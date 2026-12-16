-- Browser credentials are opaque, host-only HttpOnly cookies. Only their digests are stored.
CREATE TABLE noddsay.web_sessions (
    token_hash char(64) PRIMARY KEY,
    csrf_token varchar(64) NOT NULL,
    oauth_generation bigint NOT NULL DEFAULT 0,
    session_id uuid UNIQUE REFERENCES noddsay.auth_sessions(session_id) ON DELETE CASCADE,
    expires_at timestamptz NOT NULL,
    pending_subject varchar(255),
    pending_email varchar(254),
    pending_purpose varchar(16),
    pending_expires_at timestamptz,
    google_verified_at timestamptz
);
CREATE INDEX web_sessions_expiry_idx ON noddsay.web_sessions(expires_at);

-- Five-minute, browser-bound authorization attempts. No authorization code/provider token is stored.
CREATE TABLE noddsay.web_google_attempts (
    state_hash char(64) PRIMARY KEY,
    browser_hash char(64) NOT NULL UNIQUE REFERENCES noddsay.web_sessions(token_hash) ON DELETE CASCADE,
    purpose varchar(16) NOT NULL CHECK (purpose IN ('LOGIN', 'LINK', 'REAUTHENTICATE')),
    generation bigint NOT NULL,
    nonce varchar(64) NOT NULL,
    code_verifier varchar(64) NOT NULL,
    expires_at timestamptz NOT NULL
);
CREATE INDEX web_google_attempts_expiry_idx ON noddsay.web_google_attempts(expires_at);
