package main

import (
	"encoding/json"
	"testing"
	"time"

	"github.com/google/uuid"
)

func TestEvents(t *testing.T) {
	id := uuid.New()
	for name, payload := range map[string]any{
		"CartItemAdded":               map[string]any{"product_id": id},
		"CartItemAvailabilityChanged": map[string]any{"product_id": id, "status": "SOLD", "version": 2, "source_event_id": uuid.New()},
		"OrderConfirmed":              map[string]any{"order_id": id, "total_minor": 123, "currency": "RUB"},
		"OrderReserved":               map[string]any{"order_id": id, "total_minor": 123, "product_ids": []uuid.UUID{uuid.New()}},
		"OrderCancelled":              map[string]any{"order_id": id, "reason": "PRICE_CHANGED"},
	} {
		data, _ := json.Marshal(payload)
		e := Event{uuid.New(), name, 1, time.Now(), uuid.New(), id, data}
		if !e.valid() {
			t.Error(name)
		}
		e.Payload = json.RawMessage("{}")
		if e.valid() {
			t.Error("accepted empty payload", name)
		}
	}
}
