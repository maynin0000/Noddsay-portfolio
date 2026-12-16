CREATE TABLE noddsay.items (
    item_id varchar(64) PRIMARY KEY,
    name varchar(40) NOT NULL,
    effect_type varchar(32) NOT NULL,
    target_type varchar(16) NOT NULL CHECK (target_type IN ('SELF_TEAM','OPPONENT_TEAM')),
    duration_ms integer CHECK (duration_ms >= 0),
    active boolean NOT NULL DEFAULT false
);
CREATE TABLE noddsay.motions (
    motion_id varchar(64) PRIMARY KEY,
    motion_code varchar(64) NOT NULL UNIQUE,
    name varchar(40) NOT NULL,
    description text NOT NULL
);
CREATE TABLE noddsay.item_motion_rules (
    item_id varchar(64) NOT NULL REFERENCES noddsay.items(item_id),
    motion_id varchar(64) NOT NULL REFERENCES noddsay.motions(motion_id),
    purpose varchar(16) NOT NULL CHECK (purpose IN ('USE','COUNTER')),
    PRIMARY KEY(item_id,motion_id,purpose)
);
