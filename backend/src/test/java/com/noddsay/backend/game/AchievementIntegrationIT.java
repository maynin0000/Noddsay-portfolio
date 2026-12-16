package com.noddsay.backend.game;

import java.net.URI;
import java.net.http.*;
import java.util.*;
import java.util.concurrent.*;
import com.noddsay.backend.auth.*;
import com.noddsay.backend.common.ApiException;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import tools.jackson.databind.JsonNode;
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.*;

@SpringBootTest(webEnvironment=SpringBootTest.WebEnvironment.RANDOM_PORT)
class AchievementIntegrationIT {
    @Autowired GameSupport g;
    @Autowired AuthService auth;
    @Autowired AchievementService service;
    @LocalServerPort int port;
    String map,item,achievement,character;
    AuthDtos.AuthSession session;
    AuthDtos.Principal principal;
    final String password="Progress_test_password_123!";

    @BeforeEach void fixture() {
        String suffix=UUID.randomUUID().toString();
        map="map-"+suffix; item="item-"+suffix; achievement="ach-"+suffix; character="char-"+suffix;
        String email=suffix+"@example.com";
        auth.register(new AuthDtos.RegisterRequest(email,password,null,"테스트 계정",SignupProofFixture.issue(g.db,email)));
        session=auth.login(new AuthDtos.LoginRequest(email,password)); principal=auth.authenticate(session.accessToken());
        g.db.update("INSERT INTO noddsay.maps(map_id,map_version,name,scene_key,rules_version,active) VALUES (?,'1.0.0','테스트','Test','1.0.0',true)",map);
        g.db.update("INSERT INTO noddsay.items(item_id,name,effect_type,target_type,active) VALUES (?,'테스트','STUN','OPPONENT_TEAM',true)",item);
        g.db.update("INSERT INTO noddsay.achievements(achievement_id,name,description,metric_code,target_value,condition,active) VALUES (?,'두 번 완주','테스트','COMPLETED_PLAY',2,?::jsonb,true)",achievement,g.encode(object("mapId",map)));
        g.db.update("INSERT INTO noddsay.characters(character_id,name,asset_key,unlock_achievement_id,active) VALUES (?,'해금',?,?,true)",character,character,achievement);
    }
    @AfterEach void cleanup() {
        g.db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?",session.user().email());
        g.db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?",principal.userId());
        g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?",principal.userId());
        g.db.update("DELETE FROM noddsay.characters WHERE character_id=?",character);
        g.db.update("DELETE FROM noddsay.achievements WHERE achievement_id=?",achievement);
        g.db.update("DELETE FROM noddsay.items WHERE item_id=?",item);
        g.db.update("DELETE FROM noddsay.maps WHERE map_id=?",map);
    }
    JsonNode body() { return g.node(object("mapId",map,"mapVersion","1.0.0","rulesVersion","1.0.0","completed",true,"itemUses",List.of(),"itemCounters",List.of())); }
    long progress() { return g.db.queryForObject("SELECT COALESCE(sum(progress_value),0) FROM noddsay.user_achievements WHERE user_id=?",Long.class,principal.userId()); }

    @Test void retriesAndConcurrentRequestsAwardOnceAndKeepOriginalReply() throws Exception {
        UUID event=UUID.randomUUID();
        var start=new CountDownLatch(1);
        JsonNode first;
        try(var pool=Executors.newVirtualThreadPerTaskExecutor()) {
            var one=pool.submit(()->{start.await();return service.submit(principal,event,body());});
            var two=pool.submit(()->{start.await();return service.submit(principal,event,body());});
            start.countDown();first=one.get(10,TimeUnit.SECONDS);
            assertThat(g.canonical(two.get(10,TimeUnit.SECONDS))).isEqualTo(g.canonical(first));
        }
        assertThat(progress()).isEqualTo(1);
        var next=service.submit(principal,UUID.randomUUID(),body());
        assertThat(next.get("unlockedCharacterIds").get(0).asText()).isEqualTo(character);
        assertThat(progress()).isEqualTo(2);
        service.submit(principal,UUID.randomUUID(),body());
        assertThat(progress()).isEqualTo(2);
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.user_characters WHERE user_id=?",Long.class,principal.userId())).isEqualTo(1);
        g.db.update("UPDATE noddsay.maps SET active=false WHERE map_id=?",map);
        assertThat(g.canonical(service.submit(principal,event,body()))).isEqualTo(g.canonical(first));
        var changed=(tools.jackson.databind.node.ObjectNode)body();changed.put("completed",false);
        assertThatThrownBy(()->service.submit(principal,event,changed)).isInstanceOf(ApiException.class).hasMessage("IDEMPOTENCY_CONFLICT");
    }

    @Test void invalidMetricsAndUnknownCatalogRollbackEverything() {
        var invalid=(tools.jackson.databind.node.ObjectNode)body();
        invalid.set("itemUses",g.node(List.of(object("itemId",item,"count",1001))));
        assertThatThrownBy(()->service.submit(principal,UUID.randomUUID(),invalid)).isInstanceOf(ApiException.class);
        invalid.set("itemUses",g.node(List.of(object("itemId","unknown","count",1))));
        assertThatThrownBy(()->service.submit(principal,UUID.randomUUID(),invalid)).hasMessage("ITEM_NOT_AVAILABLE");
        invalid.set("itemUses",g.node(List.of(object("itemId",item,"count",1),object("itemId",item,"count",1))));
        assertThatThrownBy(()->service.submit(principal,UUID.randomUUID(),invalid)).hasMessage("VALIDATION_FAILED");
        g.db.update("UPDATE noddsay.achievements SET condition='{"+"\"bad\":true}' WHERE achievement_id=?",achievement);
        assertThatThrownBy(()->service.submit(principal,UUID.randomUUID(),body())).hasMessage("CONTENT_CONFIGURATION_INVALID");
        assertThat(progress()).isZero();
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.progress_receipts WHERE user_id=?",Long.class,principal.userId())).isZero();
    }

    @Test void itemFiltersAccumulateUsesAndCountersSeparately() {
        g.db.update("UPDATE noddsay.achievements SET metric_code='ITEM_USE',target_value=10,condition=?::jsonb WHERE achievement_id=?",g.encode(object("itemId",item)),achievement);
        var input=(tools.jackson.databind.node.ObjectNode)body();
        input.set("itemUses",g.node(List.of(object("itemId",item,"count",3))));
        input.set("itemCounters",g.node(List.of(object("itemId",item,"count",7))));
        service.submit(principal,UUID.randomUUID(),input);
        assertThat(progress()).isEqualTo(3);
    }

    @Test void httpRequiresBearerRejectsOversizeAndDoesNotTrustUserId() throws Exception {
        String url="http://127.0.0.1:"+port+"/api/v1/users/me/progress-events/"+UUID.randomUUID();
        var client=HttpClient.newHttpClient();
        var anonymous=HttpRequest.newBuilder(URI.create(url)).header("Content-Type","application/json").PUT(HttpRequest.BodyPublishers.ofString(g.encode(body()))).build();
        assertThat(client.send(anonymous,HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(401);
        var oversized=HttpRequest.newBuilder(URI.create(url)).header("Content-Type","application/json").header("Authorization","Bearer "+session.accessToken()).PUT(HttpRequest.BodyPublishers.ofString("x".repeat(17000))).build();
        assertThat(client.send(oversized,HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(413);
        var invalid=(tools.jackson.databind.node.ObjectNode)body();invalid.put("userId",UUID.randomUUID().toString());
        assertThatThrownBy(()->service.submit(principal,UUID.randomUUID(),invalid)).hasMessage("MALFORMED_REQUEST");
        auth.logout(new AuthDtos.RefreshRequest(session.refreshToken()));
        assertThatThrownBy(()->service.submit(principal,UUID.randomUUID(),body())).hasMessage("AUTHENTICATION_REQUIRED");
    }
}
