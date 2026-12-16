package com.noddsay.backend.game;

import org.apache.kafka.common.TopicPartition;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.kafka.listener.CommonErrorHandler;
import org.springframework.kafka.listener.DeadLetterPublishingRecoverer;
import org.springframework.kafka.listener.DefaultErrorHandler;
import org.springframework.kafka.support.ExponentialBackOffWithMaxRetries;

/**
 * Consumer failure policy for ranking events. Spring Kafka's default retries 10 times without delay and then
 * only logs, so a few seconds of DB outage would silently drop refreshes. Here a failure is retried with
 * exponential backoff (default 1 s, 2 s, ... up to 30 s, 6 retries), then the record is published to
 * {@code <topic>.DLT} for inspection. Malformed payloads skip the retries.
 * Whatever still ends up missing is repaired from gameplay_logs by {@link RankingReconciler}.
 */
@Configuration
@ConditionalOnProperty(name = "app.rankings.projection", havingValue = "kafka")
class RankingKafkaConfiguration {
    static final String DLT_SUFFIX = ".DLT";

    @Bean
    CommonErrorHandler rankingErrorHandler(KafkaTemplate<String, String> kafka,
            @Value("${app.rankings.kafka.retry.max-retries:6}") int maxRetries,
            @Value("${app.rankings.kafka.retry.initial-interval-ms:1000}") long initial,
            @Value("${app.rankings.kafka.retry.max-interval-ms:30000}") long max) {
        var recoverer = new DeadLetterPublishingRecoverer(kafka,
                (record, error) -> new TopicPartition(record.topic() + DLT_SUFFIX, -1));
        var backOff = new ExponentialBackOffWithMaxRetries(maxRetries);
        backOff.setInitialInterval(initial);
        backOff.setMultiplier(2);
        backOff.setMaxInterval(max);
        var handler = new DefaultErrorHandler(recoverer, backOff);
        handler.addNotRetryableExceptions(IllegalArgumentException.class);
        return handler;
    }
}
