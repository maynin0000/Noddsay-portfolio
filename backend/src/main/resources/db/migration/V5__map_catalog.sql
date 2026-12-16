CREATE TABLE noddsay.maps (
    map_id varchar(64) NOT NULL, map_version varchar(64) NOT NULL,
    rules_version varchar(64) NOT NULL, active boolean NOT NULL DEFAULT false,
    definition jsonb NOT NULL, PRIMARY KEY(map_id,map_version)
);
-- Reference configuration only: activate after a matching Unity scene is delivered.
INSERT INTO noddsay.maps VALUES ('aegean-delivery','1.0.0','1.0.0',false,
'{"mapId":"aegean-delivery","mapVersion":"1.0.0","rulesVersion":"1.0.0","name":"에게해 배송","sceneKey":"AegeanDelivery","isActive":false,"minClientVersion":"0.1.0","checkpoints":[{"checkpointId":"CP1","order":1},{"checkpointId":"FINISH","order":2}],"rules":{"raceTimeoutMs":300000,"submissionGraceMs":30000,"syncWindowMs":250}}');
