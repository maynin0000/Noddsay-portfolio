package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.sql.Timestamp;
import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.util.HexFormat;
import java.util.Locale;
import java.util.Map;
import javax.crypto.Mac;
import javax.crypto.spec.SecretKeySpec;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Service;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;

@Service
class SignupEmailVerification {
    private static final Duration CODE_TTL = Duration.ofMinutes(5), PROOF_TTL = Duration.ofMinutes(5);
    private static final Duration RESEND = Duration.ofMinutes(1), SEND_WINDOW = Duration.ofHours(1);
    private static final int MAX_SENDS = 5, MAX_FAILURES = 5;
    private static final SecureRandom RANDOM = new SecureRandom();
    private final JdbcTemplate db;
    private final TransactionTemplate tx;
    private final AuthInput input;
    private final SignupMailer mail;
    private final EmailDailyQuota quota;
    private final Clock clock;
    private final byte[] secret;

    SignupEmailVerification(JdbcTemplate db, PlatformTransactionManager manager, AuthInput input, SignupMailer mail, EmailDailyQuota quota,
            Clock clock, @Value("${app.auth.signup.code-key:}") String secret) {
        this.db = db; this.tx = new TransactionTemplate(manager); this.input = input;
        this.mail = mail; this.clock = clock; this.secret = secret.getBytes(StandardCharsets.UTF_8);
        this.quota = quota;
    }

    record Proof(String signupToken, Instant expiresAt) {
        @Override public String toString() { return "Proof[redacted]"; }
    }

    void send(String address) {
        String email = input.email(address);
        mail.requireConfigured();
        // Reserve the attempt before SMTP I/O so concurrent sends cannot race and a slow SMTP
        // server never holds a pooled DB connection. Failed sends still count towards the limit.
        var delivery = tx.execute(status -> {
            Instant now = clock.instant();
            var candidate = newCode(email);
            db.update("""
                    DELETE FROM noddsay.signup_email_verifications WHERE email IN
                    (SELECT email FROM noddsay.signup_email_verifications WHERE last_sent_at < ?
                     ORDER BY last_sent_at LIMIT 100 FOR UPDATE SKIP LOCKED)
                    """, Timestamp.from(now.minus(Duration.ofDays(1))));
            int inserted = db.update("""
                    INSERT INTO noddsay.signup_email_verifications(email,last_sent_at,window_start,send_count,code_mac)
                    VALUES (?,?,?,1,?) ON CONFLICT (email) DO NOTHING
                    """, email, Timestamp.from(now), Timestamp.from(now), candidate.mac);
            if (inserted == 1) {
                quota.reserve();
                return candidate;
            }
            var row = db.queryForObject("""
                    SELECT last_sent_at,window_start,send_count,code_mac FROM noddsay.signup_email_verifications
                    WHERE email=? FOR UPDATE
                    """, (r,i) -> new Window(r.getTimestamp(1).toInstant(), r.getTimestamp(2).toInstant(), r.getInt(3), r.getString(4)), email);
            Instant retry = row.lastSent.plus(RESEND);
            boolean newWindow = !now.isBefore(row.start.plus(SEND_WINDOW));
            Instant windowEnd = row.start.plus(SEND_WINDOW);
            if (!newWindow && row.count >= MAX_SENDS && windowEnd.isAfter(retry)) retry = windowEnd;
            if (now.isBefore(retry)) throw limited(Duration.between(now, retry));
            quota.reserve();
            while (candidate.mac.equals(row.mac)) candidate = newCode(email);
            db.update("""
                    UPDATE noddsay.signup_email_verifications SET last_sent_at=?,window_start=?,send_count=?,
                    code_mac=?,failures=0 WHERE email=?
                    """, Timestamp.from(now), Timestamp.from(newWindow ? now : row.start), newWindow ? 1 : row.count + 1, candidate.mac, email);
            return candidate;
        });
        try { mail.send(email, delivery.code); }
        catch (ApiException failure) {
            db.update("UPDATE noddsay.signup_email_verifications SET code_mac=NULL WHERE email=? AND code_mac=?", email, delivery.mac);
            throw failure;
        }
    }

    Proof verify(String address, String code) {
        String email = input.email(address);
        if (code == null || !code.matches("[0-9]{6}")) throw invalid();
        String mac = codeMac(email, code);
        var proof = tx.execute(status -> {
            var rows = db.query("""
                    SELECT code_mac,last_sent_at,failures FROM noddsay.signup_email_verifications WHERE email=? FOR UPDATE
                    """, (r,i) -> new Challenge(r.getString(1), r.getTimestamp(2).toInstant(), r.getInt(3)), email);
            if (rows.isEmpty()) return null;
            var row = rows.getFirst();
            Instant now = clock.instant();
            if (row.mac == null || row.failures >= MAX_FAILURES || !now.isBefore(row.sent.plus(CODE_TTL))) return null;
            if (!MessageDigest.isEqual(row.mac.getBytes(StandardCharsets.US_ASCII), mac.getBytes(StandardCharsets.US_ASCII))) {
                db.update("UPDATE noddsay.signup_email_verifications SET failures=failures+1 WHERE email=?", email);
                return null; // Throw after committing the failed guess.
            }
            String token = AuthTokens.generate("su_");
            Instant expiry = now.plus(PROOF_TTL);
            db.update("UPDATE noddsay.signup_email_verifications SET code_mac=NULL,proof_hash=?,proof_expires_at=? WHERE email=?",
                    AuthTokens.hash(token), Timestamp.from(expiry), email);
            return new Proof(token, expiry);
        });
        if (proof == null) throw invalid();
        return proof;
    }

    // Called inside the same transaction as the account insert. A failed insert rolls back consumption.
    void consume(String email, String token) {
        if (token == null || !token.matches("su_[A-Za-z0-9_-]{43}") ||
                db.update("""
                        UPDATE noddsay.signup_email_verifications SET proof_hash=NULL,proof_expires_at=NULL
                        WHERE email=? AND proof_hash=? AND proof_expires_at>?
                        """, email, AuthTokens.hash(token), Timestamp.from(clock.instant())) != 1) {
            throw new ApiException(422, "SIGNUP_VERIFICATION_REQUIRED", "가입할 이메일을 인증해주세요.");
        }
    }

    private Delivery newCode(String email) {
        String code = String.format(Locale.ROOT, "%06d", RANDOM.nextInt(1_000_000));
        return new Delivery(code, codeMac(email, code));
    }

    private String codeMac(String email, String code) {
        if (secret.length < 32) throw SignupMailer.unavailable();
        try {
            Mac mac = Mac.getInstance("HmacSHA256");
            mac.init(new SecretKeySpec(secret, "HmacSHA256"));
            return HexFormat.of().formatHex(mac.doFinal(("signup\n" + email + "\n" + code).getBytes(StandardCharsets.UTF_8)));
        } catch (GeneralSecurityException error) { throw new IllegalStateException(error); }
    }
    private static ApiException invalid() { return new ApiException(422, "EMAIL_VERIFICATION_INVALID", "인증번호가 올바르지 않거나 만료되었습니다."); }
    private static ApiException limited(Duration wait) {
        return new ApiException(429, "EMAIL_RESEND_LIMITED", "잠시 후 다시 요청해주세요.")
                .withContext(Map.of("retryAfterSeconds", Math.max(1L, Math.ceilDiv(wait.toMillis(), 1000L))));
    }
    private record Delivery(String code, String mac) {
        @Override public String toString() { return "Delivery[redacted]"; }
    }
    private record Window(Instant lastSent, Instant start, int count, String mac) {}
    private record Challenge(String mac, Instant sent, int failures) {}
}
