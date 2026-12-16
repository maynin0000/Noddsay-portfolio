package com.noddsay.backend.auth;

import com.icegreen.greenmail.util.GreenMail;
import com.icegreen.greenmail.util.ServerSetup;
import java.net.URI;
import java.net.http.*;
import java.time.*;
import java.util.*;
import java.util.concurrent.*;
import java.util.regex.Pattern;
import org.junit.jupiter.api.*;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.CsvSource;
import org.junit.jupiter.params.provider.ValueSource;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.mail.javamail.JavaMailSenderImpl;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;
import org.springframework.test.context.bean.override.mockito.MockitoSpyBean;
import org.springframework.transaction.PlatformTransactionManager;
import tools.jackson.databind.*;
import static org.assertj.core.api.Assertions.*;
import static org.mockito.Mockito.*;

@SpringBootTest(webEnvironment=SpringBootTest.WebEnvironment.RANDOM_PORT,properties={
        "app.auth.requests-per-minute=10000", "app.auth.signup.from=no-reply@example.test",
        "app.auth.signup.code-key=test-only-key-not-for-production-198",
        "app.auth.password-reset.code-key=test-only-key-not-for-production-198",
        "spring.mail.host=127.0.0.1", "spring.mail.properties[mail.smtp.auth]=false",
        "spring.mail.properties[mail.smtp.starttls.enable]=false", "spring.mail.properties[mail.smtp.starttls.required]=false"})
class PasswordResetIntegrationIT {
    static final GreenMail smtp=new GreenMail(new ServerSetup(0,"127.0.0.1","smtp"));
    static final String WEB="/web/auth/", SEND=WEB+"password-resets", ORIGIN="https://k15a206.p.ssafy.io";
    static final String OLD="Old-password_12345!", NEW="New-password_67890!";
    @DynamicPropertySource static void smtpPort(DynamicPropertyRegistry props) {
        smtp.start(); props.add("spring.mail.port",()->smtp.getSmtp().getPort());
    }
    @AfterAll static void stopMail() { smtp.stop(); }
    @LocalServerPort int port;
    @Autowired JdbcTemplate db;
    @Autowired ObjectMapper mapper;
    @Autowired PasswordResetService reset;
    @Autowired JavaMailSenderImpl sender;
    @Autowired PlatformTransactionManager manager;
    @Autowired AuthInput input;
    @Autowired SignupMailer mail;
    @Autowired EmailDailyQuota quota;
    @Autowired Clock clock;
    @MockitoSpyBean PasswordEncoder passwords;
    final HttpClient http=HttpClient.newHttpClient();
    final String email=UUID.randomUUID()+"@example.test", other=UUID.randomUUID()+"@example.test";
    final Set<String> cookies=new HashSet<>();
    String cookie,csrf;
    UUID user;
    @BeforeEach void setup() throws Exception {
        remember(call(WEB+"session",null));
        var body=SignupProofFixture.verified(db,Map.of("email",email,"password",OLD,"displayName","비밀번호 확인"));
        var account=call("/auth/register",body); assertThat(account.statusCode()).as(account.body()).isEqualTo(201);
        user=UUID.fromString(json(account).get("userId").asText());
    }
    @AfterEach void clean() throws Exception {
        for(String c:cookies) db.update("DELETE FROM noddsay.web_sessions WHERE token_hash=?",AuthTokens.hash(c.split("=",2)[1]));
        db.update("DELETE FROM noddsay.auth_sessions WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email IN (?,?))",email,other);
        db.update("DELETE FROM noddsay.accounts WHERE email IN (?,?)",email,other);
        db.update("DELETE FROM noddsay.password_reset_requests WHERE email IN (?,?)",email,other);
        db.update("DELETE FROM noddsay.signup_email_verifications WHERE email IN (?,?)",email,other);
        smtp.purgeEmailFromAllMailboxes();
    }
    void remember(HttpResponse<String> r) {
        cookie=r.headers().firstValue("Set-Cookie").orElseThrow().split(";",2)[0]; cookies.add(cookie);
        csrf=json(r).get("csrfToken").asText();
    }
    HttpResponse<String> call(String path,Map<String,String> body) throws Exception { return call(path,body,cookie,csrf,null); }
    HttpResponse<String> call(String path,Map<String,String> body,String c,String x,String bearer) throws Exception {
        var b=HttpRequest.newBuilder(URI.create("http://127.0.0.1:"+port+"/api/v1"+path)).header("Origin",ORIGIN);
        if(c!=null)b.header("Cookie",c); if(x!=null)b.header("X-CSRF-Token",x); if(bearer!=null)b.header("Authorization","Bearer "+bearer);
        if(body!=null)b.header("Content-Type","application/json").POST(HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(body)));
        return http.send(b.build(),HttpResponse.BodyHandlers.ofString());
    }
    JsonNode json(HttpResponse<String> r) { return mapper.readTree(r.body()); }
    void error(HttpResponse<String> r,int status,String code) {
        assertThat(r.statusCode()).as(r.body()).isEqualTo(status); assertThat(json(r).get("code").asText()).isEqualTo(code);
    }
    HttpResponse<String> send(String address) throws Exception { return call(SEND,Map.of("email",address)); }
    HttpResponse<String> verify(String code) throws Exception { return call(SEND+"/verify",Map.of("email",email,"code",code)); }
    HttpResponse<String> complete(String token) throws Exception { return call(SEND+"/complete",Map.of("verificationToken",token,"newPassword",NEW)); }
    String sentCode(int count) throws Exception {
        assertThat(send(" "+email.toUpperCase(Locale.ROOT)+" ").statusCode()).isEqualTo(202);
        assertThat(reset.deliverNext()).isTrue(); return inbox(count);
    }
    String inbox(int count) throws Exception {
        assertThat(smtp.waitForIncomingEmail(3000,count)).isTrue();
        var msg=smtp.getReceivedMessages()[count-1];
        assertThat(msg.getAllRecipients()[0].toString()).isEqualTo(email);
        assertThat(msg.getSubject()).isEqualTo("노디세이 비밀번호 재설정 인증번호");
        var match=Pattern.compile("인증번호는 ([0-9]{6}) 입니다").matcher(msg.getContent().toString());
        assertThat(match.find()).isTrue(); return match.group(1);
    }
    String proof(String code) throws Exception {
        var r=verify(code); assertThat(r.statusCode()).as(r.body()).isEqualTo(200);
        assertThat(r.headers().firstValue("Cache-Control")).contains("no-store");
        assertThat(json(r).get("expiresAt").asText()).isNotBlank();
        String token=json(r).get("verificationToken").asText();
        assertThat(token).matches("pr_[A-Za-z0-9_-]{43}");
        assertThat(db.queryForObject("SELECT proof_hash FROM noddsay.password_reset_requests WHERE email=?",String.class,email)).isEqualTo(AuthTokens.hash(token));
        return token;
    }
    void age(int seconds) { db.update("UPDATE noddsay.password_reset_requests SET requested_at=now()-make_interval(secs => ?) WHERE email=?",seconds,email); }
    int used() { return db.queryForObject("SELECT COALESCE(sum(attempts),0)::integer FROM noddsay.email_daily_quotas",Integer.class); }
    <T> List<T> race(Callable<T> a,Callable<T> b) throws Exception {
        try(var exec=Executors.newFixedThreadPool(2)) {
            var gate=new CountDownLatch(1);
            var one=exec.submit(()->{gate.await();return a.call();}); var two=exec.submit(()->{gate.await();return b.call();});
            gate.countDown(); return List.of(one.get(20,TimeUnit.SECONDS),two.get(20,TimeUnit.SECONDS));
        }
    }

    @Test void actualSmtpResetRevokesWebAppAndPendingAppHandoffAndPreservesGoogleLink() throws Exception {
        db.update("INSERT INTO noddsay.external_identities VALUES ('GOOGLE',?,?,now())","reset-test-"+user,user);
        var app=json(call("/auth/login",Map.of("email",email,"password",OLD)));
        var logged=call(WEB+"login",Map.of("email",email,"password",OLD));
        String oldCookie=logged.headers().firstValue("Set-Cookie").orElseThrow().split(";",2)[0]; cookies.add(oldCookie);
        String oldCsrf=json(logged).get("csrfToken").asText();
        var launch=call("/web/game-launches",Map.of(),oldCookie,oldCsrf,null);
        String id=json(launch).get("launchId").asText(), verifier="k".repeat(43);
        var bound=call("/auth/desktop/launches/"+id+"/bind",Map.of("codeChallenge",GoogleAuthService.challenge(verifier)));
        assertThat(call("/web/game-launches/"+id+"/approve",Map.of("confirmationCode",json(bound).get("confirmationCode").asText()),oldCookie,oldCsrf,null).statusCode()).isEqualTo(200);
        cookie=null; csrf=null; remember(call(WEB+"session",null));
        String code=sentCode(1),token=proof(code);
        error(verify(code),422,"EMAIL_VERIFICATION_INVALID");
        var done=complete(token); assertThat(done.statusCode()).as(done.body()).isEqualTo(204); assertThat(done.body()).isEmpty();
        error(complete(token),422,"PASSWORD_RESET_VERIFICATION_REQUIRED");
        error(call("/auth/login",Map.of("email",email,"password",OLD)),401,"INVALID_CREDENTIALS");
        error(call("/users/me",null,null,null,app.get("accessToken").asText()),401,"AUTHENTICATION_REQUIRED");
        error(call("/auth/refresh",Map.of("refreshToken",app.get("refreshToken").asText())),401,"REFRESH_TOKEN_INVALID");
        assertThat(json(call(WEB+"session",null,oldCookie,null,null)).get("status").asText()).isEqualTo("ANONYMOUS");
        assertThat(call("/auth/desktop/launches/"+id+"/exchange",Map.of("codeVerifier",verifier)).statusCode()).isEqualTo(401);
        var fresh=call(WEB+"login",Map.of("email",email,"password",NEW));
        assertThat(fresh.statusCode()).as(fresh.body()).isEqualTo(200); remember(fresh);
        assertThat(json(fresh).get("status").asText()).isEqualTo("AUTHENTICATED");
        assertThat(db.queryForObject("SELECT count(*) FROM noddsay.external_identities WHERE user_id=?",Integer.class,user)).isOne();
        assertThat(db.queryForObject("SELECT credential_version FROM noddsay.accounts WHERE user_id=?",Long.class,user)).isEqualTo(1L);
    }

    String rejectedAddress(String kind) {
        if(kind.equals("missing")) return other;
        if(kind.contains("google")) db.update("UPDATE noddsay.accounts SET password_hash=NULL WHERE user_id=?",user);
        if(kind.startsWith("disabled")) db.update("UPDATE noddsay.accounts SET enabled=false WHERE user_id=?",user);
        return email;
    }
    void rejectWithoutSideEffects(String address,int status,String code) throws Exception {
        var requests=db.queryForList("SELECT * FROM noddsay.password_reset_requests ORDER BY email");
        var budget=db.queryForList("SELECT * FROM noddsay.email_daily_quotas ORDER BY quota_date");
        int messages=smtp.getReceivedMessages().length;
        for(int i=0;i<2;i++) {
            var response=send(" "+address.toUpperCase(Locale.ROOT)+" ");
            error(response,status,code);
            assertThat(response.headers().firstValue("Cache-Control")).contains("no-store");
            assertThat(db.queryForList("SELECT * FROM noddsay.password_reset_requests ORDER BY email")).isEqualTo(requests);
            assertThat(db.queryForList("SELECT * FROM noddsay.email_daily_quotas ORDER BY quota_date")).isEqualTo(budget);
            assertThat(smtp.getReceivedMessages()).hasSize(messages);
        }
    }

    @ParameterizedTest
    @CsvSource({"missing,404,PASSWORD_RESET_ACCOUNT_NOT_FOUND", "google,409,PASSWORD_RESET_GOOGLE_ONLY",
            "disabled,403,ACCOUNT_DISABLED", "disabled-google,403,ACCOUNT_DISABLED"})
    void accountErrorsDoNotCreateRequestsSendMailOrConsumeBudget(String kind,int status,String code) throws Exception {
        String address=rejectedAddress(kind);
        rejectWithoutSideEffects(address,status,code);
        assertThat(reset.deliverNext()).isFalse();
        error(call(SEND+"/verify",Map.of("email",address,"code","000000")),422,"EMAIL_VERIFICATION_INVALID");
    }

    @ParameterizedTest
    @CsvSource({"missing,404,PASSWORD_RESET_ACCOUNT_NOT_FOUND", "google,409,PASSWORD_RESET_GOOGLE_ONLY",
            "disabled,403,ACCOUNT_DISABLED", "disabled-google,403,ACCOUNT_DISABLED"})
    void accountErrorsPrecedeCooldownAndDailyQuotaAndPreserveExistingProof(String kind,int status,String code) throws Exception {
        String address=rejectedAddress(kind);
        // A legacy request or one issued before the account changed must remain untouched.
        db.update("""
                INSERT INTO noddsay.password_reset_requests
                (email,request_id,requested_at,window_start,send_count,delivery_state,code_mac,failures,proof_hash,proof_expires_at)
                VALUES (?,?,now(),now(),5,'VERIFIED',?,2,?,now()+interval '5 minutes')
                """,address,UUID.randomUUID(),"a".repeat(64),AuthTokens.hash("proof-"+address));
        rejectWithoutSideEffects(address,status,code);
        String day=LocalDate.now(clock.withZone(ZoneId.of("Asia/Seoul"))).toString();
        var original=db.queryForList("SELECT attempts,warning_emitted FROM noddsay.email_daily_quotas WHERE quota_date=?::date",day);
        try {
            db.update("INSERT INTO noddsay.email_daily_quotas VALUES (?::date,300,true) ON CONFLICT(quota_date) DO UPDATE SET attempts=300,warning_emitted=true",day);
            // This would be deleted by the normal queue cleanup if account checks ran too late.
            db.update("UPDATE noddsay.password_reset_requests SET requested_at=now()-interval '2 days' WHERE email=?",address);
            rejectWithoutSideEffects(address,status,code);
        } finally {
            if(original.isEmpty()) db.update("DELETE FROM noddsay.email_daily_quotas WHERE quota_date=?::date",day);
            else db.update("UPDATE noddsay.email_daily_quotas SET attempts=?,warning_emitted=? WHERE quota_date=?::date",original.getFirst().get("attempts"),original.getFirst().get("warning_emitted"),day);
        }
    }

    @Test void acceptanceIsEmpty202AndDoesNotWaitForSmtp() throws Exception {
        int before=used();
        var accepted=send(email);
        assertThat(accepted.statusCode()).isEqualTo(202);
        assertThat(accepted.body()).isEmpty();
        assertThat(accepted.headers().firstValue("Cache-Control")).contains("no-store");
        assertThat(smtp.getReceivedMessages()).isEmpty();
        assertThat(used()).isEqualTo(before);
        assertThat(db.queryForObject("SELECT delivery_state FROM noddsay.password_reset_requests WHERE email=?",String.class,email)).isEqualTo("QUEUED");
        assertThat(reset.deliverNext()).isTrue(); inbox(1);
        assertThat(used()).isEqualTo(before+1);
    }

    @ParameterizedTest @ValueSource(booleans={false,true})
    void workerRechecksEligibilityAfterAcceptance(boolean googleOnly) throws Exception {
        int before=used();
        assertThat(send(email).statusCode()).isEqualTo(202);
        if(googleOnly) db.update("UPDATE noddsay.accounts SET password_hash=NULL WHERE user_id=?",user);
        else db.update("UPDATE noddsay.accounts SET enabled=false WHERE user_id=?",user);
        assertThat(reset.deliverNext()).isTrue();
        assertThat(smtp.getReceivedMessages()).isEmpty();
        assertThat(used()).isEqualTo(before);
        assertThat(db.queryForObject("SELECT delivery_state FROM noddsay.password_reset_requests WHERE email=?",String.class,email)).isEqualTo("IGNORED");
    }

    @ParameterizedTest @ValueSource(booleans={false,true})
    void inputAndConfigurationChecksPrecedeAccountLookup(boolean missingMailConfiguration) {
        var unavailableMail=mock(SignupMailer.class);
        doThrow(SignupMailer.unavailable()).when(unavailableMail).requireConfigured();
        var service=new PasswordResetService(db,manager,input,missingMailConfiguration?unavailableMail:mail,
                quota,passwords,clock,missingMailConfiguration?"test-only-key-not-for-production-216":"short");
        var requests=db.queryForList("SELECT * FROM noddsay.password_reset_requests ORDER BY email");
        var budget=db.queryForList("SELECT * FROM noddsay.email_daily_quotas ORDER BY quota_date");
        assertThatThrownBy(()->service.send("invalid-address")).isInstanceOfSatisfying(com.noddsay.backend.common.ApiException.class,
                e->{assertThat(e.status()).isEqualTo(422);assertThat(e.code()).isEqualTo("VALIDATION_FAILED");});
        assertThatThrownBy(()->service.send(other)).isInstanceOfSatisfying(com.noddsay.backend.common.ApiException.class,
                e->{assertThat(e.status()).isEqualTo(503);assertThat(e.code()).isEqualTo("EMAIL_DELIVERY_UNAVAILABLE");});
        assertThat(db.queryForList("SELECT * FROM noddsay.password_reset_requests ORDER BY email")).isEqualTo(requests);
        assertThat(db.queryForList("SELECT * FROM noddsay.email_daily_quotas ORDER BY quota_date")).isEqualTo(budget);
    }

    @Test void resendInvalidatesCodeAndProofAndEnforcesGuessExpiryAndHourlyLimits() throws Exception {
        String old=sentCode(1); age(61); String current=sentCode(2);
        error(verify(old),422,"EMAIL_VERIFICATION_INVALID");
        String wrong=current.equals("000000")?"000001":"000000";
        for(int i=0;i<4;i++)error(verify(wrong),422,"EMAIL_VERIFICATION_INVALID");
        error(verify(current),422,"EMAIL_VERIFICATION_INVALID");
        // Stay beyond the expiry boundary despite sub-second DB/JVM clock precision differences.
        age(61); current=sentCode(3); age(301); error(verify(current),422,"EMAIL_VERIFICATION_INVALID");
        String token=proof(sentCode(4)); age(61); sentCode(5);
        error(complete(token),422,"PASSWORD_RESET_VERIFICATION_REQUIRED");
        age(61); error(send(email),429,"EMAIL_RESEND_LIMITED");
        db.update("UPDATE noddsay.password_reset_requests SET window_start=now()-interval '1 hour' WHERE email=?",email);
        token=proof(sentCode(6));
        db.update("UPDATE noddsay.password_reset_requests SET proof_expires_at=now()-interval '1 second' WHERE email=?",email);
        error(complete(token),422,"PASSWORD_RESET_VERIFICATION_REQUIRED");
    }

    @Test void concurrentSendVerifyAndCompleteEachSucceedOnce() throws Exception {
        assertThat(race(()->send(email),()->send(email))).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(202,429);
        assertThat(race(reset::deliverNext,reset::deliverNext)).containsExactlyInAnyOrder(true,false);
        String code=inbox(1);
        var checked=race(()->verify(code),()->verify(code));
        assertThat(checked).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(200,422);
        String token=json(checked.stream().filter(r->r.statusCode()==200).findFirst().orElseThrow()).get("verificationToken").asText();
        assertThat(race(()->complete(token),()->complete(token))).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(204,422);
    }

    @Test void validationCsrfOriginAndPurposeBoundariesDoNotConsumeValidProof() throws Exception {
        error(send("not-an-email"),422,"VALIDATION_FAILED");
        error(call(SEND,Map.of("email",email),cookie,"invalid",null),403,"WEB_REQUEST_FORBIDDEN");
        error(call(SEND+"/verify",Map.of("email",email,"code","123456"),cookie,"invalid",null),403,"WEB_REQUEST_FORBIDDEN");
        error(call(SEND+"/complete",Map.of("verificationToken","pr_"+"x".repeat(43),"newPassword",NEW),cookie,"invalid",null),403,"WEB_REQUEST_FORBIDDEN");
        var foreign=HttpRequest.newBuilder(URI.create("http://127.0.0.1:"+port+"/api/v1"+SEND)).header("Origin","https://evil.example")
                .header("Cookie",cookie).header("X-CSRF-Token",csrf).header("Content-Type","application/json").POST(HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(Map.of("email",email)))).build();
        error(http.send(foreign,HttpResponse.BodyHandlers.ofString()),403,"WEB_REQUEST_FORBIDDEN");
        String signup=SignupProofFixture.issue(db,email); error(complete(signup),422,"PASSWORD_RESET_VERIFICATION_REQUIRED");
        String code=sentCode(1); error(call(WEB+"email-verifications/verify",Map.of("email",email,"code",code)),422,"EMAIL_VERIFICATION_INVALID");
        String token=proof(code);
        error(call(SEND+"/complete",Map.of("verificationToken",token,"newPassword","short")),422,"VALIDATION_FAILED");
        error(call(WEB+"register",Map.of("email",other,"password",NEW,"displayName","다른 이름","signupToken",token)),422,"SIGNUP_VERIFICATION_REQUIRED");
        assertThat(complete(token).statusCode()).isEqualTo(204);
        remember(call(WEB+"login",Map.of("email",email,"password",NEW)));
        error(send(email),409,"ALREADY_AUTHENTICATED");
    }

    @Test void queuedRequestSurvivesServiceRecreationAndSmtpFailureDoesNotUndoAcceptance() throws Exception {
        int before=used(), previous=sender.getPort();
        assertThat(send(email).statusCode()).isEqualTo(202);
        assertThat(smtp.getReceivedMessages()).isEmpty();
        var restarted=new PasswordResetService(db,manager,input,mail,quota,passwords,clock,"test-only-key-not-for-production-198");
        sender.setPort(0);
        try { assertThat(restarted.deliverNext()).isTrue(); } finally { sender.setPort(previous); }
        assertThat(used()).isEqualTo(before+1);
        assertThat(db.queryForObject("SELECT code_mac IS NULL AND proof_hash IS NULL AND delivery_state='FAILED' FROM noddsay.password_reset_requests WHERE email=?",Boolean.class,email)).isTrue();
        error(send(email),429,"EMAIL_RESEND_LIMITED");
        age(61); assertThat(send(email).statusCode()).isEqualTo(202); restarted.deliverNext();
        assertThat(complete(proof(inbox(1))).statusCode()).isEqualTo(204);
    }

    @Test void quotaIsSharedAndExhaustionPreservesIssuedCodeForEligibleAccounts() throws Exception {
        String day=LocalDate.now(ZoneId.of("Asia/Seoul")).toString();
        var original=db.queryForList("SELECT attempts,warning_emitted FROM noddsay.email_daily_quotas WHERE quota_date=?::date",day);
        try {
            db.update("INSERT INTO noddsay.email_daily_quotas VALUES (?::date,299,true) ON CONFLICT(quota_date) DO UPDATE SET attempts=299,warning_emitted=true",day);
            String code=sentCode(1); age(61);
            error(send(email),429,"EMAIL_DAILY_LIMIT_REACHED"); error(send(other),404,"PASSWORD_RESET_ACCOUNT_NOT_FOUND");
            error(call(WEB+"email-verifications",Map.of("email",other)),429,"EMAIL_DAILY_LIMIT_REACHED");
            assertThat(complete(proof(code)).statusCode()).isEqualTo(204);
            assertThat(db.queryForObject("SELECT attempts FROM noddsay.email_daily_quotas WHERE quota_date=?::date",Integer.class,day)).isEqualTo(300);
        } finally {
            if(original.isEmpty()) db.update("DELETE FROM noddsay.email_daily_quotas WHERE quota_date=?::date",day);
            else db.update("UPDATE noddsay.email_daily_quotas SET attempts=?,warning_emitted=? WHERE quota_date=?::date",original.getFirst().get("attempts"),original.getFirst().get("warning_emitted"),day);
        }
    }

    @ParameterizedTest @ValueSource(strings={"/auth/login", "/web/auth/login"})
    void passwordCheckedBeforeResetCannotIssueFreshSessionAfterReset(String loginPath) throws Exception {
        String token=proof(sentCode(1));
        var checked=new CountDownLatch(1); var resume=new CountDownLatch(1);
        doAnswer(invocation->{
            Object result=invocation.callRealMethod(); checked.countDown();
            assertThat(resume.await(15,TimeUnit.SECONDS)).isTrue(); return result;
        }).when(passwords).matches(eq(OLD),anyString());
        try(var exec=Executors.newSingleThreadExecutor()) {
            var login=exec.submit(()->call(loginPath,Map.of("email",email,"password",OLD)));
            try {
                assertThat(checked.await(10,TimeUnit.SECONDS)).isTrue();
                assertThat(complete(token).statusCode()).isEqualTo(204);
            } finally { resume.countDown(); }
            var result=login.get(15,TimeUnit.SECONDS);
            error(result,401,"INVALID_CREDENTIALS");
            assertThat(result.headers().allValues("Set-Cookie")).isEmpty();
            assertThat(db.queryForObject("SELECT count(*) FROM noddsay.auth_sessions WHERE user_id=?",Integer.class,user)).isZero();
        }
    }
}
