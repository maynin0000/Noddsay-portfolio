package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.time.*;
import org.junit.jupiter.api.Test;
import static org.assertj.core.api.Assertions.*;

class WebRequestLimitsTest {
    @Test void readWriteAndIpCountersAreIndependent() {
        var limits = new WebRequestLimits(new Time(), 1, 1, 2, 1);
        limits.readIp("ip"); limits.read("account:a", "ip");
        assertThatThrownBy(() -> limits.read("account:a", "ip")).isInstanceOf(ApiException.class);
        limits.write("account:a");
        assertThatThrownBy(() -> limits.write("account:a")).isInstanceOf(ApiException.class);
        limits.read("account:b", "ip"); limits.write("account:b");
        limits.readIp("ip");
        assertThatThrownBy(() -> limits.readIp("ip")).isInstanceOf(ApiException.class);
        limits.write("account:c"); limits.readIp("another-ip");
    }
    @Test void unknownSessionsShareBoundedIpBudgetAndWindowsReset() {
        var clock = new Time(); var limits = new WebRequestLimits(clock, 1, 1, 10, 1);
        limits.read(null, "ip");
        assertThatThrownBy(() -> limits.read(null, "ip")).satisfies(error -> {
            var api = (ApiException) error;
            assertThat(api.context()).containsEntry("retryAfterSeconds", 50L);
        });
        limits.read("session:verified", "ip");
        clock.now = clock.now.plusSeconds(50);
        limits.read(null, "ip"); limits.read("session:verified", "ip");
    }
    static class Time extends Clock {
        volatile Instant now = Instant.parse("2026-11-06T05:00:10Z");
        public Instant instant() { return now; }
        public ZoneId getZone() { return ZoneOffset.UTC; }
        public Clock withZone(ZoneId zone) { return Clock.fixed(now, zone); }
    }
}
