package com.noddsay.backend.auth;

import java.net.http.HttpClient;
import org.junit.jupiter.api.Test;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.context.annotation.Import;
import static org.assertj.core.api.Assertions.assertThat;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        "app.auth.requests-per-minute=60",
        // Exclude the loopback HTTP peer from the trust list to simulate a direct untrusted client.
        "server.tomcat.remoteip.internal-proxies=203\\.0\\.113\\.200"
})
@Import(ForwardedIpIntegrationIT.FixedTime.class)
class UntrustedForwardedIpIntegrationIT {
    @LocalServerPort int port;

    @Test
    void changingForwardedHeadersFromAnUntrustedPeerCannotResetTheLimit() throws Exception {
        var client = HttpClient.newHttpClient();
        for (int i = 1; i <= 60; i++) {
            assertThat(ForwardedIpIntegrationIT.login(client, port, "203.0.113." + i).statusCode())
                    .isEqualTo(422);
        }
        var limited = ForwardedIpIntegrationIT.login(client, port, "198.51.100.99");
        assertThat(limited.statusCode()).isEqualTo(429);
        assertThat(limited.body()).contains("RATE_LIMITED");
    }
}
