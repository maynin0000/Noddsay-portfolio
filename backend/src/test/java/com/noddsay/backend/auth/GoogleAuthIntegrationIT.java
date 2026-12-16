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
import org.springframework.test.context.bean.override.mockito.MockitoBean;
import tools.jackson.databind.JsonNode;
import tools.jackson.databind.ObjectMapper;
import static org.assertj.core.api.Assertions.*;
import static org.mockito.ArgumentMatchers.*;
import static org.mockito.Mockito.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = "app.auth.requests-per-minute=1000")
class GoogleAuthIntegrationIT {
    static final String PASSWORD = "Google_test_password_123!";
    static final String VERIFIER = "a".repeat(43);
    @LocalServerPort int port;
    @Autowired JdbcTemplate jdbc;
    @Autowired ObjectMapper mapper;
    @MockitoBean GoogleIdentityClient provider;
    final HttpClient http = HttpClient.newHttpClient();
    final Set<String> emails = ConcurrentHashMap.newKeySet();
    final Set<String> attempts = ConcurrentHashMap.newKeySet();
    final Set<String> subjects = ConcurrentHashMap.newKeySet();
    final Map<String, GoogleIdentityClient.Identity> identities = new ConcurrentHashMap<>();

    @BeforeEach void configureProvider() {
        when(provider.clientId()).thenReturn("test.apps.googleusercontent.com");
        when(provider.exchange(anyString(), anyString(), anyString(), anyString())).thenAnswer(invocation -> {
            assertThat((String)invocation.getArgument(1)).isEqualTo(VERIFIER);
            assertThat((String)invocation.getArgument(2)).isEqualTo("http://127.0.0.1:49152/oauth2/callback/");
            assertThat((String)invocation.getArgument(3)).startsWith("n_");
            return identities.get((String)invocation.getArgument(0));
        });
    }
    @AfterEach void cleanup() {
        for (String hash : attempts) jdbc.update("DELETE FROM noddsay.google_login_attempts WHERE token_hash = ?", hash);
        for (String sub : subjects) jdbc.update("DELETE FROM noddsay.google_registration_tickets WHERE subject = ?", sub);
        for (String email : emails) {
            jdbc.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?", email);
            jdbc.update("DELETE FROM noddsay.auth_sessions WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email = ?)", email);
            jdbc.update("DELETE FROM noddsay.teams WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email = ?)", email);
            jdbc.update("DELETE FROM noddsay.accounts WHERE email = ?", email);
        }
    }
    @Test void firstLoginNeedsDisplayNameThenUsesExistingSessionRefreshLogoutAndSubjectIdentity() throws Exception {
        String email = email(), sub = subject();
        var ticket = ticket(sub, email);
        assertThat(ticket.get("status").asText()).isEqualTo("REGISTRATION_REQUIRED");
        assertThat(ticket.get("session").isNull()).isTrue();
        assertThat(getMe(ticket.get("registrationToken").asText()).statusCode()).isEqualTo(401);
        var response = register(ticket, team()); assertThat(response.statusCode()).isEqualTo(201);
        var session = json(response); String userId = session.at("/user/userId").asText();
        assertThat(getMe(session.get("accessToken").asText()).statusCode()).isEqualTo(200);
        assertThat(jdbc.queryForObject("SELECT password_hash IS NULL FROM noddsay.accounts WHERE user_id = ?", Boolean.class, UUID.fromString(userId))).isTrue();
        assertThat(post("login", Map.of("email", email, "password", PASSWORD), null).statusCode()).isEqualTo(401);
        var changed = ticket(sub, email());
        assertThat(changed.get("status").asText()).isEqualTo("AUTHENTICATED");
        assertThat(changed.at("/session/user/userId").asText()).isEqualTo(userId);
        var refreshed = post("refresh", Map.of("refreshToken", session.get("refreshToken").asText()), null);
        assertThat(refreshed.statusCode()).isEqualTo(200);
        assertThat(post("logout", Map.of("refreshToken", json(refreshed).get("refreshToken").asText()), null).statusCode()).isEqualTo(204);
        assertThat(getMe(json(refreshed).get("accessToken").asText()).statusCode()).isEqualTo(401);
        assertError(register(ticket, team()), 401, "GOOGLE_FLOW_EXPIRED");
    }
    @Test void googleLocalRegistrationDoesNotRequireATeam() throws Exception {
        String email = email(), sub = subject();
        var pending = ticket(sub, email);
        var response = post("google/register", Map.of("registrationToken", pending.get("registrationToken").asText(), "displayName", "구글 플레이어"), null);
        assertThat(response.statusCode()).isEqualTo(201);
        var session = json(response);
        assertThat(session.get("user").has("teamId")).isFalse();
        assertThat(session.at("/user/displayName").asText()).isEqualTo("구글 플레이어");
        assertThat(getMe(session.get("accessToken").asText()).statusCode()).isEqualTo(200);
        assertThat(ticket(sub, email).get("status").asText()).isEqualTo("AUTHENTICATED");
        assertThat(post("login", Map.of("email", email, "password", PASSWORD), null).statusCode()).isEqualTo(401);
    }
    @Test void neverAutoLinksEmailAndRequiresExistingPasswordBeforeExplicitBinding() throws Exception {
        String email = email(), sub = subject(), originalTeam = team();
        assertThat(post("register", SignupProofFixture.verified(jdbc, Map.of("email", email, "password", PASSWORD, "teamName", originalTeam)), null).statusCode()).isEqualTo(201);
        var ticket = ticket(sub, email);
        assertError(register(ticket, team()), 409, "GOOGLE_ACCOUNT_LINK_REQUIRED");
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.external_identities WHERE subject = ?", Integer.class, sub)).isZero();
        var session = json(post("login", Map.of("email", email, "password", PASSWORD), null));
        var body = Map.of("registrationToken", ticket.get("registrationToken").asText(), "password", PASSWORD);
        assertThat(post("google/link", body, null).statusCode()).isEqualTo(401);
        assertError(post("google/link", Map.of("registrationToken", body.get("registrationToken"), "password", "wrong_password_123!"), session.get("accessToken").asText()), 403, "PASSWORD_CONFIRMATION_FAILED");
        assertThat(post("google/link", body, session.get("accessToken").asText()).statusCode()).isEqualTo(200);
        var again = ticket(sub, email);
        assertThat(again.at("/session/user/displayName").asText()).isEqualTo(originalTeam);
        assertThat(again.at("/session/user/userId").asText()).isEqualTo(session.at("/user/userId").asText());
        assertThat(post("login", Map.of("email", email, "password", PASSWORD), null).statusCode()).isEqualTo(200);
    }
    @Test void invalidDisplayNameDoesNotConsumeRegistrationTicket() throws Exception {
        String original = email(), team = team();
        post("register", SignupProofFixture.verified(jdbc, Map.of("email", original, "password", PASSWORD, "teamName", team)), null);
        String email = email(); var ticket = ticket(subject(), email);
        assertError(register(ticket, "x"), 422, "VALIDATION_FAILED");
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.accounts WHERE email = ?", Integer.class, email)).isZero();
        assertThat(register(ticket, team).statusCode()).isEqualTo(201);
    }
    @Test void rejectsBadRedirectStatePkceAndReplayedOrExpiredAttempts() throws Exception {
        for (String uri : List.of("https://evil.example/callback", "http://127.0.0.1.evil.example:49152/oauth2/callback/", "http://127.0.0.1:80/oauth2/callback/"))
            assertThat(post("google/start", Map.of("redirectUri", uri, "codeChallenge", GoogleAuthService.challenge(VERIFIER)), null).statusCode()).isEqualTo(422);
        String code = code(subject(), email()); var start = start();
        var body = exchangeBody(start, code);
        body.put("state", "s_" + "x".repeat(43)); assertError(post("google/exchange", body, null), 401, "GOOGLE_FLOW_EXPIRED");
        body.put("state", start.get("state").asText()); body.put("codeVerifier", "b".repeat(43));
        assertError(post("google/exchange", body, null), 401, "GOOGLE_FLOW_EXPIRED");
        body.put("codeVerifier", VERIFIER); assertThat(post("google/exchange", body, null).statusCode()).isEqualTo(200);
        assertError(post("google/exchange", body, null), 401, "GOOGLE_FLOW_EXPIRED");
        var expired = start();
        jdbc.update("UPDATE noddsay.google_login_attempts SET expires_at = now() - interval '1 minute' WHERE token_hash = ?", AuthTokens.hash(expired.get("attemptToken").asText()));
        assertError(post("google/exchange", exchangeBody(expired, code), null), 401, "GOOGLE_FLOW_EXPIRED");
        verify(provider, times(1)).exchange(anyString(), anyString(), anyString(), anyString());
    }
    @Test void concurrentTicketsCannotCreateTwoAccountsAndDisabledUsersCannotLogin() throws Exception {
        String sub = subject(), email = email(); var one = ticket(sub, email); var two = ticket(sub, email);
        try (var executor = Executors.newVirtualThreadPerTaskExecutor()) {
            var first = executor.submit(() -> register(one, team())); var second = executor.submit(() -> register(two, team()));
            assertThat(List.of(first.get().statusCode(), second.get().statusCode())).containsExactlyInAnyOrder(201, 409);
        }
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.external_identities WHERE subject = ?", Integer.class, sub)).isEqualTo(1);
        jdbc.update("UPDATE noddsay.accounts SET enabled = false WHERE email = ?", email);
        var start = start(); assertError(post("google/exchange", exchangeBody(start, code(sub, email)), null), 403, "ACCOUNT_DISABLED");
    }
    @Test void expiredRegistrationAndProviderFailuresCannotBeReplayed() throws Exception {
        var ticket = ticket(subject(), email());
        jdbc.update("UPDATE noddsay.google_registration_tickets SET expires_at = now() - interval '1 minute' WHERE token_hash = ?", AuthTokens.hash(ticket.get("registrationToken").asText()));
        assertError(register(ticket, team()), 401, "GOOGLE_FLOW_EXPIRED");
        var start = start(); var body = exchangeBody(start, "provider-error");
        when(provider.exchange(eq("provider-error"), anyString(), anyString(), anyString())).thenThrow(new com.noddsay.backend.common.ApiException(503, "GOOGLE_UNAVAILABLE", "unavailable"));
        assertError(post("google/exchange", body, null), 503, "GOOGLE_UNAVAILABLE");
        assertError(post("google/exchange", body, null), 401, "GOOGLE_FLOW_EXPIRED");
    }

    JsonNode start() throws Exception {
        var response = post("google/start", Map.of("redirectUri", "http://127.0.0.1:49152/oauth2/callback/", "codeChallenge", GoogleAuthService.challenge(VERIFIER)), null);
        assertThat(response.statusCode()).isEqualTo(200); var value = json(response);
        attempts.add(AuthTokens.hash(value.get("attemptToken").asText()));
        assertThat(value.get("authorizationUrl").asText()).contains("code_challenge_method=S256", "nonce=", "scope=openid%20email").doesNotContain(value.get("attemptToken").asText());
        return value;
    }
    JsonNode ticket(String sub, String email) throws Exception {
        var response = post("google/exchange", exchangeBody(start(), code(sub, email)), null);
        assertThat(response.statusCode()).isEqualTo(200); return json(response);
    }
    Map<String, String> exchangeBody(JsonNode start, String code) {
        return new HashMap<>(Map.of("attemptToken", start.get("attemptToken").asText(), "state", start.get("state").asText(), "code", code, "codeVerifier", VERIFIER));
    }
    String code(String sub, String email) { String code = UUID.randomUUID().toString(); identities.put(code, new GoogleIdentityClient.Identity(sub, email)); return code; }
    HttpResponse<String> register(JsonNode ticket, String team) throws Exception { return post("google/register", Map.of("registrationToken", ticket.get("registrationToken").asText(), "teamName", team), null); }
    HttpResponse<String> post(String path, Object body, String token) throws Exception {
        var builder = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/auth/" + path)).header("Content-Type", "application/json");
        if (token != null) builder.header("Authorization", "Bearer " + token);
        return http.send(builder.POST(HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(body))).build(), HttpResponse.BodyHandlers.ofString());
    }
    HttpResponse<String> getMe(String token) throws Exception { return http.send(HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/users/me")).header("Authorization", "Bearer " + token).build(), HttpResponse.BodyHandlers.ofString()); }
    JsonNode json(HttpResponse<String> response) { return mapper.readTree(response.body()); }
    void assertError(HttpResponse<String> response, int status, String code) { assertThat(response.statusCode()).as(response.body()).isEqualTo(status); assertThat(json(response).get("code").asText()).isEqualTo(code); }
    String email() { String email = "google-it-" + UUID.randomUUID() + "@example.com"; emails.add(email); return email; }
    String subject() { String sub = "test-" + UUID.randomUUID(); subjects.add(sub); return sub; }
    String team() { return "G" + UUID.randomUUID().toString().substring(0, 8); }
}
