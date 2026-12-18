package main

import (
	"context"
	"crypto/rsa"
	_ "embed"
	"encoding/json"
	"log"
	"net/http"
	"os"
	"strconv"
	"time"

	"github.com/fairwix/ReWear/internal/api"
	"github.com/golang-jwt/jwt/v5"
	"github.com/jackc/pgx/v5/pgxpool"
)

//go:embed schema.sql
var schema string

type service struct {
	db                *pgxpool.Pool
	key               *rsa.PublicKey
	cartKey, orderKey string
	hub               hub
}

func main() {
	api.HealthCommand()
	api.Telemetry("notification")
	pem, err := os.ReadFile(api.Env("JWT_PUBLIC_KEY_FILE"))
	if err != nil {
		log.Fatal(err)
	}
	key, err := jwt.ParseRSAPublicKeyFromPEM(pem)
	if err != nil || key.N.BitLen() < 2048 {
		log.Fatal("invalid RSA public key")
	}
	s := &service{db: api.Database(schema), key: key, cartKey: api.Env("CART_SERVICE_KEY"), orderKey: api.Env("ORDER_SERVICE_KEY")}
	if len(s.cartKey) < 32 || len(s.orderKey) < 32 || s.cartKey == s.orderKey {
		log.Fatal("service keys must be distinct and at least 32 bytes each")
	}
	if url := os.Getenv("RABBITMQ_URL"); url != "" {
		go s.consumeEvents(context.Background(), url)
	}
	api.Run("127.0.0.1:8082", s.routes())
}

func (s *service) routes() http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("POST /internal/events", s.receive)
	mux.HandleFunc("GET /api/notifications", s.history)
	mux.HandleFunc("GET /hubs/notifications", s.connect)
	return api.Server(s.db, mux)
}

type notification struct {
	ID         string          `json:"id"`
	Sequence   int64           `json:"sequence"`
	Type       string          `json:"type"`
	Payload    json.RawMessage `json:"payload"`
	CreatedAt  time.Time       `json:"created_at"`
	LastSentAt *time.Time      `json:"last_sent_at"`
}

func (s *service) list(ctx context.Context, user string, after, offset, limit int64, history bool) ([]notification, int64, error) {
	order := "ASC"
	if history {
		order = "DESC"
	}
	rows, err := s.db.Query(ctx, `SELECT id,sequence,type,payload,created_at,
 (SELECT max(sent_at) FROM delivery_attempts WHERE notification_id=n.id),
 (SELECT last_sequence FROM user_streams WHERE user_id=$1)
 FROM notifications n WHERE user_id=$1 AND sequence>$2
 ORDER BY sequence `+order+` LIMIT $3 OFFSET $4`, user, after, limit, offset)
	if err != nil {
		return nil, 0, err
	}
	defer rows.Close()
	items := []notification{}
	var total int64
	for rows.Next() {
		var n notification
		if err := rows.Scan(&n.ID, &n.Sequence, &n.Type, &n.Payload, &n.CreatedAt, &n.LastSentAt, &total); err != nil {
			return nil, 0, err
		}
		items = append(items, n)
	}
	if err := rows.Err(); err != nil {
		return nil, 0, err
	}
	if history && len(items) == 0 && offset > 0 {
		err = s.db.QueryRow(ctx, "SELECT count(*) FROM notifications WHERE user_id=$1", user).Scan(&total)
	}
	return items, total, err
}

func (s *service) history(w http.ResponseWriter, r *http.Request) {
	c := api.Authenticate(w, r, s.key)
	if c == nil {
		return
	}
	q := r.URL.Query()
	page, size := int64(1), int64(20)
	if q.Has("page") {
		var err error
		page, err = strconv.ParseInt(q.Get("page"), 10, 32)
		if err != nil {
			page = 0
		}
	}
	if q.Has("page_size") {
		size, _ = strconv.ParseInt(q.Get("page_size"), 10, 32)
	}
	if page < 1 || size < 1 || size > 100 {
		api.Error(w, 422, "INVALID_PAGE", "Проверьте номер и размер страницы")
		return
	}
	items, total, err := s.list(r.Context(), c.Subject, 0, (page-1)*size, size, true)
	if err != nil {
		api.Unavailable(w)
		return
	}
	api.JSON(w, 200, map[string]any{"items": items, "page": page, "total": total})
}
