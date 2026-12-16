package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.util.*;
import java.util.concurrent.*;
import org.junit.jupiter.api.Test;
import static org.assertj.core.api.Assertions.*;

class LoginFailureLimiterTest {
    @Test void successfulChecksReleaseReservationButFailuresPersistUntilNextMinute() {
        var clock = new WebRequestLimitsTest.Time(); var limiter = new LoginFailureLimiter(clock, 2);
        for (int i = 0; i < 20; i++) try (var ignored = limiter.begin("target@example.test")) { }
        for (int i = 0; i < 2; i++) try (var attempt = limiter.begin("target@example.test")) { attempt.failed(); }
        assertThatThrownBy(() -> limiter.begin("target@example.test")).isInstanceOf(ApiException.class);
        try (var ignored = limiter.begin("other@example.test")) { }
        clock.now = clock.now.plusSeconds(50);
        try (var ignored = limiter.begin("target@example.test")) { }
    }
    @Test void fiftySimultaneousFailuresCannotExceedTenReservations() throws Exception {
        var limiter = new LoginFailureLimiter(new WebRequestLimitsTest.Time(), 10);
        var start = new CyclicBarrier(50);
        try (var pool = Executors.newFixedThreadPool(50)) {
            var futures = new ArrayList<Future<Boolean>>();
            for (int i = 0; i < 50; i++) futures.add(pool.submit(() -> {
                start.await(10, TimeUnit.SECONDS);
                try (var attempt = limiter.begin("same@example.test")) { attempt.failed(); return true; }
                catch (ApiException error) { assertThat(error.status()).isEqualTo(429); return false; }
            }));
            int accepted = 0;
            for (var future : futures) if (future.get(15, TimeUnit.SECONDS)) accepted++;
            assertThat(accepted).isEqualTo(10);
        }
    }
    @Test void lateCompletionFromOldMinuteDoesNotChargeNewMinute() {
        var clock = new WebRequestLimitsTest.Time(); var limiter = new LoginFailureLimiter(clock, 1);
        var old = limiter.begin("same@example.test");
        clock.now = clock.now.plusSeconds(50);
        try (var current = limiter.begin("same@example.test")) {
            old.failed(); old.close(); old.close();
        }
        try (var ignored = limiter.begin("same@example.test")) { }
    }
}
