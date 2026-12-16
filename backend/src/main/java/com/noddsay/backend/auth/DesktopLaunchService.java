package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import jakarta.servlet.http.HttpServletRequest;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.sql.Timestamp;
import java.time.*;
import java.util.*;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Service;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;

@Service
class DesktopLaunchService {
    record Created(UUID launchId, String launchUri, Instant expiresAt) {}
    record Status(UUID launchId, String status, String confirmationCode, Instant expiresAt) {}
    record BindRequest(String codeChallenge) {}
    record ApproveRequest(String confirmationCode) {}
    record ExchangeRequest(String codeVerifier) { @Override public String toString() { return "ExchangeRequest[redacted]"; } }
    private record Launch(UUID id, String browserHash, Instant expiry, String challenge, String confirmation,
                          Instant approvedAt, Instant consumedAt, int failedProofs) {}
    private record ExchangeResult(AuthDtos.AuthSession session, ApiException error) {}
    private final JdbcTemplate jdbc;
    private final WebSessionService sessions;
    private final AuthService auth;
    private final Clock clock;
    private final TransactionTemplate transactions;
    DesktopLaunchService(JdbcTemplate jdbc, WebSessionService sessions, AuthService auth, Clock clock, PlatformTransactionManager manager) {
        this.jdbc = jdbc; this.sessions = sessions; this.auth = auth; this.clock = clock; transactions = new TransactionTemplate(manager);
    }
    Created create(HttpServletRequest request) {
        return transactions.execute(tx -> {
            var context = sessions.lock(sessions.context(request)); sessions.principal(context, true);
            // Only the newest button click in this browser may authorize an app.
            jdbc.update("DELETE FROM noddsay.desktop_launches WHERE browser_hash = ?", context.hash());
            UUID id = UUID.randomUUID(); Instant expiry = clock.instant().plusSeconds(180);
            if (context.expiresAt().isBefore(expiry)) expiry = context.expiresAt();
            jdbc.update("INSERT INTO noddsay.desktop_launches (launch_id, browser_hash, expires_at) VALUES (?, ?, ?)", id, context.hash(), Timestamp.from(expiry));
            return new Created(id, "noddsay://launch?requestId=" + id, expiry);
        });
    }
    Status status(HttpServletRequest request, UUID id) {
        return transactions.execute(tx -> {
            var context = sessions.lock(sessions.context(request)); sessions.principal(context, true);
            return status(owned(context, id));
        });
    }
    Status bind(UUID id, BindRequest body) {
        if (body.codeChallenge() == null || !body.codeChallenge().matches("[A-Za-z0-9_-]{43}")) throw AuthInput.invalid("codeChallenge", "S256 PKCE challenge가 필요합니다.");
        return transactions.execute(tx -> {
            var context = appContext(id); var launch = owned(context, id); active(launch);
            if (launch.challenge() != null && !launch.challenge().equals(body.codeChallenge()))
                throw new ApiException(409, "LAUNCH_ALREADY_BOUND", "다른 앱 요청이 연결되었습니다. 웹에서 다시 시작해주세요.");
            if (launch.challenge() == null) {
                String digest = AuthTokens.hash(body.codeChallenge()).substring(0, 12).toUpperCase(Locale.ROOT);
                String confirmation = digest.substring(0, 4) + "-" + digest.substring(4, 8) + "-" + digest.substring(8);
                jdbc.update("UPDATE noddsay.desktop_launches SET code_challenge = ?, confirmation_code = ? WHERE launch_id = ?", body.codeChallenge(), confirmation, id);
            }
            return status(owned(context, id));
        });
    }
    Status approve(HttpServletRequest request, UUID id, ApproveRequest body) {
        return transactions.execute(tx -> {
            var context = sessions.lock(sessions.context(request)); sessions.principal(context, true);
            var launch = owned(context, id); active(launch);
            if (launch.confirmation() == null || !launch.confirmation().equals(body.confirmationCode()))
                throw new ApiException(409, "LAUNCH_CONFIRMATION_MISMATCH", "앱과 웹의 확인 코드가 일치하는지 확인해주세요.");
            jdbc.update("UPDATE noddsay.desktop_launches SET approved_at = COALESCE(approved_at, ?) WHERE launch_id = ?", Timestamp.from(clock.instant()), id);
            return status(owned(context, id));
        });
    }
    void cancel(HttpServletRequest request, UUID id) {
        transactions.executeWithoutResult(tx -> {
            var context = sessions.lock(sessions.context(request)); sessions.principal(context, true);
            jdbc.update("DELETE FROM noddsay.desktop_launches WHERE launch_id = ? AND browser_hash = ?", id, context.hash());
        });
    }
    AuthDtos.AuthSession exchange(UUID id, ExchangeRequest body) {
        if (body.codeVerifier() == null || !body.codeVerifier().matches("[A-Za-z0-9._~-]{43,128}")) throw AuthInput.invalid("codeVerifier", "PKCE verifier가 필요합니다.");
        var result = transactions.execute(tx -> {
            var context = appContext(id); var principal = sessions.principal(context, true);
            var launch = owned(context, id); active(launch);
            String challenge = GoogleAuthService.challenge(body.codeVerifier());
            if (launch.challenge() == null || !MessageDigest.isEqual(challenge.getBytes(StandardCharsets.US_ASCII), launch.challenge().getBytes(StandardCharsets.US_ASCII))) {
                jdbc.update("UPDATE noddsay.desktop_launches SET failed_proofs = failed_proofs + 1 WHERE launch_id = ?", id);
                // Commit the failed-attempt counter before reporting the error.
                return new ExchangeResult(null, new ApiException(401, "LAUNCH_PROOF_INVALID", "앱 인증 요청을 확인해주세요."));
            }
            if (launch.approvedAt() == null) return new ExchangeResult(null, new ApiException(409, "LAUNCH_APPROVAL_REQUIRED", "웹에서 확인 코드를 비교하고 승인해주세요."));
            jdbc.update("UPDATE noddsay.desktop_launches SET consumed_at = ? WHERE launch_id = ?", Timestamp.from(clock.instant()), id);
            return new ExchangeResult(auth.createSessionFrom(principal), null);
        });
        if (result.error() != null) throw result.error();
        return result.session();
    }
    // Lock order is always browser -> auth session -> launch, including logout/approval/exchange races.
    private WebSessionService.Context appContext(UUID id) {
        var hashes = jdbc.query("SELECT browser_hash FROM noddsay.desktop_launches WHERE launch_id = ?", (r, i) -> r.getString(1), id);
        if (hashes.isEmpty()) throw invalid();
        var context = sessions.byHash(hashes.getFirst(), true);
        if (context == null) throw invalid();
        sessions.principal(context, true);
        return context;
    }
    private Launch owned(WebSessionService.Context context, UUID id) {
        var rows = jdbc.query("SELECT * FROM noddsay.desktop_launches WHERE launch_id = ? AND browser_hash = ? FOR UPDATE",
                (r, i) -> new Launch(id, r.getString("browser_hash"), r.getTimestamp("expires_at").toInstant(), r.getString("code_challenge"),
                        r.getString("confirmation_code"), instant(r.getTimestamp("approved_at")), instant(r.getTimestamp("consumed_at")), r.getInt("failed_proofs")), id, context.hash());
        if (rows.isEmpty()) throw invalid();
        return rows.getFirst();
    }
    private void active(Launch launch) {
        if (!clock.instant().isBefore(launch.expiry()) || launch.consumedAt() != null || launch.failedProofs() >= 5) throw invalid();
    }
    private Status status(Launch launch) {
        String state = !clock.instant().isBefore(launch.expiry()) || launch.failedProofs() >= 5 ? "EXPIRED"
                : launch.consumedAt() != null ? "CONSUMED" : launch.approvedAt() != null ? "APPROVED"
                : launch.challenge() != null ? "AWAITING_APPROVAL" : "AWAITING_APP";
        return new Status(launch.id(), state, launch.confirmation(), launch.expiry());
    }
    private static Instant instant(Timestamp value) { return value == null ? null : value.toInstant(); }
    private static ApiException invalid() { return new ApiException(401, "LAUNCH_INVALID", "앱 실행 요청이 만료되었거나 사용되었습니다. 웹에서 다시 시작해주세요."); }
}
