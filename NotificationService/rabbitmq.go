package main

import (
	"bytes"
	"context"
	"errors"
	"fmt"
	"log/slog"
	"time"

	"github.com/fairwix/ReWear/internal/api"
	amqp "github.com/rabbitmq/amqp091-go"
	"go.opentelemetry.io/otel"
	"go.opentelemetry.io/otel/propagation"
	"go.opentelemetry.io/otel/trace"
)

const (
	eventsExchange = "shop.events"
	eventsQueue    = "notifications.events"
	deadQueue      = "notifications.dead"
)

var notificationBindings = map[string]string{
	"cart.item_added":                "CartItemAdded",
	"cart.item_availability_changed": "CartItemAvailabilityChanged",
	"order.reserved":                 "OrderReserved",
	"order.confirmed":                "OrderConfirmed",
	"order.cancelled":                "OrderCancelled",
}

func (s *service) consumeEvents(ctx context.Context, url string) {
	for ctx.Err() == nil {
		err := s.consumeEventsOnce(ctx, url)
		if ctx.Err() != nil {
			return
		}

		slog.Warn("RabbitMQ consumer restarting", "error", err)
		timer := time.NewTimer(2 * time.Second)
		select {
		case <-ctx.Done():
			timer.Stop()
			return
		case <-timer.C:
		}
	}
}

func (s *service) consumeEventsOnce(ctx context.Context, url string) error {
	connection, err := amqp.DialConfig(url, amqp.Config{
		Dial:      amqp.DefaultDial(5 * time.Second),
		Heartbeat: 10 * time.Second,
	})
	if err != nil {
		// Ошибка разбора URL может содержать реквизиты подключения.
		return errors.New("cannot connect to RabbitMQ")
	}
	defer func() { _ = connection.CloseDeadline(time.Now().Add(2 * time.Second)) }()

	channel, err := connection.Channel()
	if err != nil {
		return err
	}
	if err := declareNotificationQueues(channel); err != nil {
		return err
	}
	if err := channel.Qos(1, 0, false); err != nil {
		return err
	}

	deliveries, err := channel.ConsumeWithContext(ctx, eventsQueue, "", false, false, false, false, nil)
	if err != nil {
		return err
	}

	for {
		select {
		case <-ctx.Done():
			return ctx.Err()
		case delivery, ok := <-deliveries:
			if !ok {
				return errors.New("RabbitMQ closed deliveries")
			}
			if err := s.processDelivery(ctx, delivery); err != nil {
				return err
			}
		}
	}
}

func declareNotificationQueues(channel *amqp.Channel) error {
	if err := channel.ExchangeDeclare(eventsExchange, "topic", true, false, false, false, nil); err != nil {
		return err
	}
	if _, err := channel.QueueDeclare(deadQueue, true, false, false, false, nil); err != nil {
		return err
	}
	deadLetter := amqp.Table{
		"x-dead-letter-exchange":    "",
		"x-dead-letter-routing-key": deadQueue,
	}
	if _, err := channel.QueueDeclare(eventsQueue, true, false, false, false, deadLetter); err != nil {
		return err
	}
	for key := range notificationBindings {
		if err := channel.QueueBind(eventsQueue, key, eventsExchange, false, nil); err != nil {
			return err
		}
	}
	return nil
}

func (s *service) processDelivery(ctx context.Context, delivery amqp.Delivery) error {
	var event Event
	expectedType, bound := notificationBindings[delivery.RoutingKey]
	if !bound || len(delivery.Body) > api.MaxJSONBytes ||
		!api.DecodeOne(bytes.NewReader(delivery.Body), &event) || event.Type != expectedType {
		return delivery.Reject(false)
	}

	var parent string
	switch raw := delivery.Headers["traceparent"].(type) {
	case string:
		parent = raw
	case []byte:
		parent = string(raw)
	}
	ctx = otel.GetTextMapPropagator().Extract(ctx, propagation.MapCarrier{"traceparent": parent})
	ctx, span := otel.Tracer("rewear").Start(ctx, delivery.RoutingKey, trace.WithSpanKind(trace.SpanKindConsumer))
	defer span.End()
	ctx, cancel := context.WithTimeout(ctx, 5*time.Second)
	defer cancel()
	if _, err := s.Process(ctx, event); errors.Is(err, errInvalid) {
		return delivery.Reject(false)
	} else if err != nil {
		// Канал закроется, и брокер вернёт неподтверждённое сообщение в очередь.
		return fmt.Errorf("persist notification: %w", err)
	}
	slog.InfoContext(ctx, "notification saved", "event_id", event.ID, "event_type", event.Type)
	return delivery.Ack(false)
}
