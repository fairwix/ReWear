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
	"go.opentelemetry.io/otel"
	"go.opentelemetry.io/otel/attribute"
	"go.opentelemetry.io/otel/metric"
	"go.opentelemetry.io/otel/propagation"
	"go.opentelemetry.io/otel/trace"
)

func HealthCommand() {
	if len(os.Args) != 2 || os.Args[1] != "health" {
		return
	}
	client := http.Client{Timeout: 2 * time.Second}
	response, err := client.Get("http://127.0.0.1:8080/health/ready")
	if err != nil || response.StatusCode != http.StatusOK {
		os.Exit(1)
	}
	response.Body.Close()
	os.Exit(0)
}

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

type statusWriter struct {
	http.ResponseWriter
	code int
}

func (w *statusWriter) WriteHeader(code int)        { w.code = code; w.ResponseWriter.WriteHeader(code) }
func (w *statusWriter) Unwrap() http.ResponseWriter { return w.ResponseWriter }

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
	duration, _ := otel.Meter("rewear").Float64Histogram("http.server.request.duration", metric.WithUnit("s"))
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path != "/hubs/notifications" {
			ctx, cancel := context.WithTimeout(r.Context(), 15*time.Second)
			defer cancel()
			r = r.WithContext(ctx)
		}
		id := r.Header.Get("X-Request-Id")
		if uuid.Validate(id) != nil {
			id = uuid.NewString()
		}
		w.Header().Set("X-Request-Id", id)
		w.Header().Set("Cache-Control", "no-store")
		started := time.Now()
		ctx := otel.GetTextMapPropagator().Extract(r.Context(), propagation.HeaderCarrier(r.Header))
		_, route := mux.Handler(r)
		ctx, span := otel.Tracer("rewear").Start(ctx, route, trace.WithSpanKind(trace.SpanKindServer))
		defer span.End()
		result := &statusWriter{w, http.StatusOK}
		if r.URL.Path == "/hubs/notifications" {
			mux.ServeHTTP(w, r.WithContext(ctx))
			return
		}
		mux.ServeHTTP(result, r.WithContext(ctx))
		status := attribute.Int("http.response.status_code", result.code)
		span.SetAttributes(status, attribute.String("http.route", route))
		duration.Record(ctx, time.Since(started).Seconds(), metric.WithAttributes(status, attribute.String("http.route", route)))
		slog.InfoContext(ctx, "http", "request_id", id, "route", route, "status", result.code, "duration_ms", time.Since(started).Milliseconds())
	})
}

func Run(addr string, h http.Handler) {
	if v := os.Getenv("ADDR"); v != "" {
		addr = v
	}
	s := http.Server{
		Addr: addr, Handler: h,
		ReadHeaderTimeout: 5 * time.Second,
		ReadTimeout:       10 * time.Second,
		WriteTimeout:      20 * time.Second,
		IdleTimeout:       time.Minute,
		MaxHeaderBytes:    32 << 10,
	}
	if os.Getenv("OTEL_EXPORTER_OTLP_ENDPOINT") == "" {
		slog.SetDefault(slog.New(slog.NewJSONHandler(os.Stdout, nil)))
	}
	log.Print("listening on ", addr)
	log.Fatal(s.ListenAndServe())
}

const MaxJSONBytes = 64 << 10

// DecodeOne validates the same single-document contract on HTTP and AMQP.
// The caller bounds the reader before decoding.
func DecodeOne(r io.Reader, v any) bool {
	d := json.NewDecoder(r)
	d.DisallowUnknownFields()
	return d.Decode(v) == nil && d.Decode(new(any)) == io.EOF
}

func Decode(w http.ResponseWriter, r *http.Request, v any) bool {
	if !DecodeOne(http.MaxBytesReader(w, r.Body, MaxJSONBytes), v) {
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
