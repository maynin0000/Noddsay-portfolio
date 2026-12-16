package com.noddsay.backend.game;

import java.sql.Timestamp;
import java.util.*;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;
import static com.noddsay.backend.game.GameSupport.*;

@Service
public class LocalMapCatalog {
    private final GameSupport g;
    public LocalMapCatalog(GameSupport g) { this.g = g; }

    @Transactional(readOnly = true, isolation = org.springframework.transaction.annotation.Isolation.REPEATABLE_READ)
    public Object list() {
        return object("maps", g.db.queryForList("SELECT * FROM noddsay.maps WHERE active ORDER BY map_id").stream().map(this::dto).toList());
    }

    @Transactional(readOnly = true, isolation = org.springframework.transaction.annotation.Isolation.REPEATABLE_READ)
    public Object get(String id) {
        if (id == null || !id.matches("[a-z0-9][a-z0-9-]{0,63}")) throw error(422, "VALIDATION_FAILED");
        var rows = g.db.queryForList("SELECT * FROM noddsay.maps WHERE map_id = ? AND active", id);
        if (rows.isEmpty()) throw error(404, "RESOURCE_NOT_FOUND");
        return dto(rows.getFirst());
    }

    private Object dto(Map<String,Object> row) {
        var checkpoints = g.db.queryForList("SELECT * FROM noddsay.map_checkpoints WHERE map_id = ? ORDER BY sequence,checkpoint_code", row.get("map_id"));
        var codes = new HashSet<String>();
        for (var c : checkpoints) codes.add((String)c.get("checkpoint_code"));
        for (var c : checkpoints) {
            for (var next : g.parse(c.get("next_checkpoint_codes").toString())) {
                if (!next.isString() || !codes.contains(next.asText())) throw error(503, "CONTENT_CONFIGURATION_INVALID");
            }
        }
        return object("mapId",row.get("map_id"),"mapVersion",row.get("map_version"),"name",row.get("name"),
                "sceneKey",row.get("scene_key"),"rulesVersion",row.get("rules_version"),"active",row.get("active"),
                "updatedAt",((Timestamp)row.get("updated_at")).toInstant(),"checkpoints",checkpoints.stream().map(c -> object(
                    "checkpointId",c.get("checkpoint_id"),"checkpointCode",c.get("checkpoint_code"),"sequence",c.get("sequence"),
                    "type",c.get("type"),"nextCheckpointCodes",g.parse(c.get("next_checkpoint_codes").toString()))).toList());
    }
}
