package com.noddsay.backend.game;

import com.noddsay.backend.auth.*;
import java.net.URI;
import java.net.http.*;
import java.nio.charset.StandardCharsets;
import java.sql.Timestamp;
import java.util.*;
import java.util.zip.ZipInputStream;
import java.io.ByteArrayInputStream;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import tools.jackson.databind.node.ObjectNode;
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.*;

@SpringBootTest(webEnvironment=SpringBootTest.WebEnvironment.RANDOM_PORT)
class LiveGameplayIntegrationIT {
    @Autowired GameSupport g;
    @Autowired AuthService auth;
    @Autowired LiveGameplayService live;
    @Autowired DeveloperGameplayService dashboard;
    @Autowired com.noddsay.backend.camera.CameraLogService cameraLogs;
    @LocalServerPort int port;
    AuthDtos.Principal p;
    AuthDtos.AuthSession session;
    String cookie;
    @BeforeEach void setup() {
        String email=UUID.randomUUID()+"@example.com";
        auth.register(new AuthDtos.RegisterRequest(email,"Gameplay_test_password_123!",null,"대시보드 검증",SignupProofFixture.issue(g.db,email)));
        session=auth.login(new AuthDtos.LoginRequest(email,"Gameplay_test_password_123!"));p=auth.authenticate(session.accessToken());
        cookie="w_"+Base64.getUrlEncoder().withoutPadding().encodeToString(UUID.randomUUID().toString().substring(0,32).getBytes(StandardCharsets.US_ASCII));
        g.db.update("INSERT INTO noddsay.web_sessions(token_hash,csrf_token,session_id,expires_at) VALUES(?,?,?,?)",sha(cookie),"csrf-test",p.sessionId(),Timestamp.from(g.now().plusSeconds(3600)));
    }
    @AfterEach void cleanup() {
        g.db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?",p.userId());g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?",p.userId());
        g.db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?",session.user().email());
    }
    ObjectNode body() {
        var seats=new ArrayList<Object>();for(int i=1;i<=4;i++)seats.add(object("slot",i,"forward",i*10,"backward",i,"rejected",object("STUNNED",1,"COOLDOWN",2,"AIRBORNE",0,"COURSE_BLOCKED",0,"ESCAPE_HELD",0),"present",true));
        return (ObjectNode)g.node(object("schema",1,"sequence",0,"state","PLAYING","startedAt",g.now().minusSeconds(30),"mapId","tropical-river","mapName","=unsafe\",name","mapVersion","1.0.0","rulesVersion","1.0.0","clientVersion","dashboard-test","inputMode","AUTOMATED_TEST","elapsedMs",30000,"motionCollected",true,"seats",seats,"requests",List.of(object("motion","BOW","target","slot","targetId",1,"asked",3,"recognized",1,"timedOut",1,"cancelled",0,"pending",1)),"teams",List.of(object("teamId",1,"progress",0.1,"itemsUsed",0,"obstacleCollisions",1,"terrainCollisions",0),object("teamId",2,"progress",0.2,"itemsUsed",1,"obstacleCollisions",0,"terrainCollisions",2))));
    }
    DeveloperGameplayService.Filter filter() {return new DeveloperGameplayService.Filter(null,null,null,"dashboard-test","AUTOMATED_TEST",null);}
    @Test void signedInPlayerCanStartChristmasFromThePublishedCatalog() throws Exception {
        var client = HttpClient.newHttpClient();
        var base = URI.create("http://127.0.0.1:" + port + "/api/v1/");
        String bearer = "Bearer " + session.accessToken();
        var request = HttpRequest.newBuilder(base.resolve("maps")).header("Authorization", bearer).GET().build();
        var catalog = client.send(request, HttpResponse.BodyHandlers.ofString());
        assertThat(catalog.statusCode()).isEqualTo(200);
        var map = g.parse(catalog.body()).path("maps").values().stream()
                .filter(row -> row.path("sceneKey").asText().equals("Stage03_Christmas")).findFirst().orElseThrow();
        assertThat(map.path("name").asText()).isEqualTo("산타의 눈 내린 밤");
        assertThat(map.path("checkpoints").get(0).path("nextCheckpointCodes").get(0).asText()).isEqualTo("FINISH");
        var snapshot = body();
        for (String key : List.of("mapId", "mapVersion", "rulesVersion")) snapshot.put(key, map.path(key).asText());
        snapshot.put("mapName", map.path("name").asText());
        var start = HttpRequest.newBuilder(base.resolve("users/me/gameplay-live/" + UUID.randomUUID()))
                .header("Authorization", bearer).header("Content-Type", "application/json")
                .PUT(HttpRequest.BodyPublishers.ofString(g.encode(snapshot))).build();
        assertThat(client.send(start, HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(200);
    }
    @Test void replayOrderingFinalizationAndStaleState() {
        UUID id=UUID.randomUUID();var b=body();live.submit(p,id,b);live.submit(p,id,b);
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_live_sessions WHERE user_id=?",Long.class,p.userId())).isEqualTo(1);
        b.put("elapsedMs",30001);assertThatThrownBy(()->live.submit(p,id,b)).hasMessage("IDEMPOTENCY_CONFLICT");
        b.put("elapsedMs",30000);g.db.update("UPDATE noddsay.gameplay_live_sessions SET received_at=now()-interval '20 seconds' WHERE user_id=?",p.userId());
        assertThat(g.node(dashboard.list(filter(),0,50)).path("games").get(0).path("state").asText()).isEqualTo("STALE");
        b.put("sequence",2).put("state","FINISHED");live.submit(p,id,b);
        b.put("sequence",1).put("state","PLAYING");live.submit(p,id,b);
        assertThat(g.node(dashboard.detail(p.userId(),id)).path("state").asText()).isEqualTo("FINISHED");
        b.put("sequence",3);assertThatThrownBy(()->live.submit(p,id,b)).hasMessage("SESSION_FINALIZED");
    }
    @Test void malformedCountsAndCounterRegressionAreRejected() {
        UUID id=UUID.randomUUID();var invalid=body();((ObjectNode)invalid.path("requests").get(0)).put("asked",99);
        assertThatThrownBy(()->live.submit(p,id,invalid)).hasMessage("VALIDATION_FAILED");
        var b=body();live.submit(p,id,b);b.put("sequence",1);((ObjectNode)b.path("seats").get(0)).put("forward",0);var bad=b;
        assertThatThrownBy(()->live.submit(p,id,bad)).hasMessage("COUNTER_REGRESSION");
    }
    HttpResponse<byte[]> get(String path,boolean logged) throws Exception {
        var r=HttpRequest.newBuilder(URI.create("http://127.0.0.1:"+port+path));
        if(logged)r.header("Cookie","__Host-noddsay-web="+cookie);
        return HttpClient.newHttpClient().send(r.GET().build(),HttpResponse.BodyHandlers.ofByteArray());
    }
    @Test void liveUploadRequiresOwnerTokenAndCapsBodySize() throws Exception {
        String path="http://127.0.0.1:"+port+"/api/v1/users/me/gameplay-live/"+UUID.randomUUID();
        var request=HttpRequest.newBuilder(URI.create(path)).header("Content-Type","application/json");var client=HttpClient.newHttpClient();
        assertThat(client.send(request.PUT(HttpRequest.BodyPublishers.ofString(g.encode(body()))).build(),HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(401);
        request.header("Authorization","Bearer "+session.accessToken());
        assertThat(client.send(request.PUT(HttpRequest.BodyPublishers.ofString("x".repeat(65537))).build(),HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(413);
        var invalid=body();invalid.put("userId",UUID.randomUUID().toString());
        assertThat(client.send(request.PUT(HttpRequest.BodyPublishers.ofString(g.encode(invalid))).build(),HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(400);
    }
    @Test void concurrentRetriesKeepOneSnapshotAndLegacyGamesRemainUncollected() throws Exception {
        UUID id=UUID.randomUUID();var b=body();
        try(var workers=java.util.concurrent.Executors.newFixedThreadPool(4)) {
            var tasks=new ArrayList<java.util.concurrent.Callable<Object>>();for(int i=0;i<8;i++)tasks.add(()->live.submit(p,id,b));
            for(var r:workers.invokeAll(tasks))r.get();
        }
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_live_sessions WHERE user_id=?",Long.class,p.userId())).isEqualTo(1);
        UUID legacy=UUID.randomUUID();var old=g.node(object("mapId","tropical-river","mapName","강","mapVersion","1.0.0","clientVersion","legacy-test","inputMode","CAMERA","startedAt",g.now().minusSeconds(60),"playDurationMs",40000,"teams",List.of()));
        g.db.update("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,body) VALUES(?,?,?,?::jsonb)",p.userId(),legacy,g.hash(old),g.encode(old));
        var filter=new DeveloperGameplayService.Filter(null,null,null,"legacy-test",null,null);
        var listing=g.node(dashboard.list(filter,0,50));
        assertThat(listing.path("games").get(0).path("live").isNull()).isTrue();
        assertThat(listing.path("stats").get(0).path("telemetryGames").asLong()).isZero();
        assertThat(listing.path("stats").get(0).path("averageFinishMs").isNull()).isTrue();
    }
    @Test void everyReadAndCsvRequiresExplicitDeveloperGrant() throws Exception {
        UUID id=UUID.randomUUID();live.submit(p,id,body());
        for(String suffix:List.of("",".csv.zip","/"+p.userId()+"/"+id)) {
            String path="/api/v1/web/developer/games"+suffix;
            assertThat(get(path,false).statusCode()).isEqualTo(401);
            assertThat(get(path,true).statusCode()).isEqualTo(403);
        }
        g.db.update("INSERT INTO noddsay.developer_accounts(user_id) VALUES(?)",p.userId());
        assertThat(get("/api/v1/web/developer/games",true).statusCode()).isEqualTo(200);
        var download=get("/api/v1/web/developer/games.csv.zip?version=dashboard-test",true);
        assertThat(download.statusCode()).isEqualTo(200);
        var files=new HashMap<String,String>();try(var zip=new ZipInputStream(new ByteArrayInputStream(download.body()),StandardCharsets.UTF_8)) {java.util.zip.ZipEntry e;while((e=zip.getNextEntry())!=null)files.put(e.getName(),new String(zip.readAllBytes(),StandardCharsets.UTF_8));}
        assertThat(files).hasSize(10);assertThat(files.get("games.csv")).startsWith("\ufeff").contains("'=unsafe\"\",name");
        assertThat(files.get("camera.csv").lines().count()).isEqualTo(1);
        assertThat(files.get("camera_requests.csv").lines().count()).isEqualTo(1);
        assertThat(files.get("seats.csv").lines().count()).isEqualTo(5);
        assertThat(files.get("motion_requests.csv").lines().count()).isEqualTo(2);
        g.db.update("DELETE FROM noddsay.developer_accounts WHERE user_id=?",p.userId());
        assertThat(get("/api/v1/web/developer/games.csv.zip",true).statusCode()).isEqualTo(403);
    }
    @Test void interruptedFinalRemainsInterruptedAndUsesLatestReceipt() {
        UUID id=UUID.randomUUID();var b=body();live.submit(p,id,b);
        var result=b.deepCopy();result.put("endReason","INTERRUPTED").put("playDurationMs",30000);
        var received=Timestamp.from(g.now().plusSeconds(1));
        g.db.update("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,body,received_at) VALUES(?,?,?,?::jsonb,?)",p.userId(),id,g.hash(result),g.encode(result),received);
        var detail=g.node(dashboard.detail(p.userId(),id));
        var listing=g.node(dashboard.list(filter(),0,50)).path("games").get(0);
        assertThat(detail.path("state").asText()).isEqualTo("INTERRUPTED");
        assertThat(listing.path("state")).isEqualTo(detail.path("state"));
        assertThat(listing.path("receivedAt")).isEqualTo(detail.path("receivedAt"));
        result.put("endReason","ABORTED");
        g.db.update("UPDATE noddsay.gameplay_logs SET body=?::jsonb WHERE user_id=? AND event_id=?",g.encode(result),p.userId(),id);
        assertThat(g.node(dashboard.detail(p.userId(),id)).path("state").asText()).isEqualTo("INTERRUPTED");
    }
    @Test void namesAreFrozenAcrossSnapshotsAndLegacyNamesStayNull() {
        var b=body();UUID id=UUID.randomUUID();
        ((ObjectNode)b.path("teams").get(0)).put("teamName","한강 노젓기");
        ((ObjectNode)b.path("teams").get(1)).put("teamName","사막 탐험대");
        live.submit(p,id,b);
        assertThat(g.node(dashboard.detail(p.userId(),id)).path("teamNames").get(0).path("teamName").asText()).isEqualTo("한강 노젓기");
        b.put("sequence",1);((ObjectNode)b.path("teams").get(0)).put("teamName","바뀐 이름");
        assertThatThrownBy(()->live.submit(p,id,b)).hasMessage("SESSION_METADATA_CHANGED");
        var invalid=body();((ObjectNode)invalid.path("teams").get(0)).put("teamName","x".repeat(13));
        assertThatThrownBy(()->live.submit(p,UUID.randomUUID(),invalid)).hasMessage("VALIDATION_FAILED");
        UUID legacy=UUID.randomUUID();live.submit(p,legacy,body());
        assertThat(g.node(dashboard.detail(p.userId(),legacy)).path("teamNames").get(0).path("teamName").isNull()).isTrue();
    }
    @Test void cameraJoinIsOwnerScopedAndMetricsCoverTheWholeFilterNotOnlyPage() throws Exception {
        UUID first=UUID.randomUUID(),second=UUID.randomUUID(),missing=UUID.randomUUID();
        var b=body();((ObjectNode)b.path("teams").get(0)).put("teamName","한강 노젓기");
        ((tools.jackson.databind.node.ArrayNode)b.path("requests")).add(g.node(object("motion","EAGLE","target","team","targetId",1,"asked",10,"recognized",2,"timedOut",8,"cancelled",0,"pending",0)));
        for(UUID id:List.of(first,second,missing))live.submit(p,id,b);
        var camera=(ObjectNode)g.json.readTree(getClass().getResourceAsStream("/camera-summary-v1.json"));
        camera.put("clientVersion","dashboard-test");
        for(UUID id:List.of(first,second,UUID.randomUUID())) {
            camera.put("eventId",id.toString());
            cameraLogs.store(p,id,g.encode(camera).getBytes(StandardCharsets.UTF_8),null);
        }
        // An identical event ID belonging to another account must never attach to this account's race.
        String email=UUID.randomUUID()+"@example.com";
        auth.register(new AuthDtos.RegisterRequest(email,"Gameplay_test_password_123!",null,"다른 계정",SignupProofFixture.issue(g.db,email)));
        var other=auth.authenticate(auth.login(new AuthDtos.LoginRequest(email,"Gameplay_test_password_123!")).accessToken());
        try {
            camera.put("eventId",missing.toString());
            cameraLogs.store(other,missing,g.encode(camera).getBytes(StandardCharsets.UTF_8),null);
            var page=g.node(dashboard.list(filter(),0,1));
            assertThat(page.path("total").asInt()).isEqualTo(3);
            assertThat(page.path("games").size()).isEqualTo(1);
            assertThat(page.path("games").get(0).has("_camera")).isFalse();
            assertThat(page.path("camera").path("games").asInt()).isEqualTo(2);
            assertThat(page.path("camera").path("motions").get(0).path("recognized").asInt()).isEqualTo(20);
            assertThat(page.path("camera").path("listeningWindows").path("asked").asInt()).isEqualTo(8);
            assertThat(page.path("stats").get(0).path("recognized").asInt()).isEqualTo(3);
            assertThat(g.node(dashboard.detail(p.userId(),missing)).path("camera").isNull()).isTrue();
            assertThat(g.node(dashboard.detail(p.userId(),first)).path("camera").path("requests").size()).isEqualTo(2);
            var excluded=new DeveloperGameplayService.Filter(null,null,null,"other-version",null,null);
            assertThat(g.node(dashboard.list(excluded,0,50)).path("camera").path("games").asInt()).isZero();
            var files=new HashMap<String,String>();
            try(var zip=new ZipInputStream(new ByteArrayInputStream(dashboard.csv(filter())),StandardCharsets.UTF_8)) {
                java.util.zip.ZipEntry entry;while((entry=zip.getNextEntry())!=null)files.put(entry.getName(),new String(zip.readAllBytes(),StandardCharsets.UTF_8));
            }
            assertThat(files.get("camera.csv").lines().count()).isEqualTo(9);
            assertThat(files.get("camera_requests.csv").lines().count()).isEqualTo(5);
            assertThat(files.get("camera_requests.csv")).contains("\"EAGLE\"").contains("\"한강 노젓기\",\"true\"");
            assertThat(files.get("games.csv")).contains("\"한강 노젓기\"");
        } finally {
            g.db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?",other.userId());
            g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?",other.userId());
            g.db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?",email);
        }
    }
}
