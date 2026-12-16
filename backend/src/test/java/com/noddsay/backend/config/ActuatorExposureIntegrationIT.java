package com.noddsay.backend.config;

import java.net.URI;
import java.net.http.*;
import org.junit.jupiter.api.*;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalManagementPort;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.test.context.ActiveProfiles;
import static org.assertj.core.api.Assertions.*;

/**
 * SecurityConfiguration permits GET /actuator/prometheus in every profile. These tests pin down why that is safe:
 * outside the perf profile the endpoint is not exposed at all, and in the perf profile it is served only on the
 * separate loopback management port, never on the public API port.
 *
 * "Not served" is checked as: no metrics in the body, and the same status as a path that does not exist.
 * That status is 401 rather than 404 because Spring Security protects the /error dispatch of unknown paths.
 */
class ActuatorExposureIntegrationIT {
    static final HttpClient http = HttpClient.newHttpClient();

    static HttpResponse<String> get(int port, String path) throws Exception {
        return http.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + path)).GET().build(),
                HttpResponse.BodyHandlers.ofString());
    }

    static void assertNotServed(int port) throws Exception {
        var prometheus = get(port, "/actuator/prometheus");
        assertThat(prometheus.statusCode()).isNotEqualTo(200)
                .isEqualTo(get(port, "/actuator/no-such-endpoint").statusCode());
        assertThat(prometheus.body()).doesNotContain("jvm_", "noddsay_login", "hikaricp_");
    }

    @Nested @SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
    class DeploymentProfile {
        @LocalServerPort int port;

        @Test void prometheusIsNotServedOnTheApiPort() throws Exception {
            assertNotServed(port);
            assertThat(get(port, "/actuator/health").statusCode()).isEqualTo(200);
        }
    }

    @Nested @SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = "management.server.port=0")
    @ActiveProfiles("perf")
    class PerfProfile {
        @LocalServerPort int port;
        @LocalManagementPort int managementPort;

        @Test void prometheusIsOnlyOnTheManagementPort() throws Exception {
            assertThat(managementPort).isNotEqualTo(port);
            assertNotServed(port);
            var metrics = get(managementPort, "/actuator/prometheus");
            assertThat(metrics.statusCode()).isEqualTo(200);
            assertThat(metrics.body()).contains("jvm_");
        }
    }
}
