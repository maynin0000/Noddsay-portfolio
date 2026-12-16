package com.noddsay.backend.game;

/**
 * The ranking query used before V32 (aggregating gameplay_logs on every request). Tests use it as an oracle:
 * the ranking_best_records read model must return exactly what this query returns.
 */
public final class LegacyRankingQuery {
    private LegacyRankingQuery() {}

    /** Parameters: mapId, mapVersion, rulesVersion, limit. Columns: team_name, finish_time_ms, received_at, event_id. */
    public static final String SQL = """
            WITH runs AS (
                SELECT l.user_id, l.event_id, l.received_at,
                       l.body->>'mapId' AS map_id,
                       (t->>'teamId')::numeric::int AS team_id,
                       coalesce(o.team_name, t->>'teamName') AS team_name,
                       (t->>'finishTimeMs')::numeric::bigint AS finish_time_ms
                FROM noddsay.gameplay_logs l
                JOIN noddsay.accounts a ON a.user_id = l.user_id AND a.enabled
                CROSS JOIN LATERAL jsonb_array_elements(l.body->'teams') t
                LEFT JOIN noddsay.ranking_team_name_overrides o
                  ON o.user_id = l.user_id AND o.event_id = l.event_id
                 AND o.team_id = (t->>'teamId')::numeric::int
                 AND o.map_id = l.body->>'mapId'
                 AND o.expected_finish_time_ms = (t->>'finishTimeMs')::numeric::bigint
                WHERE l.body->>'mapId' = ? AND l.body->>'mapVersion' = ? AND l.body->>'rulesVersion' = ?
                  AND l.body->>'inputMode' = 'CAMERA'
                  AND t->'completed' = 'true'::jsonb
                  AND jsonb_typeof(t->'finishTimeMs') = 'number'
                  AND (jsonb_typeof(t->'teamName') = 'string' OR o.team_name IS NOT NULL)
            ), eligible AS (
                SELECT * FROM runs
                WHERE team_name <> '개발자'
                  AND NOT (received_at <= TIMESTAMPTZ '2026-11-13T00:59:57Z'
                           AND ((map_id = 'tropical-river' AND finish_time_ms < 138050)
                             OR (map_id = 'desert-oasis' AND finish_time_ms < 135362)))
            ), best AS (
                SELECT DISTINCT ON (user_id, team_name) *
                FROM eligible
                ORDER BY user_id, team_name, finish_time_ms, received_at, event_id, team_id
            )
            SELECT team_name, finish_time_ms, received_at, event_id
            FROM best
            ORDER BY finish_time_ms, received_at, user_id, event_id, team_id
            LIMIT ?
            """;

    /** The same columns and order, read from the V32 read model. */
    public static final String READ_MODEL_SQL = """
            SELECT r.team_name, r.finish_time_ms, r.received_at, r.event_id
            FROM noddsay.ranking_best_records r
            JOIN noddsay.accounts a ON a.user_id = r.user_id AND a.enabled
            WHERE r.map_id = ? AND r.map_version = ? AND r.rules_version = ?
            ORDER BY r.finish_time_ms, r.received_at, r.user_id, r.event_id, r.team_id
            LIMIT ?
            """;
}
