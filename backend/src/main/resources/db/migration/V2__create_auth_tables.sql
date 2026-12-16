CREATE TABLE nodyssey.accounts (
    user_id uuid PRIMARY KEY,
    email varchar(254) NOT NULL UNIQUE,
    password_hash varchar(255) NOT NULL,
    enabled boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE nodyssey.teams (
    team_id uuid PRIMARY KEY,
    user_id uuid NOT NULL UNIQUE REFERENCES nodyssey.accounts(user_id),
    name varchar(10) NOT NULL,
    name_key varchar(10) NOT NULL UNIQUE,
    CHECK (char_length(name) BETWEEN 2 AND 10)
);

CREATE TABLE nodyssey.auth_sessions (
    session_id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES nodyssey.accounts(user_id),
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    revoked_at timestamptz,
    CHECK (expires_at > created_at)
);
CREATE INDEX auth_sessions_user_idx ON nodyssey.auth_sessions(user_id);

-- Store only SHA-256 digests of independently generated 256-bit random tokens.
CREATE TABLE nodyssey.access_tokens (
    token_hash char(64) PRIMARY KEY,
    session_id uuid NOT NULL REFERENCES nodyssey.auth_sessions(session_id) ON DELETE CASCADE,
    expires_at timestamptz NOT NULL
);
CREATE INDEX access_tokens_session_idx ON nodyssey.access_tokens(session_id);

CREATE TABLE nodyssey.refresh_tokens (
    token_hash char(64) PRIMARY KEY,
    session_id uuid NOT NULL REFERENCES nodyssey.auth_sessions(session_id) ON DELETE CASCADE,
    consumed_at timestamptz
);
-- Retain consumed hashes for the session lifetime to detect replay.
CREATE INDEX refresh_tokens_session_idx ON nodyssey.refresh_tokens(session_id);
