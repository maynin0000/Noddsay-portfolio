package com.noddsay.backend.game;

import com.noddsay.backend.auth.AuthRateLimiter;
import java.sql.Timestamp;
import java.time.Clock;
import java.util.ArrayList;
import java.util.Map;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Isolation;
import org.springframework.transaction.annotation.Transactional;
import static com.noddsay.backend.game.GameSupport.*;

/**
 * Public best-finish ranking per active map version, built from client-reported gameplay logs.
 * It is a display ranking, not an anti-cheat verified competition record.
 * Reads the ranking_best_records read model, which {@link RankingUpdates} keeps in step with uploads.
 */
@Service
public class RankingService {
    static final int DEFAULT_LIMIT = 10;
    static final int MAX_LIMIT = 100;

    // ranking_best_records already holds one best eligible run per account/team (see V32 and the
    // ranking policy doc), so this reads at most `limit` rows in ranking order from its index.
    private static final String RANKING_SQL = """
            SELECT r.team_name, r.finish_time_ms, r.received_at, r.event_id
            FROM noddsay.ranking_best_records r
            JOIN noddsay.accounts a ON a.user_id = r.user_id AND a.enabled
            WHERE r.map_id = ? AND r.map_version = ? AND r.rules_version = ?
            ORDER BY r.finish_time_ms, r.received_at, r.user_id, r.event_id, r.team_id
            LIMIT ?
            """;

    private final GameSupport g;
    private final AuthRateLimiter limiter;

    public RankingService(GameSupport g, Clock clock,
            @Value("${app.rankings.requests-per-minute:600}") int requestsPerMinute) {
        this.g = g;
        this.limiter = new AuthRateLimiter(clock, requestsPerMinute);
    }

    /** Per-IP ceiling for the anonymous endpoint, separate from auth and web read counters. */
    public void admit(String remoteAddress) {
        if (!limiter.allow(remoteAddress))
            throw error(429, "RATE_LIMITED").withContext(Map.of("retryAfterSeconds", limiter.retryAfterSeconds()));
    }

    @Transactional(readOnly = true, isolation = Isolation.REPEATABLE_READ)
    public Object top(String mapId, Integer limit) {
        if (mapId == null || !mapId.matches("[a-z0-9][a-z0-9-]{0,63}")) throw error(422, "VALIDATION_FAILED");
        int size = limit == null ? DEFAULT_LIMIT : limit;
        if (size < 1 || size > MAX_LIMIT) throw error(422, "VALIDATION_FAILED");
        var maps = g.db.queryForList(
                "SELECT map_version,rules_version,name FROM noddsay.maps WHERE map_id=? AND active", mapId);
        if (maps.isEmpty()) throw error(404, "RESOURCE_NOT_FOUND");
        var map = maps.getFirst();
        var entries = new ArrayList<Object>();
        int rank = 0;
        for (var row : g.db.queryForList(RANKING_SQL, mapId, map.get("map_version"), map.get("rules_version"), size)) {
            entries.add(object("rank", ++rank, "teamName", row.get("team_name"),
                    "finishTimeMs", ((Number) row.get("finish_time_ms")).longValue(),
                    "recordedAt", ((Timestamp) row.get("received_at")).toInstant(), "eventId", row.get("event_id")));
        }
        return object("mapId", mapId, "mapName", map.get("name"), "mapVersion", map.get("map_version"),
                "rulesVersion", map.get("rules_version"), "asOf", g.now(), "entries", entries);
    }
}
