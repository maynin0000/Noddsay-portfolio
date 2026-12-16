package com.noddsay.backend.auth;

import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.time.Clock;
import java.time.Instant;
import java.time.ZoneOffset;
import org.junit.jupiter.api.Test;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Import;
import org.springframework.context.annotation.Primary;
import static org.assertj.core.api.Assertions.assertThat;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT,
        properties = "app.auth.requests-per-minute=60")
@Import(ForwardedIpIntegrationIT.FixedTime.class)
class ForwardedIpIntegrationIT {
    @LocalServerPort int port;

    @Test
    void nativeTomcatSeparatesClientsBehindATrustedProxy() throws Exception {
        // Loopback stands in for the trusted Nginx/Docker peer; these are its overwritten headers.
        var client = HttpClient.newHttpClient();
        for (int i = 0; i < 60; i++) {
            assertThat(login(client, port, "203.0.113.10").statusCode()).isEqualTo(422);
        }
        var limited = login(client, port, "203.0.113.10");
        assertThat(limited.statusCode()).isEqualTo(429);
        assertThat(limited.body()).contains("RATE_LIMITED");
        assertThat(limited.headers().firstValue("Retry-After")).contains("50");
        assertThat(login(client, port, "198.51.100.20").statusCode()).isEqualTo(422);
        assertThat(login(client, port, "203.0.113.10").statusCode()).isEqualTo(429);
    }

    static HttpResponse<String> login(HttpClient client, int port, String forwardedFor) throws Exception {
        return client.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/auth/login"))
                .header("Content-Type", "application/json")
                .header("X-Forwarded-For", forwardedFor)
                .header("X-Forwarded-Proto", "https")
                .POST(HttpRequest.BodyPublishers.ofString("{}"))
                .build(), HttpResponse.BodyHandlers.ofString());
    }

    @TestConfiguration(proxyBeanMethods = false)
    static class FixedTime {
        @Bean @Primary
        Clock forwardedIpTestClock() {
            return Clock.fixed(Instant.parse("2026-10-27T01:00:10Z"), ZoneOffset.UTC);
        }
    }
}
