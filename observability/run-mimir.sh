#!/usr/bin/env bash
set -eu
mkdir -p /data/mimir
cd /data/mimir
exec mimir -config.file=/otel-lgtm/mimir.yaml
