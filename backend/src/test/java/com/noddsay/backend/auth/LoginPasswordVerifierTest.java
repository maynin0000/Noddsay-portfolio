package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import io.micrometer.core.instrument.simple.SimpleMeterRegistry;
import java.time.Duration;
import java.util.concurrent.*;
import java.util.concurrent.atomic.AtomicBoolean;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.Timeout;
import org.springframework.security.crypto.password.PasswordEncoder;
import static org.assertj.core.api.Assertions.*;
import static org.mockito.Mockito.*;

@Timeout(10)
class LoginPasswordVerifierTest {
    final PasswordEncoder passwords = mock(PasswordEncoder.class);
    final SimpleMeterRegistry meters = new SimpleMeterRegistry();

    void busy(Runnable call) {
        assertThatThrownBy(call::run).isInstanceOfSatisfying(ApiException.class, error -> {
            assertThat(error.status()).isEqualTo(503);
            assertThat(error.code()).isEqualTo("SERVICE_UNAVAILABLE");
        });
    }

    @Test void excessChecksAreRejectedAndCapacityReturnsAfterCompletion() throws Exception {
        var entered = new CountDownLatch(2); var release = new CountDownLatch(1);
        when(passwords.matches("password", "hash")).thenAnswer(call -> {
            entered.countDown(); assertThat(release.await(5, TimeUnit.SECONDS)).isTrue(); return true;
        });
        var verifier = new LoginPasswordVerifier(passwords, 2, 0, Duration.ofSeconds(1), meters);
        try (var pool = Executors.newFixedThreadPool(2)) {
            var one = pool.submit(() -> verifier.matches("password", "hash"));
            var two = pool.submit(() -> verifier.matches("password", "hash"));
            try {
                assertThat(entered.await(3, TimeUnit.SECONDS)).isTrue();
                busy(() -> verifier.matches("password", "hash"));
                verify(passwords, times(2)).matches("password", "hash");
            } finally { release.countDown(); }
            assertThat(one.get()).isTrue(); assertThat(two.get()).isTrue();
        }
        assertThat(verifier.matches("password", "hash")).isTrue();
        assertThat(meters.get("noddsay.login.password.queue").timer().count()).isEqualTo(3);
        assertThat(meters.get("noddsay.login.password.hash").timer().count()).isEqualTo(3);
        assertThat(meters.get("noddsay.login.password.rejected").tag("reason", "queue_full").counter().count())
                .isEqualTo(1);
    }

    @Test void timeoutReleasesWaitingCapacityWithoutStartingPasswordCheck() throws Exception {
        var entered = new CountDownLatch(1); var release = new CountDownLatch(1);
        when(passwords.matches("password", "hash")).thenAnswer(call -> {
            entered.countDown(); assertThat(release.await(5, TimeUnit.SECONDS)).isTrue(); return true;
        });
        var verifier = new LoginPasswordVerifier(passwords, 1, 1, Duration.ofMillis(30), meters);
        try (var pool = Executors.newSingleThreadExecutor()) {
            var active = pool.submit(() -> verifier.matches("password", "hash"));
            try {
                assertThat(entered.await(3, TimeUnit.SECONDS)).isTrue();
                busy(() -> verifier.matches("password", "hash"));
                verify(passwords, times(1)).matches("password", "hash");
            } finally { release.countDown(); }
            assertThat(active.get()).isTrue();
        }
        assertThat(verifier.matches("password", "hash")).isTrue();
    }

    @Test void interruptedWaitPreservesInterruptAndReleasesCapacity() throws Exception {
        var verifier = new LoginPasswordVerifier(passwords, 1, 0, Duration.ofSeconds(1), meters);
        var interrupted = new AtomicBoolean();
        try (var pool = Executors.newSingleThreadExecutor()) {
            pool.submit(() -> {
                Thread.currentThread().interrupt();
                busy(() -> verifier.matches("password", "hash"));
                interrupted.set(Thread.currentThread().isInterrupted());
                Thread.interrupted();
            }).get();
        }
        assertThat(interrupted).isTrue(); verifyNoInteractions(passwords);
        when(passwords.matches("password", "hash")).thenReturn(true);
        assertThat(verifier.matches("password", "hash")).isTrue();
    }

    @Test void encoderFailureAndMismatchDoNotLeakPermits() {
        var verifier = new LoginPasswordVerifier(passwords, 1, 0, Duration.ofSeconds(1), meters);
        when(passwords.matches("password", "hash")).thenThrow(new IllegalArgumentException("invalid hash")).thenReturn(false, true);
        assertThatThrownBy(() -> verifier.matches("password", "hash")).isInstanceOf(IllegalArgumentException.class);
        assertThat(verifier.matches("password", "hash")).isFalse();
        assertThat(verifier.matches("password", "hash")).isTrue();
    }
}
