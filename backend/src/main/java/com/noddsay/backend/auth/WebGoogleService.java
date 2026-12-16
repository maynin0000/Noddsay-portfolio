package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import jakarta.servlet.http.*;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.sql.Timestamp;
import java.time.*;
import java.util.*;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Service;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;

@Service
class WebGoogleService {
    record StartRequest(String purpose) {}
    record StartResponse(String authorizationUrl, Instant expiresAt) {}
    record RegisterRequest(String displayName) {}
    record LinkRequest(String password) { @Override public String toString() { return "LinkRequest[redacted]"; } }
    private record Attempt(String purpose, String nonce, String verifier, Instant expiry, long generation) {}
    private final JdbcTemplate jdbc;
    private final WebSessionService sessions;
    private final WebAuthPolicy policy;
    private final WebGoogleClient google;
    private final GoogleAuthService identities;
    private final AuthService auth;
    private final AuthRepository accounts;
    private final Clock clock;
    private final TransactionTemplate transactions;
    WebGoogleService(JdbcTemplate jdbc, WebSessionService sessions, WebAuthPolicy policy, WebGoogleClient google,
            GoogleAuthService identities, AuthService auth, AuthRepository accounts, Clock clock, PlatformTransactionManager manager) {
        this.jdbc = jdbc; this.sessions = sessions; this.policy = policy; this.google = google; this.identities = identities;
        this.auth = auth; this.accounts = accounts; this.clock = clock; transactions = new TransactionTemplate(manager);
    }
    StartResponse start(HttpServletRequest request, StartRequest body) {
        String clientId = google.clientId();
        if (body.purpose() == null || !Set.of("LOGIN", "LINK", "REAUTHENTICATE").contains(body.purpose())) throw AuthInput.invalid("purpose", "LOGIN, LINK, REAUTHENTICATE 중 하나를 선택해주세요.");
        String state = AuthTokens.generate("ws_"), nonce = AuthTokens.generate("wn_"), verifier = AuthTokens.generate("");
        Instant expiry = clock.instant().plusSeconds(300);
        transactions.executeWithoutResult(tx -> {
            var context = sessions.lock(sessions.context(request));
            if (body.purpose().equals("LOGIN")) WebSessionService.requireAnonymous(context);
            else sessions.principal(context, true);
            // A second start supersedes an older attempt in this browser.
            jdbc.update("DELETE FROM noddsay.web_google_attempts WHERE browser_hash = ? OR expires_at <= ?", context.hash(), Timestamp.from(clock.instant()));
            jdbc.update("UPDATE noddsay.web_sessions SET oauth_generation = oauth_generation + 1 WHERE token_hash = ?", context.hash());
            jdbc.update("INSERT INTO noddsay.web_google_attempts (state_hash, browser_hash, purpose, nonce, code_verifier, expires_at, generation) VALUES (?, ?, ?, ?, ?, ?, ?)",
                    AuthTokens.hash(state), context.hash(), body.purpose(), nonce, verifier, Timestamp.from(expiry), context.generation() + 1);
            clearPending(context);
        });
        String url = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&scope=openid%20email&client_id=" + encode(clientId)
                + "&redirect_uri=" + encode(policy.callback()) + "&state=" + encode(state) + "&nonce=" + encode(nonce)
                + "&code_challenge_method=S256&code_challenge=" + GoogleAuthService.challenge(verifier)
                + "&prompt=select_account";
        return new StartResponse(url, expiry);
    }
    void callback(HttpServletRequest request, HttpServletResponse response, String state, String code, String error) {
        if (state == null || !state.matches("ws_[A-Za-z0-9_-]{43}")) throw expired();
        var original = sessions.context(request);
        // Commit consumption before contacting Google; ambiguous failures require a new attempt.
        Attempt attempt = transactions.execute(tx -> {
            var context = sessions.lock(original);
            var rows = jdbc.query("SELECT * FROM noddsay.web_google_attempts WHERE state_hash = ? AND browser_hash = ? FOR UPDATE",
                    (r, i) -> new Attempt(r.getString("purpose"), r.getString("nonce"), r.getString("code_verifier"), r.getTimestamp("expires_at").toInstant(), r.getLong("generation")),
                    AuthTokens.hash(state), context.hash());
            if (rows.isEmpty() || !clock.instant().isBefore(rows.getFirst().expiry())) throw expired();
            jdbc.update("DELETE FROM noddsay.web_google_attempts WHERE state_hash = ?", AuthTokens.hash(state));
            return rows.getFirst();
        });
        if (error != null) throw new ApiException(400, "GOOGLE_LOGIN_CANCELLED", "Google 인증을 취소했습니다. 다시 시작해주세요.");
        if (code == null || code.isBlank() || code.length() > 4096) throw expired();
        var identity = google.exchange(code, attempt.verifier(), policy.callback(), attempt.nonce());
        transactions.executeWithoutResult(tx -> {
            var context = sessions.lock(original);
            if (context.generation() != attempt.generation() || !clock.instant().isBefore(attempt.expiry())) throw expired();
            identities.lockSubject(identity.subject());
            var userId = identities.userId(identity.subject());
            switch (attempt.purpose()) {
                case "LOGIN" -> {
                    WebSessionService.requireAnonymous(context);
                    if (userId.isPresent()) sessions.establish(context, auth.createSession(userId.get()), response, clock.instant());
                    else {
                        // Check only after Google verification; an email match never authorizes login/linking.
                        if (accounts.accountByEmail(identity.email()).isPresent()) throw linkRequired();
                        pending(context, identity, "LOGIN");
                    }
                }
                case "LINK" -> {
                    sessions.principal(context, true);
                    if (userId.isPresent()) throw new ApiException(409, "GOOGLE_IDENTITY_ALREADY_LINKED", "이미 연결된 Google 계정입니다.");
                    pending(context, identity, "LINK");
                }
                case "REAUTHENTICATE" -> {
                    var principal = sessions.principal(context, true);
                    if (userId.isEmpty() || !userId.get().equals(principal.userId())) throw new ApiException(403, "GOOGLE_ACCOUNT_MISMATCH", "현재 로그인 계정과 연결된 Google 계정으로 인증해주세요.");
                    jdbc.update("UPDATE noddsay.web_sessions SET google_verified_at = ? WHERE token_hash = ?", Timestamp.from(clock.instant()), context.hash());
                }
                default -> throw expired();
            }
        });
        response.setStatus(303); response.setHeader("Location", policy.completion());
    }
    WebSessionService.Snapshot register(HttpServletRequest request, HttpServletResponse response, RegisterRequest body) {
        String name = AuthInput.displayName(body.displayName(), null);
        return transactions.execute(tx -> {
            var context = sessions.lock(sessions.context(request));
            WebSessionService.requireAnonymous(context); requirePending(context, "LOGIN");
            identities.lockSubject(context.subject());
            if (identities.userId(context.subject()).isPresent()) throw new ApiException(409, "GOOGLE_IDENTITY_ALREADY_LINKED", "이미 연결된 Google 계정입니다.");
            UUID id = UUID.randomUUID();
            // Keep the final uniqueness check: another signup can happen after the callback.
            if (!accounts.insertAccount(id, context.email(), null, name, clock.instant())) throw linkRequired();
            identities.insertIdentity(id, context.subject());
            return sessions.establish(context, auth.createSession(id), response, clock.instant());
        });
    }
    WebSessionService.Snapshot link(HttpServletRequest request, LinkRequest body) {
        return transactions.execute(tx -> {
            var context = sessions.lock(sessions.context(request)); requirePending(context, "LINK");
            var principal = sessions.principal(context, true); auth.confirmPassword(principal, body.password());
            identities.lockSubject(context.subject());
            jdbc.queryForObject("SELECT user_id FROM noddsay.accounts WHERE user_id = ? FOR UPDATE", UUID.class, principal.userId());
            identities.insertIdentity(principal.userId(), context.subject()); clearPending(context);
            return sessions.snapshot(sessions.byHash(context.hash(), false));
        });
    }
    private void pending(WebSessionService.Context context, GoogleIdentityClient.Identity identity, String purpose) {
        jdbc.update("UPDATE noddsay.web_sessions SET pending_subject = ?, pending_email = ?, pending_purpose = ?, pending_expires_at = ? WHERE token_hash = ?",
                identity.subject(), identity.email(), purpose, Timestamp.from(clock.instant().plusSeconds(600)), context.hash());
    }
    private void clearPending(WebSessionService.Context context) {
        jdbc.update("UPDATE noddsay.web_sessions SET pending_subject = NULL, pending_email = NULL, pending_purpose = NULL, pending_expires_at = NULL WHERE token_hash = ?", context.hash());
    }
    private void requirePending(WebSessionService.Context context, String purpose) {
        if (!purpose.equals(context.purpose()) || context.pendingExpiry() == null || !clock.instant().isBefore(context.pendingExpiry())) throw expired();
    }
    private static ApiException expired() { return new ApiException(401, "GOOGLE_FLOW_EXPIRED", "Google 인증을 다시 시작해주세요."); }
    private static ApiException linkRequired() { return new ApiException(409, "GOOGLE_ACCOUNT_LINK_REQUIRED", "같은 이메일의 계정이 있습니다. 이메일 로그인 후 Google 계정을 연결해주세요."); }
    private static String encode(String text) { return URLEncoder.encode(text, StandardCharsets.UTF_8); }
}
