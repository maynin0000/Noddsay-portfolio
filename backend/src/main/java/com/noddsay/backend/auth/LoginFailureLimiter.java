package com.noddsay.backend.auth;

import java.time.Clock;
import java.util.HashMap;
import java.util.Map;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;

/** Failed password checks for a normalized email, shared across browser sessions, native clients and IPs. */
@Component
public final class LoginFailureLimiter {
    private static final int MAX_KEYS = 10_000;
    private final Clock clock;
    private final int limit;
    private final Map<String, Window> windows = new HashMap<>();
    private static final class Window {
        final long minute;
        int failures, inFlight;
        Window(long minute) { this.minute = minute; }
    }
    public LoginFailureLimiter(Clock clock,
            @Value("${app.auth.login-failures-per-minute:10}") int limit) {
        if (limit < 1) throw new IllegalArgumentException("Login failure limit must be positive");
        this.clock = clock; this.limit = limit;
    }
    synchronized Attempt begin(String normalizedEmail) {
        long minute = clock.instant().getEpochSecond() / 60;
        String key = AuthTokens.hash(normalizedEmail);
        var window = windows.get(key);
        if (window == null || window.minute != minute) {
            if (windows.size() >= MAX_KEYS) {
                windows.entrySet().removeIf(e -> e.getValue().minute != minute);
                if (windows.size() >= MAX_KEYS) throw limited();
            }
            window = new Window(minute);
            windows.put(key, window);
        }
        // Reserve before password hashing, so simultaneous attempts cannot race past the failure budget.
        if (window.failures + window.inFlight >= limit) throw limited();
        window.inFlight++;
        return new Attempt(window);
    }
    private com.noddsay.backend.common.ApiException limited() {
        return WebRequestLimits.limited(60 - Math.floorMod(clock.instant().getEpochSecond(), 60));
    }
    final class Attempt implements AutoCloseable {
        private final Window window;
        private boolean failed, closed;
        private Attempt(Window window) { this.window = window; }
        void failed() { failed = true; }
        @Override public void close() {
            synchronized (LoginFailureLimiter.this) {
                if (closed) return;
                closed = true;
                window.inFlight--;
                if (failed) window.failures++;
            }
        }
    }
}
