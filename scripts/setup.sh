#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
umask 077
./scripts/setup-go.sh
chmod 644 .local-go/public.pem
for key in CART_DB_PASSWORD ORDER_DB_PASSWORD IMAGE_DB_PASSWORD CATALOG_DB_PASSWORD CATALOG_SERVICE_KEY AWS_SECRET_ACCESS_KEY ADMIN_PASSWORD DEMO_PASSWORD; do
    if ! grep -q "^$key=" .local-go/services.env; then
        printf '%s=%s\n' "$key" "$(openssl rand -hex 20)" >> .local-go/services.env
    fi
done
if ! grep -q '^AWS_ACCESS_KEY_ID=' .local-go/services.env; then
    printf 'AWS_ACCESS_KEY_ID=%s\n' "$(openssl rand -hex 10)" >> .local-go/services.env
fi
