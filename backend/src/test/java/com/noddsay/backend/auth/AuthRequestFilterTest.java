package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiErrorWriter;
import com.noddsay.backend.common.RequestIdFilter;
import java.time.*;
import org.junit.jupiter.api.Test;
import org.springframework.mock.web.*;
import tools.jackson.databind.json.JsonMapper;
import static org.assertj.core.api.Assertions.*;

class AuthRequestFilterTest {
    @Test
    void rateLimitReturns429AndIgnoresSpoofedForwardedAddress() throws Exception {
        var limiter = new AuthRateLimiter(Clock.fixed(Instant.parse("2026-10-26T01:00:10Z"), ZoneOffset.UTC), 1);
        var filter = new AuthRequestFilter(limiter, new ApiErrorWriter(new JsonMapper()));
        var first = request();
        filter.doFilter(first, new MockHttpServletResponse(), new MockFilterChain());
        var second = request();
        second.addHeader("X-Forwarded-For", "203.0.113.9");
        var response = new MockHttpServletResponse();
        var chain = new MockFilterChain();
        filter.doFilter(second, response, chain);
        assertThat(response.getStatus()).isEqualTo(429);
        assertThat(response.getHeader("Retry-After")).isEqualTo("50");
        assertThat(response.getContentAsString()).contains("RATE_LIMITED", "test-request");
        assertThat(chain.getRequest()).isNull();
    }

    @Test
    void bodyLimitAppliesEvenWithoutContentLength() throws Exception {
        var filter = new AuthRequestFilter(new AuthRateLimiter(Clock.systemUTC(), 10), new ApiErrorWriter(new JsonMapper()));
        var request = new MockHttpServletRequest("POST", "/api/v1/auth/login") {
            @Override public long getContentLengthLong() { return -1; }
            @Override public int getContentLength() { return -1; }
        };
        request.setServletPath("/api/v1/auth/login");
        request.setContent(new byte[16385]);
        var response = new MockHttpServletResponse();
        var chain = new MockFilterChain();
        filter.doFilter(request, response, chain);
        assertThat(response.getStatus()).isEqualTo(413);
        assertThat(chain.getRequest()).isNull();
    }

    @Test
    void rateLimitResetsAtTheNextMinute() {
        class MutableClock extends Clock {
            Instant instant = Instant.parse("2026-10-26T01:00:59Z");
            public ZoneId getZone() { return ZoneOffset.UTC; }
            public Clock withZone(ZoneId zone) { return this; }
            public Instant instant() { return instant; }
        }
        var clock = new MutableClock();
        var limiter = new AuthRateLimiter(clock, 1);
        assertThat(limiter.allow("127.0.0.1")).isTrue();
        assertThat(limiter.allow("127.0.0.1")).isFalse();
        clock.instant = clock.instant.plusSeconds(1);
        assertThat(limiter.allow("127.0.0.1")).isTrue();
    }

    private MockHttpServletRequest request() {
        var request = new MockHttpServletRequest("POST", "/api/v1/auth/login");
        request.setServletPath("/api/v1/auth/login");
        request.setRemoteAddr("127.0.0.1");
        request.setAttribute(RequestIdFilter.ATTRIBUTE, "test-request");
        request.setContent("{}".getBytes(java.nio.charset.StandardCharsets.UTF_8));
        return request;
    }
}
