package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.time.Clock;
import java.util.Map;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;

/** Separate budgets: polling must never consume the authentication budget of a shared network. */
@Component
public final class WebRequestLimits {
    private final AuthRateLimiter writes, reads, readIps, unverifiedIps;

    public WebRequestLimits(Clock clock,
            @Value("${app.auth.subject-requests-per-minute:60}") int writes,
            @Value("${app.auth.web.read-requests-per-minute:120}") int reads,
            @Value("${app.auth.web.read-ip-requests-per-minute:3000}") int readIps,
            @Value("${app.auth.web.unverified-requests-per-minute:120}") int unverifiedIps) {
        this.writes = new AuthRateLimiter(clock, writes);
        this.reads = new AuthRateLimiter(clock, reads);
        this.readIps = new AuthRateLimiter(clock, readIps);
        this.unverifiedIps = new AuthRateLimiter(clock, unverifiedIps);
    }

    void readIp(String ip) { require(readIps, ip); }
    void read(String verifiedSubject, String ip) {
        // No cookie, expired cookie and invented cookies share one IP budget, before bootstrap can create DB rows.
        if (verifiedSubject == null) require(unverifiedIps, ip);
        else require(reads, verifiedSubject);
    }
    void write(String verifiedSubject) {
        // Invalid/missing sessions still pass through the coarse IP guard and the controller's authorization.
        if (verifiedSubject != null) require(writes, verifiedSubject);
    }
    private static void require(AuthRateLimiter limiter, String key) {
        if (!limiter.allow(key)) throw limited(limiter.retryAfterSeconds());
    }
    static ApiException limited(long retryAfter) {
        return new ApiException(429, "RATE_LIMITED", "잠시 후 다시 시도해주세요.")
                .withContext(Map.of("retryAfterSeconds", retryAfter));
    }
}
