package com.noddsay.backend.auth;

import java.time.Clock;
import java.util.HashMap;
import java.util.Map;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;

@Component
public class AuthRateLimiter {
    private final Map<String, Window> windows = new HashMap<>();
    private final Clock clock;
    private final int limit;
    private static final int MAX_KEYS = 10_000;
    private record Window(long minute, int count) {}

    public AuthRateLimiter(Clock clock, @Value("${app.auth.requests-per-minute:600}") int limit) {
        if (limit < 1) throw new IllegalArgumentException("Auth request limit must be positive");
        this.clock = clock;
        this.limit = limit;
    }

    // Bounded, single-process fixed windows. Callers supply a trusted IP or a server-validated subject.
    public synchronized boolean allow(String remoteAddress) {
        long minute = clock.instant().getEpochSecond() / 60;
        var window = windows.get(remoteAddress);
        if (window == null && windows.size() >= MAX_KEYS) {
            windows.entrySet().removeIf(entry -> entry.getValue().minute() != minute);
            if (windows.size() >= MAX_KEYS) return false;
        }
        int count = window == null || window.minute() != minute ? 0 : window.count();
        if (count >= limit) return false;
        windows.put(remoteAddress, new Window(minute, count + 1));
        return true;
    }

    public long retryAfterSeconds() { return 60 - Math.floorMod(clock.instant().getEpochSecond(), 60); }
}
