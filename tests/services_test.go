package tests

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"maps"
	"net/http"
	"os"
	"strings"
	"testing"
	"time"

	"github.com/coder/websocket"
	"github.com/google/uuid"
)

type object = map[string]any

var client = http.Client{Timeout: 5 * time.Second}

func request(t *testing.T, url string, body object, key string, status int) object {
	t.Helper()
	method := "GET"
	if body != nil {
		method = "POST"
	}
	data, _ := json.Marshal(body)
	req, err := http.NewRequest(method, url, bytes.NewReader(data))
	if err != nil {
		t.Fatal(err)
	}
	req.Header.Set("Content-Type", "application/json")
	if strings.HasSuffix(url, "/internal/events") {
		req.Header.Set("X-Service-Key", key)
	} else if key != "" {
		req.Header.Set("Authorization", "Bearer "+key)
	}
	res, err := client.Do(req)
	if err != nil {
		t.Fatal(err)
	}
	defer res.Body.Close()
	var out object
	if err = json.NewDecoder(res.Body).Decode(&out); err != nil {
		t.Fatal(err)
	}
	if res.Header.Get("Cache-Control") != "no-store" {
		t.Fatal("private response missing no-store")
	}
	if res.StatusCode != status {
		t.Fatalf("%s: got %d, want %d", url, res.StatusCode, status)
	}
	if status >= 400 && out["error"].(object)["request_id"] != res.Header.Get("X-Request-Id") {
		t.Fatal("request id mismatch")
	}
	return out
}

func connect(t *testing.T, ctx context.Context, addr, token string, after int) *websocket.Conn {
	t.Helper()
	conn, _, err := websocket.Dial(ctx, "ws://"+addr+"/hubs/notifications", &websocket.DialOptions{HTTPHeader: http.Header{"Authorization": {"Bearer " + token}}})
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { conn.CloseNow() })
	send(t, ctx, conn, `{"protocol":"json","version":1}`)
	if _, msg, err := conn.Read(ctx); err != nil || string(msg) != "{}\x1e" {
		t.Fatal("handshake", err)
	}
	send(t, ctx, conn, fmt.Sprintf(`{"type":1,"target":"Resume","arguments":[%d],"invocationId":"1"}`, after))
	if _, msg, err := conn.Read(ctx); err != nil || !bytes.Contains(msg, []byte(`"type":3`)) {
		t.Fatal("resume", err)
	}
	return conn
}

func send(t *testing.T, ctx context.Context, c *websocket.Conn, msg string) {
	t.Helper()
	if err := c.Write(ctx, websocket.MessageText, []byte(msg+"\x1e")); err != nil {
		t.Fatal(err)
	}
}

func receive(t *testing.T, ctx context.Context, c *websocket.Conn, seq int) {
	t.Helper()
	_, data, err := c.Read(ctx)
	if err != nil {
		t.Fatal(err)
	}
	var msg struct {
		Target    string
		Arguments []struct{ Sequence int }
	}
	if json.Unmarshal(bytes.TrimSuffix(data, []byte{30}), &msg) != nil || msg.Target != "NotificationCreated" || len(msg.Arguments) != 1 || msg.Arguments[0].Sequence != seq {
		t.Fatalf("unexpected push: %s", data)
	}
	send(t, ctx, c, fmt.Sprintf(`{"type":1,"target":"Ack","arguments":[%d],"invocationId":"2"}`, seq))
	if _, msg, err := c.Read(ctx); err != nil || !bytes.Contains(msg, []byte(`"type":3`)) {
		t.Fatal("ack", err)
	}
}

func TestServices(t *testing.T) {
	if os.Getenv("AUTH_ADDR") == "" || os.Getenv("NOTIFICATION_ADDR") == "" {
		t.Skip("run scripts/test-go.sh")
	}
	auth := "http://" + os.Getenv("AUTH_ADDR") + "/api/auth/"
	addr := os.Getenv("NOTIFICATION_ADDR")
	history := "http://" + addr + "/api/notifications"
	events := "http://" + addr + "/internal/events"
	cart, order := os.Getenv("CART_SERVICE_KEY"), os.Getenv("ORDER_SERVICE_KEY")
	creds := object{"email": "Alice@example.org", "password": "correct-password"}
	request(t, auth+"register", object{"email": "alice@example.org", "password": "correct-password", "role": "admin"}, "", 422)
	user := request(t, auth+"register", creds, "", 201)
	creds["email"] = "alice@example.org"
	request(t, auth+"register", creds, "", 409)
	token := request(t, auth+"login", creds, "", 200)["access_token"].(string)
	me := request(t, auth+"me", nil, token, 200)
	if me["id"] != user["user_id"] || me["role"] != "customer" || me["email"] != creds["email"] {
		t.Fatal("wrong profile")
	}
	admin := request(t, auth+"login", object{"email": os.Getenv("ADMIN_EMAIL"), "password": os.Getenv("ADMIN_PASSWORD")}, "", 200)["access_token"].(string)
	if request(t, auth+"me", nil, admin, 200)["role"] != "admin" {
		t.Fatal("bootstrap failed")
	}
	request(t, history, nil, "", 401)
	request(t, history, nil, token+"x", 401)
	request(t, history+"?page=0", nil, token, 422)
	event := object{"event_id": uuid.New(), "event_type": "CartItemAdded", "schema_version": 1, "occurred_at": time.Now(), "user_id": me["id"], "aggregate_id": uuid.New(), "payload": object{"product_id": uuid.New()}}
	request(t, events, event, "", 401)
	request(t, events, event, order, 403)
	request(t, events, object{"event_type": "CartItemAdded"}, cart, 422)
	extra := maps.Clone(event)
	extra["payload"] = object{"product_id": uuid.New(), "address": "not part of the v1 contract"}
	request(t, events, extra, cart, 422)
	request(t, auth+"register", object{"email": "bob@example.org", "password": strings.Repeat("x", 70000)}, "", 422)
	ctx, cancel := context.WithTimeout(t.Context(), 10*time.Second)
	defer cancel()
	// Browsers must not be allowed to open a hub from a different origin.
	crossOrigin, res, err := websocket.Dial(ctx, "ws://"+addr+"/hubs/notifications", &websocket.DialOptions{
		HTTPHeader: http.Header{"Authorization": {"Bearer " + token}, "Origin": {"https://other.invalid"}},
	})
	if crossOrigin != nil {
		crossOrigin.CloseNow()
	}
	if err == nil || res == nil || res.StatusCode != http.StatusForbidden {
		t.Fatal("wrong cross-origin policy")
	}
	conn := connect(t, ctx, addr, token, 0)
	request(t, events, event, cart, 201)
	receive(t, ctx, conn, 1)
	conn.CloseNow()
	request(t, events, event, cart, 200)
	event["event_id"] = uuid.New()
	event["event_type"] = "OrderConfirmed"
	event["payload"] = object{"order_id": event["aggregate_id"], "total_minor": 100, "currency": "RUB"}
	request(t, events, event, order, 201)
	resumed := connect(t, ctx, addr, token, 1)
	receive(t, ctx, resumed, 2)
	resumed.CloseNow()
	page := request(t, history+"?page=2&page_size=1", nil, token, 200)
	item := page["items"].([]any)[0].(object)
	if page["total"] != float64(2) || item["sequence"] != float64(1) || item["last_sent_at"] == nil {
		t.Fatal(page)
	}
	if request(t, history+"?user_id="+me["id"].(string), nil, admin, 200)["total"] != float64(0) {
		t.Fatal("other user's history")
	}
	t.Run("parallel delivery", func(t *testing.T) {
		for i := 0; i < 12; i++ {
			t.Run(fmt.Sprint(i), func(t *testing.T) {
				t.Parallel()
				copy := maps.Clone(event)
				copy["event_id"] = uuid.New()
				request(t, events, copy, order, 201)
				request(t, events, copy, order, 200)
			})
		}
	})
	items := request(t, history, nil, token, 200)["items"].([]any)
	if len(items) != 14 {
		t.Fatalf("got %d notifications", len(items))
	}
	for i, item := range items {
		if item.(object)["sequence"] != float64(14-i) {
			t.Fatal("sequence gap")
		}
	}
	for i := 0; i < 5; i++ {
		request(t, auth+"login", object{"email": creds["email"], "password": "wrong-password"}, "", 401)
	}
	request(t, auth+"login", creds, "", 401)
}
