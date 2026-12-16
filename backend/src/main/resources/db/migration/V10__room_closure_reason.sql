ALTER TABLE noddsay.rooms ADD COLUMN closed_reason varchar(20)
    CHECK(closed_reason IN ('USER_EXIT','SESSION_REVOKED','EXPIRED'));
