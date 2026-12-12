package main

import (
	"context"
	"crypto/subtle"
	"encoding/json"
	"errors"
	"net/http"
	"time"

	"github.com/fairwix/ReWear/internal/api"
	"github.com/google/uuid"
)

type Event struct {
	ID         uuid.UUID       `json:"event_id"`
	Type       string          `json:"event_type"`
	Version    int             `json:"schema_version"`
	OccurredAt time.Time       `json:"occurred_at"`
	User       uuid.UUID       `json:"user_id"`
	Aggregate  uuid.UUID       `json:"aggregate_id"`
	Payload    json.RawMessage `json:"payload"`
}

func (s *service) receive(w http.ResponseWriter, r *http.Request) {
	key := []byte(r.Header.Get("X-Service-Key"))
	cart := subtle.ConstantTimeCompare(key, []byte(s.cartKey)) == 1
	order := subtle.ConstantTimeCompare(key, []byte(s.orderKey)) == 1
	if !cart && !order {
		api.Error(w, 401, "INVALID_KEY", "Требуется сервисный ключ")
		return
	}
	var e Event
	if !api.Decode(w, r, &e) {
		return
	}
	if cart && e.publisher() != "cart" || order && e.publisher() != "order" {
		api.Error(w, 403, "FORBIDDEN", "Событие не разрешено для этого сервиса")
		return
	}
	created, err := s.Process(r.Context(), e)
	if errors.Is(err, errInvalid) {
		api.Error(w, 422, "INVALID_EVENT", "Проверьте поля события")
		return
	}
	if err != nil {
		api.Unavailable(w)
		return
	}
	status := 200
	if created {
		status = 201
	}
	api.JSON(w, status, map[string]bool{"created": created})
}

func (e Event) publisher() string {
	switch e.Type {
	case "CartItemAdded", "CartItemAvailabilityChanged":
		return "cart"
	case "OrderReserved", "OrderConfirmed", "OrderCancelled":
		return "order"
	}
	return ""
}

var errInvalid = errors.New("invalid event")

func (e Event) valid() bool {
	if e.Version != 1 || e.OccurredAt.IsZero() || e.User == uuid.Nil || e.Aggregate == uuid.Nil || e.ID == uuid.Nil {
		return false
	}
	var p struct {
		Product  uuid.UUID   `json:"product_id"`
		Products []uuid.UUID `json:"product_ids"`
		Order    uuid.UUID   `json:"order_id"`
		Source   uuid.UUID   `json:"source_event_id"`
		Status   string      `json:"status"`
		Version  int64       `json:"version"`
		Total    *int64      `json:"total_minor"`
		Currency string      `json:"currency"`
		Reason   string      `json:"reason"`
	}
	if json.Unmarshal(e.Payload, &p) != nil {
		return false
	}
	switch e.Type {
	case "CartItemAdded":
		return p.Product != uuid.Nil
	case "CartItemAvailabilityChanged":
		return p.Product != uuid.Nil && p.Source != uuid.Nil && p.Version > 0 && (p.Status == "AVAILABLE" || p.Status == "RESERVED" || p.Status == "SOLD")
	case "OrderReserved":
		for _, id := range p.Products {
			if id == uuid.Nil {
				return false
			}
		}
		return p.Order == e.Aggregate && len(p.Products) > 0 && p.Total != nil && *p.Total >= 0
	case "OrderConfirmed":
		return p.Order == e.Aggregate && p.Total != nil && *p.Total >= 0 && p.Currency == "RUB"
	case "OrderCancelled":
		return p.Order == e.Aggregate && p.Reason != ""
	}
	return false
}

// Process вызывается для одной доставки. Дубль откатывает и выдачу номера.
func (s *service) Process(ctx context.Context, e Event) (bool, error) {
	if !e.valid() {
		return false, errInvalid
	}
	tx, err := s.db.Begin(ctx)
	if err != nil {
		return false, err
	}
	defer tx.Rollback(ctx)
	var seq int64
	err = tx.QueryRow(ctx, `INSERT INTO user_streams(user_id,last_sequence) VALUES($1,1)
 ON CONFLICT(user_id) DO UPDATE SET last_sequence=user_streams.last_sequence+1,updated_at=now()
 RETURNING last_sequence`, e.User).Scan(&seq)
	if err != nil {
		return false, err
	}
	result, err := tx.Exec(ctx, `INSERT INTO notifications(user_id,event_id,sequence,type,payload)
 VALUES($1,$2,$3,$4,$5) ON CONFLICT(event_id) DO NOTHING`, e.User, e.ID, seq, e.Type, e.Payload)
	if err != nil {
		return false, err
	}
	created := result.RowsAffected() == 1
	if created {
		err = tx.Commit(ctx)
	} else {
		err = tx.Rollback(ctx)
	}
	if err != nil {
		return false, err
	}
	s.hub.notify(e.User.String())
	return created, nil
}
