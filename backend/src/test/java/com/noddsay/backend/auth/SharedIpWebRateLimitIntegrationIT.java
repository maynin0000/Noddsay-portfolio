package com.noddsay.backend.auth;

import java.net.URI;
import java.net.http.*;
import java.time.*;
import java.util.*;
import java.util.concurrent.*;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.*;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.context.annotation.*;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.security.crypto.password.PasswordEncoder;
import tools.jackson.databind.ObjectMapper;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
@Import(SharedIpWebRateLimitIntegrationIT.TimeConfiguration.class)
@Timeout(180)
class SharedIpWebRateLimitIntegrationIT {
    static final String ORIGIN = "https://k15a206.p.ssafy.io", IP = "203.0.113.50", PASSWORD = "Shared_ip_test_123!";
    @LocalServerPort int port;
    @Autowired JdbcTemplate db;
    @Autowired ObjectMapper mapper;
    @Autowired PasswordEncoder passwords;
    @Autowired TestClock clock;
    final HttpClient http = HttpClient.newBuilder().connectTimeout(Duration.ofSeconds(10)).build();
    final Set<UUID> users = ConcurrentHashMap.newKeySet();
    final Set<String> cookies = ConcurrentHashMap.newKeySet();
    String passwordHash;

    @BeforeEach void newWindow() {
        clock.now = clock.now.plusSeconds(120).truncatedTo(java.time.temporal.ChronoUnit.MINUTES);
        passwordHash = passwords.encode(PASSWORD);
    }
    @AfterEach void cleanup() {
        for (String cookie : cookies) db.update("DELETE FROM noddsay.web_sessions WHERE token_hash=?", hash(cookie));
        for (UUID id : users) {
            db.update("DELETE FROM noddsay.auth_sessions WHERE user_id=?", id);
            db.update("DELETE FROM noddsay.accounts WHERE user_id=?", id);
        }
    }
    String account() {
        UUID id = UUID.randomUUID(); users.add(id);
        String email = id + "@example.test";
        db.update("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES (?,?,?,'Shared IP')", id, email, passwordHash);
        return email;
    }
    Browser anonymous(String ip) throws Exception {
        var browser = new Browser(ip); browser.expect(browser.get("/web/auth/session"), 200); return browser;
    }

    @Test void fiftyUsersShareOneIpWithoutSharingIndividualBudgets() throws Exception {
        var browsers = new Browser[50]; var emails = new String[50]; var launches = new String[50];
        for (int i = 0; i < 50; i++) emails[i] = account();
        try (var pool = Executors.newFixedThreadPool(50)) {
            wave(pool, i -> {
                var browser = anonymous(IP); browsers[i] = browser;
                browser.expect(browser.post("/web/auth/login", Map.of("email", emails[i], "password", PASSWORD)), 200);
                var created = browser.post("/web/game-launches", Map.of()); browser.expect(created, 201);
                launches[i] = mapper.readTree(created.body()).get("launchId").asText();
            });
            // 50 simultaneous clients x 20 polling rounds: 1,000 GETs in the SAME simulated minute.
            // A controllable clock models 3-second cadence without a slow/sleep-based test.
            for (int round = 0; round < 20; round++) {
                wave(pool, i -> browsers[i].expect(browsers[i].get("/web/game-launches/" + launches[i]), 200));
                if (round < 19) clock.now = clock.now.plusSeconds(3);
            }
            wave(pool, i -> {
                browsers[i].expect(browsers[i].get("/web/auth/session"), 200);
                browsers[i].expect(browsers[i].post("/web/game-launches/" + launches[i] + "/cancel", Map.of()), 204);
            });
        }
        System.out.println("SHARED_IP_50_PASS: 50 concurrent HTTP clients, 50 real password logins, 50 launches, 1000 polls, 50 cancellations; no 429");
    }

    @Test void hundredReadsDoNotConsumeSixtyWritesAndEachSubjectIsIsolated() throws Exception {
        var first = anonymous(IP);
        for (int i = 0; i < 100; i++) first.expect(first.get("/web/auth/session"), 200);
        for (int i = 0; i < 60; i++) first.expect(first.post("/web/auth/login", Map.of()), 422);
        limited(first.post("/web/auth/login", Map.of()), "60");
        first.expect(first.get("/web/auth/session"), 200);
        var other = anonymous(IP); other.expect(other.post("/web/auth/login", Map.of()), 422);
        for (int i = 0; i < 120; i++) other.expect(other.get("/web/auth/session"), 200);
        limited(other.get("/web/auth/session"), "60");
        other.expect(other.post("/web/auth/login", Map.of()), 422);
        clock.now = clock.now.plusSeconds(60);
        first.expect(first.post("/web/auth/login", Map.of()), 422);
        other.expect(other.get("/web/auth/session"), 200);
    }

    @Test void differentBrowserSessionsOfSameAccountShareLimitsAndRetainOwnershipChecks() throws Exception {
        String email = account(); var first = anonymous(IP); var second = anonymous(IP);
        first.expect(first.post("/web/auth/login", Map.of("email", email, "password", PASSWORD)), 200);
        second.expect(second.post("/web/auth/login", Map.of("email", email, "password", PASSWORD)), 200);
        var created = first.post("/web/game-launches", Map.of()); first.expect(created, 201);
        String id = mapper.readTree(created.body()).get("launchId").asText();
        second.expect(second.get("/web/game-launches/" + id), 401); // Same account does not own another browser's launch.
        for (int i = 0; i < 119; i++) first.expect(first.get("/web/auth/session"), 200);
        limited(second.get("/web/auth/session"), "60");
        // Read exhaustion must not prevent cancellation, and account writes are shared across both sessions.
        second.expect(second.post("/web/game-launches/" + id + "/cancel", Map.of()), 204);
        for (int i = 0; i < 58; i++) first.expect(first.post("/web/game-launches/" + id + "/cancel", Map.of()), 204);
        limited(second.post("/web/game-launches", Map.of()), "60");
    }

    @Test void forgedCookiesCannotMintNewBudgetsOrUnboundedAnonymousRows() throws Exception {
        String ip = "203.0.113.51";
        for (int i = 0; i < 120; i++) {
            var browser = new Browser(ip); browser.cookie = "__Host-noddsay-web=" + AuthTokens.generate("w_");
            browser.expect(browser.get("/web/auth/session"), 200);
        }
        int before = db.queryForObject("SELECT count(*) FROM noddsay.web_sessions", Integer.class);
        var forged = new Browser(ip); forged.cookie = "__Host-noddsay-web=" + AuthTokens.generate("w_");
        limited(forged.get("/web/auth/session"), "60");
        assertThat(db.queryForObject("SELECT count(*) FROM noddsay.web_sessions", Integer.class)).isEqualTo(before);
        anonymous("203.0.113.52");
    }

    @Test void targetLoginFailuresSurviveIpSessionAndClientChanges() throws Exception {
        String email = account();
        for (int i = 0; i < 10; i++) {
            var browser = anonymous("203.0.113." + (60 + i));
            var failed = browser.post(i % 2 == 0 ? "/web/auth/login" : "/auth/login",
                    Map.of("email", "  " + email.toUpperCase(Locale.ROOT) + "  ", "password", "Wrong_password_123!"));
            browser.expect(failed, 401);
        }
        var fresh = anonymous("203.0.113.80");
        limited(fresh.post("/web/auth/login", Map.of("email", email, "password", PASSWORD)), "60");
        fresh.expect(fresh.post("/web/auth/login", Map.of("email", account(), "password", PASSWORD)), 200);
        clock.now = clock.now.plusSeconds(60);
        var retry = anonymous("203.0.113.81");
        retry.expect(retry.post("/auth/login", Map.of("email", email, "password", PASSWORD)), 200);
    }

    @Test void rateLimitIdentityPreservesDisabledAndRevokedAccountLogout() throws Exception {
        String email = account(); var browser = anonymous(IP);
        browser.expect(browser.post("/web/auth/login", Map.of("email", email, "password", PASSWORD)), 200);
        db.update("UPDATE noddsay.accounts SET enabled=false WHERE email=?", email);
        browser.expect(browser.get("/web/auth/session"), 403);
        browser.expect(browser.post("/web/auth/logout", Map.of()), 204);
        browser.expect(browser.get("/web/auth/session"), 200);
        db.update("UPDATE noddsay.accounts SET enabled=true WHERE email=?", email);
        browser.expect(browser.post("/web/auth/login", Map.of("email", email, "password", PASSWORD)), 200);
        db.update("UPDATE noddsay.auth_sessions SET revoked_at=now() WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email=?)", email);
        browser.expect(browser.post("/web/auth/logout", Map.of()), 204);
        browser.expect(browser.get("/web/auth/session"), 200);
    }

    void limited(HttpResponse<String> response, String retryAfter) {
        assertThat(response.statusCode()).as(response.body()).isEqualTo(429);
        assertThat(response.body()).contains("RATE_LIMITED");
        assertThat(response.headers().firstValue("Retry-After")).contains(retryAfter);
    }
    @FunctionalInterface interface Work { void run(int i) throws Exception; }
    void wave(ExecutorService pool, Work work) throws Exception {
        var start = new CyclicBarrier(50); var futures = new ArrayList<Future<?>>();
        for (int i = 0; i < 50; i++) {
            final int index = i;
            futures.add(pool.submit(() -> { start.await(30, TimeUnit.SECONDS); work.run(index); return null; }));
        }
        for (var future : futures) future.get(90, TimeUnit.SECONDS);
    }
    static String hash(String cookie) { return AuthTokens.hash(cookie.substring(cookie.indexOf('=') + 1)); }
    class Browser {
        final String ip; String cookie, csrf;
        Browser(String ip) { this.ip = ip; }
        HttpResponse<String> get(String path) throws Exception { return call(path, null); }
        HttpResponse<String> post(String path, Object body) throws Exception { return call(path, body); }
        HttpResponse<String> call(String path, Object body) throws Exception {
            var request = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1" + path))
                    .timeout(Duration.ofSeconds(90)).header("Origin", ORIGIN).header("X-Forwarded-For", ip);
            if (cookie != null) request.header("Cookie", cookie);
            if (csrf != null) request.header("X-CSRF-Token", csrf);
            if (body != null) request.header("Content-Type", "application/json")
                    .POST(HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(body)));
            var response = http.send(request.build(), HttpResponse.BodyHandlers.ofString());
            for (String value : response.headers().allValues("Set-Cookie")) {
                cookie = value.split(";", 2)[0]; cookies.add(cookie);
            }
            if (response.statusCode() == 200 && (path.equals("/web/auth/session") || path.equals("/web/auth/login")))
                csrf = mapper.readTree(response.body()).get("csrfToken").asText();
            return response;
        }
        void expect(HttpResponse<String> response, int status) { assertThat(response.statusCode()).as(response.body()).isEqualTo(status); }
    }
    static class TestClock extends Clock {
        volatile Instant now = Instant.parse("2026-11-06T05:00:00Z");
        public Instant instant() { return now; }
        public ZoneId getZone() { return ZoneOffset.UTC; }
        public Clock withZone(ZoneId zone) { return Clock.fixed(now, zone); }
    }
    @TestConfiguration(proxyBeanMethods = false)
    static class TimeConfiguration { @Bean @Primary TestClock sharedIpClock() { return new TestClock(); } }
}
