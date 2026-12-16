package com.noddsay.backend.game;

import com.noddsay.backend.auth.*;
import java.net.URI;
import java.net.http.*;
import java.util.*;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import tools.jackson.databind.JsonNode;
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
class RankingIntegrationIT {
    @Autowired GameSupport g;
    @Autowired AuthService auth;
    @Autowired GameplayLogService logs;
    @Autowired RankingService rankings;
    @Autowired RankingProjection projection;
    @LocalServerPort int port;
    final HttpClient http = HttpClient.newHttpClient();
    final List<AuthDtos.Principal> users = new ArrayList<>();
    final List<String> emails = new ArrayList<>();
    String map;

    @BeforeEach void setup() {
        // A private active map keeps other tests' gameplay logs out of the ranking.
        map = "test-rank-" + UUID.randomUUID();
        g.db.update("INSERT INTO noddsay.maps(map_id,map_version,name,scene_key,rules_version,active) VALUES (?,'1.0.0','랭킹 테스트','TestScene','1.0.0',true)", map);
        g.db.update("INSERT INTO noddsay.gameplay_content_versions VALUES (?,'1.0.0','1.0.0','랭킹 테스트'),(?,'0.9.0','1.0.0','랭킹 테스트')", map, map);
    }

    @AfterEach void cleanup() {
        for (var user : users) {
            g.db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?", user.userId());
            g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?", user.userId());
        }
        for (var email : emails) g.db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?", email);
        g.db.update("DELETE FROM noddsay.gameplay_content_versions WHERE map_id=?", map);
        g.db.update("DELETE FROM noddsay.maps WHERE map_id=?", map);
    }

    @Test void keepsBestCameraFinishPerAccountTeamForActiveVersionOnly() {
        var a = user("랭킹 A"); var b = user("랭킹 B");
        var slow = submit(a, "1.0.0", "CAMERA", "번개팀", 30000L, "느림보", 50000L);
        var best = submit(a, "1.0.0", "CAMERA", "번개팀", 28000L, "느림보", null);
        submit(a, "1.0.0", "KEYBOARD", "키보드팀", 1000L, "자동팀", 2000L);
        submit(a, "1.0.0", "AUTOMATED_TEST", "자동팀", 1500L, "자동팀2", null);
        submit(a, "0.9.0", "CAMERA", "구버전팀", 500L, "구버전팀2", 600L);
        submit(a, "1.0.0", "CAMERA", null, 100L, null, 200L);
        var tie = submit(b, "1.0.0", "CAMERA", "번개팀", 28000L, "모래바람", 45000L);
        // Equal times: the record the server received first ranks first.
        g.db.update("UPDATE noddsay.gameplay_logs SET received_at=now()-interval '1 minute' WHERE user_id=? AND event_id=?", a.userId(), best);
        g.transaction(() -> { projection.refresh(a.userId(), map); return null; });

        var ranking = g.node(rankings.top(map, null));
        assertThat(ranking.get("mapVersion").asText()).isEqualTo("1.0.0");
        assertThat(ranking.get("rulesVersion").asText()).isEqualTo("1.0.0");
        var entries = ranking.get("entries");
        assertThat(texts(entries, "teamName")).containsExactly("번개팀", "번개팀", "모래바람", "느림보");
        assertThat(texts(entries, "finishTimeMs")).containsExactly("28000", "28000", "45000", "50000");
        assertThat(texts(entries, "rank")).containsExactly("1", "2", "3", "4");
        assertThat(texts(entries, "eventId")).containsExactly(best.toString(), tie.toString(), tie.toString(), slow.toString());
        assertThat(entries.get(0).has("userId")).isFalse();
        assertThat(g.node(rankings.top(map, 2)).get("entries").size()).isEqualTo(2);

        g.db.update("UPDATE noddsay.accounts SET enabled=false WHERE user_id=?", b.userId());
        assertThat(texts(g.node(rankings.top(map, null)).get("entries"), "teamName")).containsExactly("번개팀", "느림보");
    }

    @Test void publicHttpContractIgnoresStaleTokensAndValidatesInput() throws Exception {
        var ok = get("/rankings?mapId=" + map, "Bearer expired-client-token");
        assertThat(ok.statusCode()).as(ok.body()).isEqualTo(200);
        var body = g.parse(ok.body());
        assertThat(body.get("mapName").asText()).isEqualTo("랭킹 테스트");
        assertThat(body.get("entries").size()).isZero();
        assertThat(ok.headers().firstValue("Set-Cookie")).isEmpty();

        assertThat(get("/rankings?mapId=Bad_Map", null).statusCode()).isEqualTo(422);
        assertThat(get("/rankings?mapId=" + map + "&limit=0", null).statusCode()).isEqualTo(422);
        assertThat(get("/rankings?mapId=" + map + "&limit=101", null).statusCode()).isEqualTo(422);
        assertThat(get("/rankings?mapId=" + map + "&limit=ten", null).statusCode()).isEqualTo(400);
        assertThat(get("/rankings", null).statusCode()).isEqualTo(400);
        assertThat(get("/rankings?mapId=missing-" + UUID.randomUUID(), null).statusCode()).isEqualTo(404);
        g.db.update("UPDATE noddsay.maps SET active=false WHERE map_id=?", map);
        assertThat(get("/rankings?mapId=" + map, null).statusCode()).isEqualTo(404);
        // The retired route keeps telling old clients to update.
        assertThat(get("/leaderboards", null).statusCode()).isEqualTo(410);
    }

    AuthDtos.Principal user(String label) {
        String email = UUID.randomUUID() + "@example.com"; emails.add(email);
        auth.register(new AuthDtos.RegisterRequest(email, "Ranking_test_password_123!", null, label, SignupProofFixture.issue(g.db, email)));
        var principal = auth.authenticate(auth.login(new AuthDtos.LoginRequest(email, "Ranking_test_password_123!")).accessToken());
        users.add(principal);
        return principal;
    }

    UUID submit(AuthDtos.Principal user, String version, String inputMode, String name1, Long finish1, String name2, Long finish2) {
        String[] names = {name1, name2}; Long[] finishes = {finish1, finish2};
        int winner = 0, done = 0;
        for (int i = 0; i < 2; i++) if (finishes[i] != null) {
            done++;
            if (winner == 0 || finishes[i] < finishes[winner - 1]) winner = i + 1;
        }
        var teams = new ArrayList<Object>();
        for (int i = 0; i < 2; i++) teams.add(object("teamId", i + 1, "teamName", names[i], "characterIds", Arrays.asList(null, null),
                "completed", finishes[i] != null, "finishTimeMs", finishes[i],
                "result", finishes[i] == null ? "DNF" : winner == i + 1 ? "WIN" : "LOSS"));
        var body = g.node(object("schema", 1, "clientVersion", "test", "mapId", map, "mapName", "랭킹 테스트", "mapVersion", version,
                "rulesVersion", "1.0.0", "startedAt", g.now().minusSeconds(70), "endedAt", g.now(), "inputMode", inputMode,
                "playDurationMs", 60000, "pausedDurationMs", 0,
                "endReason", done == 2 ? "COMPLETED" : done == 1 ? "GRACE_TIMEOUT" : "TIME_LIMIT",
                "winnerTeam", winner == 0 ? null : winner, "rules", object("wingsDurationMs", 4000),
                "teams", teams, "itemEvents", List.of(), "collisionEvents", List.of()));
        UUID id = UUID.randomUUID();
        logs.submit(user, id, body);
        return id;
    }

    HttpResponse<String> get(String path, String authorization) throws Exception {
        var request = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1" + path)).GET();
        if (authorization != null) request.header("Authorization", authorization);
        return http.send(request.build(), HttpResponse.BodyHandlers.ofString());
    }

    static List<String> texts(JsonNode entries, String field) {
        var values = new ArrayList<String>();
        for (var entry : entries) values.add(entry.get(field).asText());
        return values;
    }
}
