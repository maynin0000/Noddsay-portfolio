package com.noddsay.backend.game;

import java.sql.Timestamp;
import java.time.Instant;
import java.util.*;
import java.util.concurrent.*;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.object;

/** The V32 read model must rank exactly like the pre-V32 query, under random data and concurrent refreshes. */
@SpringBootTest
class RankingProjectionIntegrationIT {
    static final Instant CUTOFF = Instant.parse("2026-11-13T00:59:57Z");
    static final String[] NAMES = {"참가자", "BLG", "황덕", "개발자", "개발자팀", "모래바람", null};
    @Autowired GameSupport g;
    @Autowired RankingProjection projection;

    @Test void readModelMatchesLegacyQueryOnRandomHistory() {
        var random = new Random(20261208);
        // Rolled back: the policy cutoff only applies to the real tropical-river and desert-oasis ids.
        assertThatThrownBy(() -> g.transaction(() -> {
            var owners = new ArrayList<UUID>();
            for (int i = 0; i < 12; i++) owners.add(account(UUID.randomUUID()));
            var overrides = new ArrayList<Object[]>();
            for (int i = 0; i < 400; i++) {
                UUID owner = owners.get(random.nextInt(owners.size())), event = UUID.randomUUID();
                String map = random.nextBoolean() ? "tropical-river" : "desert-oasis";
                long threshold = map.equals("tropical-river") ? 138050 : 135362;
                Instant received = CUTOFF.plusSeconds(random.nextInt(7200) - 3600).plusNanos(random.nextInt(3) * 1000L);
                Long t1 = random.nextInt(5) == 0 ? null : threshold - 3000 + random.nextInt(6000);
                Long t2 = random.nextInt(5) == 0 ? null : threshold - 3000 + random.nextInt(6000);
                String mode = random.nextInt(6) == 0 ? "KEYBOARD" : "CAMERA";
                String version = random.nextInt(8) == 0 ? "0.9.0" : "1.0.0";
                insert(owner, event, map, version, mode, received, NAMES[random.nextInt(NAMES.length)], t1,
                        NAMES[random.nextInt(NAMES.length)], t2);
                if (t2 != null && random.nextInt(25) == 0) overrides.add(new Object[]{owner, event, 2, map, t2});
            }
            for (var o : overrides) // Exercises the override trigger as well.
                g.db.update("INSERT INTO noddsay.ranking_team_name_overrides(user_id,event_id,team_id,map_id,expected_finish_time_ms,team_name,reason) VALUES (?,?,?,?,?,'보정팀','test') ON CONFLICT DO NOTHING", o);
            g.db.update("UPDATE noddsay.accounts SET enabled=false WHERE user_id=?", owners.getFirst());

            for (String map : List.of("tropical-river", "desert-oasis")) {
                assertThat(readModel(map)).as(map).isEqualTo(legacy(map)).isNotEmpty();
            }
            // A full rebuild produces the same rows as the per-upload refreshes.
            var incremental = g.db.queryForList("SELECT * FROM noddsay.ranking_best_records ORDER BY 1,2,3,4,5");
            projection.rebuildAll();
            assertThat(g.db.queryForList("SELECT map_id,map_version,rules_version,user_id,team_name,team_id,finish_time_ms,received_at,event_id FROM noddsay.ranking_best_records ORDER BY 1,2,3,4,5"))
                    .isEqualTo(incremental.stream().map(r -> { var m = new LinkedHashMap<>(r); m.remove("refreshed_at"); return m; }).toList());
            throw new Rollback();
        })).isInstanceOf(Rollback.class);
    }

    @Test void concurrentRefreshesOfOneKeyNeitherFailNorDuplicate() throws Exception {
        UUID owner = g.transaction(() -> account(UUID.randomUUID()));
        String map = "test-projection-" + UUID.randomUUID();
        try {
            var pool = Executors.newFixedThreadPool(8);
            var tasks = new ArrayList<Callable<Void>>();
            for (int i = 0; i < 40; i++) {
                long time = 100_000 - i;
                tasks.add(() -> g.transaction(() -> {
                    insert(owner, UUID.randomUUID(), map, "1.0.0", "CAMERA", Instant.now(), "참가자", time, "모래바람", time + 5);
                    return null;
                }));
            }
            for (var f : pool.invokeAll(tasks)) f.get();
            pool.shutdown();
            var rows = g.db.queryForList("SELECT team_name,finish_time_ms FROM noddsay.ranking_best_records WHERE user_id=? AND map_id=? ", owner, map);
            assertThat(rows).containsExactlyInAnyOrder(Map.of("team_name", "모래바람", "finish_time_ms", 99_966L),
                    Map.of("team_name", "참가자", "finish_time_ms", 99_961L));
        } finally {
            g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?", owner); // cascades to logs and ranking rows
        }
    }

    static final class Rollback extends RuntimeException {}

    UUID account(UUID id) {
        g.db.update("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES (?,?,'test-only','투영 검증')", id, id + "@example.test");
        return id;
    }

    void insert(UUID owner, UUID event, String map, String version, String mode, Instant received,
            String name1, Long time1, String name2, Long time2) {
        var body = g.node(object("mapId", map, "mapVersion", version, "rulesVersion", "1.0.0", "inputMode", mode,
                "teams", List.of(
                        object("teamId", 1, "teamName", name1, "completed", time1 != null, "finishTimeMs", time1),
                        object("teamId", 2, "teamName", name2, "completed", time2 != null, "finishTimeMs", time2))));
        g.db.update("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,received_at,body) VALUES (?,?,?,?,?::jsonb)",
                owner, event, g.hash(body), Timestamp.from(received), g.encode(body));
        projection.refresh(owner, map);
    }

    List<Map<String, Object>> legacy(String map) { return g.db.queryForList(LegacyRankingQuery.SQL, map, "1.0.0", "1.0.0", 100); }
    List<Map<String, Object>> readModel(String map) { return g.db.queryForList(LegacyRankingQuery.READ_MODEL_SQL, map, "1.0.0", "1.0.0", 100); }
}
