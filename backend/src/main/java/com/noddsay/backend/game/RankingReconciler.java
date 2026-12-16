package com.noddsay.backend.game;

import io.micrometer.core.instrument.Counter;
import io.micrometer.core.instrument.MeterRegistry;
import java.time.Duration;
import java.util.UUID;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Component;
import org.springframework.transaction.support.TransactionTemplate;

/**
 * Kafka mode only. Finds (account, map) keys with a CAMERA log received after the key's last refresh and
 * refreshes them directly, without Kafka. This covers events lost after the consumer's retries (DLT) or a
 * broker outage longer than the outbox can absorb. The grace period leaves normal in-flight events alone;
 * the look-back window keeps the scan on gameplay_logs_received_idx.
 */
@Component
@ConditionalOnProperty(name = "app.rankings.projection", havingValue = "kafka")
public class RankingReconciler {
    private static final Logger log = LoggerFactory.getLogger(RankingReconciler.class);
    static final int BATCH = 500;
    private static final String STALE_KEYS = """
            SELECT DISTINCT l.user_id, l.body->>'mapId' AS map_id
            FROM noddsay.gameplay_logs l
            LEFT JOIN noddsay.ranking_refresh_marks m ON m.user_id = l.user_id AND m.map_id = l.body->>'mapId'
            WHERE l.received_at > now() - ?::interval AND l.received_at <= now() - ?::interval
              AND l.body->>'inputMode' = 'CAMERA' AND l.body->>'mapId' IS NOT NULL
              AND (m.refreshed_at IS NULL OR m.refreshed_at < l.received_at)
            LIMIT ?""";
    private final JdbcTemplate db;
    private final TransactionTemplate tx;
    private final RankingProjection projection;
    private final String lookBack, grace;
    private final Counter repaired;

    public RankingReconciler(JdbcTemplate db, TransactionTemplate tx, RankingProjection projection, MeterRegistry meters,
            @Value("${app.rankings.kafka.reconcile.look-back:P1D}") Duration lookBack,
            @Value("${app.rankings.kafka.reconcile.grace:PT2M}") Duration grace) {
        this.db = db; this.tx = tx; this.projection = projection;
        this.lookBack = lookBack.toMillis() + " milliseconds";
        this.grace = grace.toMillis() + " milliseconds";
        this.repaired = meters.counter("noddsay.ranking.reconciled");
    }

    /** Returns the number of keys repaired. Each key is refreshed in its own short transaction. */
    public int reconcile() {
        var keys = db.queryForList(STALE_KEYS, lookBack, grace, BATCH);
        for (var key : keys) {
            UUID user = (UUID) key.get("user_id");
            String map = (String) key.get("map_id");
            tx.executeWithoutResult(status -> projection.refresh(user, map));
        }
        if (!keys.isEmpty()) {
            repaired.increment(keys.size());
            // Should be rare: each one is a ranking event the consumer did not apply.
            log.warn("ranking reconciler repaired {} account/map keys missed by the Kafka consumer", keys.size());
        }
        return keys.size();
    }
}
