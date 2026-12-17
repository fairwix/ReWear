package api

import (
	"context"
	"log/slog"
	"os"
	"time"

	"go.opentelemetry.io/contrib/bridges/otelslog"
	"go.opentelemetry.io/otel"
	"go.opentelemetry.io/otel/attribute"
	"go.opentelemetry.io/otel/exporters/otlp/otlplog/otlploghttp"
	"go.opentelemetry.io/otel/exporters/otlp/otlpmetric/otlpmetrichttp"
	"go.opentelemetry.io/otel/exporters/otlp/otlptrace/otlptracehttp"
	"go.opentelemetry.io/otel/propagation"
	sdklog "go.opentelemetry.io/otel/sdk/log"
	"go.opentelemetry.io/otel/sdk/metric"
	"go.opentelemetry.io/otel/sdk/resource"
	"go.opentelemetry.io/otel/sdk/trace"
)

// Use route templates only. The WebSocket handshake can carry a JWT in the query.
func Telemetry(name string) {
	if os.Getenv("OTEL_EXPORTER_OTLP_ENDPOINT") == "" {
		return
	}
	ctx := context.Background()
	res := resource.NewSchemaless(attribute.String("service.name", name))
	otel.SetTextMapPropagator(propagation.TraceContext{})
	if out, err := otlptracehttp.New(ctx); err == nil {
		otel.SetTracerProvider(trace.NewTracerProvider(trace.WithResource(res), trace.WithBatcher(out)))
	}
	if out, err := otlpmetrichttp.New(ctx); err == nil {
		reader := metric.NewPeriodicReader(out, metric.WithInterval(15*time.Second))
		otel.SetMeterProvider(metric.NewMeterProvider(metric.WithResource(res), metric.WithReader(reader)))
	}
	if out, err := otlploghttp.New(ctx); err == nil {
		provider := sdklog.NewLoggerProvider(sdklog.WithResource(res), sdklog.WithProcessor(sdklog.NewBatchProcessor(out)))
		slog.SetDefault(slog.New(slog.NewMultiHandler(
			slog.NewJSONHandler(os.Stdout, nil), otelslog.NewHandler(name, otelslog.WithLoggerProvider(provider)))))
	}
}
