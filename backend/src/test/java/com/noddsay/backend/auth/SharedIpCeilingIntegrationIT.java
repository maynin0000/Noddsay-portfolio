package com.noddsay.backend.auth;

import java.net.URI;
import java.net.http.*;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.context.annotation.Import;
import org.springframework.jdbc.core.JdbcTemplate;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        "app.auth.requests-per-minute=3", "app.auth.web.read-ip-requests-per-minute=4"})
@Import(SharedIpWebRateLimitIntegrationIT.TimeConfiguration.class)
class SharedIpCeilingIntegrationIT {
    @LocalServerPort int port;
    @Autowired JdbcTemplate db;
    final HttpClient http = HttpClient.newHttpClient();

    @Test void independentCoarseBudgetsStillCapTrafficAndGoogleCallbackUsesAuthBudget() throws Exception {
        String ip = "203.0.113.90", cookie = null;
        try {
            for (int i = 0; i < 3; i++) assertThat(call("/auth/login", ip, null, true).statusCode()).isEqualTo(422);
            var authLimited = call("/auth/login", ip, null, true);
            assertThat(authLimited.statusCode()).isEqualTo(429);
            assertThat(authLimited.headers().firstValue("Retry-After")).contains("60");
            var callback = call("/web/auth/google/callback", ip, null, false);
            assertThat(callback.statusCode()).isEqualTo(303);
            assertThat(callback.headers().firstValue("Location")).contains(SharedIpWebRateLimitIntegrationIT.ORIGIN + "/auth/google/complete?error=RATE_LIMITED");
            var session = call("/web/auth/session", ip, null, false);
            assertThat(session.statusCode()).isEqualTo(200);
            cookie = session.headers().firstValue("Set-Cookie").orElseThrow().split(";", 2)[0];
            for (int i = 0; i < 3; i++) assertThat(call("/web/auth/session", ip, cookie, false).statusCode()).isEqualTo(200);
            assertThat(call("/web/auth/session", ip, cookie, false).statusCode()).isEqualTo(429);
            // A different IP has independent budgets; exhaust only its reads using a valid session cookie.
            String otherIp = "203.0.113.91";
            for (int i = 0; i < 4; i++) assertThat(call("/web/auth/session", otherIp, cookie, false).statusCode()).isEqualTo(200);
            assertThat(call("/web/auth/session", otherIp, cookie, false).statusCode()).isEqualTo(429);
            assertThat(call("/auth/login", otherIp, null, true).statusCode()).isEqualTo(422);
        } finally {
            if (cookie != null) db.update("DELETE FROM noddsay.web_sessions WHERE token_hash=?", SharedIpWebRateLimitIntegrationIT.hash(cookie));
        }
    }
    HttpResponse<String> call(String path, String ip, String cookie, boolean post) throws Exception {
        var request = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1" + path))
                .header("Origin", SharedIpWebRateLimitIntegrationIT.ORIGIN).header("X-Forwarded-For", ip);
        if (cookie != null) request.header("Cookie", cookie);
        if (post) request.header("Content-Type", "application/json").POST(HttpRequest.BodyPublishers.ofString("{}"));
        return http.send(request.build(), HttpResponse.BodyHandlers.ofString());
    }
}
