-- Additive only: existing summaries, raw receipts and file paths remain unchanged.
-- A reservation also protects a file published before the final DB commit failed.
CREATE TABLE noddsay.camera_storage_reservations (
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    event_id uuid NOT NULL,
    summary_sha256 char(64) NOT NULL,
    log_sha256 char(64) NOT NULL,
    log_key text NOT NULL UNIQUE,
    log_bytes integer NOT NULL CHECK (log_bytes BETWEEN 1 AND 5242880),
    updated_at timestamptz NOT NULL,
    PRIMARY KEY (user_id,event_id)
);
CREATE INDEX camera_storage_reservation_age_idx ON noddsay.camera_storage_reservations(updated_at);
