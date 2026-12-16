-- Immutable per-play diagnostics, independent of capped achievement progress.
CREATE TABLE noddsay.gameplay_content_versions (
    map_id varchar(64) NOT NULL REFERENCES noddsay.maps(map_id),
    map_version varchar(32) NOT NULL,
    rules_version varchar(32) NOT NULL,
    map_name varchar(80) NOT NULL,
    PRIMARY KEY(map_id,map_version,rules_version)
);
INSERT INTO noddsay.gameplay_content_versions
SELECT map_id,map_version,rules_version,name FROM noddsay.maps WHERE active;

CREATE TABLE noddsay.gameplay_logs (
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    event_id uuid NOT NULL,
    body_hash char(64) NOT NULL,
    received_at timestamptz NOT NULL DEFAULT now(),
    body jsonb NOT NULL CHECK (jsonb_typeof(body)='object'),
    PRIMARY KEY(user_id,event_id)
);
CREATE INDEX gameplay_logs_received_idx ON noddsay.gameplay_logs(received_at);
CREATE INDEX gameplay_logs_user_received_idx ON noddsay.gameplay_logs(user_id,received_at);

CREATE VIEW noddsay.gameplay_session_summary AS
SELECT user_id,event_id,(body->>'startedAt')::timestamptz AS started_at,
       (body->>'endedAt')::timestamptz AS ended_at,body->>'mapId' AS map_id,
       body->>'mapName' AS map_name,body->>'mapVersion' AS map_version,
       body->>'clientVersion' AS client_version,body->>'rulesVersion' AS rules_version,
       body->>'inputMode' AS input_mode,(body->>'playDurationMs')::bigint AS play_duration_ms,
       (body->>'pausedDurationMs')::bigint AS paused_duration_ms,body->>'endReason' AS end_reason,
       (body->>'winnerTeam')::integer AS winner_team,received_at
FROM noddsay.gameplay_logs;

CREATE VIEW noddsay.gameplay_item_timeline AS
SELECT l.user_id,l.event_id,(e->>'id')::uuid AS item_event_id,
       (e->>'relatedUseId')::uuid AS related_use_id,(e->>'elapsedMs')::bigint AS elapsed_ms,
       (e->>'actorTeam')::integer AS actor_team,(e->>'targetTeam')::integer AS target_team,
       e->>'itemId' AS item_id,e->>'itemName' AS item_name,e->>'eventType' AS event_type,
       e->>'effectType' AS effect_type,(e->>'effectDurationMs')::bigint AS effect_duration_ms
FROM noddsay.gameplay_logs l CROSS JOIN LATERAL jsonb_array_elements(l.body->'itemEvents') e;

CREATE VIEW noddsay.gameplay_collision_timeline AS
SELECT l.user_id,l.event_id,(e->>'id')::uuid AS collision_event_id,
       (e->>'elapsedMs')::bigint AS elapsed_ms,(e->>'teamId')::integer AS team_id,
       e->>'category' AS category,e->>'targetCode' AS target_code,e->>'targetName' AS target_name
FROM noddsay.gameplay_logs l CROSS JOIN LATERAL jsonb_array_elements(l.body->'collisionEvents') e;

CREATE VIEW noddsay.gameplay_team_results AS
SELECT l.user_id,l.event_id,(t->>'teamId')::integer AS team_id,
       t->'characterIds'->>0 AS player1_character_id,t->'characterIds'->>1 AS player2_character_id,
       (t->>'completed')::boolean AS completed,(t->>'finishTimeMs')::bigint AS finish_time_ms,
       t->>'result' AS result,
       (SELECT count(*) FROM noddsay.gameplay_item_timeline i WHERE i.user_id=l.user_id AND i.event_id=l.event_id AND i.actor_team=(t->>'teamId')::int AND i.event_type='USE' AND i.item_id='wings') AS wings_use_count,
       (SELECT count(*) FROM noddsay.gameplay_item_timeline i WHERE i.user_id=l.user_id AND i.event_id=l.event_id AND i.actor_team=(t->>'teamId')::int AND i.event_type='USE' AND i.item_id='siren') AS siren_use_count,
       (SELECT count(*) FROM noddsay.gameplay_item_timeline i WHERE i.user_id=l.user_id AND i.event_id=l.event_id AND i.actor_team=(t->>'teamId')::int AND i.event_type='USE' AND i.item_id='lightning-arrow') AS lightning_arrow_use_count,
       (SELECT count(*) FROM noddsay.gameplay_item_timeline i WHERE i.user_id=l.user_id AND i.event_id=l.event_id AND i.actor_team=(t->>'teamId')::int AND i.event_type='COUNTER_SUCCESS') AS counter_success_count,
       (SELECT count(*) FROM noddsay.gameplay_collision_timeline c WHERE c.user_id=l.user_id AND c.event_id=l.event_id AND c.team_id=(t->>'teamId')::int AND c.category='OBSTACLE') AS obstacle_collision_count,
       (SELECT count(*) FROM noddsay.gameplay_collision_timeline c WHERE c.user_id=l.user_id AND c.event_id=l.event_id AND c.team_id=(t->>'teamId')::int AND c.category='TERRAIN') AS terrain_collision_count
FROM noddsay.gameplay_logs l CROSS JOIN LATERAL jsonb_array_elements(l.body->'teams') t;

CREATE VIEW noddsay.gameplay_rule_snapshots AS
SELECT l.user_id,l.event_id,r.key AS rule_name,r.value::numeric AS rule_value
FROM noddsay.gameplay_logs l CROSS JOIN LATERAL jsonb_each_text(l.body->'rules') r;
