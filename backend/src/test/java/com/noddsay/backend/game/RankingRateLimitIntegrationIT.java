package com.noddsay.backend.game;

import java.net.URI;
import java.net.http.*;
import java.time.*;
import org.junit.jupiter.api.Test;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.context.annotation.*;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = "app.rankings.requests-per-minute=2")
@Import(RankingRateLimitIntegrationIT.TimeConfiguration.class)
class RankingRateLimitIntegrationIT {
    @LocalServerPort int port;
    final HttpClient http = HttpClient.newHttpClient();

    @Test void eachIpGetsItsOwnRankingBudgetBeforeValidation() throws Exception {
        // The limiter runs before map lookup, so an unknown map spends the budget like a real query.
        String ip = "203.0.113.70";
        for (int i = 0; i < 2; i++) assertThat(call(ip).statusCode()).isEqualTo(404);
        var limited = call(ip);
        assertThat(limited.statusCode()).isEqualTo(429);
        assertThat(limited.headers().firstValue("Retry-After")).contains("60");
        assertThat(call("203.0.113.71").statusCode()).isEqualTo(404);
    }

    HttpResponse<String> call(String ip) throws Exception {
        return http.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/rankings?mapId=rate-limit-check"))
                .header("X-Forwarded-For", ip).GET().build(), HttpResponse.BodyHandlers.ofString());
    }

    @TestConfiguration(proxyBeanMethods = false)
    static class TimeConfiguration {
        // Pinned to a minute boundary so the fixed window cannot roll over mid-test.
        @Bean @Primary Clock rankingClock() { return Clock.fixed(Instant.parse("2026-11-11T01:00:00Z"), ZoneOffset.UTC); }
    }
}
