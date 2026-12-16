package com.noddsay.backend.game;

import java.util.UUID;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.kafka.annotation.KafkaListener;
import org.springframework.stereotype.Component;
import org.springframework.transaction.support.TransactionTemplate;
import tools.jackson.databind.ObjectMapper;

/**
 * Applies ranking events. The refresh recomputes from gameplay_logs, so duplicates and replays are harmless.
 * A failure is retried with backoff and then sent to the dead-letter topic ({@link RankingKafkaConfiguration});
 * {@link RankingReconciler} later repairs any key whose event was lost that way.
 */
@Component
@ConditionalOnProperty(name = "app.rankings.projection", havingValue = "kafka")
public class RankingProjectionConsumer {
    private final RankingProjection projection;
    private final TransactionTemplate tx;
    private final ObjectMapper json;
    private final JdbcTemplate db;
    private final String lockTimeout;

    public RankingProjectionConsumer(RankingProjection projection, TransactionTemplate tx, ObjectMapper json,
            JdbcTemplate db, @Value("${app.rankings.kafka.lock-timeout-ms:5000}") long lockTimeoutMs) {
        this.projection = projection; this.tx = tx; this.json = json; this.db = db;
        this.lockTimeout = Long.toString(lockTimeoutMs);
    }

    @KafkaListener(topics = "${app.rankings.kafka.topic:noddsay.ranking.gameplay-recorded}",
            groupId = "${app.rankings.kafka.group:noddsay-ranking-projection}")
    public void onEvent(String value) {
        RankingEvent event = parse(value);
        tx.executeWithoutResult(status -> {
            // Fail (and retry later) instead of blocking the partition behind a long-held lock.
            db.execute("SET LOCAL lock_timeout = " + lockTimeout);
            projection.refresh(event.user(), event.map());
        });
    }

    record RankingEvent(UUID user, String map) {}

    /** A malformed payload can never succeed, so it throws a non-retryable exception and goes straight to the DLT. */
    RankingEvent parse(String value) {
        try {
            var event = json.readTree(value);
            String map = event.path("mapId").asText("");
            if (!map.matches("[a-z0-9][a-z0-9-]{0,63}")) throw new IllegalArgumentException("invalid mapId");
            return new RankingEvent(UUID.fromString(event.path("userId").asText("")), map);
        } catch (IllegalArgumentException error) {
            throw error;
        } catch (RuntimeException error) {
            throw new IllegalArgumentException("malformed ranking event", error);
        }
    }
}
