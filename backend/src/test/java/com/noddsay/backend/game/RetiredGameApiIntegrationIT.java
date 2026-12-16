package com.noddsay.backend.game;

import java.net.URI;
import java.net.http.*;
import java.util.*;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.context.ApplicationContext;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest(webEnvironment=SpringBootTest.WebEnvironment.RANDOM_PORT)
class RetiredGameApiIntegrationIT {
    @LocalServerPort int port;
    @Autowired GameSupport g;
    @Autowired ApplicationContext context;
    final HttpClient http=HttpClient.newHttpClient();

    @Test void retiredRoutesReturnGoneWithoutAuthenticationOrLegacyWrites() throws Exception {
        var before = counts();
        for (String path : List.of("/rooms", "/rooms/current", "/rooms/old-id", "/rooms/old-id/races",
                "/races/old-id", "/races/old-id/start", "/races/old-id/abort", "/races/old-id/log-batches/0",
                "/races/old-id/result", "/leaderboards", "/maps/aegean-delivery/versions/1.0.0")) {
            for (String method : List.of("GET", "POST", "PUT", "DELETE")) {
                var response = http.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:"+port+"/api/v1"+path))
                        .header("Authorization", "Bearer expired-client-token")
                        .header("Content-Type", "application/json")
                        .method(method, HttpRequest.BodyPublishers.ofString("{invalid-old-payload"))
                        .build(), HttpResponse.BodyHandlers.ofString());
                assertThat(response.statusCode()).as(method+" "+path).isEqualTo(410);
                var body=g.parse(response.body());
                assertThat(body.get("code").asText()).isEqualTo("FEATURE_RETIRED");
                assertThat(body.get("requestId").asText()).isEqualTo(response.headers().firstValue("X-Request-Id").orElseThrow());
                assertThat(response.headers().firstValue("Set-Cookie")).isEmpty();
            }
        }
        assertThat(counts()).isEqualTo(before);
        for (String bean : List.of("roomService", "raceService", "logService", "resultWorker", "leaderboardService"))
            assertThat(context.containsBean(bean)).as(bean).isFalse();
    }

    private Map<String,Long> counts() {
        var values=new LinkedHashMap<String,Long>();
        for(String table:List.of("teams","rooms","races","race_log_batches","race_results","idempotency"))
            values.put(table,g.db.queryForObject("select count(*) from noddsay."+table,Long.class));
        return values;
    }
}
