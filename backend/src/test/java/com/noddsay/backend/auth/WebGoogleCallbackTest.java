package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiErrorWriter;
import java.time.*;
import org.junit.jupiter.api.Test;
import org.springframework.dao.DataAccessResourceFailureException;
import org.springframework.mock.web.*;
import org.springframework.transaction.TransactionSystemException;
import tools.jackson.databind.json.JsonMapper;
import static org.assertj.core.api.Assertions.*;
import static org.mockito.Mockito.*;

class WebGoogleCallbackTest {
    private final WebAuthPolicy policy = new WebAuthPolicy("https://game.example", true);

    @Test void rateLimitedCallbackRedirectsButSessionReadDoesNotUseAuthBudget() throws Exception {
        var limiter = new AuthRateLimiter(Clock.fixed(Instant.parse("2026-11-04T01:00:10Z"), ZoneOffset.UTC), 1);
        var filter = new WebAuthFilter(mock(WebSessionService.class), policy, new ApiErrorWriter(new JsonMapper()), limiter,
                new WebRequestLimits(Clock.systemUTC(), 60, 120, 3000, 120));
        assertThat(limiter.allow("127.0.0.1")).isTrue();
        var callback = request("google/callback");
        callback.setQueryString("state=private-state&code=private-code&returnUrl=https://evil.example");
        var response = new MockHttpServletResponse(); var chain = new MockFilterChain();
        filter.doFilter(callback, response, chain);
        assertThat(response.getStatus()).isEqualTo(303);
        assertThat(response.getHeader("Location")).isEqualTo("https://game.example/auth/google/complete?error=RATE_LIMITED");
        assertThat(response.getHeader("Retry-After")).isEqualTo("50");
        assertThat(response.getHeader("Cache-Control")).isEqualTo("no-store");
        assertThat(response.getHeader("Referrer-Policy")).isEqualTo("no-referrer");
        assertThat(response.getContentAsString()).isEmpty();
        assertThat(chain.getRequest()).isNull();

        var session = new MockHttpServletResponse();
        var sessionChain = new MockFilterChain();
        filter.doFilter(request("session"), session, sessionChain);
        assertThat(session.getStatus()).isEqualTo(200);
        assertThat(sessionChain.getRequest()).isNotNull();
        assertThat(session.getHeader("Location")).isNull();
        assertThat(session.getHeader("Retry-After")).isNull();
    }

    @Test void databaseAndTransactionFailureRedirectWithoutLeakingDetails() {
        for (RuntimeException failure : new RuntimeException[]{new DataAccessResourceFailureException("private SQL"), new TransactionSystemException("private transaction")}) {
            var google = mock(WebGoogleService.class);
            var controller = new WebAuthController(mock(WebSessionService.class), google, policy);
            var request = request("google/callback"); var response = new MockHttpServletResponse();
            doThrow(failure).when(google).callback(request, response, "private-state", "private-code", null);
            controller.callback(request, response, "private-state", "private-code", null);
            assertThat(response.getStatus()).isEqualTo(303);
            assertThat(response.getHeader("Location")).isEqualTo("https://game.example/auth/google/complete?error=SERVICE_UNAVAILABLE");
            assertThat(response.getContentAsByteArray()).isEmpty();
        }
    }

    private MockHttpServletRequest request(String suffix) {
        String path = "/api/v1/web/auth/" + suffix;
        var request = new MockHttpServletRequest("GET", path);
        request.setServletPath(path); request.setRemoteAddr("127.0.0.1");
        return request;
    }
}
