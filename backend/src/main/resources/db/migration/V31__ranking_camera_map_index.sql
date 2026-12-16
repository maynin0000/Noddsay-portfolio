-- The ranking query only searches CAMERA logs for the active map and rule versions.
CREATE INDEX gameplay_logs_camera_map_version_idx ON noddsay.gameplay_logs
    ((body->>'mapId'), (body->>'mapVersion'), (body->>'rulesVersion'))
    WHERE (body->>'inputMode') = 'CAMERA';

-- Give the planner the joint distribution of the correlated JSONB filters.
CREATE STATISTICS noddsay.gameplay_logs_ranking_filter_stats (mcv)
    ON (body->>'mapId'), (body->>'mapVersion'), (body->>'rulesVersion'), (body->>'inputMode')
    FROM noddsay.gameplay_logs;

ANALYZE noddsay.gameplay_logs;
