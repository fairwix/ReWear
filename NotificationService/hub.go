package main

import (
	"bytes"
	"context"
	"encoding/json"
	"net/http"
	"sync"
	"time"

	"github.com/coder/websocket"
	"github.com/fairwix/ReWear/internal/api"
	"github.com/google/uuid"
	"go.opentelemetry.io/otel"
)

// В канале только сигнал. Сами сообщения всегда читаются из БД по порядку.
type hub struct {
	mu      sync.Mutex
	clients map[chan struct{}]string
}

func (h *hub) subscribe(user string) (chan struct{}, func()) {
	ch := make(chan struct{}, 1)
	h.mu.Lock()
	if h.clients == nil {
		h.clients = make(map[chan struct{}]string)
	}
	h.clients[ch] = user
	h.mu.Unlock()
	return ch, func() { h.mu.Lock(); delete(h.clients, ch); h.mu.Unlock() }
}

func (h *hub) notify(user string) {
	h.mu.Lock()
	defer h.mu.Unlock()
	for ch, owner := range h.clients {
		if user == owner {
			select {
			case ch <- struct{}{}:
			default:
			}
		}
	}
}

// SignalR JSON Hub Protocol, WebSockets с skipNegotiation.
type invocation struct {
	Type   int     `json:"type"`
	Target string  `json:"target"`
	ID     string  `json:"invocationId"`
	Args   []int64 `json:"arguments"`
}

func send(ctx context.Context, conn *websocket.Conn, value any) error {
	data, err := json.Marshal(value)
	if err != nil {
		return err
	}
	ctx, cancel := context.WithTimeout(ctx, 5*time.Second)
	defer cancel()
	return conn.Write(ctx, websocket.MessageText, append(data, 0x1e))
}

func readCalls(ctx context.Context, conn *websocket.Conn, out chan<- invocation) {
	defer close(out)
	for {
		kind, data, err := conn.Read(ctx)
		if err != nil || kind != websocket.MessageText || !bytes.HasSuffix(data, []byte{0x1e}) {
			return
		}
		for _, part := range bytes.Split(data[:len(data)-1], []byte{0x1e}) {
			var call invocation
			if json.Unmarshal(part, &call) != nil {
				return
			}
			select {
			case out <- call:
			case <-ctx.Done():
				return
			}
		}
	}
}

func (s *service) connect(w http.ResponseWriter, r *http.Request) {
	c := api.Authenticate(w, r, s.key)
	if c == nil {
		return
	}
	conn, err := websocket.Accept(w, r, nil)
	if err != nil {
		return
	}
	defer conn.CloseNow()
	active, _ := otel.Meter("rewear").Int64UpDownCounter("ws.connections")
	active.Add(r.Context(), 1)
	defer active.Add(context.Background(), -1)
	ctx, cancel := context.WithDeadline(r.Context(), c.ExpiresAt.Time)
	defer cancel()
	hello, stop := context.WithTimeout(ctx, 5*time.Second)
	kind, data, err := conn.Read(hello)
	stop()
	var handshake struct {
		Protocol string
		Version  int
	}
	if err != nil || kind != websocket.MessageText || !bytes.HasSuffix(data, []byte{0x1e}) ||
		json.Unmarshal(data[:len(data)-1], &handshake) != nil || handshake.Protocol != "json" || handshake.Version != 1 {
		return
	}
	if send(ctx, conn, struct{}{}) != nil {
		return
	}
	wake, unsubscribe := s.hub.subscribe(c.Subject)
	defer unsubscribe()
	calls := make(chan invocation, 16)
	go readCalls(ctx, conn, calls)
	ping := time.NewTicker(15 * time.Second)
	defer ping.Stop()
	connectionID := uuid.NewString()
	var sent, acked int64
	resumed := false
	for {
		select {
		case <-ctx.Done():
			return
		case <-ping.C:
			if send(ctx, conn, map[string]int{"type": 6}) != nil {
				return
			}
		case call, ok := <-calls:
			if !ok {
				return
			}
			if call.Type == 6 {
				continue
			}
			if call.Type != 1 || len(call.Args) != 1 || call.Args[0] < 0 {
				return
			}
			n := call.Args[0]
			switch call.Target {
			case "Resume":
				sent, acked, resumed = n, n, true
				select {
				case wake <- struct{}{}:
				default:
				}
			case "Ack":
				if !resumed || n < acked || n > sent {
					return
				}
				acked = n
			default:
				return
			}
			if call.ID != "" && send(ctx, conn, map[string]any{"type": 3, "invocationId": call.ID}) != nil {
				return
			}
		case <-wake:
			if !resumed {
				continue
			}
			items, _, err := s.list(ctx, c.Subject, sent, 0, 50, false)
			if err != nil {
				return
			}
			for _, item := range items {
				if !s.deliver(ctx, conn, connectionID, item) {
					return
				}
				sent = item.Sequence
			}
			if len(items) == 50 {
				select {
				case wake <- struct{}{}:
				default:
				}
			}
		}
	}
}

func (s *service) deliver(ctx context.Context, conn *websocket.Conn, connection string, item notification) bool {
	started := time.Now()
	err := send(ctx, conn, map[string]any{"type": 1, "target": "NotificationCreated", "arguments": []notification{item}})
	status := "FAILED"
	var sent *time.Time
	if err == nil {
		now := time.Now()
		sent = &now
		status = "SENT"
		delay, _ := otel.Meter("rewear").Float64Histogram("notification.delay")
		delay.Record(ctx, time.Since(item.CreatedAt).Seconds())
	}
	// После обрыва клиентского соединения всё равно фиксируем попытку.
	record, cancel := context.WithTimeout(context.WithoutCancel(ctx), 2*time.Second)
	defer cancel()
	_, dbErr := s.db.Exec(record, `INSERT INTO delivery_attempts(notification_id,connection_id,status,attempted_at,sent_at)
 VALUES($1,$2,$3,$4,$5)`, item.ID, connection, status, started, sent)
	return err == nil && dbErr == nil
}
