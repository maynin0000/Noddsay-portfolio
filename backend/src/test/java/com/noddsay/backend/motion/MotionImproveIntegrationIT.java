package com.noddsay.backend.motion;

import com.noddsay.backend.auth.*;
import com.noddsay.backend.game.GameSupport;
import java.io.ByteArrayInputStream;
import java.net.URI;
import java.net.http.*;
import java.nio.charset.StandardCharsets;
import java.sql.Timestamp;
import java.util.*;
import java.util.concurrent.*;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import tools.jackson.databind.JsonNode;
import tools.jackson.databind.node.ObjectNode;
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.*;

@SpringBootTest(webEnvironment=SpringBootTest.WebEnvironment.RANDOM_PORT,
        properties={"app.motion-improve.pc-token=integration-test-machine-token","app.auth.requests-per-minute=5000"})
class MotionImproveIntegrationIT {
    @Autowired GameSupport g;
    @Autowired AuthService auth;
    @LocalServerPort int port;
    static final String TOKEN="integration-test-machine-token",ORIGIN="https://k15a206.p.ssafy.io";
    final HttpClient http=HttpClient.newHttpClient();
    final List<Browser> browsers=new ArrayList<>();
    final String prefix="it-"+UUID.randomUUID()+"-";
    Browser developer,ordinary;
    record Browser(UUID id,String email,String cookie) {}
    @BeforeEach void setup() {
        developer=account();ordinary=account();
        g.db.update("INSERT INTO noddsay.developer_accounts(user_id) VALUES(?)",developer.id());
    }
    Browser account() {
        String email=UUID.randomUUID()+"@example.com",password="Motion_integration_password!";
        auth.register(new AuthDtos.RegisterRequest(email,password,null,"후보 검토자",SignupProofFixture.issue(g.db,email)));
        var p=auth.authenticate(auth.login(new AuthDtos.LoginRequest(email,password)).accessToken());
        String token="w_"+Base64.getUrlEncoder().withoutPadding().encodeToString(UUID.randomUUID().toString().substring(0,32).getBytes(StandardCharsets.US_ASCII));
        g.db.update("INSERT INTO noddsay.web_sessions(token_hash,csrf_token,session_id,expires_at) VALUES(?,?,?,?)",sha(token),"csrf-test",p.sessionId(),Timestamp.from(g.now().plusSeconds(3600)));
        var b=new Browser(p.userId(),email,"__Host-noddsay-web="+token);browsers.add(b);return b;
    }
    @AfterEach void cleanup() {
        g.db.update("DELETE FROM noddsay.motion_improve_candidates WHERE candidate_key LIKE ?",prefix+"%");
        for(var b:browsers) {
            g.db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?",b.id());
            g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?",b.id());
            g.db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?",b.email());
        }
    }
    HttpResponse<String> send(String method,String path,Object body,String token,Browser browser,boolean csrf,boolean chunked) throws Exception {
        var r=HttpRequest.newBuilder(URI.create("http://127.0.0.1:"+port+"/api/v1/"+path)).timeout(java.time.Duration.ofSeconds(15));
        if(token!=null)r.header("X-Motion-Improve-Token",token);
        if(browser!=null)r.header("Cookie",browser.cookie()).header("Origin",ORIGIN);
        if(csrf)r.header("X-CSRF-Token","csrf-test");
        byte[] bytes=body==null?new byte[0]:(body instanceof String s?s:g.encode(body)).getBytes(StandardCharsets.UTF_8);
        if(body!=null)r.header("Content-Type","application/json");
        r.method(method,chunked?HttpRequest.BodyPublishers.ofInputStream(()->new ByteArrayInputStream(bytes)):HttpRequest.BodyPublishers.ofByteArray(bytes));
        return http.send(r.build(),HttpResponse.BodyHandlers.ofString());
    }
    HttpResponse<String> pc(String method,String path,Object body) throws Exception { return send(method,"motion-improve/pc/candidates"+path,body,TOKEN,null,false,false); }
    HttpResponse<String> web(String method,String path,Object body,Browser b) throws Exception {return send(method,"web/developer/motion-improve/candidates"+path,body,null,b,true,false);}
    ObjectNode candidate(String key,int revision) {
        return (ObjectNode)g.node(object("id",key,"kind","threshold","target","CrocClap","targetLabel","악어박수",
                "changes",object("CrocDx",0.6),"current",object("CrocDx",0.5),"run","runs/test","judgeVersion","judge-sha",
                "summary",object("holdoutGainPp",7),"rules",List.of(object("key","gain","ok",true,"text","검증 성공률 증가","value","+7%p")),
                "table",List.of(List.of("성공률","50%","57%","+7%p")),"failures",List.of(object("game","diagnostic-id","slot",1)),"expectedRevision",revision));
    }
    JsonNode create(String suffix) throws Exception {
        String key=prefix+suffix;var r=pc("PUT","/"+key,candidate(key,0));assertThat(r.statusCode()).as(r.body()).isEqualTo(200);return g.parse(r.body());
    }
    HttpResponse<String> decision(JsonNode c,String decision,String reason) throws Exception {
        return web("POST","/"+c.path("id").asText()+"/decision",object("decision",decision,"reason",reason,"expectedRevision",c.path("revision").asLong()),developer);
    }
    JsonNode approved(String suffix) throws Exception {
        var r=decision(create(suffix),"approve","");assertThat(r.statusCode()).as(r.body()).isEqualTo(200);return g.parse(r.body());
    }
    Object claimBody(JsonNode c,UUID claim) {return object("claimId",claim,"expectedRevision",c.path("revision").asLong());}
    Object mrBody(UUID claim,int iid) {return object("claimId",claim,"url","https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/"+iid,"iid",iid,"branch","feature/S15P31A206-288-candidate-test");}

    @Test void authenticationAuthorizationCsrfAndRevocation() throws Exception {
        var c=create("auth");String path="/"+c.path("id").asText()+"/decision";
        var body=object("decision","approve","expectedRevision",1);
        assertThat(send("GET","motion-improve/pc/candidates",null,null,null,false,false).statusCode()).isEqualTo(401);
        assertThat(send("GET","motion-improve/pc/candidates",null,"wrong",null,false,false).statusCode()).isEqualTo(401);
        assertThat(web("GET","",null,null).statusCode()).isEqualTo(401);
        assertThat(web("GET","",null,ordinary).statusCode()).isEqualTo(403);
        assertThat(web("POST",path,body,ordinary).statusCode()).isEqualTo(403);
        assertThat(send("POST","web/developer/motion-improve/candidates"+path,body,null,developer,false,false).statusCode()).isEqualTo(403);
        g.db.update("DELETE FROM noddsay.developer_accounts WHERE user_id=?",developer.id());
        assertThat(web("POST",path,body,developer).statusCode()).isEqualTo(403);
        assertThat(web("GET","",null,ordinary).headers().firstValue("Cache-Control")).contains("no-store");
        assertThat(pc("GET","",null).headers().firstValue("Cache-Control")).contains("no-store");
    }
    @Test void acceptsBothKindsAndPreservesEvidenceWithoutAcceptingClientApproval() throws Exception {
        String key=prefix+"rowing";var b=candidate(key,0);b.put("kind","rowingModel");b.put("status","approved");
        b.set("changes",g.node(object("rowingModel","models/candidate.json","sha256","b".repeat(64))));
        b.set("current",g.node(object("rowingModelSha","a".repeat(64))));
        var r=pc("PUT","/"+key,b);assertThat(r.statusCode()).as(r.body()).isEqualTo(200);
        var stored=g.parse(r.body());assertThat(stored.path("status").asText()).isEqualTo("pending");
        assertThat(stored.path("kind").asText()).isEqualTo("rowingModel");
        assertThat(stored.path("changes")).isEqualTo(b.path("changes"));
        for(var field:List.of("rules","table","failures","current","summary"))assertThat(stored.path(field)).isEqualTo(b.path(field));
        assertThat(stored.path("id").asText()).isNotEqualTo(key);assertThat(stored.path("candidateKey").asText()).isEqualTo(key);
    }
    @Test void boundedBodiesIncludeChunkedRequestsAndRejectBadShapes() throws Exception {
        String key=prefix+"size";var b=candidate(key,0);b.put("targetLabel","x".repeat(65536));
        for(boolean chunked:List.of(false,true))assertThat(send("PUT","motion-improve/pc/candidates/"+key,b,TOKEN,null,false,chunked).statusCode()).isEqualTo(413);
        b=candidate(key,0);b.set("table",g.node(List.of(List.of("only one column"))));assertThat(pc("PUT","/"+key,b).statusCode()).isEqualTo(422);
        b=candidate(key,0);b.put("id","different");assertThat(pc("PUT","/"+key,b).statusCode()).isEqualTo(422);
        assertThat(pc("GET","?page=-1",null).statusCode()).isEqualTo(400);
        assertThat(web("GET","?status=unknown",null,developer).statusCode()).isEqualTo(400);
    }
    @Test void duplicateConcurrentUploadsProduceOneStableRevision() throws Exception {
        String key=prefix+"duplicate";var body=candidate(key,0);
        try(var pool=Executors.newFixedThreadPool(4)) {
            var tasks=new ArrayList<Callable<HttpResponse<String>>>();for(int i=0;i<4;i++)tasks.add(()->pc("PUT","/"+key,body));
            var ids=new HashSet<String>();for(var result:pool.invokeAll(tasks)) {var r=result.get();assertThat(r.statusCode()).as(r.body()).isEqualTo(200);var n=g.parse(r.body());ids.add(n.path("id").asText());assertThat(n.path("revision").asInt()).isEqualTo(1);}assertThat(ids).hasSize(1);
        }
    }
    @Test void staleReviewCannotApproveReplacedEvidenceAndApprovedEvidenceIsFrozen() throws Exception {
        var c=create("stale");String key=c.path("candidateKey").asText();var update=candidate(key,1);update.put("judgeVersion","new-judge");
        var changed=pc("PUT","/"+key,update);assertThat(changed.statusCode()).isEqualTo(200);
        assertThat(decision(c,"approve","").statusCode()).isEqualTo(409);
        var approved=decision(g.parse(changed.body()),"approve","");assertThat(approved.statusCode()).isEqualTo(200);
        update.put("expectedRevision",3);assertThat(pc("PUT","/"+key,update).statusCode()).isEqualTo(409);
        assertThat(pc("GET","?status=approved",null).body()).contains(key,"new-judge");
    }
    @Test void concurrentReviewDecisionsHaveOneWinner() throws Exception {
        var c=create("decisions");
        var otherDeveloper=account();g.db.update("INSERT INTO noddsay.developer_accounts(user_id) VALUES(?)",otherDeveloper.id());
        try(var pool=Executors.newFixedThreadPool(2)) {
            var a=pool.submit(()->decision(c,"approve",""));var b=pool.submit(()->web("POST","/"+c.path("id").asText()+"/decision",
                object("decision","reject","reason","검증 부족","expectedRevision",c.path("revision").asLong()),otherDeveloper));
            assertThat(List.of(a.get().statusCode(),b.get().statusCode())).containsExactlyInAnyOrder(200,409);
        }
    }
    @Test void webProjectionSharesPcIdentityAndDoesNotRewriteEvidence() throws Exception {
        var c=create("web-contract");String id=c.path("id").asText();
        var original=g.db.queryForMap("SELECT payload::text,payload_hash,revision FROM noddsay.motion_improve_candidates WHERE id=?",UUID.fromString(id));
        assertThat(c.has("review")).isFalse();
        var page=g.parse(web("GET","?status=pending&page=0",null,developer).body());
        JsonNode web=null;for(var item:page.path("items"))if(item.path("id").asText().equals(id))web=item;
        assertThat(web).isNotNull();assertThat(web.path("revision")).isEqualTo(c.path("revision"));
        assertThat(web.path("candidateKey")).isEqualTo(c.path("candidateKey"));
        assertThat(web.path("review").path("metrics").path(0).path("unit").asText()).isEqualTo("%");
        assertThat(web.path("review").path("rules").size()).isEqualTo(5);
        assertThat(web.path("review").path("missedRequests").path(0).path("description").asText()).contains("diagnostic-id","자리 1");
        assertThat(g.db.queryForMap("SELECT payload::text,payload_hash,revision FROM noddsay.motion_improve_candidates WHERE id=?",UUID.fromString(id))).isEqualTo(original);
        var response=decision(c,"approve","");assertThat(response.statusCode()).isEqualTo(200);
        assertThat(g.parse(response.body()).path("review")).isEqualTo(web.path("review"));
        var other=account();g.db.update("INSERT INTO noddsay.developer_accounts(user_id) VALUES(?)",other.id());
        assertThat(web("POST","/"+id+"/decision",object("decision","approve","expectedRevision",1),other).statusCode()).isEqualTo(409);
        assertThat(web("POST","/"+id+"/decision",object("decision","approve","expectedRevision",2),other).statusCode()).isEqualTo(409);
    }
    @Test void paginationAndStatusFilterDoNotHideCandidatesAfterFirstPage() throws Exception {
        var first=create("page-0");for(int i=1;i<21;i++)create("page-"+i);
        var a=g.parse(web("GET","?page=0",null,developer).body());var b=g.parse(web("GET","?page=1",null,developer).body());
        assertThat(a.path("total").asInt()).isEqualTo(21);assertThat(a.path("items").size()).isEqualTo(20);
        assertThat(b.path("items").size()).isEqualTo(1);
        var ids=new HashSet<String>();for(var page:List.of(a,b))for(var row:page.path("items"))ids.add(row.path("id").asText());
        assertThat(ids).hasSize(21);assertThat(decision(first,"approve","").statusCode()).isEqualTo(200);
        var approved=g.parse(web("GET","?status=approved",null,developer).body());
        assertThat(approved.path("total").asInt()).isEqualTo(1);assertThat(approved.path("items").path(0).path("id")).isEqualTo(first.path("id"));
    }
    @Test void rejectedCandidateCannotBeResubmittedOrReopenedAndReasonIsRequired() throws Exception {
        var c=create("rejected");assertThat(decision(c,"reject","  ").statusCode()).isEqualTo(400);
        var r=decision(c,"reject","검증 데이터 부족");assertThat(r.statusCode()).isEqualTo(200);
        assertThat(decision(c,"reject","검증 데이터 부족").statusCode()).isEqualTo(200);
        assertThat(decision(g.parse(r.body()),"approve","").statusCode()).isEqualTo(409);
        String key=c.path("candidateKey").asText();assertThat(pc("PUT","/"+key,candidate(key,2)).statusCode()).isEqualTo(409);
        assertThat(g.parse(r.body()).path("decidedBy").asText()).isEqualTo(developer.id().toString());
    }
    @Test void claimAndRejectionCannotBothWin() throws Exception {
        var c=approved("claim-race");String key=c.path("candidateKey").asText();
        try(var pool=Executors.newFixedThreadPool(2)) {
            var a=pool.submit(()->pc("POST","/"+key+"/mr-claim",claimBody(c,UUID.randomUUID())));
            var b=pool.submit(()->decision(c,"reject","MR 전 취소"));
            assertThat(List.of(a.get().statusCode(),b.get().statusCode())).containsExactlyInAnyOrder(200,409);
        }
    }
    @Test void failedWorkerCanResumeClaimAndRecordMrExactlyOnce() throws Exception {
        var c=approved("recovery");String key=c.path("candidateKey").asText();UUID claim=UUID.randomUUID();
        assertThat(pc("POST","/"+key+"/mr",mrBody(claim,123)).statusCode()).isEqualTo(409);
        var reserved=pc("POST","/"+key+"/mr-claim",claimBody(c,claim));assertThat(reserved.statusCode()).isEqualTo(200);
        assertThat(pc("POST","/"+key+"/mr-claim",claimBody(c,claim)).body()).isEqualTo(reserved.body());
        assertThat(pc("POST","/"+key+"/mr-claim",claimBody(c,UUID.randomUUID())).statusCode()).isEqualTo(409);
        assertThat(decision(g.parse(reserved.body()),"reject","MR 생성 중").statusCode()).isEqualTo(409);
        assertThat(pc("GET","?status=mr_pending",null).body()).contains(claim.toString());
        assertThat(web("GET","?status=mr_pending",null,developer).body()).doesNotContain(claim.toString());
        var bad=object("claimId",claim,"url","javascript:alert(1)","iid",123,"branch","feature/test");
        assertThat(pc("POST","/"+key+"/mr",bad).statusCode()).isEqualTo(422);
        var done=pc("POST","/"+key+"/mr",mrBody(claim,123));assertThat(done.statusCode()).as(done.body()).isEqualTo(200);
        assertThat(pc("POST","/"+key+"/mr",mrBody(claim,123)).body()).isEqualTo(done.body());
        assertThat(pc("POST","/"+key+"/mr",mrBody(claim,124)).statusCode()).isEqualTo(409);
        assertThat(pc("PUT","/"+key,candidate(key,4)).statusCode()).isEqualTo(409);
        assertThat(decision(g.parse(done.body()),"reject","변경 금지").statusCode()).isEqualTo(409);
    }
    @Test void simultaneousDifferentUpdatesDoNotLoseEvidence() throws Exception {
        var c=create("updates");String key=c.path("candidateKey").asText();var a=candidate(key,1);var b=candidate(key,1);a.put("run","runs/a");b.put("run","runs/b");
        try(var pool=Executors.newFixedThreadPool(2)) {
            var fa=pool.submit(()->pc("PUT","/"+key,a));var fb=pool.submit(()->pc("PUT","/"+key,b));
            assertThat(List.of(fa.get().statusCode(),fb.get().statusCode())).containsExactlyInAnyOrder(200,409);
        }
    }
}
