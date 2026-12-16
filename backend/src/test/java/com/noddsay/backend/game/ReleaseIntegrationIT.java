package com.noddsay.backend.game;
import java.net.URI;
import java.net.http.*;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import tools.jackson.databind.JsonNode;
import static org.assertj.core.api.Assertions.*;
@SpringBootTest(webEnvironment=SpringBootTest.WebEnvironment.RANDOM_PORT)
class ReleaseIntegrationIT {
    @LocalServerPort int port;
    @Autowired GameSupport g;
    final HttpClient http=HttpClient.newHttpClient();
    HttpResponse<String> call(String method,String path,Object body,Object session,Object key) throws Exception {
        return http.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:"+port+"/api/v1"+path)).GET().build(),HttpResponse.BodyHandlers.ofString());
    }
    JsonNode json(HttpResponse<String> r,int status) { assertThat(r.statusCode()).as(r.body()).isEqualTo(status); return g.parse(r.body()); }
    @Test void releasesOnlyExposePublishedActiveBuildsInNumericVersionOrder() throws Exception {
        String platform="MACOS",arch="ARM64",prefix="99998.";
        try {
            g.db.update("insert into noddsay.client_releases values (?,?,?,'https://example.invalid/test.zip',?,10,now()-interval '1 day',true)",platform,arch,prefix+"2.0","0".repeat(64));
            g.db.update("insert into noddsay.client_releases values (?,?,?,'https://example.invalid/test.zip',?,10,now()-interval '1 day',true)",platform,arch,prefix+"10.0","0".repeat(64));
            g.db.update("insert into noddsay.client_releases values (?,?,?,'https://example.invalid/test.zip',?,10,now()+interval '1 day',true)",platform,arch,prefix+"11.0","0".repeat(64));
            var result=json(call("GET","/client-releases/latest?platform=MACOS&architecture=ARM64",null,null,null),200);
            assertThat(result.get("version").asText()).isEqualTo(prefix+"10.0");
            json(call("GET","/client-releases/latest?platform=LINUX&architecture=X64",null,null,null),422);
        } finally { g.db.update("delete from noddsay.client_releases where platform=? and architecture=? and version in (?,?,?)",platform,arch,prefix+"2.0",prefix+"10.0",prefix+"11.0"); }
    }
}
