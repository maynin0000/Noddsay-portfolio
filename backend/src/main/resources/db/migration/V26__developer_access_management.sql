-- Managers are provisioned explicitly with scripts/bootstrap-developer-manager.sql.
-- No account, email domain, first signup, or client-supplied flag grants this role.
CREATE TABLE noddsay.developer_access_managers (
    user_id uuid PRIMARY KEY REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    granted_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE noddsay.developer_access_events (
    id bigserial PRIMARY KEY,
    actor_user_id uuid REFERENCES noddsay.accounts(user_id) ON DELETE SET NULL,
    target_user_id uuid REFERENCES noddsay.accounts(user_id) ON DELETE SET NULL,
    action varchar(32) NOT NULL CHECK (action IN ('DEVELOPER_GRANTED','DEVELOPER_REVOKED','MANAGER_BOOTSTRAPPED')),
    created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX developer_access_events_created_idx ON noddsay.developer_access_events(created_at DESC,id DESC);
