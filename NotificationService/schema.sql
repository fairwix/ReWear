CREATE TABLE IF NOT EXISTS user_streams (
    user_id uuid PRIMARY KEY,
    last_sequence bigint NOT NULL,
    updated_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS notifications (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES user_streams,
    event_id uuid UNIQUE NOT NULL,
    sequence bigint NOT NULL,
    type text NOT NULL,
    payload jsonb NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    UNIQUE(user_id, sequence)
);

CREATE TABLE IF NOT EXISTS delivery_attempts (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    notification_id uuid NOT NULL REFERENCES notifications,
    connection_id uuid NOT NULL,
    status text NOT NULL CHECK(status IN ('SENT','FAILED')),
    attempted_at timestamptz NOT NULL,
    sent_at timestamptz
);
CREATE INDEX IF NOT EXISTS attempts_by_notification ON delivery_attempts(notification_id, sent_at);
