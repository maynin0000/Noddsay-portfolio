INSERT INTO noddsay.maps(map_id,map_version,name,scene_key,rules_version,active) VALUES ('christmas-sled','1.0.0','산타의 눈 내린 밤','Stage03_Christmas','1.0.0',true);
INSERT INTO noddsay.map_checkpoints(map_id,checkpoint_code,sequence,type,next_checkpoint_codes) VALUES ('christmas-sled','START',0,'START','["FINISH"]'::jsonb);
INSERT INTO noddsay.map_checkpoints(map_id,checkpoint_code,sequence,type,next_checkpoint_codes) VALUES ('christmas-sled','FINISH',1,'FINISH','[]'::jsonb);
INSERT INTO noddsay.gameplay_content_versions(map_id,map_version,rules_version,map_name)
SELECT map_id,map_version,rules_version,name FROM noddsay.maps WHERE map_id='christmas-sled';
