CREATE TABLE IF NOT EXISTS carts (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid UNIQUE NOT NULL, updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS cart_items (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(), cart_id uuid NOT NULL REFERENCES carts,
    product_id uuid NOT NULL, added_at timestamptz NOT NULL DEFAULT now(),
    UNIQUE(cart_id,product_id)
);
CREATE INDEX IF NOT EXISTS cart_product ON cart_items(product_id);
CREATE TABLE IF NOT EXISTS product_availability (
    product_id uuid PRIMARY KEY, status text NOT NULL CHECK(status IN ('AVAILABLE','RESERVED','SOLD')),
    version bigint NOT NULL, updated_at timestamptz NOT NULL DEFAULT now()
);
