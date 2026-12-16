package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.sql.Date;
import java.sql.Timestamp;
import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneId;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.UUID;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;
import org.junit.jupiter.api.AfterEach;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.extension.ExtendWith;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.system.CapturedOutput;
import org.springframework.boot.test.system.OutputCaptureExtension;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.test.context.bean.override.mockito.MockitoBean;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;
import tools.jackson.databind.ObjectMapper;
import static org.assertj.core.api.Assertions.*;
import static org.mockito.ArgumentMatchers.*;
import static org.mockito.Mockito.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        "app.auth.requests-per-minute=10000", "app.auth.signup.code-key=test-only-key-not-for-production-213",
        "app.mail.daily-limit=300", "app.mail.quota-time-zone=Asia/Seoul"})
@ExtendWith(OutputCaptureExtension.class)
class EmailDailyQuotaIntegrationIT {
    private static final Instant START = Instant.parse("2035-01-15T03:00:00Z");
    private static final LocalDate DAY = LocalDate.of(2035, 1, 15);
    private static final String ORIGIN = "https://k15a206.p.ssafy.io";
    private static final String SEND = "email-verifications";
    private static final String WARNING = "EMAIL_DAILY_QUOTA_WARNING";
    @LocalServerPort int port;
    @Autowired JdbcTemplate db;
    @Autowired ObjectMapper mapper;
    @Autowired PlatformTransactionManager manager;
    @MockitoBean Clock clock;
    @MockitoBean SignupMailer mail;
    private final HttpClient http = HttpClient.newHttpClient();
    private final List<String> emails = new ArrayList<>();
    private final Map<String, String> receivedCodes = new ConcurrentHashMap<>();
    private String cookie;
    private String csrf;

    @BeforeEach void prepare() throws Exception {
        when(clock.instant()).thenReturn(START);
        doAnswer(call -> {
            receivedCodes.put(call.getArgument(0), call.getArgument(1));
            return null;
        }).when(mail).send(anyString(), anyString());
        var response = http.send(HttpRequest.newBuilder(url("session")).header("Origin", ORIGIN).GET().build(),
                HttpResponse.BodyHandlers.ofString());
        assertThat(response.statusCode()).isEqualTo(200);
        cookie = response.headers().firstValue("Set-Cookie").orElseThrow().split(";", 2)[0];
        csrf = mapper.readTree(response.body()).get("csrfToken").asText();
    }

    @AfterEach void clean() {
        if (cookie != null) db.update("DELETE FROM noddsay.web_sessions WHERE token_hash=?", AuthTokens.hash(cookie.split("=",2)[1]));
        for (String email : emails) {
            db.update("DELETE FROM noddsay.auth_sessions WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email=?)", email);
            db.update("DELETE FROM noddsay.accounts WHERE email=?", email);
            db.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?", email);
        }
        db.update("DELETE FROM noddsay.email_daily_quotas WHERE quota_date IN (?,?)",
                Date.valueOf(DAY), Date.valueOf(DAY.plusDays(1)));
    }

    @Test void concurrentRequestsShareTheLastSlotAndAnotherInstanceCannotExceedIt() throws Exception {
        seed(299);
        String firstEmail = email();
        String secondEmail = email();
        try (var executor = Executors.newFixedThreadPool(2)) {
            var gate = new CountDownLatch(1);
            var first = executor.submit(() -> { gate.await(); return post(SEND, Map.of("email", firstEmail)); });
            var second = executor.submit(() -> { gate.await(); return post(SEND, Map.of("email", secondEmail)); });
            gate.countDown();
            var responses = List.of(first.get(15, TimeUnit.SECONDS), second.get(15, TimeUnit.SECONDS));
            assertThat(responses).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(204, 429);
            var denied = responses.stream().filter(response -> response.statusCode() == 429).findFirst().orElseThrow();
            error(denied, 429, "EMAIL_DAILY_LIMIT_REACHED");
            assertThat(denied.headers().firstValue("Retry-After")).contains("43200");
        }
        assertThat(attempts(DAY)).isEqualTo(300);
        verify(mail, times(1)).send(anyString(), anyString());
        assertThatThrownBy(() -> reserve(new EmailDailyQuota(db, clock, 300, "Asia/Seoul")))
                .isInstanceOfSatisfying(ApiException.class, failure -> assertThat(failure.code()).isEqualTo("EMAIL_DAILY_LIMIT_REACHED"));
        assertThat(attempts(DAY)).isEqualTo(300);
    }

    @Test void deniedResendPreservesTheReceivedCodeAndSignupCanStillFinish() throws Exception {
        seed(299);
        String email = email();
        assertThat(post(SEND, Map.of("email", email)).statusCode()).isEqualTo(204);
        String code = receivedCodes.get(email);
        db.update("UPDATE noddsay.signup_email_verifications SET last_sent_at=? WHERE email=?",
                Timestamp.from(START.minusSeconds(61)), email);
        error(post(SEND, Map.of("email", email)), 429, "EMAIL_DAILY_LIMIT_REACHED");
        assertThat(db.queryForObject("SELECT send_count FROM noddsay.signup_email_verifications WHERE email=?", Integer.class, email)).isOne();
        var verified = post(SEND + "/verify", Map.of("email", email, "code", code));
        assertThat(verified.statusCode()).as(verified.body()).isEqualTo(200);
        String token = mapper.readTree(verified.body()).get("signupToken").asText();
        var created = post("register", Map.of("email", email, "password", "Quota_test_password_123!",
                "displayName", "발송 한도 검사", "signupToken", token));
        assertThat(created.statusCode()).as(created.body()).isEqualTo(201);
        assertThat(attempts(DAY)).isEqualTo(300);
        verify(mail, times(1)).send(anyString(), anyString());
    }

    @Test void invalidAndRateLimitedRequestsDoNotCountButSmtpFailuresDo() throws Exception {
        error(post(SEND, Map.of("email", "invalid")), 422, "VALIDATION_FAILED");
        assertThat(attempts(DAY)).isZero();
        String email = email();
        assertThat(post(SEND, Map.of("email", email)).statusCode()).isEqualTo(204);
        error(post(SEND, Map.of("email", email)), 429, "EMAIL_RESEND_LIMITED");
        assertThat(attempts(DAY)).isOne();
        db.update("UPDATE noddsay.signup_email_verifications SET send_count=5,last_sent_at=? WHERE email=?",
                Timestamp.from(START.minusSeconds(61)), email);
        error(post(SEND, Map.of("email", email)), 429, "EMAIL_RESEND_LIMITED");
        assertThat(attempts(DAY)).isOne();

        String failedEmail = email();
        doThrow(SignupMailer.unavailable()).when(mail).send(eq(failedEmail), anyString());
        error(post(SEND, Map.of("email", failedEmail)), 503, "EMAIL_DELIVERY_UNAVAILABLE");
        assertThat(attempts(DAY)).isEqualTo(2);
        assertThat(db.queryForObject("SELECT code_mac IS NULL FROM noddsay.signup_email_verifications WHERE email=?",
                Boolean.class, failedEmail)).isTrue();
        doThrow(SignupMailer.unavailable()).when(mail).requireConfigured();
        error(post(SEND, Map.of("email", email())), 503, "EMAIL_DELIVERY_UNAVAILABLE");
        assertThat(attempts(DAY)).isEqualTo(2);
    }

    @Test void koreanMidnightOpensANewBudgetAndRetryAfterRoundsUp() throws Exception {
        seed(300);
        when(clock.instant()).thenReturn(Instant.parse("2035-01-15T14:59:59.250Z"));
        // Refresh the anonymous session at the simulated time.
        prepareSession();
        String email = email();
        var denied = post(SEND, Map.of("email", email));
        error(denied, 429, "EMAIL_DAILY_LIMIT_REACHED");
        assertThat(denied.headers().firstValue("Retry-After")).contains("1");
        assertThat(mapper.readTree(denied.body()).at("/context/retryAfterSeconds").asInt()).isOne();
        when(clock.instant()).thenReturn(Instant.parse("2035-01-15T15:00:00Z"));
        assertThat(post(SEND, Map.of("email", email)).statusCode()).isEqualTo(204);
        assertThat(attempts(DAY)).isEqualTo(300);
        assertThat(attempts(DAY.plusDays(1))).isOne();
    }

    @Test void warningEmitsOnceAt240AndNotForARolledBackReservation(CapturedOutput output) {
        seed(239);
        var quota = new EmailDailyQuota(db, clock, 300, "Asia/Seoul");
        new TransactionTemplate(manager).executeWithoutResult(status -> {
            quota.reserve();
            status.setRollbackOnly();
        });
        assertThat(attempts(DAY)).isEqualTo(239);
        assertThat(output.getAll()).doesNotContain(WARNING);
        reserve(quota);
        reserve(new EmailDailyQuota(db, clock, 300, "Asia/Seoul"));
        assertThat(attempts(DAY)).isEqualTo(241);
        assertThat(output.getAll()).contains("attempts=240 limit=300");
        assertThat(output.getAll().split(WARNING, -1)).hasSize(2);
    }

    @Test void customLimitControlsBothTheCapAndWarning(CapturedOutput output) {
        var quota = new EmailDailyQuota(db, clock, 5, "UTC");
        for (int attempt = 0; attempt < 5; attempt++) reserve(quota);
        assertThatThrownBy(() -> reserve(quota)).isInstanceOf(ApiException.class);
        assertThat(attempts(DAY)).isEqualTo(5);
        assertThat(output.getAll()).contains("zone=UTC attempts=4 limit=5");
        assertThatThrownBy(() -> new EmailDailyQuota(db, clock, 0, "Asia/Seoul")).isInstanceOf(IllegalArgumentException.class);
    }

    private void prepareSession() throws Exception {
        db.update("DELETE FROM noddsay.web_sessions WHERE token_hash=?", AuthTokens.hash(cookie.split("=",2)[1]));
        var response = http.send(HttpRequest.newBuilder(url("session")).header("Origin", ORIGIN).GET().build(),
                HttpResponse.BodyHandlers.ofString());
        assertThat(response.statusCode()).isEqualTo(200);
        cookie = response.headers().firstValue("Set-Cookie").orElseThrow().split(";", 2)[0];
        csrf = mapper.readTree(response.body()).get("csrfToken").asText();
    }
    private String email() {
        String email = UUID.randomUUID() + "@example.test";
        emails.add(email);
        return email;
    }
    private URI url(String path) { return URI.create("http://127.0.0.1:" + port + "/api/v1/web/auth/" + path); }
    private HttpResponse<String> post(String path, Map<String,String> body) throws Exception {
        return http.send(HttpRequest.newBuilder(url(path)).header("Origin", ORIGIN).header("Cookie", cookie)
                .header("X-CSRF-Token", csrf).header("Content-Type", "application/json")
                .POST(HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(body))).build(), HttpResponse.BodyHandlers.ofString());
    }
    private void error(HttpResponse<String> response, int status, String code) {
        assertThat(response.statusCode()).as(response.body()).isEqualTo(status);
        assertThat(mapper.readTree(response.body()).get("code").asText()).isEqualTo(code);
    }
    private void seed(int count) {
        db.update("INSERT INTO noddsay.email_daily_quotas (quota_date,attempts) VALUES (?,?)", Date.valueOf(DAY), count);
    }
    private int attempts(LocalDate day) {
        return db.queryForObject("SELECT COALESCE(sum(attempts),0) FROM noddsay.email_daily_quotas WHERE quota_date=?",
                Integer.class, Date.valueOf(day));
    }
    private void reserve(EmailDailyQuota quota) {
        new TransactionTemplate(manager).executeWithoutResult(status -> quota.reserve());
    }
}
