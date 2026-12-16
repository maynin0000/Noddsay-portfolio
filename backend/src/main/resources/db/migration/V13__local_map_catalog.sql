-- Preserve all old versions for rollback/audit; the local catalog holds one current version per map.
ALTER TABLE noddsay.maps RENAME TO legacy_maps;
CREATE TABLE noddsay.maps (
    map_id varchar(64) PRIMARY KEY,
    map_version varchar(32) NOT NULL,
    name varchar(80) NOT NULL,
    scene_key varchar(128) NOT NULL,
    rules_version varchar(32) NOT NULL,
    active boolean NOT NULL DEFAULT false,
    updated_at timestamptz NOT NULL DEFAULT now()
);
INSERT INTO noddsay.maps (map_id,map_version,name,scene_key,rules_version,active)
SELECT DISTINCT ON (map_id) map_id,map_version,definition->>'name',definition->>'sceneKey',rules_version,active
FROM noddsay.legacy_maps
ORDER BY map_id,active DESC,string_to_array(map_version,'.')::numeric[] DESC;

CREATE TABLE noddsay.map_checkpoints (
    checkpoint_id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    map_id varchar(64) NOT NULL REFERENCES noddsay.maps(map_id),
    checkpoint_code varchar(64) NOT NULL,
    sequence integer NOT NULL CHECK (sequence >= 0),
    type varchar(16) NOT NULL CHECK (type IN ('START','CHECKPOINT','FINISH','BRANCH')),
    next_checkpoint_codes jsonb NOT NULL DEFAULT '[]' CHECK (jsonb_typeof(next_checkpoint_codes) = 'array'),
    UNIQUE (map_id,checkpoint_code),
    CHECK (type <> 'FINISH' OR next_checkpoint_codes = '[]'::jsonb)
);
WITH checkpoints AS (
    SELECT m.map_id, c->>'checkpointId' AS code, (c->>'order')::integer AS sequence,
        lead(c->>'checkpointId') OVER (PARTITION BY m.map_id ORDER BY (c->>'order')::integer) AS next_code
    FROM noddsay.maps m JOIN noddsay.legacy_maps old USING (map_id,map_version)
    CROSS JOIN LATERAL jsonb_array_elements(old.definition->'checkpoints') c
)
INSERT INTO noddsay.map_checkpoints (map_id,checkpoint_code,sequence,type,next_checkpoint_codes)
SELECT map_id,code,sequence,CASE WHEN next_code IS NULL THEN 'FINISH' ELSE 'CHECKPOINT' END,
    CASE WHEN next_code IS NULL THEN '[]'::jsonb ELSE jsonb_build_array(next_code) END FROM checkpoints;
