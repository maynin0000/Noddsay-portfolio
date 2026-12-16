-- Launch IDs route the app; they are not bearer credentials. PKCE and browser approval are both required.
CREATE TABLE noddsay.desktop_launches (
    launch_id uuid PRIMARY KEY,
    browser_hash char(64) NOT NULL UNIQUE REFERENCES noddsay.web_sessions(token_hash) ON DELETE CASCADE,
    expires_at timestamptz NOT NULL,
    code_challenge varchar(43),
    confirmation_code varchar(14),
    approved_at timestamptz,
    consumed_at timestamptz,
    failed_proofs integer NOT NULL DEFAULT 0 CHECK (failed_proofs BETWEEN 0 AND 5),
    CHECK ((code_challenge IS NULL) = (confirmation_code IS NULL)),
    CHECK (approved_at IS NULL OR code_challenge IS NOT NULL),
    CHECK (consumed_at IS NULL OR approved_at IS NOT NULL)
);
CREATE INDEX desktop_launch_expiry_idx ON noddsay.desktop_launches(expires_at);
