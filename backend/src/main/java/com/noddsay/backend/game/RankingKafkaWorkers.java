package com.noddsay.backend.game;

import java.time.Duration;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.SmartLifecycle;
import org.springframework.scheduling.concurrent.ThreadPoolTaskScheduler;
import org.springframework.stereotype.Component;

/**
 * Runs the outbox relay, its cleanup and the reconciler on a dedicated scheduler. Spring's shared @Scheduled
 * pool has one thread, which also delivers password-reset mail every second; a broker outage can hold the
 * relay for seconds per attempt and must not delay that mail. It also keeps the relay independent of whether
 * another component enabled @Scheduled.
 */
@Component
@ConditionalOnProperty(name = "app.rankings.projection", havingValue = "kafka")
class RankingKafkaWorkers implements SmartLifecycle {
    static final String THREAD_PREFIX = "ranking-kafka-";
    private final ThreadPoolTaskScheduler scheduler = new ThreadPoolTaskScheduler();
    private final RankingOutboxRelay relay;
    private final RankingReconciler reconciler;
    private final Duration relayInterval, cleanupInterval, reconcileInterval;
    private volatile boolean running;

    RankingKafkaWorkers(RankingOutboxRelay relay, RankingReconciler reconciler,
            @Value("${app.rankings.kafka.relay-interval:PT0.2S}") Duration relayInterval,
            @Value("${app.rankings.kafka.cleanup-interval:PT1H}") Duration cleanupInterval,
            @Value("${app.rankings.kafka.reconcile.interval:PT5M}") Duration reconcileInterval) {
        this.relay = relay; this.reconciler = reconciler;
        this.relayInterval = relayInterval; this.cleanupInterval = cleanupInterval; this.reconcileInterval = reconcileInterval;
        // Relay and reconciler get separate threads, so a slow reconcile cannot delay publishing either.
        scheduler.setPoolSize(2);
        scheduler.setThreadNamePrefix(THREAD_PREFIX);
        scheduler.setWaitForTasksToCompleteOnShutdown(true);
        scheduler.setAwaitTerminationSeconds(15);
    }

    @Override public void start() {
        scheduler.initialize();
        scheduler.scheduleWithFixedDelay(guard(relay::relay), relayInterval);
        scheduler.scheduleWithFixedDelay(guard(relay::cleanup), cleanupInterval);
        scheduler.scheduleWithFixedDelay(guard(() -> reconciler.reconcile()), reconcileInterval);
        running = true;
    }

    @Override public void stop() {
        running = false;
        scheduler.shutdown();
    }

    @Override public boolean isRunning() { return running; }

    /** A failed run (e.g. broker or DB down) is logged by the scheduler's handler and retried on the next tick. */
    private static Runnable guard(Runnable task) {
        return () -> {
            try { task.run(); }
            catch (RuntimeException error) {
                org.slf4j.LoggerFactory.getLogger(RankingKafkaWorkers.class).warn("ranking kafka worker failed; retrying next tick", error);
            }
        };
    }
}
