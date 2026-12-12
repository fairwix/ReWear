package api

import (
	"context"
	"encoding/json"
	"io"
	"log"
	"log/slog"
	"net/http"
	"os"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5/pgxpool"
)

func Env(name string) string {
	value := os.Getenv(name)
	if value == "" {
		log.Fatal("missing ", name)
	}
	return value
}

func Database(schema string) *pgxpool.Pool {
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	cfg, err := pgxpool.ParseConfig(Env("DATABASE_URL"))
	if err != nil {
		log.Fatal("invalid DATABASE_URL")
	}
	cfg.MaxConns = 5
	db, err := pgxpool.NewWithConfig(ctx, cfg)
	if err != nil {
		log.Fatal("cannot open database")
	}
	if _, err = db.Exec(ctx, schema); err != nil {
		log.Fatal("database initialization: ", err)
	}
	return db
}

func Server(db *pgxpool.Pool, mux *http.ServeMux) http.Handler {
	mux.HandleFunc("GET /health/live", func(w http.ResponseWriter, r *http.Request) { w.WriteHeader(200) })
	mux.HandleFunc("GET /health/ready", func(w http.ResponseWriter, r *http.Request) {
		ctx, cancel := context.WithTimeout(r.Context(), time.Second)
		defer cancel()
		if db.Ping(ctx) != nil {
			Unavailable(w)
			return
		}
		w.WriteHeader(200)
	})
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		id := r.Header.Get("X-Request-Id")
		if uuid.Validate(id) != nil {
			id = uuid.NewString()
		}
		w.Header().Set("X-Request-Id", id)
		w.Header().Set("Cache-Control", "no-store")
		started := time.Now()
		mux.ServeHTTP(w, r)
		slog.Info("http", "request_id", id, "route", r.Pattern, "duration_ms", time.Since(started).Milliseconds())
	})
}

func Run(addr string, h http.Handler) {
	if v := os.Getenv("ADDR"); v != "" {
		addr = v
	}
	s := http.Server{Addr: addr, Handler: h, ReadHeaderTimeout: 5 * time.Second, ReadTimeout: 10 * time.Second, IdleTimeout: time.Minute}
	slog.SetDefault(slog.New(slog.NewJSONHandler(os.Stdout, nil)))
	log.Print("listening on ", addr)
	log.Fatal(s.ListenAndServe())
}

func Decode(w http.ResponseWriter, r *http.Request, v any) bool {
	d := json.NewDecoder(http.MaxBytesReader(w, r.Body, 64<<10))
	d.DisallowUnknownFields()
	if d.Decode(v) != nil || d.Decode(new(any)) != io.EOF {
		Error(w, 422, "INVALID_BODY", "Проверьте поля запроса")
		return false
	}
	return true
}

func JSON(w http.ResponseWriter, status int, v any) {
	w.Header().Set("Content-Type", "application/json")
	w.WriteHeader(status)
	json.NewEncoder(w).Encode(v)
}

func Error(w http.ResponseWriter, status int, code, msg string) {
	JSON(w, status, map[string]any{"error": map[string]string{"code": code, "message": msg, "request_id": w.Header().Get("X-Request-Id")}})
}

func Unavailable(w http.ResponseWriter) {
	Error(w, 503, "UNAVAILABLE", "Сервис временно недоступен")
}
