#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
umask 077
mkdir -p "${REWEAR_STATE_DIR:-.local-go}"
cd "${REWEAR_STATE_DIR:-.local-go}"
if [ ! -f private.pem ]; then
  openssl genrsa -out private.pem 2048
fi
if [ ! -f public.pem ] || [ private.pem -nt public.pem ]; then
  openssl rsa -in private.pem -pubout -out public.pem
fi
if [ ! -f services.env ]; then
  {
    echo "LOCAL_UID=$(id -u)"
    echo "LOCAL_GID=$(id -g)"
    for name in AUTH_DB_PASSWORD NOTIFICATION_DB_PASSWORD CART_SERVICE_KEY ORDER_SERVICE_KEY; do
      value=$(openssl rand -hex 32)
      echo "$name=$value"
    done
  } > services.env
fi
if ! grep -q '^RABBITMQ_PASSWORD=' services.env; then
  value=$(openssl rand -hex 32)
  printf 'RABBITMQ_PASSWORD=%s\n' "$value" >> services.env
fi
