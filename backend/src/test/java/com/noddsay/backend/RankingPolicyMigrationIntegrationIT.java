package com.noddsay.backend;

import java.sql.*;
import java.util.UUID;
import org.flywaydb.core.Flyway;
import org.junit.jupiter.api.Test;
import static org.assertj.core.api.Assertions.*;

class RankingPolicyMigrationIntegrationIT {
    @Test void upgradeFromV26SeedsCorrectionsWithoutChangingSourceLogs() throws Exception {
        String url = System.getenv("DB_URL"), user = System.getenv("DB_USERNAME"), password = System.getenv("DB_PASSWORD");
        assertThat(url).as("Use a dedicated local integration database").isNotBlank();
        String database = "ranking_migration_" + UUID.randomUUID().toString().replace("-", "");
        String testUrl = url.replaceFirst("/[^/?]+(\\?.*)?$", "/" + database);
        try (var admin = DriverManager.getConnection(url, user, password); var ddl = admin.createStatement()) {
            ddl.execute("CREATE DATABASE " + database);
            try {
                Flyway.configure().dataSource(testUrl, user, password).defaultSchema("public")
                        .locations("classpath:db/migration").target("26").load().migrate();
                String owner = "e94cb426-bba1-4637-a0af-fd809333c442";
                String before;
                try (var c = DriverManager.getConnection(testUrl, user, password); var s = c.createStatement()) {
                    s.execute("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES ('" + owner + "','migration@example.test','keep-this-hash','기존 계정')");
                    s.execute("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,received_at,body) VALUES ('" + owner
                            + "','67fadedd-f0f8-4b72-b40f-4f390c444529','" + "a".repeat(64)
                            + "','2026-11-10T03:44:26.265878Z','{\"mapId\":\"tropical-river\",\"teams\":[{\"teamId\":2,\"completed\":true,\"finishTimeMs\":138050}]}')");
                    before = snapshot(s);
                }
                var flyway = Flyway.configure().dataSource(testUrl, user, password).defaultSchema("public")
                        .locations("classpath:db/migration").target("27").load();
                assertThat(flyway.migrate().migrationsExecuted).isEqualTo(1);
                assertThat(flyway.migrate().migrationsExecuted).isZero();
                try (var c = DriverManager.getConnection(testUrl, user, password); var s = c.createStatement()) {
                    assertThat(snapshot(s)).isEqualTo(before);
                    try (var rows = s.executeQuery("SELECT team_name,team_id,map_id,expected_finish_time_ms FROM noddsay.ranking_team_name_overrides ORDER BY team_name")) {
                        assertThat(rows.next()).isTrue();
                        assertThat(rows.getString(1)).isEqualTo("BLG");
                        assertThat(rows.getInt(2)).isEqualTo(2);
                        assertThat(rows.getString(3)).isEqualTo("tropical-river");
                        assertThat(rows.getLong(4)).isEqualTo(138050);
                        assertThat(rows.next()).isTrue();
                        assertThat(rows.getString(1)).isEqualTo("황덕");
                        assertThat(rows.getInt(2)).isEqualTo(1);
                        assertThat(rows.getLong(4)).isEqualTo(144709);
                        assertThat(rows.next()).isFalse();
                    }
                }
            } finally {
                ddl.execute("DROP DATABASE " + database);
            }
        }
    }

    String snapshot(Statement s) throws SQLException {
        try (var rows = s.executeQuery("SELECT row_to_json(l)::text FROM noddsay.gameplay_logs l")) {
            assertThat(rows.next()).isTrue();
            String original = rows.getString(1);
            assertThat(rows.next()).isFalse();
            return original;
        }
    }
}
