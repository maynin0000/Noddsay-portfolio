-- Only for a disposable local PostgreSQL database. Never apply to production.
INSERT INTO noddsay.maps(map_id,map_version,name,scene_key,rules_version,active)
VALUES('local4-api-test','1.0.0','로컬 API 테스트 강','FixtureRiver','1.0.0',true)
ON CONFLICT(map_id) DO UPDATE SET map_version='1.0.0',rules_version='1.0.0',active=true;
INSERT INTO noddsay.map_checkpoints(map_id,checkpoint_code,sequence,type,next_checkpoint_codes)
VALUES('local4-api-test','start',0,'START','["finish"]'),('local4-api-test','finish',1,'FINISH','[]')
ON CONFLICT(map_id,checkpoint_code) DO NOTHING;
INSERT INTO noddsay.items(item_id,name,effect_type,target_type,duration_ms,active)
VALUES('LOCAL4_TEST_ITEM','테스트 아이템','BOOST','SELF_TEAM',1000,true)
ON CONFLICT(item_id) DO NOTHING;
INSERT INTO noddsay.achievements(achievement_id,name,description,metric_code,target_value,condition,active)
VALUES('LOCAL4_TEST_CLEAR','테스트 완주','로컬 연동 검증','COMPLETED_PLAY',1,'{"mapId":"local4-api-test"}',true)
ON CONFLICT(achievement_id) DO NOTHING;
INSERT INTO noddsay.characters(character_id,name,asset_key,is_default,unlock_achievement_id,active)
VALUES('local4-test-unlock','테스트 해금','test-unlock',false,'LOCAL4_TEST_CLEAR',true)
ON CONFLICT(character_id) DO NOTHING;
