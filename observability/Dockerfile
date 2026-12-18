FROM grafana/mimir:2.17.3 AS mimir
FROM grafana/otel-lgtm@sha256:6e5adca86c16a083ab3b0b64a2b023e0edf2ab4aafd2135482fabc2e0e443de2
COPY --from=mimir /bin/mimir /usr/local/bin/mimir
COPY mimir.yaml ./
COPY rewear.json load.json ./dashboards/
COPY --chmod=755 run-mimir.sh ./run-prometheus.sh
COPY dashboards.yaml ./grafana/conf/provisioning/dashboards/rewear.yaml
RUN sed -i 's|9090/api/v1/status/runtimeinfo|9090/ready|' run-all.sh && \
    sed -i 's|9090/api/v1/otlp|9090/otlp|' otelcol-config.yaml && \
    sed -i 's|9090/api/v1/write|9090/api/v1/push|' tempo-config.yaml && \
    sed -i -e 's|127.0.0.1:9090|127.0.0.1:9090/prometheus|' grafana/conf/provisioning/datasources/grafana-datasources.yaml
RUN sed -i 's|9090/-/ready|9090/ready|' docker/healthcheck.sh
HEALTHCHECK --interval=10s --timeout=5s --start-period=60s --start-interval=3s CMD ["/otel-lgtm/docker/healthcheck.sh"]
