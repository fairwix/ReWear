CREATE TABLE IF NOT EXISTS orders (
    id uuid PRIMARY KEY, user_id uuid NOT NULL, idempotency_key text NOT NULL,
    status text NOT NULL DEFAULT 'PROCESSING' CHECK(status IN ('PROCESSING','CANCELLED','CONFIRMED')),
    total_minor bigint, reason text, created_at timestamptz NOT NULL DEFAULT now(),
    UNIQUE(user_id,idempotency_key)
);
CREATE TABLE IF NOT EXISTS order_items (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(), order_id uuid NOT NULL REFERENCES orders,
    product_id uuid NOT NULL, title_snapshot text NOT NULL, price_minor bigint NOT NULL CHECK(price_minor>0),
    UNIQUE(order_id, product_id)
);
CREATE TABLE IF NOT EXISTS checkouts (
    order_id uuid PRIMARY KEY REFERENCES orders, selection jsonb NOT NULL,
    recipient text NOT NULL, address text NOT NULL, expected_total_minor bigint NOT NULL,
    phase text NOT NULL DEFAULT 'INIT' CHECK(phase IN ('INIT','RESERVED','FINALIZING','RELEASING','DONE','CLEANED')),
    request_hash text NOT NULL, traceparent text
);
CREATE TABLE IF NOT EXISTS payment_attempts (
    order_id uuid PRIMARY KEY REFERENCES orders, result text NOT NULL CHECK(result IN ('SUCCESS','DECLINED')),
    created_at timestamptz NOT NULL DEFAULT now()
);
