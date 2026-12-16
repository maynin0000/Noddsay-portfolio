package com.noddsay.backend.game;

import java.util.ArrayList;
import java.util.UUID;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.TimeUnit;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.kafka.support.SendResult;
import org.springframework.stereotype.Component;
import org.springframework.transaction.support.TransactionTemplate;

/**
 * Publishes committed ranking outbox rows to Kafka. Rows are claimed with FOR UPDATE SKIP LOCKED, so several API
 * instances can relay concurrently without sending a row twice in the normal case; a crash between the broker
 * ack and the commit can resend, which the idempotent consumer tolerates (at-least-once).
 * The record key is user:map, so all events for one account and map stay ordered in one partition.
 * The producer's max.block.ms and the 10 s send wait bound how long a broker outage holds the relay thread.
 */
@Component
@ConditionalOnProperty(name = "app.rankings.projection", havingValue = "kafka")
public class RankingOutboxRelay {
    static final int BATCH = 200;
    private final JdbcTemplate db;
    private final TransactionTemplate tx;
    private final KafkaTemplate<String, String> kafka;
    private final String topic;

    public RankingOutboxRelay(JdbcTemplate db, TransactionTemplate tx, KafkaTemplate<String, String> kafka,
            @Value("${app.rankings.kafka.topic:noddsay.ranking.gameplay-recorded}") String topic) {
        this.db = db; this.tx = tx; this.kafka = kafka; this.topic = topic;
    }

    /** Scheduled by {@link RankingKafkaWorkers} on its own thread, never on the shared @Scheduled thread. */
    public void relay() {
        while (relayBatch() == BATCH) { /* drain a backlog without waiting for the next tick */ }
    }

    int relayBatch() {
        Integer sent = tx.execute(status -> {
            var rows = db.queryForList("""
                    SELECT id,user_id,map_id,event_id,reason FROM noddsay.ranking_outbox
                    WHERE published_at IS NULL ORDER BY id LIMIT ? FOR UPDATE SKIP LOCKED""", BATCH);
            if (rows.isEmpty()) return 0;
            var futures = new ArrayList<CompletableFuture<SendResult<String, String>>>();
            for (var row : rows) {
                var user = (UUID) row.get("user_id");
                var map = (String) row.get("map_id");
                var event = row.get("event_id");
                // A tiny fixed-shape payload; values are UUIDs and validated map ids, so no escaping is needed.
                String value = "{\"userId\":\"" + user + "\",\"mapId\":\"" + map + "\",\"eventId\":"
                        + (event == null ? "null" : "\"" + event + "\"") + ",\"reason\":\"" + row.get("reason") + "\"}";
                futures.add(kafka.send(topic, user + ":" + map, value));
            }
            try {
                CompletableFuture.allOf(futures.toArray(CompletableFuture[]::new)).get(10, TimeUnit.SECONDS);
            } catch (Exception error) {
                // Roll back: the rows stay pending and are retried on the next tick.
                throw new IllegalStateException("ranking outbox publish failed", error);
            }
            var ids = rows.stream().map(r -> ((Number) r.get("id")).longValue()).toArray(Long[]::new);
            db.update("UPDATE noddsay.ranking_outbox SET published_at=now() WHERE id = ANY(?)",
                    (Object) ids);
            return rows.size();
        });
        return sent == null ? 0 : sent;
    }

    public void cleanup() {
        db.update("DELETE FROM noddsay.ranking_outbox WHERE published_at < now() - interval '1 day'");
    }
}
