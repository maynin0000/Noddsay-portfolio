CREATE TABLE noddsay.camera_log_summaries (
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    event_id uuid NOT NULL,
    created_at timestamptz NOT NULL,
    raw_expires_at timestamptz NOT NULL,
    client_version varchar(128) NOT NULL,
    map_id varchar(128) NOT NULL,
    map_version varchar(128) NOT NULL,
    rules_version varchar(128) NOT NULL,
    duration_ms bigint NOT NULL CHECK (duration_ms BETWEEN 0 AND 86400000),
    camera_name varchar(128) NOT NULL,
    summary jsonb NOT NULL,
    summary_sha256 char(64) NOT NULL,
    log_key text UNIQUE,
    log_bytes integer CHECK (log_bytes BETWEEN 1 AND 5242880),
    log_sha256 char(64),
    PRIMARY KEY (user_id, event_id),
    CHECK (log_key IS NULL OR (log_bytes IS NOT NULL AND log_sha256 IS NOT NULL))
);
CREATE INDEX camera_log_expiry_idx ON noddsay.camera_log_summaries(raw_expires_at) WHERE log_key IS NOT NULL;
CREATE INDEX camera_log_created_idx ON noddsay.camera_log_summaries(created_at);

-- Counts attempts (including duplicates and invalid payloads), independently of storage rollback.
CREATE TABLE noddsay.camera_log_rate_limits (
    user_id uuid PRIMARY KEY REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    window_start timestamptz NOT NULL,
    attempts integer NOT NULL CHECK (attempts > 0)
);
