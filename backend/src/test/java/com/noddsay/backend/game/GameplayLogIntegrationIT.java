package com.noddsay.backend.game;

import com.noddsay.backend.auth.*;
import java.net.URI;
import java.net.http.*;
import java.util.*;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import tools.jackson.databind.node.ObjectNode;
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.*;

@SpringBootTest(webEnvironment=SpringBootTest.WebEnvironment.RANDOM_PORT)
class GameplayLogIntegrationIT {
    @Autowired GameSupport g;
    @Autowired AuthService auth;
    @Autowired GameplayLogService logs;
    @Autowired LiveGameplayService live;
    @LocalServerPort int port;
    AuthDtos.AuthSession session;
    AuthDtos.Principal principal;
    @BeforeEach void setup() {
        String email=UUID.randomUUID()+"@example.com";
        auth.register(new AuthDtos.RegisterRequest(email,"Gameplay_test_password_123!",null,"로그 검증",SignupProofFixture.issue(g.db,email)));
        session=auth.login(new AuthDtos.LoginRequest(email,"Gameplay_test_password_123!"));principal=auth.authenticate(session.accessToken());
    }
    @AfterEach void cleanup() {
        g.db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?",principal.userId());
        g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?",principal.userId());
        g.db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?",session.user().email());
    }
    ObjectNode body() {
        String use=UUID.randomUUID().toString();
        return (ObjectNode)g.node(object("schema",1,"clientVersion","test","mapId","tropical-river","mapName","포세이돈의 물장난","mapVersion","1.0.0","rulesVersion","1.0.0",
            "startedAt",g.now().minusSeconds(45),"endedAt",g.now(),"inputMode","AUTOMATED_TEST","playDurationMs",40000,"pausedDurationMs",5000,
            "endReason","GRACE_TIMEOUT","winnerTeam",1,"rules",object("wingsDurationMs",4000,"wingsCruiseSpeed",6.5),
            "teams",List.of(object("teamId",1,"characterIds",Arrays.asList(null,null),"completed",true,"finishTimeMs",25000,"result","WIN"),
                object("teamId",2,"characterIds",Arrays.asList(null,null),"completed",false,"finishTimeMs",null,"result","DNF")),
            "itemEvents",List.of(object("id",use,"relatedUseId",null,"elapsedMs",5000,"actorTeam",1,"targetTeam",2,"itemId","lightning-arrow","itemName","번개 화살","eventType","USE","effectType","LIGHTNING_CHALLENGE","effectDurationMs",5000),
                object("id",UUID.randomUUID(),"relatedUseId",use,"elapsedMs",7000,"actorTeam",2,"targetTeam",1,"itemId","lightning-arrow","itemName","번개 화살","eventType","COUNTER_SUCCESS","effectType","RELEASE","effectDurationMs",0)),
            "collisionEvents",List.of(object("id",UUID.randomUUID(),"elapsedMs",3000,"teamId",1,"category","OBSTACLE","targetCode","low-log-1","targetName","낮은 통나무"))));
    }
    @Test void immutableReplayStoresRawEventsAndViewsPreserveNullFinish() {
        UUID id=UUID.randomUUID();var b=body();logs.submit(principal,id,b);logs.submit(principal,id,b);
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_logs WHERE user_id=?",Long.class,principal.userId())).isEqualTo(1);
        assertThat(g.db.queryForObject("SELECT obstacle_collision_count FROM noddsay.gameplay_team_results WHERE user_id=? AND team_id=1",Long.class,principal.userId())).isEqualTo(1);
        assertThat(g.db.queryForObject("SELECT finish_time_ms FROM noddsay.gameplay_team_results WHERE user_id=? AND team_id=2",Long.class,principal.userId())).isNull();
        assertThat(g.db.queryForObject("SELECT counter_success_count FROM noddsay.gameplay_team_results WHERE user_id=? AND team_id=2",Long.class,principal.userId())).isEqualTo(1);
        b.put("playDurationMs",40001);assertThatThrownBy(()->logs.submit(principal,id,b)).hasMessage("IDEMPOTENCY_CONFLICT");
    }
    @Test void badReferencesAndTimelineRollback() {
        var b=body();((ObjectNode)b.get("itemEvents").get(1)).put("relatedUseId",UUID.randomUUID().toString());
        assertThatThrownBy(()->logs.submit(principal,UUID.randomUUID(),b)).hasMessage("VALIDATION_FAILED");
        var bad=body();((ObjectNode)bad.get("collisionEvents").get(0)).put("elapsedMs",999999);
        assertThatThrownBy(()->logs.submit(principal,UUID.randomUUID(),bad)).hasMessage("VALIDATION_FAILED");
        var unknown=body();unknown.put("mapVersion","future");assertThatThrownBy(()->logs.submit(principal,UUID.randomUUID(),unknown)).hasMessage("CONTENT_VERSION_MISMATCH");
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_logs WHERE user_id=?",Long.class,principal.userId())).isZero();
    }
    @Test void teamNamesPersistAndCannotDisagreeWithLiveInEitherArrivalOrder() {
        var fixture=new LiveGameplayIntegrationIT();fixture.g=g;
        var snapshot=fixture.body();var result=body();
        for(var node:List.of(snapshot,result)) {
            ((ObjectNode)node.path("teams").get(0)).put("teamName","한강 노젓기");
            ((ObjectNode)node.path("teams").get(1)).put("teamName","사막 탐험대");
        }
        UUID first=UUID.randomUUID();live.submit(principal,first,snapshot);logs.submit(principal,first,result);
        assertThat(g.db.queryForObject("SELECT body->'teams'->0->>'teamName' FROM noddsay.gameplay_logs WHERE user_id=? AND event_id=?",String.class,principal.userId(),first)).isEqualTo("한강 노젓기");
        var changed=result.deepCopy();((ObjectNode)changed.path("teams").get(0)).put("teamName","다른 경기");
        UUID liveFirst=UUID.randomUUID();live.submit(principal,liveFirst,snapshot);
        assertThatThrownBy(()->logs.submit(principal,liveFirst,changed)).hasMessage("SESSION_METADATA_CHANGED");
        UUID finalFirst=UUID.randomUUID();logs.submit(principal,finalFirst,changed);
        assertThatThrownBy(()->live.submit(principal,finalFirst,snapshot)).hasMessage("SESSION_METADATA_CHANGED");
        for(String value:List.of(" "," 줄바꿈","줄\n바꿈","이름이열두글자를초과합니다")) {
            var invalid=body();((ObjectNode)invalid.path("teams").get(0)).put("teamName",value);
            assertThatThrownBy(()->logs.submit(principal,UUID.randomUUID(),invalid)).hasMessage("VALIDATION_FAILED");
        }
    }
    @Test void concurrentRetriesAndDifferentAccountsKeepIndependentRecords() throws Exception {
        UUID id=UUID.randomUUID();var b=body();
        try(var workers=java.util.concurrent.Executors.newFixedThreadPool(4)) {
            var tasks=new ArrayList<java.util.concurrent.Callable<Object>>();
            for(int i=0;i<8;i++)tasks.add(()->logs.submit(principal,id,b));
            for(var result:workers.invokeAll(tasks))result.get();
        }
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_logs WHERE user_id=? AND event_id=?",Long.class,principal.userId(),id)).isEqualTo(1);
        String email=UUID.randomUUID()+"@example.com";
        auth.register(new AuthDtos.RegisterRequest(email,"Gameplay_test_password_123!",null,"다른 계정",SignupProofFixture.issue(g.db,email)));
        var otherSession=auth.login(new AuthDtos.LoginRequest(email,"Gameplay_test_password_123!"));var other=auth.authenticate(otherSession.accessToken());
        try {
            var second=body();second.put("mapName","다른 계정의 독립 기록");logs.submit(other,id,second);
            assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_logs WHERE event_id=?",Long.class,id)).isEqualTo(2);
            assertThat(g.db.queryForObject("SELECT body->>'mapName' FROM noddsay.gameplay_logs WHERE user_id=? AND event_id=?",String.class,principal.userId(),id)).isEqualTo("포세이돈의 물장난");
        } finally {
            g.db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?",other.userId());
            g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?",other.userId());
            g.db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?",email);
        }
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_logs WHERE user_id=?",Long.class,other.userId())).isZero();
    }
    @Test void httpAuthenticationSizeAndOwnerAreEnforced() throws Exception {
        var client=HttpClient.newHttpClient();String url="http://127.0.0.1:"+port+"/api/v1/users/me/gameplay-logs/"+UUID.randomUUID();
        var request=HttpRequest.newBuilder(URI.create(url)).header("Content-Type","application/json");
        assertThat(client.send(request.PUT(HttpRequest.BodyPublishers.ofString(g.encode(body()))).build(),HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(401);
        request.header("Authorization","Bearer "+session.accessToken());
        assertThat(client.send(request.PUT(HttpRequest.BodyPublishers.ofString("x".repeat(2*1024*1024+1))).build(),HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(413);
        var input=body();input.put("userId",UUID.randomUUID().toString());
        assertThat(client.send(request.PUT(HttpRequest.BodyPublishers.ofString(g.encode(input))).build(),HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(400);
        assertThat(client.send(request.PUT(HttpRequest.BodyPublishers.ofString(g.encode(body()))).build(),HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(200);
    }
}
