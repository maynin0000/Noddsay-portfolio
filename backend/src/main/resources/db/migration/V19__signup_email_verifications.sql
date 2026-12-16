-- One row per normalized address serializes resends and concurrent verification.
CREATE TABLE noddsay.signup_email_verifications (
    email varchar(254) PRIMARY KEY,
    last_sent_at timestamptz NOT NULL,
    window_start timestamptz NOT NULL,
    send_count integer NOT NULL CHECK (send_count BETWEEN 1 AND 5),
    code_mac char(64),
    failures integer NOT NULL DEFAULT 0 CHECK (failures BETWEEN 0 AND 5),
    proof_hash char(64),
    proof_expires_at timestamptz,
    CHECK ((proof_hash IS NULL) = (proof_expires_at IS NULL))
);
CREATE INDEX signup_email_last_sent_idx ON noddsay.signup_email_verifications(last_sent_at);
