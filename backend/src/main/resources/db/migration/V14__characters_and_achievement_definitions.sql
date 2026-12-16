CREATE TABLE noddsay.achievements (
    achievement_id varchar(64) PRIMARY KEY,
    name varchar(80) NOT NULL,
    description text NOT NULL,
    metric_code varchar(32) NOT NULL CHECK (metric_code IN ('COMPLETED_PLAY','ITEM_USE','ITEM_COUNTER')),
    target_value bigint NOT NULL CHECK (target_value > 0),
    condition jsonb NOT NULL DEFAULT '{}' CHECK (jsonb_typeof(condition) = 'object'),
    active boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE noddsay.characters (
    character_id varchar(64) PRIMARY KEY,
    name varchar(40) NOT NULL,
    asset_key varchar(128) NOT NULL,
    is_default boolean NOT NULL DEFAULT false,
    unlock_achievement_id varchar(64) REFERENCES noddsay.achievements(achievement_id),
    active boolean NOT NULL DEFAULT false,
    CHECK (NOT is_default OR unlock_achievement_id IS NULL)
);
CREATE TABLE noddsay.user_characters (
    user_id uuid NOT NULL REFERENCES noddsay.accounts(user_id) ON DELETE CASCADE,
    character_id varchar(64) NOT NULL REFERENCES noddsay.characters(character_id),
    unlocked_at timestamptz NOT NULL DEFAULT now(),
    unlock_source varchar(16) NOT NULL CHECK (unlock_source IN ('ACHIEVEMENT','ADMIN')),
    PRIMARY KEY (user_id,character_id)
);
-- Preserve the existing Unity selector's six freely selectable cosmetic characters.
-- asset_key resolves through CharacterOption.id; no remote asset download is implied.
INSERT INTO noddsay.characters (character_id,name,asset_key,is_default,active) VALUES
('wing_band','날개 머리띠','wing_band',true,true),
('ribbon','리본','ribbon',true,true),
('rope_knot','밧줄 매듭','rope_knot',true,true),
('shell_band','조개 머리띠','shell_band',true,true),
('wave_band','물결 머리띠','wave_band',true,true),
('sun_medallion','태양 메달','sun_medallion',true,true);
