-- psql -v ON_ERROR_STOP=1 -v manager_user_id='<existing account UUID>' -f this-file.sql
-- Run once against the intended database after V26; no automatic startup grant.
\set ON_ERROR_STOP on
BEGIN;
SELECT set_config('noddsay.bootstrap_manager', :'manager_user_id', true);
DO $$
DECLARE target uuid := current_setting('noddsay.bootstrap_manager')::uuid;
BEGIN
    PERFORM pg_advisory_xact_lock(251,1);
    PERFORM user_id FROM noddsay.accounts WHERE user_id=target AND enabled FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'An existing enabled account UUID is required'; END IF;
    IF EXISTS(SELECT 1 FROM noddsay.developer_access_managers WHERE user_id=target) THEN RETURN; END IF;
    IF EXISTS(SELECT 1 FROM noddsay.developer_access_managers) THEN
        RAISE EXCEPTION 'A manager already exists; use the documented operator recovery process';
    END IF;
    INSERT INTO noddsay.developer_access_managers(user_id) VALUES(target);
    INSERT INTO noddsay.developer_access_events(actor_user_id,target_user_id,action)
        VALUES(target,target,'MANAGER_BOOTSTRAPPED');
END $$;
COMMIT;
