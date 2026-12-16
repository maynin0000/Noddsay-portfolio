-- Since V32 the public ranking reads ranking_best_records, and refreshes find one account's logs through the
-- gameplay_logs primary key. No query filters gameplay_logs on map/version/mode any more, so the V31 index and
-- its extended statistics only added write and ANALYZE cost (see docs/development/ranking-read-model.md).
DROP INDEX noddsay.gameplay_logs_camera_map_version_idx;
DROP STATISTICS noddsay.gameplay_logs_ranking_filter_stats;

-- When each (account, map) was last recomputed, including keys that produce no ranking row
-- (e.g. only unnamed teams). The Kafka-mode reconciler compares this with gameplay_logs.received_at to find
-- uploads whose ranking event was lost (consumer gave up, message sent to the dead-letter topic).
CREATE TABLE noddsay.ranking_refresh_marks (
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    map_id text NOT NULL,
    refreshed_at timestamptz NOT NULL,
    PRIMARY KEY (user_id, map_id)
);

CREATE OR REPLACE FUNCTION noddsay.refresh_ranking_best(p_user uuid, p_map text) RETURNS void
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM pg_advisory_xact_lock(hashtextextended('ranking:' || p_user::text || ':' || p_map, 0));
    DELETE FROM noddsay.ranking_best_records r WHERE r.user_id = p_user AND r.map_id = p_map;
    INSERT INTO noddsay.ranking_best_records
        (map_id, map_version, rules_version, user_id, team_name, team_id, finish_time_ms, received_at, event_id)
    SELECT c.map_id, c.map_version, c.rules_version, c.user_id, c.team_name, c.team_id,
           c.finish_time_ms, c.received_at, c.event_id
    FROM noddsay.ranking_best_candidates(p_user, p_map) c;
    -- now() is this transaction's start. Inline mode refreshes in the upload transaction, so the mark equals the
    -- log's received_at; an asynchronous refresh starts after the upload committed, so the mark is later.
    INSERT INTO noddsay.ranking_refresh_marks(user_id, map_id, refreshed_at) VALUES (p_user, p_map, now())
    ON CONFLICT (user_id, map_id) DO UPDATE SET refreshed_at = greatest(noddsay.ranking_refresh_marks.refreshed_at,
                                                                        EXCLUDED.refreshed_at);
END $$;

CREATE OR REPLACE FUNCTION noddsay.rebuild_ranking_best() RETURNS bigint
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
    INSERT INTO noddsay.ranking_refresh_marks(user_id, map_id, refreshed_at)
    SELECT DISTINCT l.user_id, l.body->>'mapId', now() FROM noddsay.gameplay_logs l
    WHERE l.body->>'inputMode' = 'CAMERA' AND l.body->>'mapId' IS NOT NULL
    ON CONFLICT (user_id, map_id) DO UPDATE SET refreshed_at = EXCLUDED.refreshed_at;
    RETURN inserted;
END $$;

-- Every existing key was fully computed by V32's rebuild.
INSERT INTO noddsay.ranking_refresh_marks(user_id, map_id, refreshed_at)
SELECT DISTINCT l.user_id, l.body->>'mapId', now() FROM noddsay.gameplay_logs l
WHERE l.body->>'inputMode' = 'CAMERA' AND l.body->>'mapId' IS NOT NULL;
