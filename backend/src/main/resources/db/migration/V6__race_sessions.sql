CREATE TABLE noddsay.races (
    race_id uuid PRIMARY KEY, room_id uuid NOT NULL REFERENCES noddsay.rooms(room_id),
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id), team_id uuid NOT NULL REFERENCES noddsay.teams(team_id),
    map_snapshot jsonb NOT NULL, client_version varchar(64) NOT NULL, platform varchar(10) NOT NULL,
    status varchar(10) NOT NULL CHECK(status IN ('READY','RUNNING','FINISHED','ABORTED','EXPIRED')),
    created_at timestamptz NOT NULL, ready_expires_at timestamptz NOT NULL,
    started_at timestamptz, submission_deadline timestamptz, token_hash char(64) NOT NULL,
    abort_reason varchar(32)
);
CREATE UNIQUE INDEX races_one_active_per_room ON noddsay.races(room_id) WHERE status IN ('READY','RUNNING');
CREATE INDEX races_owner ON noddsay.races(user_id);
