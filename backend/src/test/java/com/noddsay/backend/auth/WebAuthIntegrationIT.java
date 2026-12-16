package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.net.*;
import java.net.http.*;
import java.nio.charset.StandardCharsets;
import java.time.Instant;
import java.util.*;
import java.util.concurrent.*;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.test.context.bean.override.mockito.MockitoBean;
import tools.jackson.databind.*;
import static org.assertj.core.api.Assertions.*;
import static org.mockito.ArgumentMatchers.*;
import static org.mockito.Mockito.*;

@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = "app.auth.requests-per-minute=10000")
class WebAuthIntegrationIT {
    static final String ORIGIN = "https://k15a206.p.ssafy.io", PASSWORD = "Web_test_password_123!";
    @LocalServerPort int port;
    @Autowired JdbcTemplate jdbc;
    @Autowired ObjectMapper mapper;
    @MockitoBean WebGoogleClient google;
    final HttpClient http = HttpClient.newHttpClient();
    final Set<String> emails = ConcurrentHashMap.newKeySet(), hashes = ConcurrentHashMap.newKeySet();
    final Map<String, GoogleIdentityClient.Identity> identities = new ConcurrentHashMap<>();
    @BeforeEach void provider() {
        when(google.clientId()).thenReturn("web-test.apps.googleusercontent.com");
        when(google.exchange(anyString(), anyString(), anyString(), anyString())).thenAnswer(call -> {
            assertThat((String)call.getArgument(2)).isEqualTo(ORIGIN + "/api/v1/web/auth/google/callback");
            assertThat((String)call.getArgument(3)).startsWith("wn_");
            var value = identities.get((String)call.getArgument(0));
            if (value == null) throw new ApiException(401, "GOOGLE_AUTH_INVALID", "invalid");
            return value;
        });
    }
    @AfterEach void clean() {
        for (String hash : hashes) jdbc.update("DELETE FROM noddsay.web_sessions WHERE token_hash = ?", hash);
        for (String email : emails) {
            jdbc.update("DELETE FROM noddsay.signup_email_verifications WHERE email=?", email);
            jdbc.update("DELETE FROM noddsay.auth_sessions WHERE user_id IN (SELECT user_id FROM noddsay.accounts WHERE email = ?)", email);
            jdbc.update("DELETE FROM noddsay.accounts WHERE email = ?", email);
        }
    }
    class Browser {
        String cookie, csrf;
        Browser() throws Exception { assertThat(get("session").statusCode()).isEqualTo(200); }
        String hash() { return AuthTokens.hash(cookie.substring(cookie.indexOf('=') + 1)); }
        HttpResponse<String> get(String path) throws Exception { return send("GET", path, null, ORIGIN, csrf); }
        HttpResponse<String> post(String path, Object body) throws Exception { return send("POST", path, body, ORIGIN, csrf); }
        HttpResponse<String> send(String method, String path, Object body, String origin, String csrfValue) throws Exception {
            var builder = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/web/auth/" + path));
            if (origin != null) builder.header("Origin", origin);
            if (csrfValue != null) builder.header("X-CSRF-Token", csrfValue);
            if (cookie != null) builder.header("Cookie", cookie);
            if (body != null) builder.header("Content-Type", "application/json");
            var result = http.send(builder.method(method, body == null ? HttpRequest.BodyPublishers.noBody() : HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(body))).build(), HttpResponse.BodyHandlers.ofString());
            for (String value : result.headers().allValues("Set-Cookie")) {
                cookie = value.split(";", 2)[0];
                if (cookie.endsWith("=")) cookie = null;
                else hashes.add(hash());
            }
            if (result.body().startsWith("{")) {
                var json = json(result);
                if (json.has("csrfToken")) csrf = json.get("csrfToken").asText();
            }
            return result;
        }
        Map<String,String> start(String purpose) throws Exception {
            var result = post("google/start", Map.of("purpose", purpose)); assertThat(result.statusCode()).isEqualTo(200);
            var query = new HashMap<String,String>();
            for (String pair : URI.create(json(result).get("authorizationUrl").asText()).getRawQuery().split("&")) {
                String[] parts = pair.split("=", 2); query.put(parts[0], URLDecoder.decode(parts[1], StandardCharsets.UTF_8));
            }
            return query;
        }
        HttpResponse<String> callback(Map<String,String> start, String code) throws Exception {
            return get("google/callback?state=" + start.get("state") + "&code=" + code);
        }
    }
    String email() { String value = "web-" + UUID.randomUUID() + "@example.com"; emails.add(value); return value; }
    String identity(String email) { String code = UUID.randomUUID().toString(); identities.put(code, new GoogleIdentityClient.Identity("sub-" + code, email)); return code; }
    JsonNode json(HttpResponse<String> result) { return mapper.readTree(result.body()); }
    void error(HttpResponse<String> result, int status, String code) { assertThat(result.statusCode()).as(result.body()).isEqualTo(status); assertThat(json(result).get("code").asText()).isEqualTo(code); }
    void callbackError(HttpResponse<String> result, String code) {
        assertThat(result.statusCode()).as(result.body()).isEqualTo(303);
        assertThat(result.headers().firstValue("Location")).contains(ORIGIN + "/auth/google/complete?error=" + code);
        assertThat(result.headers().firstValue("Cache-Control")).contains("no-store");
        assertThat(result.headers().firstValue("Referrer-Policy")).contains("no-referrer");
        assertThat(result.body()).isEmpty();
    }
    HttpResponse<String> register(Browser browser, String email) throws Exception { return browser.post("register", Map.of("email", email, "password", PASSWORD, "displayName", "웹 플레이어", "signupToken", SignupProofFixture.issue(jdbc,email))); }

    @Test void emailRegistrationRotatesCookiePersistsSessionAndPreservesBearerLogin() throws Exception {
        var browser = new Browser(); String anonymous = browser.cookie, oldCsrf = browser.csrf, email = email();
        var created = register(browser, email); assertThat(created.statusCode()).isEqualTo(201);
        assertThat(created.headers().firstValue("Set-Cookie").orElseThrow()).contains("Secure", "HttpOnly", "SameSite=Lax", "Path=/").doesNotContain("Domain=");
        assertThat(browser.cookie).isNotEqualTo(anonymous); assertThat(browser.csrf).isNotEqualTo(oldCsrf);
        assertThat(created.body()).doesNotContain("accessToken", "refreshToken", "password");
        assertThat(json(browser.get("session")).at("/user/email").asText()).isEqualTo(email);
        assertThat(created.headers().firstValue("Cache-Control")).contains("no-store");
        var request = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/auth/login"))
                .header("Content-Type", "application/json").POST(HttpRequest.BodyPublishers.ofString(mapper.writeValueAsString(Map.of("email", email, "password", PASSWORD)))).build();
        var legacy = http.send(request, HttpResponse.BodyHandlers.ofString()); assertThat(legacy.statusCode()).isEqualTo(200);
        assertThat(json(legacy).at("/user/userId")).isEqualTo(json(created).at("/user/userId"));
        assertThat(json(legacy).get("accessToken").asText()).startsWith("a_");
        assertThat(browser.post("logout", null).statusCode()).isEqualTo(204);
        assertThat(json(browser.get("session")).get("status").asText()).isEqualTo("ANONYMOUS");
        browser.cookie = anonymous;
        assertThat(json(browser.get("session")).get("status").asText()).isEqualTo("ANONYMOUS");
    }
    @Test void rejectsCsrfMissingOrForeignOriginAndDoesNotAcceptCookieOnBearerApis() throws Exception {
        var browser = new Browser(); var body = Map.of("email", email(), "password", PASSWORD, "displayName", "웹 플레이어");
        error(browser.send("POST", "register", body, "https://attacker.example", browser.csrf), 403, "WEB_REQUEST_FORBIDDEN");
        error(browser.send("POST", "register", body, null, browser.csrf), 403, "WEB_REQUEST_FORBIDDEN");
        error(browser.send("POST", "register", body, ORIGIN, "forged"), 403, "WEB_REQUEST_FORBIDDEN");
        error(browser.send("POST", "register", body, ORIGIN, null), 403, "WEB_REQUEST_FORBIDDEN");
        assertThat(browser.post("register", SignupProofFixture.verified(jdbc, body)).statusCode()).isEqualTo(201);
        var request = HttpRequest.newBuilder(URI.create("http://127.0.0.1:" + port + "/api/v1/users/me")).header("Cookie", browser.cookie).GET().build();
        assertThat(http.send(request, HttpResponse.BodyHandlers.ofString()).statusCode()).isEqualTo(401);
        error(browser.send("GET", "session", null, "https://attacker.example", null), 403, "WEB_REQUEST_FORBIDDEN");
        error(register(browser, email()), 409, "ALREADY_AUTHENTICATED");
    }
    @Test void googleNewAccountRequiresDisplayNameThenExistingSubjectLogsIn() throws Exception {
        var browser = new Browser(); String email = email(), code = identity(email); var start = browser.start("LOGIN");
        assertThat(start.get("redirect_uri")).isEqualTo(ORIGIN + "/api/v1/web/auth/google/callback");
        assertThat(start.get("code_challenge_method")).isEqualTo("S256");
        var callback = browser.callback(start, code); assertThat(callback.statusCode()).isEqualTo(303);
        assertThat(callback.headers().firstValue("Location")).contains(ORIGIN + "/auth/google/complete");
        var pending = json(browser.get("session")); assertThat(pending.get("status").asText()).isEqualTo("REGISTRATION_REQUIRED");
        assertThat(pending.get("registrationEmail").asText()).isEqualTo(email);
        callbackError(browser.callback(start, code), "GOOGLE_FLOW_EXPIRED");
        var created = browser.post("google/register", Map.of("displayName", "구글 계정")); assertThat(created.statusCode()).isEqualTo(201);
        var second = new Browser(); assertThat(second.callback(second.start("LOGIN"), code).statusCode()).isEqualTo(303);
        assertThat(json(second.get("session")).get("user")).isEqualTo(json(created).get("user"));
        var verifier = org.mockito.ArgumentCaptor.forClass(String.class);
        verify(google, times(2)).exchange(eq(code), verifier.capture(), eq(start.get("redirect_uri")), anyString());
        assertThat(GoogleAuthService.challenge(verifier.getAllValues().getFirst())).isEqualTo(start.get("code_challenge"));
    }
    @Test void callbackRequiresSameBrowserAndRejectsCancelExpiryAndSupersededStarts() throws Exception {
        var browser = new Browser(); var other = new Browser(); String code = identity(email()); var start = browser.start("LOGIN");
        callbackError(other.callback(start, code), "GOOGLE_FLOW_EXPIRED");
        var replacement = browser.start("LOGIN"); callbackError(browser.callback(start, code), "GOOGLE_FLOW_EXPIRED");
        callbackError(browser.get("google/callback?state=" + replacement.get("state") + "&error=access_denied&error_description=private-provider-detail"), "GOOGLE_LOGIN_CANCELLED");
        callbackError(browser.callback(replacement, code), "GOOGLE_FLOW_EXPIRED");
        start = browser.start("LOGIN"); jdbc.update("UPDATE noddsay.web_google_attempts SET expires_at = now() - interval '1 second' WHERE browser_hash = ?", browser.hash());
        callbackError(browser.callback(start, code), "GOOGLE_FLOW_EXPIRED"); verify(google, never()).exchange(anyString(), anyString(), anyString(), anyString());
    }
    @Test void sameEmailNeverAutoLinksAndExplicitLinkRequiresPassword() throws Exception {
        String email = email(), code = identity(email); var owner = new Browser(); register(owner, email);
        var browser = new Browser(); var start = browser.start("LOGIN");
        callbackError(browser.callback(start, code), "GOOGLE_ACCOUNT_LINK_REQUIRED");
        var snapshot = json(browser.get("session"));
        assertThat(snapshot.get("status").asText()).isEqualTo("ANONYMOUS");
        assertThat(snapshot.get("registrationEmail").isNull()).isTrue();
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.web_sessions WHERE token_hash = ? AND (pending_subject IS NOT NULL OR pending_email IS NOT NULL OR pending_purpose IS NOT NULL OR pending_expires_at IS NOT NULL)", Integer.class, browser.hash())).isZero();
        callbackError(browser.callback(start, code), "GOOGLE_FLOW_EXPIRED");
        error(browser.post("google/register", Map.of("displayName", "충돌 계정")), 401, "GOOGLE_FLOW_EXPIRED");
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.external_identities WHERE subject = ?", Integer.class, identities.get(code).subject())).isZero();
        owner.callback(owner.start("LINK"), code);
        error(owner.post("google/link", Map.of("password", "wrong_password_123!")), 403, "PASSWORD_CONFIRMATION_FAILED");
        assertThat(owner.post("google/link", Map.of("password", PASSWORD)).statusCode()).isEqualTo(200);
        error(owner.post("google/link", Map.of("password", PASSWORD)), 401, "GOOGLE_FLOW_EXPIRED");
        callbackError(owner.callback(owner.start("REAUTHENTICATE"), identity(email())), "GOOGLE_ACCOUNT_MISMATCH");
        assertThat(owner.callback(owner.start("REAUTHENTICATE"), code).statusCode()).isEqualTo(303);
        assertThat(Instant.parse(json(owner.get("session")).get("googleVerifiedAt").asText())).isAfter(Instant.now().minusSeconds(60));
    }
    @Test void revokedExpiredAndDisabledAccountsCannotKeepUsingBrowserSession() throws Exception {
        var browser = new Browser(); String email = email(); register(browser, email);
        jdbc.update("UPDATE noddsay.auth_sessions SET revoked_at = now() WHERE session_id = (SELECT session_id FROM noddsay.web_sessions WHERE token_hash = ?)", browser.hash());
        assertThat(json(browser.get("session")).get("status").asText()).isEqualTo("ANONYMOUS");
        assertThat(browser.post("login", Map.of("email", email, "password", PASSWORD)).statusCode()).isEqualTo(200);
        jdbc.update("UPDATE noddsay.accounts SET enabled = false WHERE email = ?", email);
        error(browser.get("session"), 403, "ACCOUNT_DISABLED");
    }
    @Test void lateProviderResponseCannotCompleteAnAttemptSupersededDuringNetworkExchange() throws Exception {
        var browser = new Browser(); String code = identity(email()); var start = browser.start("LOGIN");
        var entered = new CountDownLatch(1); var release = new CountDownLatch(1);
        when(google.exchange(eq(code), anyString(), anyString(), anyString())).thenAnswer(call -> {
            entered.countDown(); assertThat(release.await(10, TimeUnit.SECONDS)).isTrue(); return identities.get(code);
        });
        try (var executor = Executors.newVirtualThreadPerTaskExecutor()) {
            var late = executor.submit(() -> browser.callback(start, code));
            assertThat(entered.await(10, TimeUnit.SECONDS)).isTrue();
            try { browser.start("LOGIN"); } finally { release.countDown(); }
            callbackError(late.get(10, TimeUnit.SECONDS), "GOOGLE_FLOW_EXPIRED");
        } finally { release.countDown(); }
        assertThat(json(browser.get("session")).get("status").asText()).isEqualTo("ANONYMOUS");
    }
    @Test void unconfiguredWebGoogleDoesNotDisableEmailLogin() throws Exception {
        var browser = new Browser(); when(google.clientId()).thenThrow(new ApiException(503, "GOOGLE_WEB_NOT_CONFIGURED", "not configured"));
        error(browser.post("google/start", Map.of("purpose", "LOGIN")), 503, "GOOGLE_WEB_NOT_CONFIGURED");
        assertThat(register(browser, email()).statusCode()).isEqualTo(201);
    }
    @Test void emailCreatedAfterCallbackIsStillRejectedAtRegistration() throws Exception {
        String email = email(), code = identity(email); var browser = new Browser();
        assertThat(browser.callback(browser.start("LOGIN"), code).statusCode()).isEqualTo(303);
        assertThat(json(browser.get("session")).get("status").asText()).isEqualTo("REGISTRATION_REQUIRED");
        var owner = new Browser(); assertThat(register(owner, email).statusCode()).isEqualTo(201);
        error(browser.post("google/register", Map.of("displayName", "뒤늦은 가입")), 409, "GOOGLE_ACCOUNT_LINK_REQUIRED");
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.accounts WHERE email = ?", Integer.class, email)).isEqualTo(1);
        assertThat(jdbc.queryForObject("SELECT count(*) FROM noddsay.external_identities WHERE subject = ?", Integer.class, identities.get(code).subject())).isZero();
    }
    @Test void missingMalformedAndExpiredBrowserSessionsRedirectWithoutProviderExchange() throws Exception {
        var browser = new Browser(); String code = identity(email()); var start = browser.start("LOGIN");
        callbackError(browser.get("google/callback?code=" + code), "GOOGLE_FLOW_EXPIRED");
        callbackError(browser.get("google/callback?state=invalid&code=" + code), "GOOGLE_FLOW_EXPIRED");
        String cookie = browser.cookie;
        browser.cookie = null; callbackError(browser.callback(start, code), "GOOGLE_FLOW_EXPIRED");
        browser.cookie = "__Host-noddsay-web=invalid"; callbackError(browser.callback(start, code), "GOOGLE_FLOW_EXPIRED");
        browser.cookie = cookie;
        jdbc.update("UPDATE noddsay.web_sessions SET expires_at = now() - interval '1 second' WHERE token_hash = ?", browser.hash());
        callbackError(browser.callback(start, code), "GOOGLE_FLOW_EXPIRED");
        verify(google, never()).exchange(anyString(), anyString(), anyString(), anyString());
    }
    @Test void missingCodeConsumesAttemptAndCannotBeRetried() throws Exception {
        var browser = new Browser(); var start = browser.start("LOGIN");
        callbackError(browser.get("google/callback?state=" + start.get("state")), "GOOGLE_FLOW_EXPIRED");
        callbackError(browser.callback(start, identity(email())), "GOOGLE_FLOW_EXPIRED");
        verify(google, never()).exchange(anyString(), anyString(), anyString(), anyString());
    }
    @Test void providerErrorsRedirectWithOnlyServerCodeAndConsumeAttempt() throws Exception {
        for (String errorCode : List.of("GOOGLE_WEB_NOT_CONFIGURED", "GOOGLE_UNAVAILABLE", "GOOGLE_AUTH_INVALID", "GOOGLE_EMAIL_UNAVAILABLE")) {
            var browser = new Browser(); String code = identity(email()); var start = browser.start("LOGIN");
            when(google.exchange(eq(code), anyString(), anyString(), anyString())).thenThrow(new ApiException(503, errorCode, "private provider payload " + code));
            callbackError(browser.callback(start, code), errorCode);
            callbackError(browser.callback(start, code), "GOOGLE_FLOW_EXPIRED");
            assertThat(json(browser.get("session")).get("status").asText()).isEqualTo("ANONYMOUS");
            verify(google, times(1)).exchange(eq(code), anyString(), anyString(), anyString());
        }
    }
}
