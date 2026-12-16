package com.noddsay.backend.auth;

import java.net.URI;
import java.net.http.*;
import java.util.*;
import java.util.concurrent.*;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.jdbc.core.JdbcTemplate;
import tools.jackson.databind.*;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = "app.auth.requests-per-minute=10000")
class DesktopLaunchIntegrationIT {
    static final String ORIGIN = "https://k15a206.p.ssafy.io", VERIFIER = "a".repeat(43), OTHER = "b".repeat(43);
    @LocalServerPort int port;
    @Autowired JdbcTemplate jdbc;
    @Autowired ObjectMapper mapper;
    final HttpClient http = HttpClient.newHttpClient();
    final Set<String> emails = ConcurrentHashMap.newKeySet(), hashes = ConcurrentHashMap.newKeySet();
    class Browser {
        String cookie, csrf, userId;
        Browser(boolean authenticated) throws Exception {
            call("GET", "/web/auth/session", null);
            if (authenticated) {
                String email = "handoff-" + UUID.randomUUID() + "@example.com"; emails.add(email);
                var response = call("POST", "/web/auth/register", Map.of("email", email, "password", "Handoff_test_password_123!", "displayName", "앱 계정", "signupToken", SignupProofFixture.issue(jdbc,email)));
                assertThat(response.statusCode()).as(response.body()).isEqualTo(201); userId = json(response).at("/user/userId").asText();
            }
        }
        String hash() { return AuthTokens.hash(cookie.substring(cookie.indexOf('=') + 1)); }
        HttpResponse<String> call(String method, String path, Object body) throws Exception {
            var builder = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1" + path)).header("Origin", ORIGIN);
            if (cookie != null) builder.header("Cookie", cookie);
            if (csrf != null) builder.header("X-CSRF-Token", csrf);
            var response = send(builder, method, body);
            for (var header : response.headers().allValues("Set-Cookie")) {
                cookie = header.split(";", 2)[0]; if (cookie.endsWith("=")) cookie = null; else hashes.add(hash());
            }
            if (response.body().startsWith("{")) { var value = json(response); if (value.has("csrfToken")) csrf = value.get("csrfToken").asText(); }
            return response;
        }
        String create() throws Exception { var result = call("POST", "/web/game-launches", null); assertThat(result.statusCode()).isEqualTo(201); return json(result).get("launchId").asText(); }
        HttpResponse<String> approve(String id, String confirmation) throws Exception { return call("POST", "/web/game-launches/" + id + "/approve", Map.of("confirmationCode", confirmation)); }
    }
    HttpResponse<String> send(HttpRequest.Builder request, String method, Object body) throws Exception {
        if (body != null) request.header("Content-Type", "application/json");
        return http.send(request.method(method, body == null ? HttpRequest.BodyPublishers.noBody() : HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(body))).build(), HttpResponse.BodyHandlers.ofString());
    }
    HttpResponse<String> app(String id, String action, Object body) throws Exception {
        return send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/auth/desktop/launches/" + id + "/" + action)), "POST", body);
    }
    String bind(String id) throws Exception {
        var result = app(id, "bind", Map.of("codeChallenge", GoogleAuthService.challenge(VERIFIER))); assertThat(result.statusCode()).as(result.body()).isEqualTo(200);
        return json(result).get("confirmationCode").asText();
    }
    HttpResponse<String> exchange(String id, String verifier) throws Exception { return app(id, "exchange", Map.of("codeVerifier", verifier)); }
    JsonNode json(HttpResponse<String> result) { return mapper.readTree(result.body()); }
    void error(HttpResponse<String> result, int status, String code) { assertThat(result.statusCode()).as(result.body()).isEqualTo(status); assertThat(json(result).get("code").asText()).isEqualTo(code); }
    @AfterEach void clean() {
        for (String hash : hashes) jdbc.update("DELETE FROM noddsay.web_sessions WHERE token_hash = ?", hash);
        for (String email : emails) {
            jdbc.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?", email);
            jdbc.update("DELETE FROM noddsay.auth_sessions WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email = ?)", email);
            jdbc.update("DELETE FROM noddsay.accounts WHERE email = ?", email);
        }
    }
    @Test void webApprovalAndPkceIssueTheSameAccountOnlyToTheApp() throws Exception {
        var browser = new Browser(true);
        var created = browser.call("POST", "/web/game-launches", null); assertThat(created.statusCode()).isEqualTo(201);
        String id = json(created).get("launchId").asText();
        assertThat(json(created).get("launchUri").asText()).isEqualTo("noddsay://launch?requestId=" + id);
        assertThat(created.body()).doesNotContain("accessToken", "refreshToken", "codeVerifier");
        String code = bind(id); assertThat(code).matches("[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}");
        assertThat(json(browser.call("GET", "/web/game-launches/" + id, null)).get("confirmationCode").asText()).isEqualTo(code);
        error(exchange(id, VERIFIER), 409, "LAUNCH_APPROVAL_REQUIRED");
        assertThat(browser.approve(id, code).statusCode()).isEqualTo(200);
        var session = exchange(id, VERIFIER); assertThat(session.statusCode()).isEqualTo(200);
        assertThat(json(session).at("/user/userId").asText()).isEqualTo(browser.userId);
        assertThat(session.headers().firstValue("Cache-Control")).contains("no-store");
        var me = http.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/users/me"))
                .header("Authorization", "Bearer " + json(session).get("accessToken").asText()).GET().build(), HttpResponse.BodyHandlers.ofString());
        assertThat(me.statusCode()).isEqualTo(200); assertThat(json(me).get("userId").asText()).isEqualTo(browser.userId);
        error(exchange(id, VERIFIER), 401, "LAUNCH_INVALID");
        assertThat(json(browser.call("GET", "/web/game-launches/" + id, null)).get("status").asText()).isEqualTo("CONSUMED");
        browser.call("POST", "/web/auth/logout", null);
        var refreshed = send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/auth/refresh")), "POST", Map.of("refreshToken", json(session).get("refreshToken").asText()));
        assertThat(refreshed.statusCode()).isEqualTo(200); // Already-issued app session is independent of browser logout.
    }
    @Test void launchIdOrConfirmationAloneCannotAuthenticateAndOnlyOwnerCanApprove() throws Exception {
        var owner = new Browser(true); var stranger = new Browser(true); var anon = new Browser(false);
        error(anon.call("POST", "/web/game-launches", null), 401, "AUTHENTICATION_REQUIRED");
        String id = owner.create(), code = bind(id);
        error(stranger.approve(id, code), 401, "LAUNCH_INVALID");
        error(owner.approve(id, "0000-0000-0000"), 409, "LAUNCH_CONFIRMATION_MISMATCH");
        error(app(id, "bind", Map.of("codeChallenge", GoogleAuthService.challenge(OTHER))), 409, "LAUNCH_ALREADY_BOUND");
        assertThat(bind(id)).isEqualTo(code); // Lost bind response is retryable with the same PKCE challenge.
        owner.approve(id, code);
        error(exchange(id, OTHER), 401, "LAUNCH_PROOF_INVALID");
        assertThat(exchange(id, VERIFIER).statusCode()).isEqualTo(200);
    }
    @Test void fiveInvalidProofsExpireTheRequestAndCountersCommit() throws Exception {
        var owner = new Browser(true); String id = owner.create(); owner.approve(id, bind(id));
        for (int i = 0; i < 5; i++) error(exchange(id, OTHER), 401, "LAUNCH_PROOF_INVALID");
        error(exchange(id, VERIFIER), 401, "LAUNCH_INVALID");
        assertThat(jdbc.queryForObject("SELECT failed_proofs FROM noddsay.desktop_launches WHERE launch_id = ?", Integer.class, UUID.fromString(id))).isEqualTo(5);
    }
    @Test void logoutExpiryCancelAndNewLaunchInvalidatePendingExchange() throws Exception {
        var owner = new Browser(true); String id = owner.create(); owner.approve(id, bind(id));
        owner.call("POST", "/web/auth/logout", null); error(exchange(id, VERIFIER), 401, "LAUNCH_INVALID");
        owner = new Browser(true); id = owner.create(); owner.approve(id, bind(id));
        jdbc.update("UPDATE noddsay.desktop_launches SET expires_at = now() - interval '1 second' WHERE launch_id = ?", UUID.fromString(id));
        error(exchange(id, VERIFIER), 401, "LAUNCH_INVALID");
        id = owner.create(); owner.approve(id, bind(id));
        assertThat(owner.call("POST", "/web/game-launches/" + id + "/cancel", null).statusCode()).isEqualTo(204);
        error(exchange(id, VERIFIER), 401, "LAUNCH_INVALID");
        id = owner.create(); bind(id); owner.create(); error(exchange(id, VERIFIER), 401, "LAUNCH_INVALID");
    }
    @Test void expiredBrowserSessionAndDisabledAccountCannotIssueAppSession() throws Exception {
        var owner = new Browser(true); String id = owner.create(); owner.approve(id, bind(id));
        jdbc.update("UPDATE noddsay.web_sessions SET expires_at = now() - interval '1 second' WHERE token_hash = ?", owner.hash());
        error(exchange(id, VERIFIER), 401, "LAUNCH_INVALID");
        owner = new Browser(true); id = owner.create(); owner.approve(id, bind(id));
        jdbc.update("UPDATE noddsay.accounts SET enabled = false WHERE user_id = ?", UUID.fromString(owner.userId));
        error(exchange(id, VERIFIER), 403, "ACCOUNT_DISABLED");
    }
    @Test void concurrentExchangeIssuesExactlyOneSession() throws Exception {
        var owner = new Browser(true); String id = owner.create(); owner.approve(id, bind(id));
        try (var pool = Executors.newVirtualThreadPerTaskExecutor()) {
            var gate = new CountDownLatch(1);
            var first = pool.submit(() -> { gate.await(); return exchange(id, VERIFIER); });
            var second = pool.submit(() -> { gate.await(); return exchange(id, VERIFIER); });
            gate.countDown(); assertThat(List.of(first.get(10, TimeUnit.SECONDS).statusCode(), second.get(10, TimeUnit.SECONDS).statusCode())).containsExactlyInAnyOrder(200, 401);
        }
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.auth_sessions WHERE user_id = ?", Integer.class, UUID.fromString(owner.userId))).isEqualTo(2);
    }
    @Test void browserMutationsRequireCsrfAndForgedOwnerFieldsAreRejected() throws Exception {
        var owner = new Browser(true); String id = owner.create(); String code = bind(id);
        String csrf = owner.csrf; owner.csrf = "forged"; error(owner.approve(id, code), 403, "WEB_REQUEST_FORBIDDEN"); owner.csrf = csrf;
        error(app(id, "exchange", Map.of("codeVerifier", VERIFIER, "userId", UUID.randomUUID().toString())), 400, "MALFORMED_REQUEST");
        error(app(id, "bind", Map.of("codeChallenge", "short")), 422, "VALIDATION_FAILED");
    }
}
