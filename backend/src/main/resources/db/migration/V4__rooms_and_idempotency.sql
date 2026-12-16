CREATE TABLE noddsay.rooms (
    room_id uuid PRIMARY KEY, user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id),
    team_id uuid NOT NULL REFERENCES noddsay.teams(team_id),
    auth_session_id uuid NOT NULL REFERENCES noddsay.auth_sessions(session_id),
    status varchar(10) NOT NULL CHECK (status IN ('OPEN','CLOSED')),
    current_race_id uuid, created_at timestamptz NOT NULL, expires_at timestamptz NOT NULL
);
CREATE UNIQUE INDEX rooms_one_open_per_user ON noddsay.rooms(user_id) WHERE status='OPEN';
CREATE INDEX rooms_session ON noddsay.rooms(auth_session_id) WHERE status='OPEN';
CREATE TABLE noddsay.idempotency (
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id), operation text NOT NULL, request_key uuid NOT NULL,
    body_hash char(64) NOT NULL, response text NOT NULL, encrypted boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL, PRIMARY KEY(user_id,operation,request_key)
);
