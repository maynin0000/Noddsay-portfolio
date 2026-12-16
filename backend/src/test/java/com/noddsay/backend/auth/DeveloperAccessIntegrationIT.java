package com.noddsay.backend.auth;

import com.noddsay.backend.game.GameSupport;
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
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.*;

@SpringBootTest(webEnvironment=SpringBootTest.WebEnvironment.RANDOM_PORT)
class DeveloperAccessIntegrationIT {
    @Autowired GameSupport g;
    @Autowired AuthService auth;
    @LocalServerPort int port;
    record Browser(UUID id,String email,String cookie) {}
    List<Browser> browsers=new ArrayList<>();
    Browser manager,member;
    static final String ORIGIN="https://k15a206.p.ssafy.io";
    @BeforeEach void setup() {
        manager=account();member=account();
        g.db.update("INSERT INTO noddsay.developer_access_managers(user_id) VALUES(?)",manager.id());
    }
    Browser account() {
        String email=UUID.randomUUID()+"@example.com";
        auth.register(new AuthDtos.RegisterRequest(email,"Developer_test_password!",null,"권한 테스트",SignupProofFixture.issue(g.db,email)));
        var login=auth.login(new AuthDtos.LoginRequest(email,"Developer_test_password!"));
        var p=auth.authenticate(login.accessToken());
        String token="w_"+Base64.getUrlEncoder().withoutPadding().encodeToString(UUID.randomUUID().toString().substring(0,32).getBytes(StandardCharsets.US_ASCII));
        g.db.update("INSERT INTO noddsay.web_sessions(token_hash,csrf_token,session_id,expires_at) VALUES(?,?,?,?)",sha(token),"csrf-test",p.sessionId(),Timestamp.from(g.now().plusSeconds(3600)));
        var b=new Browser(p.userId(),email,"__Host-noddsay-web="+token);browsers.add(b);return b;
    }
    @AfterEach void cleanup() {
        for(var b:browsers) {
            g.db.update("DELETE FROM noddsay.developer_access_events WHERE actor_user_id=? OR target_user_id=?",b.id(),b.id());
            g.db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?",b.id());
            g.db.update("DELETE FROM noddsay.accounts WHERE user_id=?",b.id());
            g.db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?",b.email());
        }
    }
    HttpResponse<String> send(Browser b,String path,Object body,String origin,String csrf) throws Exception {
        var r=HttpRequest.newBuilder(URI.create("http://127.0.0.1:"+port+"/api/v1/web/developer/"+path));
        if(b!=null)r.header("Cookie",b.cookie());
        if(origin!=null)r.header("Origin",origin);
        if(csrf!=null)r.header("X-CSRF-Token",csrf);
        if(body!=null)r.header("Content-Type","application/json").POST(HttpRequest.BodyPublishers.ofString(g.encode(body)));
        else r.GET();
        return HttpClient.newHttpClient().send(r.build(),HttpResponse.BodyHandlers.ofString());
    }
    HttpResponse<String> get(Browser b,String path) throws Exception {return send(b,path,null,ORIGIN,null);}
    HttpResponse<String> change(Browser b,UUID target,boolean next,boolean previous) throws Exception {
        return send(b,"members/"+target,object("developer",next,"expectedDeveloper",previous),ORIGIN,"csrf-test");
    }
    long audit() {return g.db.queryForObject("SELECT count(*) FROM noddsay.developer_access_events WHERE actor_user_id=?",Long.class,manager.id());}

    @Test void rolesAndEveryReadRequireAppropriatePrivilege() throws Exception {
        assertThat(get(manager,"access").body()).contains("\"canViewDashboard\":true","\"canManageDevelopers\":true");
        assertThat(get(member,"access").body()).contains("\"canViewDashboard\":false","\"canManageDevelopers\":false");
        assertThat(get(manager,"games").statusCode()).isEqualTo(200);
        for(String path:List.of("access","members","access-events","games","games.csv.zip"))assertThat(get(null,path).statusCode()).isEqualTo(401);
        for(String path:List.of("members","access-events","games","games.csv.zip"))assertThat(get(member,path).statusCode()).isEqualTo(403);
        assertThat(change(member,member.id(),true,false).statusCode()).isEqualTo(403);
        assertThat(audit()).isZero();
    }
    @Test void grantAndRevokeApplyToExistingSessionAndRetainGameRecords() throws Exception {
        UUID event=UUID.randomUUID();var body=g.node(object("mapId","tropical-river","mapName","강","mapVersion","1","clientVersion","access-it","inputMode","CAMERA","startedAt",g.now(),"playDurationMs",1000,"teams",List.of()));
        g.db.update("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,body) VALUES(?,?,?,?::jsonb)",member.id(),event,g.hash(body),g.encode(body));
        assertThat(change(manager,member.id(),true,false).statusCode()).isEqualTo(200);
        assertThat(get(member,"access").body()).contains("\"canViewDashboard\":true","\"canManageDevelopers\":false");
        for(String path:List.of("games","games.csv.zip","games/"+member.id()+"/"+event))assertThat(get(member,path).statusCode()).isEqualTo(200);
        assertThat(get(member,"members").statusCode()).isEqualTo(403);
        assertThat(change(member,manager.id(),false,true).statusCode()).isEqualTo(403);
        assertThat(change(manager,member.id(),false,true).statusCode()).isEqualTo(200);
        for(String path:List.of("games","games.csv.zip","games/"+member.id()+"/"+event))assertThat(get(member,path).statusCode()).isEqualTo(403);
        assertThat(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_logs WHERE user_id=?",Long.class,member.id())).isEqualTo(1);
        assertThat(audit()).isEqualTo(2);
        var history=get(manager,"access-events");assertThat(history.statusCode()).isEqualTo(200);
        assertThat(history.body()).contains("DEVELOPER_GRANTED","DEVELOPER_REVOKED",manager.email(),member.email());
        assertThat(history.headers().firstValue("Cache-Control")).contains("no-store");
    }
    @Test void concurrentDuplicateRequestsCreateOneGrantAndOneAuditEvent() throws Exception {
        try(var workers=Executors.newFixedThreadPool(4)) {
            var tasks=new ArrayList<Callable<HttpResponse<String>>>();
            for(int i=0;i<4;i++)tasks.add(()->change(manager,member.id(),true,false));
            for(var result:workers.invokeAll(tasks))assertThat(result.get().statusCode()).isEqualTo(200);
        }
        assertThat(audit()).isEqualTo(1);
        assertThat(change(manager,member.id(),true,false).body()).contains("\"changed\":false");
        assertThat(change(manager,member.id(),false,true).body()).contains("\"changed\":true");
        assertThat(change(manager,member.id(),false,true).body()).contains("\"changed\":false");
        assertThat(audit()).isEqualTo(2);
    }
    @Test void csrfOriginAndForgedManagerFieldsNeverChangePrivileges() throws Exception {
        var body=object("developer",true,"expectedDeveloper",false);
        assertThat(send(manager,"members/"+member.id(),body,ORIGIN,null).statusCode()).isEqualTo(403);
        assertThat(send(manager,"members/"+member.id(),body,"https://evil.example","csrf-test").statusCode()).isEqualTo(403);
        assertThat(send(manager,"members/"+member.id(),object("developer",true,"expectedDeveloper",false,"manager",true),ORIGIN,"csrf-test").statusCode()).isEqualTo(400);
        assertThat(send(manager,"members/"+member.id(),object("developer","true"),ORIGIN,"csrf-test").statusCode()).isEqualTo(422);
        assertThat(get(member,"access").body()).contains("\"canViewDashboard\":false");assertThat(audit()).isZero();
    }
    @Test void managerProtectionDisabledAccountsAndStaleStateAreRejected() throws Exception {
        assertThat(change(manager,manager.id(),false,true).statusCode()).isEqualTo(409);
        var other=account();g.db.update("INSERT INTO noddsay.developer_access_managers(user_id) VALUES(?)",other.id());
        assertThat(change(manager,other.id(),false,true).statusCode()).isEqualTo(409);
        assertThat(change(manager,member.id(),true,true).statusCode()).isEqualTo(409);
        assertThat(change(manager,UUID.randomUUID(),true,false).statusCode()).isEqualTo(404);
        g.db.update("UPDATE noddsay.accounts SET enabled=false WHERE user_id=?",member.id());
        assertThat(change(manager,member.id(),true,false).statusCode()).isEqualTo(409);
        g.db.update("INSERT INTO noddsay.developer_accounts(user_id) VALUES(?)",member.id());
        assertThat(change(manager,member.id(),false,true).statusCode()).isEqualTo(200);
    }
    @Test void exactEmailSearchPaginationAndRevokedManagerAreChecked() throws Exception {
        assertThat(get(manager,"members?email="+member.email().toUpperCase(Locale.ROOT)).body()).contains(member.email());
        assertThat(get(manager,"members?email=absent@example.com").body()).contains("\"total\":0");
        assertThat(get(manager,"members?email=example").statusCode()).isEqualTo(422);
        assertThat(get(manager,"members?limit=51").statusCode()).isEqualTo(400);
        assertThat(get(manager,"access-events?offset=-1").statusCode()).isEqualTo(400);
        g.db.update("DELETE FROM noddsay.developer_access_managers WHERE user_id=?",manager.id());
        assertThat(get(manager,"members").statusCode()).isEqualTo(403);
        assertThat(change(manager,member.id(),true,false).statusCode()).isEqualTo(403);
    }
}
