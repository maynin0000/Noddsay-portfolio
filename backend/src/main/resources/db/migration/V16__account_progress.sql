CREATE TABLE noddsay.user_achievements (
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    achievement_id varchar(64) NOT NULL REFERENCES noddsay.achievements(achievement_id),
    progress_value bigint NOT NULL DEFAULT 0 CHECK (progress_value >= 0),
    achieved_at timestamptz,
    updated_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (user_id,achievement_id)
);
-- Minimal durable deduplication receipt, not a match history: no map, scores, photos or raw events.
-- Do not expire receipts independently of the account, or an old retry could award progress twice.
CREATE TABLE noddsay.progress_receipts (
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    event_id uuid NOT NULL,
    body_hash char(64) NOT NULL,
    response jsonb NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (user_id,event_id)
);
CREATE INDEX progress_receipts_rate_idx ON noddsay.progress_receipts(user_id,created_at);
