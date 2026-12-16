-- Public-ranking display corrections only. Never update the immutable gameplay_logs body/hash/time.
-- No source FK: these verified records may be absent from a fresh/local DB, or imported later.
-- The query requires the complete owner/event/team key plus the verified map and finish time.
CREATE TABLE noddsay.ranking_team_name_overrides (
    user_id uuid NOT NULL,
    event_id uuid NOT NULL,
    team_id smallint NOT NULL CHECK (team_id IN (1, 2)),
    map_id varchar(64) NOT NULL,
    expected_finish_time_ms bigint NOT NULL CHECK (expected_finish_time_ms >= 0),
    team_name varchar(12) NOT NULL CHECK (length(btrim(team_name)) > 0),
    reason text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (user_id, event_id, team_id)
);

-- Checked against the shared DB on 2026-11-13; approved in S15P31A206-279.
INSERT INTO noddsay.ranking_team_name_overrides
    (user_id, event_id, team_id, map_id, expected_finish_time_ms, team_name, reason)
VALUES
    ('e94cb426-bba1-4637-a0af-fd809333c442', '67fadedd-f0f8-4b72-b40f-4f390c444529',
     2, 'tropical-river', 138050, 'BLG', 'S15P31A206-279: 팀명 수집 이전 참가자 기록'),
    ('e94cb426-bba1-4637-a0af-fd809333c442', '74a9e03e-6c43-4378-9dce-f92b1c420eae',
     1, 'tropical-river', 144709, '황덕', 'S15P31A206-279: 팀명 수집 이전 참가자 기록');
