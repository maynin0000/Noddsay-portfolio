CREATE TABLE noddsay.race_results (
    result_id uuid PRIMARY KEY, race_id uuid NOT NULL UNIQUE REFERENCES noddsay.races(race_id) ON DELETE CASCADE,
    team_id uuid NOT NULL REFERENCES noddsay.teams(team_id), map_id varchar(64) NOT NULL,
    map_version varchar(64) NOT NULL, rules_version varchar(64) NOT NULL,
    status varchar(10) NOT NULL CHECK(status IN ('PENDING','ACCEPTED','HELD','REJECTED')),
    duration_ms bigint NOT NULL CHECK(duration_ms>0), batch_count integer NOT NULL CHECK(batch_count BETWEEN 1 AND 64),
    body_hash char(64) NOT NULL, submitted_at timestamptz NOT NULL, validated_at timestamptz,
    sync_rate double precision, player1_strokes integer, player2_strokes integer,
    reason_codes jsonb NOT NULL DEFAULT '[]', attempts integer NOT NULL DEFAULT 0, next_attempt_at timestamptz NOT NULL
);
CREATE INDEX results_pending ON noddsay.race_results(next_attempt_at,submitted_at) WHERE status='PENDING';
CREATE INDEX results_ranking ON noddsay.race_results(map_id,map_version,rules_version,submitted_at) WHERE status='ACCEPTED';
