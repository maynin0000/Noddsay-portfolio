-- Existing email credentials and all game ownership remain unchanged.
ALTER TABLE noddsay.accounts ALTER COLUMN password_hash DROP NOT NULL;

CREATE TABLE noddsay.external_identities (
    provider varchar(16) NOT NULL CHECK (provider = 'GOOGLE'),
    subject varchar(255) NOT NULL,
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (provider, subject),
    UNIQUE (user_id, provider)
);

-- Raw attempt/registration bearer tokens and authorization codes are never persisted.
CREATE TABLE noddsay.google_login_attempts (
    token_hash char(64) PRIMARY KEY,
    state_hash char(64) NOT NULL,
    nonce varchar(64) NOT NULL,
    code_challenge varchar(43) NOT NULL,
    redirect_uri varchar(128) NOT NULL,
    expires_at timestamptz NOT NULL
);
CREATE INDEX google_attempt_expiry_idx ON noddsay.google_login_attempts(expires_at);

CREATE TABLE noddsay.google_registration_tickets (
    token_hash char(64) PRIMARY KEY,
    subject varchar(255) NOT NULL,
    email varchar(254) NOT NULL,
    expires_at timestamptz NOT NULL
);
CREATE INDEX google_ticket_expiry_idx ON noddsay.google_registration_tickets(expires_at);
