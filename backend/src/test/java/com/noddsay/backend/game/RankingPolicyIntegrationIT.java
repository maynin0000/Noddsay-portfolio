package com.noddsay.backend.game;

import java.sql.Timestamp;
import java.time.Instant;
import java.util.*;
import java.util.stream.Stream;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.Arguments;
import org.junit.jupiter.params.provider.MethodSource;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.transaction.annotation.Transactional;
import tools.jackson.databind.JsonNode;
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.object;

/** Query real PostgreSQL with historical fixtures; every fixture is rolled back after its test. */
@SpringBootTest
@Transactional
class RankingPolicyIntegrationIT {
    static final Instant CUTOFF = Instant.parse("2026-11-13T00:59:57Z");
    static final UUID LEGACY_OWNER = UUID.fromString("e94cb426-bba1-4637-a0af-fd809333c442");
    static final UUID BLG = UUID.fromString("67fadedd-f0f8-4b72-b40f-4f390c444529");
    static final UUID HWANG = UUID.fromString("74a9e03e-6c43-4378-9dce-f92b1c420eae");
    static final UUID DESERT_OWNER = UUID.fromString("5f901ddb-911d-4404-9805-e468e91bf7dc");
    static final UUID ANY = UUID.fromString("e5786024-c9e8-42a2-9bdc-90fcce477e23");
    @Autowired GameSupport g;
    @Autowired RankingService rankings;
    @Autowired RankingProjection projection;

    static Stream<Arguments> boundaries() {
        var cases = new ArrayList<Arguments>();
        for (String map : List.of("tropical-river", "desert-oasis"))
            for (int micros : new int[]{-1, 0, 1})
                for (int delta : new int[]{-1, 0, 1})
                    cases.add(Arguments.of(map, micros, delta));
        return cases.stream();
    }

    @ParameterizedTest @MethodSource("boundaries")
    void cutoffUsesServerMicrosecondsAndStrictlyFasterTimes(String map, int micros, int delta) {
        UUID owner = account(UUID.randomUUID()), event = UUID.randomUUID();
        long threshold = map.equals("tropical-river") ? 138050 : 135362;
        run(owner, event, map, CUTOFF.plusNanos(micros * 1000L), "참가자", threshold + delta, null, null);
        // A client clock after the cutoff must not rescue an older server receipt.
        var entries = entries(map);
        assertThat(values(entries, "eventId").contains(event.toString()))
                .isEqualTo(!(micros <= 0 && delta < 0));
    }

    @Test void verifiedCorrectionsAreTeamScopedAndNeverRewriteOriginalLogs() {
        account(LEGACY_OWNER); account(DESERT_OWNER);
        run(LEGACY_OWNER, BLG, "tropical-river", CUTOFF.minusSeconds(100), null, null, null, 138050L);
        run(LEGACY_OWNER, HWANG, "tropical-river", CUTOFF.minusSeconds(90), null, 144709L, null, null);
        run(DESERT_OWNER, ANY, "desert-oasis", CUTOFF.minusSeconds(80), "우리팀나와", 126342L, "아무거나", 135362L);
        // Missing name and explicit JSON null both occurred in legacy clients.
        g.db.update("UPDATE noddsay.gameplay_logs SET body=body #- '{teams,1,teamName}' WHERE user_id=? AND event_id=?", LEGACY_OWNER, BLG);
        projection.refresh(LEGACY_OWNER, "tropical-river");
        var before = originals();

        assertThat(values(entries("tropical-river"), "teamName")).containsExactly("BLG", "황덕");
        assertThat(values(entries("tropical-river"), "finishTimeMs")).containsExactly("138050", "144709");
        assertThat(values(entries("tropical-river"), "rank")).containsExactly("1", "2");
        assertThat(values(entries("desert-oasis"), "teamName")).containsExactly("아무거나");
        assertThat(values(entries("desert-oasis"), "eventId")).containsExactly(ANY.toString());
        assertThat(originals()).isEqualTo(before);
    }

    @Test void correctionDoesNotLeakToOtherOwnerEventOrTeam() {
        account(LEGACY_OWNER);
        UUID otherOwner = account(UUID.randomUUID());
        // A valid same-game teammate has no correction and remains unnamed.
        run(LEGACY_OWNER, BLG, "tropical-river", CUTOFF, null, 150000L, null, 138050L);
        run(otherOwner, BLG, "tropical-river", CUTOFF, null, 150000L, null, 138050L);
        run(LEGACY_OWNER, UUID.randomUUID(), "tropical-river", CUTOFF, null, 150000L, null, 138050L);
        assertThat(values(entries("tropical-river"), "teamName")).containsExactly("BLG");
    }

    @Test void correctionRequiresVerifiedMapAndFinishTime() {
        account(LEGACY_OWNER);
        run(LEGACY_OWNER, BLG, "desert-oasis", CUTOFF, null, null, null, 138050L);
        run(LEGACY_OWNER, HWANG, "tropical-river", CUTOFF, null, 144710L, null, null);
        assertThat(entries("tropical-river").size()).isZero();
        assertThat(entries("desert-oasis").size()).isZero();
    }

    @Test void exclusionsRunBeforeBestSelectionAndOnlyExcludeTheNamedTeam() {
        UUID owner = account(UUID.randomUUID());
        run(owner, UUID.randomUUID(), "tropical-river", CUTOFF.minusSeconds(10), "참가자", 130000L, "개발자", 150000L);
        UUID surviving = UUID.randomUUID();
        run(owner, surviving, "tropical-river", CUTOFF, "참가자", 140000L, "개발자팀", 145000L);
        run(owner, UUID.randomUUID(), "tropical-river", CUTOFF.plusSeconds(1), "개발자", 100000L, "다른참가자", 146000L);
        assertThat(values(entries("tropical-river"), "teamName")).containsExactly("참가자", "개발자팀", "다른참가자");
        assertThat(entries("tropical-river").get(0).get("eventId").asText()).isEqualTo(surviving.toString());

        UUID newRecord = UUID.randomUUID();
        run(owner, newRecord, "tropical-river", CUTOFF.plusNanos(1000), "참가자", 120000L, null, null);
        assertThat(values(entries("tropical-river"), "teamName")).containsExactly("참가자", "개발자팀", "다른참가자");
        assertThat(entries("tropical-river").get(0).get("eventId").asText()).isEqualTo(newRecord.toString());
        assertThat(g.node(rankings.top("tropical-river", 1)).get("entries").size()).isEqualTo(1);
    }

    @Test void correctedNamesUseExistingBestAndTieRules() {
        account(LEGACY_OWNER); UUID otherOwner = account(UUID.randomUUID());
        run(LEGACY_OWNER, BLG, "tropical-river", CUTOFF.minusSeconds(10), null, null, null, 138050L);
        run(LEGACY_OWNER, UUID.randomUUID(), "tropical-river", CUTOFF, "BLG", 140000L, null, null);
        UUID tied = UUID.randomUUID();
        run(otherOwner, tied, "tropical-river", CUTOFF, "BLG", 138050L, null, null);
        assertThat(values(entries("tropical-river"), "eventId")).containsExactly(BLG.toString(), tied.toString());
        UUID faster = UUID.randomUUID();
        run(LEGACY_OWNER, faster, "tropical-river", CUTOFF.plusNanos(1000), "BLG", 130000L, null, null);
        assertThat(values(entries("tropical-river"), "eventId")).containsExactly(faster.toString(), tied.toString());
    }

    @Test void displayOverrideDoesNotBypassVersionModeCompletionOrAccountEligibility() {
        account(LEGACY_OWNER);
        run(LEGACY_OWNER, BLG, "tropical-river", CUTOFF, null, null, null, 138050L);
        for (String change : List.of("{\"inputMode\":\"KEYBOARD\"}", "{\"inputMode\":\"AUTOMATED_TEST\"}",
                "{\"mapVersion\":\"0.9.0\"}", "{\"rulesVersion\":\"0.9.0\"}")) {
            var original = g.db.queryForObject("SELECT body::text FROM noddsay.gameplay_logs WHERE event_id=?", String.class, BLG);
            g.db.update("UPDATE noddsay.gameplay_logs SET body=body || ?::jsonb WHERE event_id=?", change, BLG);
            projection.refresh(LEGACY_OWNER, "tropical-river");
            assertThat(entries("tropical-river").size()).isZero();
            g.db.update("UPDATE noddsay.gameplay_logs SET body=?::jsonb WHERE event_id=?", original, BLG);
            projection.refresh(LEGACY_OWNER, "tropical-river");
        }
        g.db.update("UPDATE noddsay.accounts SET enabled=false WHERE user_id=?", LEGACY_OWNER);
        assertThat(entries("tropical-river").size()).isZero();
        g.db.update("UPDATE noddsay.accounts SET enabled=true WHERE user_id=?", LEGACY_OWNER);
        g.db.update("UPDATE noddsay.gameplay_logs SET body=jsonb_set(body,'{teams,1,completed}','false') WHERE event_id=?", BLG);
        projection.refresh(LEGACY_OWNER, "tropical-river");
        assertThat(entries("tropical-river").size()).isZero();
    }

    UUID account(UUID id) {
        g.db.update("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES (?,?,'test-only','랭킹 검증')", id, id + "@example.test");
        return id;
    }

    void run(UUID owner, UUID event, String map, Instant received, String name1, Long time1, String name2, Long time2) {
        var body = g.node(object("mapId", map, "mapVersion", "1.0.0", "rulesVersion", "1.0.0", "inputMode", "CAMERA",
                "startedAt", "2026-11-13T01:59:57Z", "teams", List.of(
                object("teamId", 1, "teamName", name1, "completed", time1 != null, "finishTimeMs", time1),
                object("teamId", 2, "teamName", name2, "completed", time2 != null, "finishTimeMs", time2))));
        g.db.update("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,received_at,body) VALUES (?,?,?,?,?::jsonb)",
                owner, event, g.hash(body), Timestamp.from(received), g.encode(body));
        // Fixtures bypass the upload API, so they refresh the ranking read model the way an upload does.
        projection.refresh(owner, map);
    }

    JsonNode entries(String map) { return g.node(rankings.top(map, null)).get("entries"); }
    static List<String> values(JsonNode entries, String field) {
        var result = new ArrayList<String>();
        for (var entry : entries) result.add(entry.get(field).asText());
        return result;
    }
    List<Map<String, Object>> originals() {
        return g.db.queryForList("SELECT user_id,event_id,body::text,body_hash,received_at FROM noddsay.gameplay_logs ORDER BY user_id,event_id");
    }
}
