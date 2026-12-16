package com.noddsay.backend.auth;

import java.net.URI;
import java.net.http.*;
import java.time.Duration;
import java.util.*;
import java.util.concurrent.*;
import org.junit.jupiter.api.*;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.ValueSource;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.dao.DataAccessResourceFailureException;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.test.context.bean.override.mockito.MockitoSpyBean;
import org.springframework.transaction.support.TransactionSynchronization;
import org.springframework.transaction.support.TransactionSynchronizationManager;
import tools.jackson.databind.ObjectMapper;
import static org.assertj.core.api.Assertions.*;
import static org.mockito.ArgumentMatchers.*;
import static org.mockito.Mockito.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        "spring.datasource.hikari.maximum-pool-size=2", "spring.datasource.hikari.connection-timeout=1000"})
@Timeout(60)
class LoginTransactionIntegrationIT {
    static final String ORIGIN = "https://k15a206.p.ssafy.io", PASSWORD = "Login_transaction_219!";
    @LocalServerPort int port;
    @Autowired JdbcTemplate db;
    @Autowired ObjectMapper json;
    @MockitoSpyBean PasswordEncoder passwords;
    @MockitoSpyBean WebSessionService sessions;
    final HttpClient http = HttpClient.newBuilder().connectTimeout(Duration.ofSeconds(5)).build();
    final Set<UUID> users = new HashSet<>();
    final Set<String> cookies = ConcurrentHashMap.newKeySet();
    String passwordHash;

    @BeforeEach void setup() { passwordHash = passwords.encode(PASSWORD); }
    @AfterEach void cleanup() {
        for (String cookie : cookies) db.update("DELETE FROM noddsay.web_sessions WHERE token_hash=?", hash(cookie));
        for (UUID user : users) {
            db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?", user);
            db.update("DELETE FROM noddsay.accounts WHERE user_id=?", user);
        }
    }
    String account() {
        UUID id = UUID.randomUUID(); users.add(id); String email = id + "@example.test";
        db.update("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES (?,?,?,'Login transaction')", id, email, passwordHash);
        return email;
    }
    record Browser(String cookie, String csrf) {}
    Browser browser() throws Exception {
        var response = call(null, "session", null); status(response, 200);
        return new Browser(response.headers().firstValue("Set-Cookie").orElseThrow().split(";",2)[0],
                json.readTree(response.body()).get("csrfToken").asText());
    }
    HttpResponse<String> call(Browser browser, String path, Object body) throws Exception {
        var builder = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/web/auth/" + path))
                .timeout(Duration.ofSeconds(30)).header("Origin", ORIGIN);
        if (browser != null) builder.header("Cookie", browser.cookie()).header("X-CSRF-Token", browser.csrf());
        if (body != null) builder.header("Content-Type", "application/json").POST(HttpRequest.BodyPublishers.ofString(json.writeValueAsString(body)));
        var response = http.send(builder.build(), HttpResponse.BodyHandlers.ofString());
        for (String value : response.headers().allValues("Set-Cookie")) {
            String cookie = value.split(";",2)[0]; if (!cookie.endsWith("=")) cookies.add(cookie);
        }
        return response;
    }
    HttpResponse<String> login(Browser browser, String email) throws Exception {
        return call(browser, "login", Map.of("email", email, "password", PASSWORD));
    }
    static String hash(String cookie) { return AuthTokens.hash(cookie.split("=",2)[1]); }
    static void status(HttpResponse<String> response, int expected) { assertThat(response.statusCode()).as(response.body()).isEqualTo(expected); }
    int sessionCount() {
        return users.stream().mapToInt(id -> db.queryForObject("SELECT count(*) FROM noddsay.auth_sessions WHERE user_id=?", Integer.class, id)).sum();
    }
    void rejected(HttpResponse<String> response, int expected, String code) {
        status(response, expected); assertThat(response.body()).contains(code);
        assertThat(response.headers().allValues("Set-Cookie")).isEmpty();
        assertThat(sessionCount()).isZero();
    }
    final class HashGate implements AutoCloseable {
        final CountDownLatch entered, release = new CountDownLatch(1);
        HashGate(int count) {
            entered = new CountDownLatch(count);
            doAnswer(call -> {
                assertThat(TransactionSynchronizationManager.isActualTransactionActive()).isFalse();
                Object result = call.callRealMethod();
                entered.countDown();
                assertThat(release.await(20, TimeUnit.SECONDS)).isTrue();
                return result;
            }).when(passwords).matches(eq(PASSWORD), anyString());
        }
        void await() throws Exception { assertThat(entered.await(12, TimeUnit.SECONDS)).isTrue(); }
        public void close() { release.countDown(); }
    }

    @Test void morePasswordChecksThanConnectionsLeaveDatabaseAndHttpReadsAvailable() throws Exception {
        var observer = browser(); var clients = List.of(browser(), browser(), browser());
        var emails = List.of(account(), account(), account());
        // Three blocked checks exceed the TWO-connection pool. Waiting for all three also catches the old outer transaction.
        try (var executor = Executors.newFixedThreadPool(3); var gate = new HashGate(3)) {
            var futures = new ArrayList<Future<HttpResponse<String>>>();
            for (int i=0; i<3; i++) { int n=i; futures.add(executor.submit(() -> login(clients.get(n), emails.get(n)))); }
            gate.await();
            status(call(observer, "session", null), 200);
            assertThat(db.queryForObject("SELECT 1", Integer.class)).isEqualTo(1);
            gate.close();
            for (var future : futures) status(future.get(10, TimeUnit.SECONDS), 200);
            assertThat(sessionCount()).isEqualTo(3);
        }
    }

    @Test void accountDisabledDuringPasswordCheckCannotReceiveSession() throws Exception {
        var browser = browser(); String email = account();
        try (var executor = Executors.newSingleThreadExecutor(); var gate = new HashGate(1)) {
            var pending = executor.submit(() -> login(browser, email)); gate.await();
            db.update("UPDATE noddsay.accounts SET enabled=false WHERE email=?", email);
            gate.close(); rejected(pending.get(10, TimeUnit.SECONDS), 403, "ACCOUNT_DISABLED");
        }
    }

    @Test void simultaneousLoginsOfOneBrowserIssueExactlyOneSession() throws Exception {
        var browser = browser(); String a = account(), b = account();
        try (var executor = Executors.newFixedThreadPool(2); var gate = new HashGate(2)) {
            var one = executor.submit(() -> login(browser, a)); var two = executor.submit(() -> login(browser, b));
            gate.await(); gate.close();
            var results = List.of(one.get(10,TimeUnit.SECONDS), two.get(10,TimeUnit.SECONDS));
            assertThat(results).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(200,401);
            assertThat(results.stream().filter(r -> r.statusCode()==401).findFirst().orElseThrow().headers().allValues("Set-Cookie")).isEmpty();
            assertThat(sessionCount()).isEqualTo(1);
            assertThat(db.queryForObject("SELECT count(*) FROM noddsay.web_sessions WHERE token_hash=?",Integer.class,hash(browser.cookie()))).isZero();
        }
    }

    @ParameterizedTest @ValueSource(strings={"logout", "expiry", "replacement"})
    void browserInvalidatedDuringHashingCannotFinishLogin(String change) throws Exception {
        var browser = browser(); String email = account();
        try (var executor = Executors.newSingleThreadExecutor(); var gate = new HashGate(1)) {
            var pending = executor.submit(() -> login(browser,email)); gate.await();
            if (change.equals("logout")) status(call(browser,"logout",Map.of()),204);
            else {
                db.update("UPDATE noddsay.web_sessions SET expires_at=now()-interval '1 second' WHERE token_hash=?",hash(browser.cookie()));
                if (change.equals("replacement")) status(call(browser,"session",null),200);
            }
            gate.close(); rejected(pending.get(10,TimeUnit.SECONDS),401,"AUTHENTICATION_REQUIRED");
        }
    }

    @Test void failureAtCommitRollsBackSessionsAndDoesNotPublishCookie() throws Exception {
        var browser = browser(); String email = account();
        doAnswer(call -> {
            Object snapshot = call.callRealMethod();
            WebSessionService.Context context = call.getArgument(0);
            if (context.sessionId()!=null) TransactionSynchronizationManager.registerSynchronization(new TransactionSynchronization() {
                @Override public void beforeCommit(boolean readOnly) { throw new DataAccessResourceFailureException("injected commit failure"); }
            });
            return snapshot;
        }).when(sessions).snapshot(any());
        rejected(login(browser,email),503,"SERVICE_UNAVAILABLE");
        status(call(browser,"session",null),200);
        assertThat(db.queryForObject("SELECT session_id IS NULL FROM noddsay.web_sessions WHERE token_hash=?",Boolean.class,hash(browser.cookie()))).isTrue();
    }
}
