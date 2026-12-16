-- Epochs revoke web, access and refresh sessions atomically, including in-flight token issuance.
ALTER TABLE noddsay.accounts ADD COLUMN credential_version bigint NOT NULL DEFAULT 0;
ALTER TABLE noddsay.auth_sessions ADD COLUMN credential_version bigint NOT NULL DEFAULT 0;

-- All syntactically valid addresses use the same queue/rate-limit path, regardless of account existence.
CREATE TABLE noddsay.password_reset_requests (
    email varchar(254) PRIMARY KEY,
    request_id uuid NOT NULL,
    requested_at timestamptz NOT NULL,
    window_start timestamptz NOT NULL,
    send_count integer NOT NULL CHECK (send_count BETWEEN 1 AND 5),
    delivery_state varchar(16) NOT NULL CHECK (delivery_state IN ('QUEUED','SENDING','SENT','FAILED','IGNORED','VERIFIED','CONSUMED')),
    user_id uuid REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    credential_version bigint,
    code_mac char(64),
    failures integer NOT NULL DEFAULT 0 CHECK (failures BETWEEN 0 AND 5),
    proof_hash char(64) UNIQUE,
    proof_expires_at timestamptz
);
CREATE INDEX password_reset_queue_idx ON noddsay.password_reset_requests(requested_at) WHERE delivery_state = 'QUEUED';
