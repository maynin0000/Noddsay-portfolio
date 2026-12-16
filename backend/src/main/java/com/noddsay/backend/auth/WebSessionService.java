package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import jakarta.servlet.http.HttpServletRequest;
import jakarta.servlet.http.HttpServletResponse;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.sql.Timestamp;
import java.time.*;
import java.util.*;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Service;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;
import org.springframework.transaction.support.TransactionSynchronization;
import org.springframework.transaction.support.TransactionSynchronizationManager;

@Service
public class WebSessionService {
    private final JdbcTemplate jdbc;
    private final AuthService auth;
    private final AuthRepository accounts;
    private final WebAuthPolicy policy;
    private final Clock clock;
    private final TransactionTemplate transactions;
    public record Context(String hash, String csrf, UUID sessionId, Instant expiresAt,
                          String subject, String email, String purpose, Instant pendingExpiry, Instant verifiedAt, long generation) {
        @Override public String toString() { return "WebContext[redacted]"; }
    }
    public record Snapshot(String status, AuthDtos.User user, String csrfToken, Instant expiresAt,
                           String registrationEmail, Instant googleVerifiedAt) {}

    WebSessionService(JdbcTemplate jdbc, AuthService auth, AuthRepository accounts, WebAuthPolicy policy,
            Clock clock, PlatformTransactionManager manager) {
        this.jdbc = jdbc; this.auth = auth; this.accounts = accounts; this.policy = policy;
        this.clock = clock; transactions = new TransactionTemplate(manager);
    }
    public Context context(HttpServletRequest request) { return find(policy.cookie(request), false); }
    String requestLimitKey(HttpServletRequest request) {
        var context = context(request);
        if (context == null) return null;
        if (context.sessionId() == null) return "session:" + context.hash();
        try { return "account:" + principal(context, false).userId(); }
        catch (ApiException error) {
            // A rate-limit identity is not authorization. Keep bootstrap recovery and logout usable
            // for revoked/disabled logins; the controller still applies its original access checks.
            if (error.status() == 401 || error.status() == 403) return "session:" + context.hash();
            throw error;
        }
    }
    Context find(String token, boolean lock) {
        if (token == null || !token.matches("w_[A-Za-z0-9_-]{43}")) return null;
        return byHash(AuthTokens.hash(token), lock);
    }
    Context byHash(String hash, boolean lock) {
        var rows = jdbc.query("SELECT * FROM noddsay.web_sessions WHERE token_hash = ?" + (lock ? " FOR UPDATE" : ""),
                (r, i) -> new Context(r.getString("token_hash"), r.getString("csrf_token"), r.getObject("session_id", UUID.class),
                        r.getTimestamp("expires_at").toInstant(), r.getString("pending_subject"), r.getString("pending_email"),
                        r.getString("pending_purpose"), instant(r.getTimestamp("pending_expires_at")), instant(r.getTimestamp("google_verified_at")), r.getLong("oauth_generation")), hash);
        return rows.isEmpty() || !clock.instant().isBefore(rows.getFirst().expiresAt()) ? null : rows.getFirst();
    }
    Context lock(Context context) {
        var current = context == null ? null : byHash(context.hash(), true);
        if (current == null) throw unauthenticated();
        if (current.sessionId() != null) principal(current, true);
        return current;
    }
    public AuthDtos.Principal principal(Context context, boolean lock) {
        if (context == null || context.sessionId() == null || !clock.instant().isBefore(context.expiresAt())) throw unauthenticated();
        var rows = jdbc.query("SELECT s.user_id, s.expires_at, s.revoked_at, a.enabled FROM noddsay.auth_sessions s "
                + "JOIN noddsay.accounts a USING (user_id) WHERE s.session_id = ? AND s.credential_version=a.credential_version" + (lock ? " FOR UPDATE OF s" : ""),
                (r, i) -> new Object[]{r.getObject("user_id", UUID.class), r.getTimestamp("expires_at").toInstant(), r.getTimestamp("revoked_at"), r.getBoolean("enabled")}, context.sessionId());
        if (rows.isEmpty()) throw unauthenticated();
        var row = rows.getFirst();
        if (row[2] != null || !clock.instant().isBefore((Instant) row[1])) throw unauthenticated();
        if (!Boolean.TRUE.equals(row[3])) throw new ApiException(403, "ACCOUNT_DISABLED", "사용할 수 없는 계정입니다.");
        return new AuthDtos.Principal((UUID) row[0], context.sessionId());
    }
    public void csrf(HttpServletRequest request) {
        var context = context(request);
        var headers = Collections.list(request.getHeaders("X-CSRF-Token"));
        if (context == null || headers.size() != 1 || !MessageDigest.isEqual(context.csrf().getBytes(StandardCharsets.US_ASCII),
                headers.getFirst().getBytes(StandardCharsets.US_ASCII))) throw WebAuthPolicy.denied();
    }
    public Snapshot bootstrap(HttpServletRequest request, HttpServletResponse response) {
        var context = context(request);
        if (context != null && context.sessionId() != null) {
            try { principal(context, false); }
            catch (ApiException error) {
                if (error.status() != 401) throw error;
                jdbc.update("DELETE FROM noddsay.web_sessions WHERE token_hash = ?", context.hash());
                context = null;
            }
        }
        if (context == null) context = create(null, clock.instant().plusSeconds(600), response, null);
        return snapshot(context);
    }
    Snapshot snapshot(Context context) {
        var user = context.sessionId() == null ? null : auth.me(principal(context, false));
        boolean pending = context.pendingExpiry() != null && clock.instant().isBefore(context.pendingExpiry());
        return new Snapshot(user != null ? "AUTHENTICATED" : pending ? "REGISTRATION_REQUIRED" : "ANONYMOUS",
                user, context.csrf(), context.expiresAt(), pending ? context.email() : null, context.verifiedAt());
    }
    public Snapshot login(HttpServletRequest request, HttpServletResponse response, AuthDtos.LoginRequest body) {
        var initial = context(request);
        if (initial == null) throw unauthenticated();
        requireAnonymous(initial);
        try (var login = auth.prepareLogin(body)) {
            return transactions.execute(tx -> {
                // Hashing allowed logout, expiry or another login to change this browser. Lock and reread it.
                var current = lock(initial);
                requireAnonymous(current);
                return establish(current, login.complete(), response, null);
            });
        }
    }
    public Snapshot register(HttpServletRequest request, HttpServletResponse response, AuthDtos.RegisterRequest body) {
        return transactions.execute(tx -> {
            var context = lock(context(request)); requireAnonymous(context);
            var user = auth.register(body);
            return establish(context, auth.createSession(user.userId()), response, null);
        });
    }
    Snapshot establish(Context previous, AuthDtos.AuthSession session, HttpServletResponse response, Instant verifiedAt) {
        UUID id = accounts.sessionIdByRefresh(AuthTokens.hash(session.refreshToken())).orElseThrow();
        // Browser sessions do not need a second, unused pair of Bearer credentials.
        jdbc.update("DELETE FROM noddsay.access_tokens WHERE session_id = ?", id);
        jdbc.update("DELETE FROM noddsay.refresh_tokens WHERE session_id = ?", id);
        jdbc.update("DELETE FROM noddsay.web_sessions WHERE token_hash = ?", previous.hash());
        return snapshot(create(id, session.refreshTokenExpiresAt(), response, verifiedAt));
    }
    Context create(UUID id, Instant expiry, HttpServletResponse response, Instant verifiedAt) {
        String token = AuthTokens.generate("w_"), csrf = AuthTokens.generate("c_");
        jdbc.update("INSERT INTO noddsay.web_sessions (token_hash, csrf_token, session_id, expires_at, google_verified_at) VALUES (?, ?, ?, ?, ?)",
                AuthTokens.hash(token), csrf, id, Timestamp.from(expiry), verifiedAt == null ? null : Timestamp.from(verifiedAt));
        Runnable sendCookie = () -> policy.cookie(response, token, Duration.between(clock.instant(), expiry));
        if (TransactionSynchronizationManager.isActualTransactionActive()) {
            // A later SQL/commit failure must not send the browser a cookie whose row was rolled back.
            TransactionSynchronizationManager.registerSynchronization(new TransactionSynchronization() {
                @Override public void afterCommit() { sendCookie.run(); }
            });
        } else sendCookie.run();
        return find(token, false);
    }
    public void logout(HttpServletRequest request, HttpServletResponse response) {
        transactions.executeWithoutResult(tx -> {
            var context = context(request);
            if (context != null) {
                context = byHash(context.hash(), true);
                if (context != null) {
                    if (context.sessionId() != null) { accounts.lockSession(context.sessionId()); accounts.revoke(context.sessionId(), clock.instant()); }
                    jdbc.update("DELETE FROM noddsay.web_sessions WHERE token_hash = ?", context.hash());
                }
            }
        });
        policy.cookie(response, "", Duration.ZERO);
    }
    static void requireAnonymous(Context context) {
        if (context.sessionId() != null) throw new ApiException(409, "ALREADY_AUTHENTICATED", "계정을 변경하려면 먼저 로그아웃해주세요.");
    }
    static ApiException unauthenticated() { return new ApiException(401, "AUTHENTICATION_REQUIRED", "웹사이트에서 로그인해주세요."); }
    private static Instant instant(Timestamp value) { return value == null ? null : value.toInstant(); }
}
