-- Shared by every API instance using this database. Keep rows across restarts.
CREATE TABLE noddsay.email_daily_quotas (
    quota_date date PRIMARY KEY,
    attempts integer NOT NULL CHECK (attempts >= 0),
    warning_emitted boolean NOT NULL DEFAULT false
);
