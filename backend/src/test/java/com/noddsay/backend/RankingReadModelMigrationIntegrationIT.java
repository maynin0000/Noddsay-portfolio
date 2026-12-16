package com.noddsay.backend;

import com.noddsay.backend.game.LegacyRankingQuery;
import java.sql.*;
import java.util.*;
import org.flywaydb.core.Flyway;
import org.junit.jupiter.api.Test;
import static org.assertj.core.api.Assertions.*;

/** V32 backfills the ranking read model from existing logs, including the V27 display corrections. */
class RankingReadModelMigrationIntegrationIT {
    @Test void upgradeFromV31BackfillsTheSameRankingAsTheLegacyQuery() throws Exception {
        String url = System.getenv("DB_URL"), user = System.getenv("DB_USERNAME"), password = System.getenv("DB_PASSWORD");
        assertThat(url).as("Use a dedicated local integration database").isNotBlank();
        String database = "ranking_read_model_" + UUID.randomUUID().toString().replace("-", "");
        String testUrl = url.replaceFirst("/[^/?]+(\\?.*)?$", "/" + database);
        try (var admin = DriverManager.getConnection(url, user, password); var ddl = admin.createStatement()) {
            ddl.execute("CREATE DATABASE " + database);
            try {
                Flyway.configure().dataSource(testUrl, user, password).defaultSchema("public")
                        .locations("classpath:db/migration").target("31").load().migrate();
                String legacyOwner = "e94cb426-bba1-4637-a0af-fd809333c442", other = UUID.randomUUID().toString();
                try (var c = DriverManager.getConnection(testUrl, user, password); var s = c.createStatement()) {
                    s.execute("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES ('" + legacyOwner + "','m1@example.test','h','기존'),('" + other + "','m2@example.test','h','다른')");
                    // BLG has no team name in the source and is named by the V27 correction.
                    log(s, legacyOwner, "67fadedd-f0f8-4b72-b40f-4f390c444529", "2026-11-10T03:44:26Z", "tropical-river", "CAMERA", null, 150000, null, 138050);
                    log(s, legacyOwner, UUID.randomUUID().toString(), "2026-11-12T00:00:00Z", "tropical-river", "CAMERA", "옛기록", 120000, "개발자", 90000);
                    log(s, other, UUID.randomUUID().toString(), "2026-11-20T00:00:00Z", "tropical-river", "CAMERA", "참가자", 139000, "참가자", 138500);
                    log(s, other, UUID.randomUUID().toString(), "2026-11-21T00:00:00Z", "tropical-river", "KEYBOARD", "키보드", 1000, "키보드2", 2000);
                    log(s, other, UUID.randomUUID().toString(), "2026-11-21T00:00:00Z", "desert-oasis", "CAMERA", "모래바람", 140000, null, null);
                }
                var flyway = Flyway.configure().dataSource(testUrl, user, password).defaultSchema("public")
                        .locations("classpath:db/migration").target("32").load();
                assertThat(flyway.migrate().migrationsExecuted).isEqualTo(1);
                try (var c = DriverManager.getConnection(testUrl, user, password)) {
                    for (String map : List.of("tropical-river", "desert-oasis")) {
                        var legacy = rows(c, LegacyRankingQuery.SQL, map);
                        assertThat(rows(c, LegacyRankingQuery.READ_MODEL_SQL, map)).as(map).isEqualTo(legacy).isNotEmpty();
                    }
                    assertThat(rows(c, LegacyRankingQuery.READ_MODEL_SQL, "tropical-river")).extracting(r -> r.getFirst())
                            .containsExactly("BLG", "참가자");
                }
                // V33: the unused V31 index and statistics are gone, and every existing key has a refresh mark.
                assertThat(Flyway.configure().dataSource(testUrl, user, password).defaultSchema("public")
                        .locations("classpath:db/migration").target("33").load().migrate().migrationsExecuted).isEqualTo(1);
                try (var c = DriverManager.getConnection(testUrl, user, password); var s = c.createStatement()) {
                    try (var r = s.executeQuery("SELECT to_regclass('noddsay.gameplay_logs_camera_map_version_idx') IS NULL, "
                            + "NOT EXISTS (SELECT FROM pg_statistic_ext WHERE stxname = 'gameplay_logs_ranking_filter_stats'), "
                            + "(SELECT count(*) FROM noddsay.ranking_refresh_marks), "
                            + "(SELECT count(DISTINCT (user_id, body->>'mapId')) FROM noddsay.gameplay_logs WHERE body->>'inputMode' = 'CAMERA')")) {
                        assertThat(r.next()).isTrue();
                        assertThat(r.getBoolean(1)).isTrue();
                        assertThat(r.getBoolean(2)).isTrue();
                        assertThat(r.getLong(3)).isEqualTo(r.getLong(4)).isEqualTo(3);
                    }
                }
            } finally {
                ddl.execute("DROP DATABASE " + database + " WITH (FORCE)");
            }
        }
    }

    static void log(Statement s, String owner, String event, String received, String map, String mode,
            String name1, Integer time1, String name2, Integer time2) throws SQLException {
        String body = "{\"mapId\":\"" + map + "\",\"mapVersion\":\"1.0.0\",\"rulesVersion\":\"1.0.0\",\"inputMode\":\"" + mode + "\",\"teams\":["
                + team(1, name1, time1) + "," + team(2, name2, time2) + "]}";
        s.execute("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,received_at,body) VALUES ('" + owner + "','" + event
                + "','" + "a".repeat(64) + "','" + received + "','" + body + "')");
    }

    static String team(int id, String name, Integer time) {
        return "{\"teamId\":" + id + (name == null ? "" : ",\"teamName\":\"" + name + "\"")
                + ",\"completed\":" + (time != null) + ",\"finishTimeMs\":" + time + "}";
    }

    static List<List<Object>> rows(Connection c, String sql, String map) throws SQLException {
        try (var p = c.prepareStatement(sql)) {
            p.setString(1, map); p.setString(2, "1.0.0"); p.setString(3, "1.0.0"); p.setInt(4, 100);
            var result = new ArrayList<List<Object>>();
            try (var r = p.executeQuery()) {
                while (r.next()) result.add(List.of(r.getString(1), r.getLong(2), r.getTimestamp(3).toInstant(), r.getString(4)));
            }
            return result;
        }
    }
}
