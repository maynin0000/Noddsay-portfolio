package com.noddsay.backend.auth;

import java.net.URI;
import java.net.http.*;
import java.time.*;
import java.util.*;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.context.annotation.*;
import org.springframework.jdbc.core.JdbcTemplate;
import tools.jackson.databind.ObjectMapper;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest(webEnvironment=SpringBootTest.WebEnvironment.RANDOM_PORT,properties={
        "app.auth.requests-per-minute=60", "spring.mail.host=127.0.0.1",
        "app.auth.signup.from=no-reply@example.test",
        "app.auth.password-reset.code-key=test-only-key-not-for-production-216"})
@Import(PasswordResetRateLimitIntegrationIT.TimeConfiguration.class)
class PasswordResetRateLimitIntegrationIT {
    @LocalServerPort int port;
    @Autowired JdbcTemplate db;
    @Autowired ObjectMapper mapper;
    @Autowired MutableClock clock;
    final HttpClient http=HttpClient.newHttpClient();

    @Test void allAccountErrorsCountTowardSharedIpLimitAndResetAtNextMinute() throws Exception {
        String google=UUID.randomUUID()+"@example.test", disabled=UUID.randomUUID()+"@example.test";
        String missing=UUID.randomUUID()+"@example.test", cookie=null;
        db.update("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES (?,?,NULL,'Google')",UUID.randomUUID(),google);
        db.update("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name,enabled) VALUES (?,?,NULL,'Disabled',false)",UUID.randomUUID(),disabled);
        try {
            var session=call("/web/auth/session",null,null,null,"198.51.100.216");
            assertThat(session.statusCode()).isEqualTo(200);
            cookie=session.headers().firstValue("Set-Cookie").orElseThrow().split(";",2)[0];
            String csrf=mapper.readTree(session.body()).get("csrfToken").asText();
            var quota=db.queryForList("SELECT * FROM noddsay.email_daily_quotas ORDER BY quota_date");
            String[] addresses={missing,google,disabled};
            int[] statuses={404,409,403};
            String[] codes={"PASSWORD_RESET_ACCOUNT_NOT_FOUND","PASSWORD_RESET_GOOGLE_ONLY","ACCOUNT_DISABLED"};
            for(int i=0;i<60;i++) {
                var response=call("/web/auth/password-resets",Map.of("email",addresses[i%3]),cookie,csrf,"203.0.113.216");
                assertThat(response.statusCode()).as(response.body()).isEqualTo(statuses[i%3]);
                assertThat(mapper.readTree(response.body()).get("code").asText()).isEqualTo(codes[i%3]);
            }
            var limited=call("/web/auth/password-resets",Map.of("email",missing),cookie,csrf,"203.0.113.216");
            assertThat(limited.statusCode()).isEqualTo(429);
            assertThat(mapper.readTree(limited.body()).get("code").asText()).isEqualTo("RATE_LIMITED");
            assertThat(limited.headers().firstValue("Retry-After")).contains("50");
            // An exhausted verified session cannot bypass its individual budget by changing IP.
            assertThat(call("/auth/login",Map.of(),null,null,"203.0.113.216").statusCode()).isEqualTo(429);
            assertThat(call("/web/auth/password-resets",Map.of("email",missing),cookie,csrf,"203.0.113.217").statusCode()).isEqualTo(429);
            var other=call("/web/auth/session",null,null,null,"203.0.113.217");
            String otherCookie=other.headers().firstValue("Set-Cookie").orElseThrow().split(";",2)[0];
            String otherCsrf=mapper.readTree(other.body()).get("csrfToken").asText();
            try {
                assertThat(call("/web/auth/password-resets",Map.of("email",missing),otherCookie,otherCsrf,"203.0.113.217").statusCode()).isEqualTo(404);
            } finally {
                db.update("DELETE FROM noddsay.web_sessions WHERE token_hash=?",AuthTokens.hash(otherCookie.split("=",2)[1]));
            }
            clock.now=clock.now.plusSeconds(50);
            assertThat(call("/web/auth/password-resets",Map.of("email",missing),cookie,csrf,"203.0.113.216").statusCode()).isEqualTo(404);
            assertThat(db.queryForObject("SELECT count(*) FROM noddsay.password_reset_requests WHERE email IN (?,?,?)",Integer.class,missing,google,disabled)).isZero();
            assertThat(db.queryForList("SELECT * FROM noddsay.email_daily_quotas ORDER BY quota_date")).isEqualTo(quota);
        } finally {
            if(cookie!=null) db.update("DELETE FROM noddsay.web_sessions WHERE token_hash=?",AuthTokens.hash(cookie.split("=",2)[1]));
            db.update("DELETE FROM noddsay.password_reset_requests WHERE email IN (?,?,?)",missing,google,disabled);
            db.update("DELETE FROM noddsay.accounts WHERE email IN (?,?)",google,disabled);
        }
    }

    HttpResponse<String> call(String path,Map<String,String> body,String cookie,String csrf,String proxyClient) throws Exception {
        // Loopback is the trusted Nginx peer; it overwrites the forwarding header in production.
        var request=HttpRequest.newBuilder(URI.create("http://127.0.0.1:"+port+"/api/v1"+path))
                .header("Origin","https://k15a206.p.ssafy.io").header("X-Forwarded-For",proxyClient);
        if(cookie!=null) request.header("Cookie",cookie);
        if(csrf!=null) request.header("X-CSRF-Token",csrf);
        if(body!=null) request.header("Content-Type","application/json").POST(HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(body)));
        return http.send(request.build(),HttpResponse.BodyHandlers.ofString());
    }

    static class MutableClock extends Clock {
        volatile Instant now=Instant.parse("2026-11-06T01:00:10Z");
        @Override public Instant instant() { return now; }
        @Override public ZoneId getZone() { return ZoneOffset.UTC; }
        @Override public Clock withZone(ZoneId zone) { return Clock.fixed(now,zone); }
    }
    @TestConfiguration(proxyBeanMethods=false)
    static class TimeConfiguration {
        @Bean @Primary MutableClock passwordResetClock() { return new MutableClock(); }
    }
}
