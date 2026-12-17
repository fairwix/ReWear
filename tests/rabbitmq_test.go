package tests

import (
	"bytes"
	"context"
	"encoding/json"
	"os"
	"testing"
	"time"

	"github.com/google/uuid"
	amqp "github.com/rabbitmq/amqp091-go"
)

func TestRabbitMQDelivery(t *testing.T) {
	url := os.Getenv("REWEAR_TEST_RABBITMQ_URL")
	authAddr, notificationAddr := os.Getenv("AUTH_ADDR"), os.Getenv("NOTIFICATION_ADDR")
	if url == "" || authAddr == "" || notificationAddr == "" {
		t.Skip("run scripts/test-go.sh with REWEAR_TEST_RABBITMQ_URL")
	}

	auth := "http://" + authAddr + "/api/auth/"
	creds := object{"email": uuid.NewString() + "@example.org", "password": "test-password"}
	user := request(t, auth+"register", creds, "", 201)
	token := request(t, auth+"login", creds, "", 200)["access_token"].(string)

	connection, err := amqp.Dial(url)
	if err != nil {
		t.Fatal("cannot connect to test RabbitMQ")
	}
	defer connection.Close()
	ctx, cancel := context.WithTimeout(t.Context(), 15*time.Second)
	defer cancel()

	var channel *amqp.Channel
	for {
		channel, err = connection.Channel()
		if err != nil {
			t.Fatal(err)
		}
		if _, err = channel.QueueInspect("notifications.events"); err == nil {
			break
		}
		_ = channel.Close()
		select {
		case <-ctx.Done():
			t.Fatal("notification consumer did not declare its queue", err)
		case <-time.After(50 * time.Millisecond):
		}
	}
	defer channel.Close()

	event, err := json.Marshal(object{
		"event_id": uuid.New(), "event_type": "CartItemAdded", "schema_version": 1,
		"occurred_at": time.Now(), "user_id": user["user_id"], "aggregate_id": uuid.New(),
		"payload": object{"product_id": uuid.New()},
	})
	if err != nil {
		t.Fatal(err)
	}
	malformed := []byte("{")
	for _, body := range [][]byte{event, event, malformed} {
		err = channel.PublishWithContext(ctx, "shop.events", "cart.item_added", false, false, amqp.Publishing{
			DeliveryMode: amqp.Persistent, ContentType: "application/json", Body: body,
		})
		if err != nil {
			t.Fatal(err)
		}
	}

	// Prefetch 1: попадание последнего сообщения в DLQ означает, что оба предыдущих обработаны.
	for {
		dead, ok, err := channel.Get("notifications.dead", false)
		if err != nil {
			t.Fatal(err)
		}
		if ok {
			if !bytes.Equal(dead.Body, malformed) {
				t.Fatal("unexpected message in dead-letter queue; use a fresh broker")
			}
			if err := dead.Ack(false); err != nil {
				t.Fatal(err)
			}
			break
		}
		select {
		case <-ctx.Done():
			t.Fatal("malformed event was not routed to the dead-letter queue")
		case <-time.After(50 * time.Millisecond):
		}
	}

	history := request(t, "http://"+notificationAddr+"/api/notifications", nil, token, 200)
	if history["total"] != float64(1) || len(history["items"].([]any)) != 1 {
		t.Fatalf("expected exactly one notification after redelivery: %v", history)
	}
}
