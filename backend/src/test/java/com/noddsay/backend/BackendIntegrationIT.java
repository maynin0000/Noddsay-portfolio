package com.noddsay.backend;

import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.sql.Connection;
import java.util.UUID;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.jdbc.core.JdbcTemplate;
import tools.jackson.databind.ObjectMapper;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
class BackendIntegrationIT {
    @LocalServerPort int port;
    @Autowired JdbcTemplate jdbc;
    @Autowired ObjectMapper mapper;
    private final HttpClient client = HttpClient.newHttpClient();

    private HttpResponse<String> get(String path) throws Exception {
        return client.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + path))
                .header("Authorization", "Bearer invalid-test-token").GET().build(), HttpResponse.BodyHandlers.ofString());
    }

    @Test
    void healthUsesRealPostgresAndDoesNotExposeDetails() throws Exception {
        assertThat(jdbc.queryForObject("select version()", String.class)).startsWith("PostgreSQL");
        assertThat(jdbc.queryForObject("select count(*) from pg_namespace where nspname = 'noddsay'", Integer.class)).isEqualTo(1);
        assertThat(jdbc.queryForObject("select count(*) from public.flyway_schema_history where version = '3' and success", Integer.class)).isEqualTo(1);
        assertThat(jdbc.queryForObject("select count(*) from information_schema.tables where table_name = 'flyway_schema_history' and table_schema <> 'public'", Integer.class)).isZero();
        assertThat(jdbc.queryForObject("select count(*) from information_schema.tables where table_schema = 'noddsay' and table_name in ('accounts', 'teams', 'auth_sessions', 'access_tokens', 'refresh_tokens')", Integer.class)).isEqualTo(5);
        assertThat(jdbc.queryForObject("select count(*) from public.flyway_schema_history where version = '1' and success", Integer.class)).isEqualTo(1);
        for (String path : new String[]{"/actuator/health", "/actuator/health/liveness", "/actuator/health/readiness"}) {
            var response = get(path);
            assertThat(response.statusCode()).isEqualTo(200);
            assertThat(mapper.readTree(response.body()).get("status").asText()).isEqualTo("UP");
            assertThat(response.body()).doesNotContain("components", "password", "jdbc:");
            assertThatCode(() -> UUID.fromString(response.headers().firstValue("X-Request-Id").orElseThrow())).doesNotThrowAnyException();
        }
    }

    @Test
    void unimplementedApisAndOperationalDetailsStayClosed() throws Exception {
        for (String path : new String[]{"/api/v1/users/me", "/api/v1/maps", "/actuator/env", "/actuator/configprops"}) {
            var response = get(path);
            var body = mapper.readTree(response.body());
            assertThat(response.statusCode()).isEqualTo(401);
            assertThat(body.get("code").asText()).isEqualTo("AUTHENTICATION_REQUIRED");
            assertThat(body.get("requestId").asText()).isEqualTo(response.headers().firstValue("X-Request-Id").orElseThrow());
            assertThat(body.get("details").isArray()).isTrue();
            assertThat(response.headers().firstValue("Set-Cookie")).isEmpty();
        }
    }

    @Test
    void postgresTransactionRollbackKeepsPartialWritesOut() throws Exception {
        try (Connection connection = jdbc.getDataSource().getConnection(); var statement = connection.createStatement()) {
            statement.execute("create temporary table bootstrap_transaction_probe (id integer primary key)");
            connection.setAutoCommit(false);
            statement.executeUpdate("insert into bootstrap_transaction_probe values (1)");
            connection.rollback();
            try (var rows = statement.executeQuery("select count(*) from bootstrap_transaction_probe")) {
                rows.next();
                assertThat(rows.getInt(1)).isZero();
            }
            connection.rollback();
            connection.setAutoCommit(true);
        }
    }
}
