package com.noddsay.backend.game;

import java.sql.Timestamp;
import java.time.Duration;
import java.time.Instant;
import java.util.*;
import java.util.concurrent.*;
import java.util.function.BooleanSupplier;
import org.apache.kafka.clients.consumer.ConsumerConfig;
import org.apache.kafka.clients.consumer.KafkaConsumer;
import org.apache.kafka.common.serialization.StringDeserializer;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;
import org.springframework.transaction.support.TransactionTemplate;
import org.testcontainers.DockerClientFactory;
import org.testcontainers.kafka.KafkaContainer;
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.object;

/**
 * End to end through a real Kafka broker: upload transaction -> outbox -> relay -> topic -> consumer -> read model,
 * plus the failure paths: transient DB failure with retry, poison message to the DLT, and repair by the reconciler.
 * The broker is KAFKA_BOOTSTRAP_SERVERS when set, otherwise a Testcontainers broker when Docker is available.
 * Without either the class is skipped, and the skip is visible in the test report.
 */
@SpringBootTest(properties = {"app.rankings.projection=kafka",
        // Fast failure policy for the test: lock timeout 300 ms, 2 retries 200 ms apart, then the DLT.
        "app.rankings.kafka.lock-timeout-ms=300", "app.rankings.kafka.retry.max-retries=2",
        "app.rankings.kafka.retry.initial-interval-ms=200", "app.rankings.kafka.retry.max-interval-ms=200",
        // The reconciler is invoked by the test, not by its schedule.
        "app.rankings.kafka.reconcile.interval=PT1H", "app.rankings.kafka.reconcile.grace=PT0S"})
class RankingKafkaProjectionIntegrationIT {
    // A fresh topic and group per run; ${random.uuid} would differ between the producer and listener lookups.
    static final String RUN = UUID.randomUUID().toString();
    static final String TOPIC = "noddsay.ranking.it-" + RUN;
    static KafkaContainer container;

    @DynamicPropertySource static void kafka(DynamicPropertyRegistry registry) {
        String bootstrap = System.getenv("KAFKA_BOOTSTRAP_SERVERS");
        if (bootstrap == null || bootstrap.isBlank()) {
            Assumptions.assumeTrue(DockerClientFactory.instance().isDockerAvailable(),
                    "Needs KAFKA_BOOTSTRAP_SERVERS or Docker for a Testcontainers broker");
            container = new KafkaContainer("apache/kafka:4.1.1");
            container.start();
            bootstrap = container.getBootstrapServers();
        }
        String servers = bootstrap;
        registry.add("spring.kafka.bootstrap-servers", () -> servers);
        registry.add("app.rankings.kafka.topic", () -> TOPIC);
        registry.add("app.rankings.kafka.group", () -> "it-" + RUN);
    }

    @AfterAll static void stopBroker() { if (container != null) container.stop(); }

    @Autowired GameSupport g;
    @Autowired RankingUpdates updates;
    @Autowired RankingService rankings;
    @Autowired RankingReconciler reconciler;
    @Autowired TransactionTemplate tx;
    @Autowired KafkaTemplate<String, String> kafka;
    UUID owner;
    String map;

    @BeforeEach void setup() {
        owner = UUID.randomUUID();
        map = "test-kafka-" + UUID.randomUUID();
        g.db.update("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES (?,?,'test-only','카프카 검증')", owner, owner + "@example.test");
        g.db.update("INSERT INTO noddsay.maps(map_id,map_version,name,scene_key,rules_version,active) VALUES (?,'1.0.0','카프카 테스트','TestScene','1.0.0',true)", map);
    }

    @AfterEach void cleanup() {
        g.db.update("DELETE FROM noddsay.ranking_outbox WHERE user_id=?", owner);
        g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?", owner);
        g.db.update("DELETE FROM noddsay.maps WHERE map_id=?", map);
    }

    @Test void uploadReachesRankingThroughOutboxAndKafka() {
        upload("번개팀", 30_000L);
        await(() -> teams().equals(List.of("번개팀:30000")));
        UUID faster = upload("번개팀", 28_000L);
        await(() -> teams().equals(List.of("번개팀:28000")));
        assertThat(g.node(rankings.top(map, null)).get("entries").get(0).get("eventId").asText()).isEqualTo(faster.toString());
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.ranking_outbox WHERE user_id=? AND published_at IS NULL", Long.class, owner)).isZero();
    }

    @Test void replayRebuildsALostReadModelFromTheSourceLogs() {
        upload("모래바람", 41_000L);
        await(() -> !teams().isEmpty());
        // Simulate a policy change that invalidated the projection: drop it and replay through Kafka.
        g.db.update("DELETE FROM noddsay.ranking_best_records WHERE user_id=?", owner);
        assertThat(teams()).isEmpty();
        Long keys = tx.execute(status -> updates.replayAll());
        assertThat(keys).isPositive();
        await(() -> teams().equals(List.of("모래바람:41000")));
    }

    @Test void transientDatabaseFailureIsRetriedUntilTheRankingIsCorrect() throws Exception {
        try (var holder = holdRefreshLock()) {
            upload("재시도팀", 33_000L);
            // Wait until the consumer is blocked on the lock, let that attempt time out (300 ms), then release:
            // the first retry (200 ms later) succeeds.
            await(this::consumerWaitsForLock);
            Thread.sleep(350);
            holder.release();
        }
        await(() -> teams().equals(List.of("재시도팀:33000")));
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.ranking_best_records WHERE user_id=?", Long.class, owner)).isOne();
    }

    @Test void exhaustedRetriesGoToTheDltAndTheReconcilerRepairsTheRanking() throws Exception {
        UUID event;
        // Held through every attempt (3 x 300 ms + 2 x 200 ms): the consumer gives up and publishes to the DLT.
        try (var dlt = dltConsumer(); var holder = holdRefreshLock()) {
            event = upload("유실팀", 35_000L);
            assertThat(awaitDlt(dlt, owner + ":" + map)).contains(event.toString());
            holder.release();
        }
        assertThat(teams()).as("the event was dropped, so the ranking is stale").isEmpty();
        assertThat(reconciler.reconcile()).isPositive();
        assertThat(teams()).containsExactly("유실팀:35000");
        assertThat(reconciler.reconcile()).as("nothing left to repair").isZero();
    }

    @Test void malformedEventSkipsRetriesAndGoesToTheDlt() throws Exception {
        String key = "poison-" + RUN;
        try (var dlt = dltConsumer()) {
            kafka.send(TOPIC, key, "{\"userId\":\"not-a-uuid\",\"mapId\":\"x\"}").get(10, TimeUnit.SECONDS);
            assertThat(awaitDlt(dlt, key)).contains("not-a-uuid");
        }
    }

    @Test void workersDoNotUseTheSharedScheduledThread() throws Exception {
        var names = new CopyOnWriteArraySet<String>();
        for (var thread : Thread.getAllStackTraces().keySet()) names.add(thread.getName());
        assertThat(names).anyMatch(n -> n.startsWith(RankingKafkaWorkers.THREAD_PREFIX));
    }

    /** Holds the same advisory lock refresh_ranking_best takes for this key, in another transaction, until released. */
    LockHolder holdRefreshLock() throws Exception {
        var locked = new CountDownLatch(1);
        var release = new CountDownLatch(1);
        var thread = Executors.newSingleThreadExecutor();
        var done = thread.submit(() -> tx.executeWithoutResult(status -> {
            g.db.queryForList("SELECT pg_advisory_xact_lock(hashtextextended(?, 0))", "ranking:" + owner + ":" + map);
            locked.countDown();
            try { release.await(30, TimeUnit.SECONDS); } catch (InterruptedException e) { Thread.currentThread().interrupt(); }
        }));
        assertThat(locked.await(5, TimeUnit.SECONDS)).isTrue();
        return new LockHolder(thread, release, done);
    }

    record LockHolder(ExecutorService thread, CountDownLatch latch, Future<?> done) implements AutoCloseable {
        void release() throws Exception { latch.countDown(); done.get(10, TimeUnit.SECONDS); }
        @Override public void close() { latch.countDown(); thread.shutdownNow(); }
    }

    boolean consumerWaitsForLock() {
        return g.db.queryForObject("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type='Lock' AND wait_event='advisory' AND query LIKE '%refresh_ranking_best%'", Long.class) > 0;
    }

    KafkaConsumer<String, String> dltConsumer() {
        var consumer = new KafkaConsumer<String, String>(Map.of(
                ConsumerConfig.BOOTSTRAP_SERVERS_CONFIG, kafka.getProducerFactory().getConfigurationProperties().get("bootstrap.servers"),
                ConsumerConfig.GROUP_ID_CONFIG, "dlt-" + UUID.randomUUID(),
                ConsumerConfig.AUTO_OFFSET_RESET_CONFIG, "earliest"), new StringDeserializer(), new StringDeserializer());
        consumer.subscribe(List.of(TOPIC + RankingKafkaConfiguration.DLT_SUFFIX));
        return consumer;
    }

    static String awaitDlt(KafkaConsumer<String, String> consumer, String key) {
        long deadline = System.nanoTime() + Duration.ofSeconds(30).toNanos();
        while (System.nanoTime() < deadline) {
            for (var record : consumer.poll(Duration.ofMillis(200)))
                if (key.equals(record.key())) return record.value();
        }
        return fail("no DLT record for " + key);
    }

    UUID upload(String team, long finish) {
        UUID event = UUID.randomUUID();
        var body = g.node(object("mapId", map, "mapVersion", "1.0.0", "rulesVersion", "1.0.0", "inputMode", "CAMERA",
                "teams", List.of(object("teamId", 1, "teamName", team, "completed", true, "finishTimeMs", finish),
                        object("teamId", 2, "teamName", null, "completed", false, "finishTimeMs", null))));
        g.transaction(() -> {
            g.db.update("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,received_at,body) VALUES (?,?,?,?,?::jsonb)",
                    owner, event, g.hash(body), Timestamp.from(Instant.now()), g.encode(body));
            updates.recorded(owner, event, map);
            return null;
        });
        return event;
    }

    List<String> teams() {
        var result = new ArrayList<String>();
        for (var e : g.node(rankings.top(map, null)).get("entries")) result.add(e.get("teamName").asText() + ":" + e.get("finishTimeMs").asText());
        return result;
    }

    static void await(BooleanSupplier condition) {
        long deadline = System.nanoTime() + Duration.ofSeconds(30).toNanos();
        while (!condition.getAsBoolean()) {
            if (System.nanoTime() > deadline) fail("condition not met within 30 seconds");
            try { Thread.sleep(100); } catch (InterruptedException e) { throw new AssertionError(e); }
        }
    }
}
