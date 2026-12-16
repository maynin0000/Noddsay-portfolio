CREATE TABLE noddsay.race_log_batches (
    race_id uuid NOT NULL REFERENCES noddsay.races(race_id) ON DELETE CASCADE,
    batch_index integer NOT NULL CHECK(batch_index BETWEEN 0 AND 63),
    content_sha256 char(64) NOT NULL, payload jsonb NOT NULL,
    event_count integer NOT NULL CHECK(event_count BETWEEN 1 AND 500), received_at timestamptz NOT NULL,
    PRIMARY KEY(race_id,batch_index)
);
