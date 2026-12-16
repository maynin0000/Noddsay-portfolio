package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import io.micrometer.core.instrument.Counter;
import io.micrometer.core.instrument.MeterRegistry;
import io.micrometer.core.instrument.Timer;
import java.time.Duration;
import java.util.concurrent.Semaphore;
import java.util.concurrent.TimeUnit;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.stereotype.Component;

/** Bounds CPU-intensive login checks independently of DB connections and per-user request limits. */
@Component
final class LoginPasswordVerifier {
    private final PasswordEncoder passwords;
    private final Semaphore admitted, workers;
    private final long waitNanos;
    private final Timer queueTime, hashTime;
    private final Counter queueFull, queueTimeout, interrupted;

    @Autowired
    LoginPasswordVerifier(PasswordEncoder passwords, MeterRegistry meters) {
        this(passwords, 4, 64, Duration.ofSeconds(30), meters);
    }

    LoginPasswordVerifier(PasswordEncoder passwords, int concurrency, int queueCapacity, Duration wait,
            MeterRegistry meters) {
        this.passwords = passwords;
        admitted = new Semaphore(concurrency + queueCapacity);
        workers = new Semaphore(concurrency, true);
        waitNanos = wait.toNanos();
        queueTime = meters.timer("noddsay.login.password.queue");
        hashTime = meters.timer("noddsay.login.password.hash");
        queueFull = meters.counter("noddsay.login.password.rejected", "reason", "queue_full");
        queueTimeout = meters.counter("noddsay.login.password.rejected", "reason", "queue_timeout");
        interrupted = meters.counter("noddsay.login.password.rejected", "reason", "interrupted");
    }

    boolean matches(String password, String hash) {
        if (!admitted.tryAcquire()) {
            queueFull.increment();
            throw busy();
        }
        long queuedAt = System.nanoTime();
        boolean acquired = false;
        try {
            // Waiting and hashing both happen after the account query has returned its connection.
            acquired = workers.tryAcquire(waitNanos, TimeUnit.NANOSECONDS);
            if (!acquired) {
                queueTimeout.increment();
                throw busy();
            }
            queueTime.record(System.nanoTime() - queuedAt, TimeUnit.NANOSECONDS);
            return hashTime.record(() -> passwords.matches(password, hash));
        } catch (InterruptedException error) {
            interrupted.increment();
            Thread.currentThread().interrupt();
            throw busy();
        } finally {
            if (acquired) workers.release();
            admitted.release();
        }
    }

    private static ApiException busy() {
        return new ApiException(503, "SERVICE_UNAVAILABLE", "로그인 요청이 많습니다. 잠시 후 다시 시도해주세요.");
    }
}
