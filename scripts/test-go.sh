#!/bin/sh
set -eu
export GOWORK=off
cd "$(dirname "$0")/.."
work=$(mktemp -d /tmp/rewear.XXXXXXXX)
cleanup() {
  for pid in ${auth_pid:-} ${notification_pid:-}; do
    kill "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
  done
  if [ -f "$work/db/postmaster.pid" ]; then
    pg_ctl -D "$work/db" -m fast -w stop >/dev/null
  fi
  rm -rf "$work"
}
trap cleanup EXIT
trap 'exit 1' INT TERM

go build -race -o "$work/auth" ./AuthService
go build -race -o "$work/notification" ./NotificationService
initdb -D "$work/db" -A trust -U rewear --no-locale -E UTF8 >/dev/null
pg_ctl -D "$work/db" -l "$work/postgres.log" -o "-k $work -h ''" -w start
export PGHOST="$work" PGUSER=rewear PGPORT=5432
createdb auth_test
createdb notification_test
openssl genrsa -out "$work/private.pem" 2048 2>/dev/null
openssl rsa -in "$work/private.pem" -pubout -out "$work/public.pem" 2>/dev/null
export CART_SERVICE_KEY=$(openssl rand -hex 32)
export ORDER_SERVICE_KEY=$(openssl rand -hex 32)
export ADMIN_PASSWORD=$(openssl rand -hex 20)
export ADMIN_EMAIL=admin@example.org
export AUTH_ADDR=127.0.0.1:18081 NOTIFICATION_ADDR=127.0.0.1:18082
export GORACE="log_path=$work/race halt_on_error=1"
DATABASE_URL="dbname=auth_test" "$work/auth" create-admin
DATABASE_URL="dbname=auth_test" JWT_PRIVATE_KEY_FILE="$work/private.pem" ADDR=$AUTH_ADDR "$work/auth" > "$work/auth.log" &
auth_pid=$!
DATABASE_URL="dbname=notification_test" JWT_PUBLIC_KEY_FILE="$work/public.pem" ADDR=$NOTIFICATION_ADDR RABBITMQ_URL=${REWEAR_TEST_RABBITMQ_URL:-} "$work/notification" > "$work/notification.log" &
notification_pid=$!
for addr in "$AUTH_ADDR" "$NOTIFICATION_ADDR"; do
  tries=0
  until curl -fs "http://$addr/health/ready"; do
    tries=$((tries+1))
    if [ "$tries" -ge 10 ]; then echo "Service unavailable: $addr"; exit 1; fi
    sleep 1
  done
done
kill -0 "$auth_pid" "$notification_pid"
go test -race -count=1 -v ./...
if ls "$work"/race.* >/dev/null 2>&1; then cat "$work"/race.*; exit 1; fi
