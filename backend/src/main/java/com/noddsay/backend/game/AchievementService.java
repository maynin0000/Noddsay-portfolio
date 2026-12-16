package com.noddsay.backend.game;

import com.noddsay.backend.auth.AuthDtos.Principal;
import java.sql.Timestamp;
import java.util.*;
import org.springframework.stereotype.Service;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.*;

@Service
public class AchievementService {
    private final GameSupport g;
    public AchievementService(GameSupport g) { this.g = g; }

    public Object list(Principal p) { return object("achievements", progress(p.userId())); }

    public JsonNode submit(Principal p, UUID eventId, JsonNode body) {
        fields(body,"mapId","mapVersion","rulesVersion","completed","itemUses","itemCounters");
        String hash = g.hash(body);
        return g.write(p, () -> {
            // Account lock serializes all sessions. Replay is checked before current catalog validation.
            var receipts = g.db.queryForList("SELECT body_hash,response FROM noddsay.progress_receipts WHERE user_id=? AND event_id=?",p.userId(),eventId);
            if (!receipts.isEmpty()) {
                if (!hash.equals(receipts.getFirst().get("body_hash"))) throw error(409,"IDEMPOTENCY_CONFLICT");
                return g.parse(receipts.getFirst().get("response").toString());
            }
            var now = g.now();
            if (g.db.queryForObject("SELECT count(*) FROM noddsay.progress_receipts WHERE user_id=? AND created_at>?",Long.class,
                    p.userId(),Timestamp.from(now.minusSeconds(60))) >= 60) throw error(429,"RATE_LIMITED");
            String mapId = text(body,"mapId"), mapVersion = text(body,"mapVersion"), rulesVersion = text(body,"rulesVersion");
            var maps = g.db.queryForList("SELECT map_version,rules_version FROM noddsay.maps WHERE map_id=? AND active FOR SHARE",mapId);
            if (maps.isEmpty()) throw error(422,"MAP_NOT_AVAILABLE");
            if (!mapVersion.equals(maps.getFirst().get("map_version")) || !rulesVersion.equals(maps.getFirst().get("rules_version")))
                throw error(409,"CONTENT_VERSION_MISMATCH");
            if (body.get("completed") == null || !body.get("completed").isBoolean()) throw error(422,"VALIDATION_FAILED");
            var uses = counters(body.get("itemUses"));
            var counters = counters(body.get("itemCounters"));
            var allItems = new HashSet<>(uses.keySet()); allItems.addAll(counters.keySet());
            for (String id : allItems) {
                if (g.db.queryForList("SELECT item_id FROM noddsay.items WHERE item_id=? AND active FOR SHARE",id).isEmpty())
                    throw error(422,"ITEM_NOT_AVAILABLE");
            }
            for (var a : g.db.queryForList("SELECT * FROM noddsay.achievements WHERE active ORDER BY achievement_id FOR SHARE")) {
                JsonNode condition = g.parse(a.get("condition").toString());
                if (!condition.isObject() || !Set.of("mapId","itemId").containsAll(condition.propertyNames())) throw error(503,"CONTENT_CONFIGURATION_INVALID");
                for (String key : condition.propertyNames()) if (!condition.get(key).isString() || condition.get(key).asText().isBlank()) throw error(503,"CONTENT_CONFIGURATION_INVALID");
                String metric = (String)a.get("metric_code");
                if ("COMPLETED_PLAY".equals(metric) && condition.has("itemId")) throw error(503,"CONTENT_CONFIGURATION_INVALID");
                if (condition.has("mapId") && !mapId.equals(condition.get("mapId").asText())) continue;
                long delta = switch (metric) {
                    case "COMPLETED_PLAY" -> body.get("completed").asBoolean() ? 1 : 0;
                    case "ITEM_USE" -> count(uses,condition);
                    case "ITEM_COUNTER" -> count(counters,condition);
                    default -> throw error(503,"CONTENT_CONFIGURATION_INVALID");
                };
                if (delta == 0) continue;
                long target = ((Number)a.get("target_value")).longValue();
                g.db.update("""
                    INSERT INTO noddsay.user_achievements(user_id,achievement_id,progress_value,achieved_at,updated_at)
                    VALUES (?,?,LEAST(?,?),CASE WHEN ?>=? THEN ?::timestamptz ELSE NULL END,?)
                    ON CONFLICT (user_id,achievement_id) DO UPDATE SET
                        progress_value=LEAST(?::numeric,noddsay.user_achievements.progress_value::numeric+?::numeric)::bigint,
                        achieved_at=COALESCE(noddsay.user_achievements.achieved_at,CASE WHEN noddsay.user_achievements.progress_value::numeric+?::numeric>=? THEN ?::timestamptz ELSE NULL END),
                        updated_at=excluded.updated_at
                    """,p.userId(),a.get("achievement_id"),delta,target,delta,target,Timestamp.from(now),Timestamp.from(now),
                        target,delta,delta,target,Timestamp.from(now));
            }
            var unlocked = g.db.query("""
                INSERT INTO noddsay.user_characters(user_id,character_id,unlock_source,unlocked_at)
                SELECT ?,c.character_id,'ACHIEVEMENT',? FROM noddsay.characters c
                JOIN noddsay.user_achievements a ON a.achievement_id=c.unlock_achievement_id AND a.user_id=?
                WHERE c.active AND NOT c.is_default AND a.achieved_at IS NOT NULL
                ON CONFLICT DO NOTHING RETURNING character_id
                """,(r,i)->r.getString(1),p.userId(),Timestamp.from(now),p.userId());
            Collections.sort(unlocked);
            var response = g.node(object("eventId",eventId,"acceptedAt",now,"achievements",progress(p.userId()),"unlockedCharacterIds",unlocked));
            g.db.update("INSERT INTO noddsay.progress_receipts(user_id,event_id,body_hash,response,created_at) VALUES (?,?,?,?::jsonb,?)",
                p.userId(),eventId,hash,g.encode(response),Timestamp.from(now));
            return response;
        });
    }

    private List<Map<String,Object>> progress(UUID user) {
        return g.db.query("""
            SELECT a.*,COALESCE(u.progress_value,0) AS progress_value,u.achieved_at,u.updated_at
            FROM noddsay.achievements a LEFT JOIN noddsay.user_achievements u ON u.achievement_id=a.achievement_id AND u.user_id=?
            WHERE a.active ORDER BY a.achievement_id
            """,(r,i)->object("achievementId",r.getString("achievement_id"),"name",r.getString("name"),"description",r.getString("description"),
                "metricCode",r.getString("metric_code"),"targetValue",r.getLong("target_value"),"condition",g.parse(r.getString("condition")),
                "progressValue",r.getLong("progress_value"),"achievedAt",r.getTimestamp("achieved_at") == null ? null : r.getTimestamp("achieved_at").toInstant(),
                "updatedAt",r.getTimestamp("updated_at") == null ? null : r.getTimestamp("updated_at").toInstant()),user);
    }

    private static Map<String,Long> counters(JsonNode rows) {
        if (rows == null || !rows.isArray() || rows.size() > 100) throw error(422,"VALIDATION_FAILED");
        var result = new TreeMap<String,Long>(); long sum = 0;
        for (JsonNode row : rows) {
            fields(row,"itemId","count"); String id = text(row,"itemId");
            if (id.length() > 64) throw error(422,"VALIDATION_FAILED");
            long count = integer(row,"count",1,1000);
            if (result.put(id,count) != null) throw error(422,"VALIDATION_FAILED");
            sum += count;
        }
        if (sum > 10000) throw error(422,"VALIDATION_FAILED");
        return result;
    }
    private static long count(Map<String,Long> counts,JsonNode condition) {
        return condition.has("itemId") ? counts.getOrDefault(condition.get("itemId").asText(),0L) : counts.values().stream().mapToLong(Long::longValue).sum();
    }
}
