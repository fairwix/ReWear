CREATE TABLE IF NOT EXISTS users (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    email_normalized text UNIQUE NOT NULL,
    password_hash text NOT NULL,
    role text NOT NULL CHECK (role IN ('customer','admin')),
    failed_login_count int NOT NULL DEFAULT 0,
    locked_until timestamptz,
    created_at timestamptz NOT NULL DEFAULT now()
);

-- A login creates one session. Rotation never moves its absolute deadline.
CREATE TABLE IF NOT EXISTS refresh_sessions (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    expires_at timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS refresh_expiration ON refresh_sessions(expires_at);

-- Spent digests identify a replay until the session expires or is revoked.
CREATE TABLE IF NOT EXISTS refresh_tokens (
    digest bytea PRIMARY KEY CHECK (octet_length(digest) = 32),
    session_id uuid NOT NULL REFERENCES refresh_sessions(id) ON DELETE CASCADE,
    consumed boolean NOT NULL DEFAULT false
);
CREATE INDEX IF NOT EXISTS refresh_by_session ON refresh_tokens(session_id);
CREATE UNIQUE INDEX IF NOT EXISTS refresh_one_active ON refresh_tokens(session_id) WHERE NOT consumed;
