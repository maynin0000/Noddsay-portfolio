package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.net.URI;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.sql.Timestamp;
import java.time.Clock;
import java.time.Instant;
import java.util.*;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Service;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;

@Service
final class GoogleAuthService {
    private final JdbcTemplate jdbc;
    private final AuthRepository accounts;
    private final AuthService auth;
    private final GoogleIdentityClient google;
    private final Clock clock;
    private final TransactionTemplate transactions;

    GoogleAuthService(JdbcTemplate jdbc, AuthRepository accounts, AuthService auth, GoogleIdentityClient google,
            Clock clock, PlatformTransactionManager manager) {
        this.jdbc = jdbc; this.accounts = accounts; this.auth = auth; this.google = google;
        this.clock = clock; this.transactions = new TransactionTemplate(manager);
    }

    GoogleDtos.StartResponse start(GoogleDtos.StartRequest request) {
        String clientId = google.clientId();
        if (request.redirectUri() == null || !request.redirectUri().matches("http://127\\.0\\.0\\.1:[0-9]{1,5}/oauth2/callback/")) {
            throw AuthInput.invalid("redirectUri", "Windows loopback 콜백 주소가 필요합니다.");
        }
        int port = URI.create(request.redirectUri()).getPort();
        if (port < 1024 || port > 65535) throw AuthInput.invalid("redirectUri", "임시 포트를 사용해주세요.");
        if (request.codeChallenge() == null || !request.codeChallenge().matches("[A-Za-z0-9_-]{43}")) {
            throw AuthInput.invalid("codeChallenge", "S256 PKCE challenge가 필요합니다.");
        }
        Instant now = clock.instant(), expiry = now.plusSeconds(300);
        String attempt = AuthTokens.generate("g_"), state = AuthTokens.generate("s_"), nonce = AuthTokens.generate("n_");
        transactions.executeWithoutResult(tx -> {
            jdbc.update("DELETE FROM noddsay.google_login_attempts WHERE expires_at <= ?", Timestamp.from(now));
            jdbc.update("DELETE FROM noddsay.google_registration_tickets WHERE expires_at <= ?", Timestamp.from(now));
            jdbc.update("""
                    INSERT INTO noddsay.google_login_attempts
                    (token_hash, state_hash, nonce, code_challenge, redirect_uri, expires_at) VALUES (?, ?, ?, ?, ?, ?)
                    """, AuthTokens.hash(attempt), AuthTokens.hash(state), nonce, request.codeChallenge(), request.redirectUri(), Timestamp.from(expiry));
        });
        String url = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&scope=openid%20email"
                + "&client_id=" + encode(clientId) + "&redirect_uri=" + encode(request.redirectUri())
                + "&code_challenge_method=S256&code_challenge=" + encode(request.codeChallenge())
                + "&state=" + encode(state) + "&nonce=" + encode(nonce) + "&prompt=select_account";
        return new GoogleDtos.StartResponse(attempt, url, state, expiry);
    }

    GoogleDtos.ExchangeResponse exchange(GoogleDtos.ExchangeRequest request) {
        google.clientId();
        String hash = tokenHash(request.attemptToken(), "g_", "attemptToken");
        if (request.code() == null || request.code().isBlank() || request.code().length() > 4096) throw AuthInput.invalid("code", "인가 코드가 필요합니다.");
        if (request.codeVerifier() == null || !request.codeVerifier().matches("[A-Za-z0-9._~-]{43,128}")) throw AuthInput.invalid("codeVerifier", "PKCE verifier가 필요합니다.");
        String stateHash = tokenHash(request.state(), "s_", "state");
        // Consume before calling Google. Ambiguous network failures require a fresh browser login.
        Attempt attempt = transactions.execute(tx -> {
            var rows = jdbc.query("SELECT * FROM noddsay.google_login_attempts WHERE token_hash = ? FOR UPDATE",
                    (r, i) -> new Attempt(r.getString("state_hash"), r.getString("nonce"), r.getString("code_challenge"),
                            r.getString("redirect_uri"), r.getTimestamp("expires_at").toInstant()), hash);
            if (rows.isEmpty()) throw expired();
            var value = rows.getFirst();
            if (!clock.instant().isBefore(value.expiresAt()) || !value.stateHash().equals(stateHash)
                    || !value.challenge().equals(challenge(request.codeVerifier()))) throw expired();
            jdbc.update("DELETE FROM noddsay.google_login_attempts WHERE token_hash = ?", hash);
            return value;
        });
        var identity = google.exchange(request.code(), request.codeVerifier(), attempt.redirectUri(), attempt.nonce());
        return transactions.execute(tx -> {
            var userId = userId(identity.subject());
            if (userId.isPresent()) return new GoogleDtos.ExchangeResponse("AUTHENTICATED", auth.createSession(userId.get()), null, null, null);
            String ticket = AuthTokens.generate("gr_");
            Instant expiry = clock.instant().plusSeconds(600);
            jdbc.update("INSERT INTO noddsay.google_registration_tickets (token_hash, subject, email, expires_at) VALUES (?, ?, ?, ?)",
                    AuthTokens.hash(ticket), identity.subject(), identity.email(), Timestamp.from(expiry));
            return new GoogleDtos.ExchangeResponse("REGISTRATION_REQUIRED", null, ticket, identity.email(), expiry);
        });
    }

    AuthDtos.AuthSession register(GoogleDtos.RegisterRequest request) {
        String hash = tokenHash(request.registrationToken(), "gr_", "registrationToken");
        String name = AuthInput.displayName(request.displayName(), request.teamName());
        return transactions.execute(tx -> {
            Ticket ticket = lockTicket(hash);
            lockSubject(ticket.subject());
            if (userId(ticket.subject()).isPresent()) throw conflict();
            UUID userId = UUID.randomUUID();
            if (!accounts.insertAccount(userId, ticket.email(), null, name, clock.instant())) {
                throw new ApiException(409, "GOOGLE_ACCOUNT_LINK_REQUIRED", "같은 이메일의 계정이 있습니다. 이메일 로그인 후 Google 계정을 연결해주세요.");
            }
            insertIdentity(userId, ticket.subject());
            consumeTicket(hash);
            return auth.createSession(userId);
        });
    }

    AuthDtos.User link(AuthDtos.Principal principal, GoogleDtos.LinkRequest request) {
        String hash = tokenHash(request.registrationToken(), "gr_", "registrationToken");
        return transactions.execute(tx -> {
            auth.confirmPassword(principal, request.password());
            Ticket ticket = lockTicket(hash);
            lockSubject(ticket.subject());
            // Lock the target as well: two different Google subjects cannot race to bind the same account.
            jdbc.queryForObject("SELECT user_id FROM noddsay.accounts WHERE user_id = ? FOR UPDATE", UUID.class, principal.userId());
            insertIdentity(principal.userId(), ticket.subject());
            consumeTicket(hash);
            return auth.me(principal);
        });
    }

    private Ticket lockTicket(String hash) {
        var rows = jdbc.query("SELECT * FROM noddsay.google_registration_tickets WHERE token_hash = ? FOR UPDATE",
                (r, i) -> new Ticket(r.getString("subject"), r.getString("email"), r.getTimestamp("expires_at").toInstant()), hash);
        if (rows.isEmpty() || !clock.instant().isBefore(rows.getFirst().expiresAt())) throw expired();
        return rows.getFirst();
    }
    void lockSubject(String subject) {
        // Serialize register/link across distinct one-use tickets for the same external identity.
        jdbc.queryForList("SELECT pg_advisory_xact_lock(hashtextextended(?, 126))", "GOOGLE:" + subject);
    }
    Optional<UUID> userId(String subject) {
        return jdbc.query("SELECT user_id FROM noddsay.external_identities WHERE provider = 'GOOGLE' AND subject = ?",
                (r, i) -> r.getObject("user_id", UUID.class), subject).stream().findFirst();
    }
    void insertIdentity(UUID userId, String subject) {
        if (jdbc.update("INSERT INTO noddsay.external_identities (provider, subject, user_id, created_at) VALUES ('GOOGLE', ?, ?, ?) ON CONFLICT DO NOTHING",
                subject, userId, Timestamp.from(clock.instant())) != 1) throw conflict();
    }
    private void consumeTicket(String hash) { jdbc.update("DELETE FROM noddsay.google_registration_tickets WHERE token_hash = ?", hash); }
    private static String tokenHash(String value, String prefix, String field) {
        if (value == null || !value.matches(prefix + "[A-Za-z0-9_-]{43}")) throw AuthInput.invalid(field, "유효한 로그인 요청 토큰이 필요합니다.");
        return AuthTokens.hash(value);
    }
    static String challenge(String verifier) {
        try { return Base64.getUrlEncoder().withoutPadding().encodeToString(MessageDigest.getInstance("SHA-256").digest(verifier.getBytes(StandardCharsets.US_ASCII))); }
        catch (java.security.NoSuchAlgorithmException impossible) { throw new IllegalStateException(impossible); }
    }
    private static String encode(String value) { return URLEncoder.encode(value, StandardCharsets.UTF_8); }
    private static ApiException expired() { return new ApiException(401, "GOOGLE_FLOW_EXPIRED", "로그인 요청이 만료되었거나 사용되었습니다. 다시 시작해주세요."); }
    private static ApiException conflict() { return new ApiException(409, "GOOGLE_IDENTITY_ALREADY_LINKED", "이미 연결된 Google 계정입니다. 다시 로그인해주세요."); }
    private record Attempt(String stateHash, String nonce, String challenge, String redirectUri, Instant expiresAt) {}
    private record Ticket(String subject, String email, Instant expiresAt) {}
}
