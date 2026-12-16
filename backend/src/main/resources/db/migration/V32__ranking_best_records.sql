-- Read model for GET /api/v1/rankings: one best eligible run per (map version, account, team name).
-- The ranking request reads at most `limit` rows from this table, so its cost no longer grows with the
-- number of gameplay logs. gameplay_logs stays the immutable source of truth; this table can always be
-- rebuilt from it with noddsay.rebuild_ranking_best().
CREATE TABLE noddsay.ranking_best_records (
    map_id text NOT NULL,
    map_version text NOT NULL,
    rules_version text NOT NULL,
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    team_name text NOT NULL,
    team_id integer NOT NULL,
    finish_time_ms bigint NOT NULL,
    received_at timestamptz NOT NULL,
    event_id uuid NOT NULL,
    refreshed_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (map_id, map_version, rules_version, user_id, team_name)
);

-- Matches the public ranking order, so the read is an index range scan that stops after `limit` rows.
CREATE INDEX ranking_best_records_order_idx ON noddsay.ranking_best_records
    (map_id, map_version, rules_version, finish_time_ms, received_at, user_id, event_id, team_id);
CREATE INDEX ranking_best_records_user_idx ON noddsay.ranking_best_records (user_id, map_id);

-- The ranking policy (docs/development/ranking-policy.md), restricted to one account and one map.
-- Account enablement is not part of it: an account can be disabled at any time, so the read joins accounts.
-- Inlined by PostgreSQL, so the user_id predicate uses the gameplay_logs primary key.
CREATE FUNCTION noddsay.ranking_best_candidates(p_user uuid, p_map text)
RETURNS TABLE (map_id text, map_version text, rules_version text, user_id uuid, team_name text,
               team_id integer, finish_time_ms bigint, received_at timestamptz, event_id uuid)
LANGUAGE sql STABLE AS $$
    WITH runs AS (
        SELECT l.user_id, l.event_id, l.received_at,
               l.body->>'mapId' AS map_id,
               l.body->>'mapVersion' AS map_version,
               l.body->>'rulesVersion' AS rules_version,
               (t->>'teamId')::numeric::int AS team_id,
               coalesce(o.team_name, t->>'teamName') AS team_name,
               (t->>'finishTimeMs')::numeric::bigint AS finish_time_ms
        FROM noddsay.gameplay_logs l
        CROSS JOIN LATERAL jsonb_array_elements(l.body->'teams') t
        LEFT JOIN noddsay.ranking_team_name_overrides o
          ON o.user_id = l.user_id AND o.event_id = l.event_id
         AND o.team_id = (t->>'teamId')::numeric::int
         AND o.map_id = l.body->>'mapId'
         AND o.expected_finish_time_ms = (t->>'finishTimeMs')::numeric::bigint
        WHERE l.user_id = p_user AND l.body->>'mapId' = p_map
          AND l.body->>'inputMode' = 'CAMERA'
          AND l.body->>'mapVersion' IS NOT NULL AND l.body->>'rulesVersion' IS NOT NULL
          AND t->'completed' = 'true'::jsonb
          AND jsonb_typeof(t->'finishTimeMs') = 'number'
          AND (jsonb_typeof(t->'teamName') = 'string' OR o.team_name IS NOT NULL)
    )
    SELECT DISTINCT ON (map_version, rules_version, team_name)
           map_id, map_version, rules_version, user_id, team_name, team_id, finish_time_ms, received_at, event_id
    FROM runs
    WHERE team_name <> '개발자'
      AND NOT (received_at <= TIMESTAMPTZ '2026-11-13T00:59:57Z'
               AND ((map_id = 'tropical-river' AND finish_time_ms < 138050)
                 OR (map_id = 'desert-oasis' AND finish_time_ms < 135362)))
    ORDER BY map_version, rules_version, team_name, finish_time_ms, received_at, event_id, team_id
$$;

-- Recompute one (account, map) from its own logs. Idempotent, so an at-least-once event can call it again.
-- The advisory lock serializes concurrent refreshes of the same key; each statement runs after the lock,
-- so under READ COMMITTED it sees every log committed before the lock was granted.
CREATE FUNCTION noddsay.refresh_ranking_best(p_user uuid, p_map text) RETURNS void
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM pg_advisory_xact_lock(hashtextextended('ranking:' || p_user::text || ':' || p_map, 0));
    DELETE FROM noddsay.ranking_best_records r WHERE r.user_id = p_user AND r.map_id = p_map;
    INSERT INTO noddsay.ranking_best_records
        (map_id, map_version, rules_version, user_id, team_name, team_id, finish_time_ms, received_at, event_id)
    SELECT c.map_id, c.map_version, c.rules_version, c.user_id, c.team_name, c.team_id,
           c.finish_time_ms, c.received_at, c.event_id
    FROM noddsay.ranking_best_candidates(p_user, p_map) c;
END $$;

-- Full rebuild after a ranking policy change. Holds a table lock for the duration of the transaction.
CREATE FUNCTION noddsay.rebuild_ranking_best() RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE inserted bigint;
BEGIN
    LOCK TABLE noddsay.ranking_best_records IN EXCLUSIVE MODE;
    DELETE FROM noddsay.ranking_best_records;
    INSERT INTO noddsay.ranking_best_records
        (map_id, map_version, rules_version, user_id, team_name, team_id, finish_time_ms, received_at, event_id)
    SELECT c.map_id, c.map_version, c.rules_version, c.user_id, c.team_name, c.team_id,
           c.finish_time_ms, c.received_at, c.event_id
    FROM (SELECT DISTINCT l.user_id, l.body->>'mapId' AS map_id
          FROM noddsay.gameplay_logs l
          WHERE l.body->>'inputMode' = 'CAMERA' AND l.body->>'mapId' IS NOT NULL) k
    CROSS JOIN LATERAL noddsay.ranking_best_candidates(k.user_id, k.map_id) c;
    GET DIAGNOSTICS inserted = ROW_COUNT;
    RETURN inserted;
END $$;

-- Display corrections are rare manual writes; keep the read model in step with them.
CREATE FUNCTION noddsay.ranking_override_changed() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP IN ('UPDATE', 'DELETE') THEN PERFORM noddsay.refresh_ranking_best(OLD.user_id, OLD.map_id); END IF;
    IF TG_OP IN ('INSERT', 'UPDATE') THEN PERFORM noddsay.refresh_ranking_best(NEW.user_id, NEW.map_id); END IF;
    RETURN NULL;
END $$;
CREATE TRIGGER ranking_team_name_overrides_refresh
    AFTER INSERT OR UPDATE OR DELETE ON noddsay.ranking_team_name_overrides
    FOR EACH ROW EXECUTE FUNCTION noddsay.ranking_override_changed();

-- Kafka mode only: the upload transaction stores the event here, and a relay publishes it after commit
-- (transactional outbox), so a stored log is never left without its ranking event.
CREATE TABLE noddsay.ranking_outbox (
    id bigserial PRIMARY KEY,
    user_id uuid NOT NULL,
    map_id text NOT NULL,
    event_id uuid,
    reason varchar(16) NOT NULL CHECK (reason IN ('RECORDED', 'REPLAY')),
    created_at timestamptz NOT NULL DEFAULT now(),
    published_at timestamptz
);
CREATE INDEX ranking_outbox_pending_idx ON noddsay.ranking_outbox (id) WHERE published_at IS NULL;

SELECT noddsay.rebuild_ranking_best();
ANALYZE noddsay.ranking_best_records;
