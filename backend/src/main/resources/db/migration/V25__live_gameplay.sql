-- Mutable, cumulative live snapshots. Final gameplay_logs remain immutable.
CREATE TABLE noddsay.gameplay_live_sessions (
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    event_id uuid NOT NULL,
    sequence bigint NOT NULL CHECK(sequence >= 0),
    received_at timestamptz NOT NULL DEFAULT now(),
    body jsonb NOT NULL,
    PRIMARY KEY(user_id,event_id)
);
CREATE INDEX gameplay_live_received_idx ON noddsay.gameplay_live_sessions(received_at);
CREATE INDEX gameplay_live_started_idx ON noddsay.gameplay_live_sessions((body->>'startedAt'));

-- No automatic grants: an operator explicitly grants/revokes a developer account.
CREATE TABLE noddsay.developer_accounts (
    user_id uuid PRIMARY KEY REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    granted_at timestamptz NOT NULL DEFAULT now()
);
