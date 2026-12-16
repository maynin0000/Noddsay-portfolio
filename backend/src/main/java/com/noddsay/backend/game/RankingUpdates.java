package com.noddsay.backend.game;

import java.util.UUID;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Component;

/**
 * Called inside the upload transaction after a gameplay log is stored.
 * <ul>
 *   <li>{@code inline} (default): refresh the ranking row in the same transaction. Read-after-write consistent,
 *       no extra infrastructure.</li>
 *   <li>{@code kafka}: store an outbox row in the same transaction. {@link RankingOutboxRelay} publishes it to
 *       Kafka after commit and {@link RankingProjectionConsumer} refreshes the ranking asynchronously.</li>
 * </ul>
 */
@Component
public class RankingUpdates {
    private final JdbcTemplate db;
    private final RankingProjection projection;
    private final boolean kafka;

    public RankingUpdates(JdbcTemplate db, RankingProjection projection,
            @Value("${app.rankings.projection:inline}") String mode) {
        if (!mode.equals("inline") && !mode.equals("kafka"))
            throw new IllegalArgumentException("app.rankings.projection must be inline or kafka: " + mode);
        this.db = db;
        this.projection = projection;
        this.kafka = mode.equals("kafka");
    }

    public void recorded(UUID userId, UUID eventId, String mapId) {
        if (kafka) db.update("INSERT INTO noddsay.ranking_outbox(user_id,map_id,event_id,reason) VALUES (?,?,?,'RECORDED')",
                userId, mapId, eventId);
        else projection.refresh(userId, mapId);
    }

    /**
     * Replays every (account, map) with CAMERA logs, e.g. after a ranking policy change. In kafka mode the
     * refreshes go through the topic, so a large backfill is spread over consumers instead of one long
     * transaction; in inline mode it is a single rebuild. Returns the number of keys or ranking rows.
     */
    public long replayAll() {
        if (!kafka) return projection.rebuildAll();
        return db.update("""
                INSERT INTO noddsay.ranking_outbox(user_id,map_id,reason)
                SELECT DISTINCT user_id, body->>'mapId', 'REPLAY' FROM noddsay.gameplay_logs
                WHERE body->>'inputMode' = 'CAMERA' AND body->>'mapId' IS NOT NULL
                """);
    }
}
