package com.noddsay.backend.auth;

import java.net.URI;
import java.net.http.*;
import java.util.*;
import java.util.concurrent.*;
import org.junit.jupiter.api.AfterEach;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.security.crypto.password.PasswordEncoder;
import tools.jackson.databind.JsonNode;
import tools.jackson.databind.ObjectMapper;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT,
        properties = "app.auth.requests-per-minute=1000")
class AuthIntegrationIT {
    private static final String PASSWORD = "Auth_test_password_123!";
    @LocalServerPort int port;
    @Autowired JdbcTemplate jdbc;
    @Autowired ObjectMapper mapper;
    @Autowired PasswordEncoder passwords;
    private final HttpClient client = HttpClient.newHttpClient();
    private final Set<String> emails = ConcurrentHashMap.newKeySet();

    @AfterEach
    void cleanOnlyThisTestsAccounts() {
        for (String email : emails) {
            jdbc.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?", email);
            jdbc.update("DELETE FROM noddsay.auth_sessions WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email = ?)", email);
            jdbc.update("DELETE FROM noddsay.teams WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email = ?)", email);
            jdbc.update("DELETE FROM noddsay.accounts WHERE email = ?", email);
        }
    }

    @Test
    void registrationNormalizesIdentityAndLoginDoesNotLeakSecrets() throws Exception {
        String email = email();
        String team = team();
        var registered = postVerified(Map.of("email", "  " + email.toUpperCase(Locale.ROOT) + "  ",
                "password", PASSWORD, "teamName", " " + team + " "));
        assertThat(registered.statusCode()).isEqualTo(201);
        var user = json(registered);
        assertThat(user.get("email").asText()).isEqualTo(email);
        assertThat(user.get("displayName").asText()).isEqualTo(team);
        assertThat(registered.body()).doesNotContain("password", "Token");
        String stored = jdbc.queryForObject("SELECT password_hash FROM noddsay.accounts WHERE email = ?", String.class, email);
        assertThat(stored).startsWith("{pbkdf2-sha256-600k}").isNotEqualTo(PASSWORD);
        assertThat(passwords.matches(PASSWORD, stored)).isTrue();
        var session = login(email);
        assertThat(session.get("tokenType").asText()).isEqualTo("Bearer");
        var me = get("/api/v1/users/me", access(session));
        assertThat(me.statusCode()).isEqualTo(200);
        assertThat(json(me)).isEqualTo(user);
        assertThat(me.headers().firstValue("Set-Cookie")).isEmpty();
        assertThat(me.headers().firstValue("Cache-Control").orElseThrow()).contains("no-store");
        var hashes = jdbc.queryForList("SELECT token_hash FROM noddsay.access_tokens WHERE session_id IN (SELECT session_id FROM noddsay.auth_sessions WHERE user_id = ?)",
                String.class, UUID.fromString(user.get("userId").asText()));
        assertThat(hashes).containsExactly(AuthTokens.hash(access(session)));
        assertThat(hashes).doesNotContain(access(session));
        String refreshHash = jdbc.queryForObject("SELECT token_hash FROM noddsay.refresh_tokens WHERE token_hash = ?",
                String.class, AuthTokens.hash(refresh(session)));
        assertThat(refreshHash).isNotEqualTo(refresh(session));
    }

    @Test
    void emailIsUniqueButLegacyDisplayNameAliasCanBeShared() throws Exception {
        String email = email();
        String team = team();
        register(email, team, PASSWORD);
        error(postVerified(Map.of("email", email.toUpperCase(Locale.ROOT), "password", PASSWORD, "teamName", team())),
                409, "EMAIL_ALREADY_EXISTS");
        String rejectedEmail = email();
        assertThat(postVerified(Map.of("email", rejectedEmail, "password", PASSWORD, "teamName", team.toUpperCase(Locale.ROOT))).statusCode()).isEqualTo(201);
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.accounts WHERE email = ?", Integer.class, rejectedEmail)).isEqualTo(1);
    }

    @Test
    void concurrentRegistrationsEnforceUniqueEmailButAllowSharedNames() throws Exception {
        String email = email();
        String proof = SignupProofFixture.issue(jdbc, email);
        var sameEmail = race(() -> post("register", Map.of("signupToken", proof, "email", email, "password", PASSWORD, "teamName", team())),
                () -> post("register", Map.of("signupToken", proof, "email", email, "password", PASSWORD, "teamName", team())));
        assertThat(sameEmail).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(201, 422);
        String sharedTeam = team();
        String left = email();
        String right = email();
        var sameTeam = race(() -> postVerified(Map.of("email", left, "password", PASSWORD, "teamName", sharedTeam)),
                () -> postVerified(Map.of("email", right, "password", PASSWORD, "teamName", sharedTeam.toUpperCase(Locale.ROOT))));
        assertThat(sameTeam).extracting(HttpResponse::statusCode).containsExactly(201, 201);
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.accounts WHERE email IN (?, ?)", Integer.class, left, right)).isEqualTo(2);
    }

    @Test
    void unicodePasswordUsesCodePointsAndNeverTruncatesOrTrims() throws Exception {
        String email = email();
        String password = "한😀".repeat(63) + "ab"; // 128 code points, well beyond bcrypt's 72-byte boundary.
        String name = "가" + UUID.randomUUID().toString().substring(0, 8);
        String decomposed = java.text.Normalizer.normalize(name, java.text.Normalizer.Form.NFD);
        register(email, decomposed, password);
        assertThat(post("login", Map.of("email", email, "password", password)).statusCode()).isEqualTo(200);
        error(post("login", Map.of("email", email, "password", password.substring(0, password.length() - 1) + "c")),
                401, "INVALID_CREDENTIALS");
        error(post("register", Map.of("email", email(), "teamName", team(), "password", password + "x")), 422, "VALIDATION_FAILED");
        String spacedEmail = email();
        register(spacedEmail, team(), "  " + PASSWORD + "  ");
        error(post("login", Map.of("email", spacedEmail, "password", PASSWORD)), 401, "INVALID_CREDENTIALS");
        assertThat(post("login", Map.of("email", spacedEmail, "password", "  " + PASSWORD + "  ")).statusCode()).isEqualTo(200);
    }

    @Test
    void rejectsMalformedUnknownAndWronglyTypedFieldsWithoutEchoingCredentials() throws Exception {
        error(postRaw("register", "{broken"), 400, "MALFORMED_REQUEST");
        error(postRaw("register", "null"), 400, "MALFORMED_REQUEST");
        error(postRaw("login", "{\"email\":\"a@example.com\",\"email\":\"b@example.com\"}"), 400, "MALFORMED_REQUEST");
        error(postRaw("login", "{} {}"), 400, "MALFORMED_REQUEST");
        error(postRaw("register", "{\"email\":\"test@example.com\",\"password\":\"" + PASSWORD + "\",\"teamName\":\"ValidTeam\",\"role\":\"ADMIN\"}"),
                400, "MALFORMED_REQUEST");
        error(postRaw("login", "{\"email\":\"test@example.com\",\"password\":12345678901234}"), 400, "MALFORMED_REQUEST");
        error(post("register", Map.of("email", "bad", "password", PASSWORD, "teamName", team())), 422, "VALIDATION_FAILED");
        error(post("register", Map.of("email", email(), "password", "short", "teamName", team())), 422, "VALIDATION_FAILED");
        error(post("register", Map.of("email", email(), "password", PASSWORD, "teamName", "bad name")), 422, "VALIDATION_FAILED");
        error(post("login", Map.of()), 422, "VALIDATION_FAILED");
        error(post("refresh", Map.of("refreshToken", "short")), 422, "VALIDATION_FAILED");
        error(post("register", Map.of("email", email(), "password", "x".repeat(17000), "teamName", team())), 413, "PAYLOAD_TOO_LARGE");
    }

    @Test
    void unsupportedContentTypeReturnsTheCommonError() throws Exception {
        var response = client.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/auth/login"))
                .header("Content-Type", "text/plain").POST(HttpRequest.BodyPublishers.ofString("{}"))
                .build(), HttpResponse.BodyHandlers.ofString());
        error(response, 415, "UNSUPPORTED_MEDIA_TYPE");
    }

    @Test
    void wrongPasswordAndUnknownEmailHaveTheSamePublicError() throws Exception {
        String email = email();
        register(email, team(), PASSWORD);
        var wrong = error(post("login", Map.of("email", email, "password", "Wrong_password_123!")), 401, "INVALID_CREDENTIALS");
        var absent = error(post("login", Map.of("email", email(), "password", PASSWORD)), 401, "INVALID_CREDENTIALS");
        assertThat(wrong.get("message")).isEqualTo(absent.get("message"));
    }

    @Test
    void refreshReplayCommitsFamilyRevocationAndLeavesOtherLoginIntact() throws Exception {
        String email = email();
        register(email, team(), PASSWORD);
        var first = login(email);
        var other = login(email);
        var rotatedResponse = post("refresh", Map.of("refreshToken", refresh(first)));
        assertThat(rotatedResponse.statusCode()).isEqualTo(200);
        var rotated = json(rotatedResponse);
        assertThat(refresh(rotated)).isNotEqualTo(refresh(first));
        assertThat(access(rotated)).isNotEqualTo(access(first));
        assertThat(rotated.get("refreshTokenExpiresAt")).isEqualTo(first.get("refreshTokenExpiresAt"));
        assertThat(get("/api/v1/users/me", access(rotated)).statusCode()).isEqualTo(200);
        error(post("refresh", Map.of("refreshToken", refresh(first))), 401, "REFRESH_TOKEN_INVALID");
        error(get("/api/v1/users/me", access(rotated)), 401, "AUTHENTICATION_REQUIRED");
        error(get("/api/v1/users/me", access(first)), 401, "AUTHENTICATION_REQUIRED");
        error(post("refresh", Map.of("refreshToken", refresh(rotated))), 401, "REFRESH_TOKEN_INVALID");
        assertThat(get("/api/v1/users/me", access(other)).statusCode()).isEqualTo(200);
    }

    @Test
    void concurrentRefreshIssuesAtMostOnceAndReplayRevokesTheWinner() throws Exception {
        String email = email();
        register(email, team(), PASSWORD);
        var original = login(email);
        var responses = race(() -> post("refresh", Map.of("refreshToken", refresh(original))),
                () -> post("refresh", Map.of("refreshToken", refresh(original))));
        assertThat(responses).extracting(HttpResponse::statusCode).containsExactlyInAnyOrder(200, 401);
        var winner = json(responses.stream().filter(r -> r.statusCode() == 200).findFirst().orElseThrow());
        error(get("/api/v1/users/me", access(winner)), 401, "AUTHENTICATION_REQUIRED");
        error(post("refresh", Map.of("refreshToken", refresh(winner))), 401, "REFRESH_TOKEN_INVALID");
    }

    @Test
    void logoutIsIdempotentAndCannotInvalidateAnotherLogin() throws Exception {
        String email = email();
        register(email, team(), PASSWORD);
        var first = login(email);
        var other = login(email);
        for (int i = 0; i < 2; i++) {
            var response = post("logout", Map.of("refreshToken", refresh(first)));
            assertThat(response.statusCode()).isEqualTo(204);
            assertThat(response.body()).isEmpty();
        }
        assertThat(post("logout", Map.of("refreshToken", "unknown".repeat(8))).statusCode()).isEqualTo(204);
        error(get("/api/v1/users/me", access(first)), 401, "AUTHENTICATION_REQUIRED");
        error(post("refresh", Map.of("refreshToken", refresh(first))), 401, "REFRESH_TOKEN_INVALID");
        assertThat(get("/api/v1/users/me", access(other)).statusCode()).isEqualTo(200);
    }

    @Test
    void refreshRacingLogoutNeverLeavesAUsableSession() throws Exception {
        String email = email();
        register(email, team(), PASSWORD);
        var original = login(email);
        var responses = race(() -> post("refresh", Map.of("refreshToken", refresh(original))),
                () -> post("logout", Map.of("refreshToken", refresh(original))));
        assertThat(responses.get(1).statusCode()).isEqualTo(204);
        assertThat(responses.getFirst().statusCode()).isIn(200, 401);
        if (responses.getFirst().statusCode() == 200) {
            error(get("/api/v1/users/me", access(json(responses.getFirst()))), 401, "AUTHENTICATION_REQUIRED");
        }
        error(get("/api/v1/users/me", access(original)), 401, "AUTHENTICATION_REQUIRED");
    }

    @Test
    void expiryForgedTokensAndDisabledAccountsAreRejected() throws Exception {
        String email = email();
        register(email, team(), PASSWORD);
        var session = login(email);
        error(get("/api/v1/users/me", null), 401, "AUTHENTICATION_REQUIRED");
        error(get("/api/v1/users/me", AuthTokens.generate("a_")), 401, "AUTHENTICATION_REQUIRED");
        error(get("/api/v1/users/me", refresh(session)), 401, "AUTHENTICATION_REQUIRED");
        jdbc.update("UPDATE noddsay.access_tokens SET expires_at = now() - interval '1 second' WHERE token_hash = ?", AuthTokens.hash(access(session)));
        error(get("/api/v1/users/me", access(session)), 401, "ACCESS_TOKEN_EXPIRED");
        var rotated = json(post("refresh", Map.of("refreshToken", refresh(session))));
        jdbc.update("UPDATE noddsay.accounts SET enabled = false WHERE email = ?", email);
        error(get("/api/v1/users/me", access(rotated)), 403, "ACCOUNT_DISABLED");
        error(post("login", Map.of("email", email, "password", PASSWORD)), 403, "ACCOUNT_DISABLED");
        error(post("refresh", Map.of("refreshToken", refresh(rotated))), 403, "ACCOUNT_DISABLED");
        jdbc.update("UPDATE noddsay.accounts SET enabled = true WHERE email = ?", email);
        error(get("/api/v1/users/me", access(rotated)), 401, "AUTHENTICATION_REQUIRED");
        var expiredSession = login(email);
        jdbc.update("UPDATE noddsay.auth_sessions SET created_at = now() - interval '8 days', expires_at = now() - interval '1 day' WHERE session_id = (SELECT session_id FROM noddsay.refresh_tokens WHERE token_hash = ?)",
                AuthTokens.hash(refresh(expiredSession)));
        error(post("refresh", Map.of("refreshToken", refresh(expiredSession))), 401, "REFRESH_TOKEN_INVALID");
        error(get("/api/v1/users/me", access(expiredSession)), 401, "AUTHENTICATION_REQUIRED");
    }

    @Test
    void userIdentityIsDerivedFromBearerAndUnimplementedRoutesRemainClosed() throws Exception {
        String left = email();
        String right = email();
        var leftUser = register(left, team(), PASSWORD);
        var rightUser = register(right, team(), PASSWORD);
        var leftSession = login(left);
        var rightSession = login(right);
        assertThat(json(get("/api/v1/users/me?userId=" + rightUser.get("userId").asText(), access(leftSession))))
                .isEqualTo(leftUser);
        assertThat(json(get("/api/v1/users/me", access(rightSession)))).isEqualTo(rightUser);
        error(get("/api/v1/rooms/current", access(leftSession)), 410, "FEATURE_RETIRED");
        for (String path : new String[]{"/actuator/env", "/actuator/configprops"}) {
            error(get(path, access(leftSession)), 403, "ACCESS_DENIED");
        }
    }

    @Test
    void localAccountUsesDisplayNameWithoutTeamAndPreservesTokenLifecycle() throws Exception {
        String email = email();
        var registered = postVerified(Map.of("email", email, "password", PASSWORD, "displayName", "  로컬 플레이어  "));
        assertThat(registered.statusCode()).isEqualTo(201);
        assertThat(json(registered).get("displayName").asText()).isEqualTo("로컬 플레이어");
        assertThat(json(registered).has("teamId")).isFalse();
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.teams WHERE user_id = ?", Integer.class,
                UUID.fromString(json(registered).get("userId").asText()))).isZero();
        assertThat(postVerified(Map.of("email", email(), "password", PASSWORD, "displayName", "로컬 플레이어")).statusCode()).isEqualTo(201);
        var session = login(email);
        assertThat(json(get("/api/v1/users/me", access(session))).get("displayName").asText()).isEqualTo("로컬 플레이어");
        var refreshed = post("refresh", Map.of("refreshToken", refresh(session)));
        assertThat(refreshed.statusCode()).isEqualTo(200);
        assertThat(post("logout", Map.of("refreshToken", refresh(json(refreshed)))).statusCode()).isEqualTo(204);
        error(get("/api/v1/users/me", access(json(refreshed))), 401, "AUTHENTICATION_REQUIRED");
        for (String invalid : List.of("a", "a".repeat(41), "bad\nname", "bad\u200Bname"))
            error(post("register", Map.of("email", email(), "password", PASSWORD, "displayName", invalid)), 422, "VALIDATION_FAILED");
        error(post("register", Map.of("email", email(), "password", PASSWORD, "displayName", "새이름", "teamName", "다른이름")), 422, "VALIDATION_FAILED");
    }

    private String email() {
        String value = "auth-it-" + UUID.randomUUID() + "@example.com";
        emails.add(value);
        return value;
    }
    private String team() { return "t" + UUID.randomUUID().toString().replace("-", "").substring(0, 9); }
    private String access(JsonNode session) { return session.get("accessToken").asText(); }
    private String refresh(JsonNode session) { return session.get("refreshToken").asText(); }
    private JsonNode json(HttpResponse<String> response) { return mapper.readTree(response.body()); }
    private HttpResponse<String> postVerified(Map<String,String> body) throws Exception {
        return post("register", SignupProofFixture.verified(jdbc, body));
    }
    private JsonNode register(String email, String team, String password) throws Exception {
        var response = postVerified(Map.of("email", email, "teamName", team, "password", password));
        assertThat(response.statusCode()).isEqualTo(201);
        return json(response);
    }
    private JsonNode login(String email) throws Exception {
        var response = post("login", Map.of("email", email, "password", PASSWORD));
        assertThat(response.statusCode()).isEqualTo(200);
        return json(response);
    }
    private HttpResponse<String> post(String action, Object body) throws Exception { return postRaw(action, mapper.writeValueAsString(body)); }
    private HttpResponse<String> postRaw(String action, String body) throws Exception {
        return client.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/auth/" + action))
                .header("Content-Type", "application/json").header("Authorization", "Bearer stale-access-token")
                .POST(HttpRequest.BodyPublishers.ofString(body)).build(), HttpResponse.BodyHandlers.ofString());
    }
    private HttpResponse<String> get(String path, String token) throws Exception {
        var builder = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + path)).GET();
        if (token != null) builder.header("Authorization", "Bearer " + token);
        return client.send(builder.build(), HttpResponse.BodyHandlers.ofString());
    }
    private JsonNode error(HttpResponse<String> response, int status, String code) {
        assertThat(response.statusCode()).isEqualTo(status);
        var body = json(response);
        assertThat(body.get("code").asText()).isEqualTo(code);
        assertThat(body.get("requestId").asText()).isEqualTo(response.headers().firstValue("X-Request-Id").orElseThrow());
        assertThat(body.get("details").isArray()).isTrue();
        assertThat(response.body()).doesNotContain(PASSWORD, "password_hash", "SELECT ", "Jdbc", "Exception");
        return body;
    }
    private List<HttpResponse<String>> race(Callable<HttpResponse<String>> left, Callable<HttpResponse<String>> right) throws Exception {
        var start = new CountDownLatch(1);
        try (var executor = Executors.newVirtualThreadPerTaskExecutor()) {
            var first = executor.submit(() -> { start.await(); return left.call(); });
            var second = executor.submit(() -> { start.await(); return right.call(); });
            start.countDown();
            return List.of(first.get(20, TimeUnit.SECONDS), second.get(20, TimeUnit.SECONDS));
        }
    }
}
