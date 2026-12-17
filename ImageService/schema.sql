CREATE TABLE IF NOT EXISTS images (
    id uuid PRIMARY KEY, object_key text NOT NULL UNIQUE,
    content_type text NOT NULL, size_bytes bigint NOT NULL CHECK(size_bytes BETWEEN 1 AND 5242880),
    etag text NOT NULL, status text NOT NULL DEFAULT 'READY' CHECK (status='READY'),
    created_at timestamptz NOT NULL DEFAULT now()
);
