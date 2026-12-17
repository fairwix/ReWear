package main

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"log/slog"
	"time"

	amqp "github.com/rabbitmq/amqp091-go"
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
	if !bound || json.Unmarshal(delivery.Body, &event) != nil || event.Type != expectedType {
		return delivery.Reject(false)
	}

	ctx, cancel := context.WithTimeout(ctx, 5*time.Second)
	defer cancel()
	if _, err := s.Process(ctx, event); errors.Is(err, errInvalid) {
		return delivery.Reject(false)
	} else if err != nil {
		// Канал закроется, и брокер вернёт неподтверждённое сообщение в очередь.
		return fmt.Errorf("persist notification: %w", err)
	}
	return delivery.Ack(false)
}
