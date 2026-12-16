package com.noddsay.backend.auth;

import com.icegreen.greenmail.util.GreenMail;
import com.icegreen.greenmail.util.ServerSetup;
import java.net.URI;
import java.net.http.*;
import java.util.*;
import java.util.concurrent.*;
import java.util.regex.Pattern;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.mail.javamail.JavaMailSenderImpl;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;
import tools.jackson.databind.*;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        "app.auth.requests-per-minute=10000", "app.auth.signup.from=no-reply@example.test",
        "app.auth.signup.code-key=test-only-key-not-for-production-209",
        "spring.mail.host=127.0.0.1", "spring.mail.properties[mail.smtp.auth]=false",
        "spring.mail.properties[mail.smtp.starttls.enable]=false", "spring.mail.properties[mail.smtp.starttls.required]=false"})
class SignupVerificationIntegrationIT {
    static final GreenMail smtp = new GreenMail(new ServerSetup(0, "127.0.0.1", "smtp"));
    static final String WEB = "/web/auth/", SEND = WEB+"email-verifications", VERIFY = SEND+"/verify";
    static final String ORIGIN = "https://k15a206.p.ssafy.io", PASSWORD = "Only-for-test_12345!";
    @DynamicPropertySource static void smtpPort(DynamicPropertyRegistry props) {
        smtp.start();
        props.add("spring.mail.port", () -> smtp.getSmtp().getPort());
    }
    @AfterAll static void closeMailbox() { smtp.stop(); }

    @LocalServerPort int port;
    @Autowired JdbcTemplate db;
    @Autowired ObjectMapper mapper;
    @Autowired JavaMailSenderImpl sender;
    final HttpClient http = HttpClient.newHttpClient();
    final String email = UUID.randomUUID()+"@example.test";
    final Set<String> cookies = new HashSet<>();
    String cookie, csrf;
    @BeforeEach void bootstrap() throws Exception {
        var r = call(WEB+"session", null);
        remember(r);
    }
    @AfterEach void clean() throws Exception {
        for (String value : cookies) db.update("DELETE FROM noddsay.web_sessions WHERE token_hash=?", AuthTokens.hash(value.split("=",2)[1]));
        db.update("DELETE FROM noddsay.auth_sessions WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email=?)",email);
        db.update("DELETE FROM noddsay.accounts WHERE email=?",email);
        db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?",email);
        smtp.purgeEmailFromAllMailboxes();
    }
    void remember(HttpResponse<String> r) {
        cookie=r.headers().firstValue("Set-Cookie").orElseThrow().split(";",2)[0]; cookies.add(cookie);
        csrf=json(r).get("csrfToken").asText();
    }
    HttpResponse<String> call(String path, Map<String,String> body) throws Exception {
        var b=HttpRequest.newBuilder(URI.create("http://127.0.0.1:"+port+"/api/v1"+path)).header("Origin",ORIGIN);
        if(cookie!=null) b.header("Cookie",cookie);
        if(csrf!=null) b.header("X-CSRF-Token",csrf);
        if(body!=null) b.header("Content-Type","application/json").POST(HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(body)));
        return http.send(b.build(), HttpResponse.BodyHandlers.ofString());
    }
    JsonNode json(HttpResponse<String> r) { return mapper.readTree(r.body()); }
    void error(HttpResponse<String> r,int status,String code) {
        assertThat(r.statusCode()).as(r.body()).isEqualTo(status); assertThat(json(r).get("code").asText()).isEqualTo(code);
    }
    Map<String,String> signup(String address,String token) {
        var body=new HashMap<>(Map.of("email",address,"password",PASSWORD,"displayName","가입 확인"));
        if(token!=null) body.put("signupToken",token);
        return body;
    }
    String inbox(int count) throws Exception {
        assertThat(smtp.waitForIncomingEmail(3000,count)).isTrue();
        var msg=smtp.getReceivedMessages()[count-1];
        assertThat(msg.getAllRecipients()[0].toString()).isEqualTo(email);
        assertThat(msg.getFrom()[0].toString()).isEqualTo("no-reply@example.test");
        var match=Pattern.compile("인증번호는 ([0-9]{6}) 입니다").matcher(msg.getContent().toString());
        assertThat(match.find()).isTrue(); return match.group(1);
    }
    String send(int count) throws Exception {
        var r=call(SEND,Map.of("email"," "+email.toUpperCase(Locale.ROOT)+" "));
        assertThat(r.statusCode()).as(r.body()).isEqualTo(204); assertThat(r.body()).isEmpty(); return inbox(count);
    }
    HttpResponse<String> verify(String code) throws Exception { return call(VERIFY,Map.of("email",email,"code",code)); }
    String proof(String code) throws Exception {
        var result=verify(code);
        assertThat(result.statusCode()).as(result.body()).isEqualTo(200);
        assertThat(json(result).get("expiresAt")).isNotNull();
        assertThat(result.headers().firstValue("Cache-Control")).contains("no-store");
        return json(result).get("signupToken").asText();
    }
    void age(int seconds) {
        db.update("UPDATE noddsay.signup_email_verifications SET last_sent_at=now()-make_interval(secs => ?) WHERE email=?",seconds,email);
    }

    @Test void actualMailboxToWebSignupAndLoginAndNoUnverifiedAlternative() throws Exception {
        error(call(WEB+"register",signup(email,null)),422,"SIGNUP_VERIFICATION_REQUIRED");
        error(call("/auth/register",signup(email,null)),422,"SIGNUP_VERIFICATION_REQUIRED");
        error(call("/auth/register",signup(email,"gr_"+"x".repeat(43))),422,"SIGNUP_VERIFICATION_REQUIRED");
        String code=send(1), token=proof(code);
        error(verify(code),422,"EMAIL_VERIFICATION_INVALID");
        assertThat(db.queryForObject("SELECT proof_hash FROM noddsay.signup_email_verifications WHERE email=?",String.class,email))
                .isEqualTo(AuthTokens.hash(token));
        error(call("/auth/register",signup("other@example.test",token)),422,"SIGNUP_VERIFICATION_REQUIRED");
        var created=call(WEB+"register",signup(email,token));
        assertThat(created.statusCode()).as(created.body()).isEqualTo(201); remember(created);
        assertThat(json(created).get("status").asText()).isEqualTo("AUTHENTICATED");
        error(call("/auth/register",signup(email,token)),422,"SIGNUP_VERIFICATION_REQUIRED");
        assertThat(call(WEB+"logout",Map.of()).statusCode()).isEqualTo(204);
        cookie=null; csrf=null; remember(call(WEB+"session",null));
        var login=call(WEB+"login",Map.of("email",email,"password",PASSWORD)); remember(login);
        assertThat(json(login).at("/user/email").asText()).isEqualTo(email);
    }

    @Test void cooldownExpiryResendAndFailedGuessesPersist() throws Exception {
        String old=send(1);
        var limited=call(SEND,Map.of("email",email));
        error(limited,429,"EMAIL_RESEND_LIMITED");
        assertThat(Integer.parseInt(limited.headers().firstValue("Retry-After").orElseThrow())).isBetween(1,60);
        age(61); String current=send(2);
        error(verify(old),422,"EMAIL_VERIFICATION_INVALID");
        String wrong=current.equals("000000") ? "000001" : "000000";
        for(int i=0;i<4;i++) error(verify(wrong),422,"EMAIL_VERIFICATION_INVALID");
        error(verify(current),422,"EMAIL_VERIFICATION_INVALID");
        age(61); current=send(3);
        age(301); error(verify(current),422,"EMAIL_VERIFICATION_INVALID");
        String token=proof(send(4));
        // PostgreSQL and the JVM can sample wall time at different precision on Windows.
        db.update("UPDATE noddsay.signup_email_verifications SET proof_expires_at=now()-interval '1 second' WHERE email=?",email);
        error(call("/auth/register",signup(email,token)),422,"SIGNUP_VERIFICATION_REQUIRED");
        age(61); send(5); age(61);
        error(call(SEND,Map.of("email",email)),429,"EMAIL_RESEND_LIMITED");
    }

    @Test void concurrentSendVerifyAndCrossEndpointSignupEachSucceedOnlyOnce() throws Exception {
        var sends=race(() -> call(SEND,Map.of("email",email)), () -> call(SEND,Map.of("email",email)));
        assertThat(sends).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(204,429);
        String code=inbox(1);
        var checks=race(() -> verify(code), () -> verify(code));
        assertThat(checks).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(200,422);
        String token=json(checks.stream().filter(r->r.statusCode()==200).findFirst().orElseThrow()).get("signupToken").asText();
        var signups=race(() -> call("/auth/register",signup(email,token)), () -> call(WEB+"register",signup(email,token)));
        assertThat(signups).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(201,422);
        assertThat(db.queryForObject("SELECT count(*) FROM noddsay.accounts WHERE email=?",Integer.class,email)).isOne();
    }
    List<HttpResponse<String>> race(Callable<HttpResponse<String>> a, Callable<HttpResponse<String>> b) throws Exception {
        try(var exec=Executors.newFixedThreadPool(2)) {
            var gate=new CountDownLatch(1);
            var one=exec.submit(()->{gate.await();return a.call();}); var two=exec.submit(()->{gate.await();return b.call();});
            gate.countDown(); return List.of(one.get(15,TimeUnit.SECONDS),two.get(15,TimeUnit.SECONDS));
        }
    }

    @Test void duplicateAccountDoesNotCommitProofConsumption() throws Exception {
        String token = proof(send(1));
        assertThat(call("/auth/register",signup(email,token)).statusCode()).isEqualTo(201);
        age(61);
        String duplicate = proof(send(2));
        error(call("/auth/register",signup(email,duplicate)),409,"EMAIL_ALREADY_EXISTS");
        assertThat(db.queryForObject("SELECT proof_hash FROM noddsay.signup_email_verifications WHERE email=?",String.class,email))
                .isEqualTo(AuthTokens.hash(duplicate));
    }

    @Test void deliveryFailureLeavesNoValidCodeAndStillLimitsRetries() throws Exception {
        int previous=sender.getPort(); sender.setPort(0);
        try {
            error(call(SEND,Map.of("email",email)),503,"EMAIL_DELIVERY_UNAVAILABLE");
        } finally { sender.setPort(previous); }
        assertThat(db.queryForObject("SELECT code_mac IS NULL FROM noddsay.signup_email_verifications WHERE email=?",Boolean.class,email)).isTrue();
        error(call(SEND,Map.of("email",email)),429,"EMAIL_RESEND_LIMITED");
    }

    @Test void sendAndVerifyRequireTheWebCsrfToken() throws Exception {
        csrf="invalid";
        error(call(SEND,Map.of("email",email)),403,"WEB_REQUEST_FORBIDDEN");
        error(verify("123456"),403,"WEB_REQUEST_FORBIDDEN");
        assertThat(smtp.getReceivedMessages()).isEmpty();
    }
}
