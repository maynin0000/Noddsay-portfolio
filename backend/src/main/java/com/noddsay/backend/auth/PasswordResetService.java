package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.nio.charset.StandardCharsets;
import java.security.*;
import java.sql.Timestamp;
import java.time.*;
import java.util.*;
import javax.crypto.Mac;
import javax.crypto.spec.SecretKeySpec;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.stereotype.Service;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.support.TransactionTemplate;

@Service
class PasswordResetService {
    private static final Logger LOG = LoggerFactory.getLogger(PasswordResetService.class);
    private static final SecureRandom RANDOM = new SecureRandom();
    private static final Duration TTL = Duration.ofMinutes(5);
    private final JdbcTemplate db;
    private final TransactionTemplate tx;
    private final AuthInput input;
    private final SignupMailer mail;
    private final EmailDailyQuota quota;
    private final PasswordEncoder passwords;
    private final Clock clock;
    private final byte[] secret;

    PasswordResetService(JdbcTemplate db, PlatformTransactionManager manager, AuthInput input, SignupMailer mail,
            EmailDailyQuota quota, PasswordEncoder passwords, Clock clock,
            @Value("${app.auth.password-reset.code-key:}") String secret) {
        this.db=db; this.tx=new TransactionTemplate(manager); this.input=input; this.mail=mail;
        this.quota=quota; this.passwords=passwords; this.clock=clock; this.secret=secret.getBytes(StandardCharsets.UTF_8);
    }
    record Proof(String verificationToken, Instant expiresAt) {
        @Override public String toString() { return "Proof[redacted]"; }
    }
    private record Window(Instant sent, Instant start, int count) {}
    private record Eligibility(boolean enabled, boolean hasPassword) {}
    private record Challenge(UUID id, String email, Instant requested, String mac, int failures, String state) {}
    private record Delivery(UUID id, String email, String code) {
        @Override public String toString() { return "Delivery[redacted]"; }
    }

    void send(String address) {
        String email=input.email(address);
        requireConfigured();
        // Account errors precede quota/cooldown checks and every queue mutation (including cleanup).
        // SMTP remains asynchronous; acceptance does not guarantee delivery.
        tx.executeWithoutResult(status -> {
            requireEligibleAccount(email);
            Instant now=clock.instant();
            quota.requireAvailable();
            db.update("""
                    DELETE FROM noddsay.password_reset_requests WHERE email IN
                    (SELECT email FROM noddsay.password_reset_requests WHERE requested_at < ?
                     ORDER BY requested_at LIMIT 100 FOR UPDATE SKIP LOCKED)
                    """, Timestamp.from(now.minus(Duration.ofDays(1))));
            int inserted=db.update("""
                    INSERT INTO noddsay.password_reset_requests(email,request_id,requested_at,window_start,send_count,delivery_state)
                    VALUES (?,?,?,?,1,'QUEUED') ON CONFLICT (email) DO NOTHING
                    """,email,UUID.randomUUID(),Timestamp.from(now),Timestamp.from(now));
            if (inserted==1) return;
            var row=db.queryForObject("""
                    SELECT requested_at,window_start,send_count FROM noddsay.password_reset_requests WHERE email=? FOR UPDATE
                    """,(r,i)->new Window(r.getTimestamp(1).toInstant(),r.getTimestamp(2).toInstant(),r.getInt(3)),email);
            Instant retry=row.sent.plusSeconds(60), windowEnd=row.start.plusSeconds(3600);
            boolean fresh=!now.isBefore(windowEnd);
            if (!fresh && row.count>=5 && windowEnd.isAfter(retry)) retry=windowEnd;
            if (now.isBefore(retry)) throw new ApiException(429,"EMAIL_RESEND_LIMITED","잠시 후 다시 요청해주세요.")
                    .withContext(Map.of("retryAfterSeconds",Math.max(1L,Math.ceilDiv(Duration.between(now,retry).toMillis(),1000L))));
            db.update("""
                    UPDATE noddsay.password_reset_requests SET request_id=?,requested_at=?,window_start=?,send_count=?,
                    delivery_state='QUEUED',user_id=NULL,credential_version=NULL,failures=0,proof_hash=NULL,proof_expires_at=NULL WHERE email=?
                    """,UUID.randomUUID(),Timestamp.from(now),Timestamp.from(fresh?now:row.start),fresh?1:row.count+1,email);
        });
    }

    private void requireEligibleAccount(String email) {
        var accounts=db.query("SELECT enabled,password_hash IS NOT NULL FROM noddsay.accounts WHERE email=?",
                (r,i)->new Eligibility(r.getBoolean(1),r.getBoolean(2)),email);
        if(accounts.isEmpty()) throw new ApiException(404,"PASSWORD_RESET_ACCOUNT_NOT_FOUND","가입되지 않은 이메일이에요. 회원가입 후 이용해주세요.");
        var account=accounts.getFirst();
        if(!account.enabled) throw new ApiException(403,"ACCOUNT_DISABLED","사용할 수 없는 계정입니다.");
        if(!account.hasPassword) throw new ApiException(409,"PASSWORD_RESET_GOOGLE_ONLY","Google로 가입한 계정이에요. Google로 로그인해주세요.");
    }

    // A durable queue, claimed with SKIP LOCKED across servers. Only eligible accounts reserve an SMTP slot.
    // No raw code is persisted. A crash after reservation does not resend or refund an ambiguous delivery.
    boolean deliverNext() {
        UUID[] claimed={null};
        try {
            Delivery delivery=tx.execute(status -> {
                var rows=db.query("""
                        SELECT request_id,email,requested_at,code_mac,failures,delivery_state FROM noddsay.password_reset_requests
                        WHERE delivery_state='QUEUED' ORDER BY requested_at LIMIT 1 FOR UPDATE SKIP LOCKED
                        """,(r,i)->new Challenge(r.getObject(1,UUID.class),r.getString(2),r.getTimestamp(3).toInstant(),r.getString(4),r.getInt(5),r.getString(6)));
                if(rows.isEmpty()) return null;
                var row=rows.getFirst(); claimed[0]=row.id;
                var accounts=db.query("""
                        SELECT user_id,credential_version FROM noddsay.accounts WHERE email=? AND enabled
                        AND password_hash IS NOT NULL AND created_at<=?
                        """,(r,i)->new Object[]{r.getObject(1,UUID.class),r.getLong(2)},row.email,Timestamp.from(row.requested));
                if(accounts.isEmpty() || !clock.instant().isBefore(row.requested.plus(TTL))) {
                    db.update("UPDATE noddsay.password_reset_requests SET delivery_state='IGNORED',code_mac=NULL WHERE request_id=?",row.id);
                    return null;
                }
                requireConfigured();
                quota.reserve();
                String code, mac;
                do { code=String.format(Locale.ROOT,"%06d",RANDOM.nextInt(1_000_000)); mac=codeMac(row.email,code); }
                while(mac.equals(row.mac));
                var account=accounts.getFirst();
                db.update("""
                        UPDATE noddsay.password_reset_requests SET delivery_state='SENDING',user_id=?,credential_version=?,code_mac=?
                        WHERE request_id=?
                        """,account[0],account[1],mac,row.id);
                return new Delivery(row.id,row.email,code);
            });
            if(delivery!=null) {
                mail.sendPasswordReset(delivery.email,delivery.code);
                db.update("UPDATE noddsay.password_reset_requests SET delivery_state='SENT' WHERE request_id=? AND delivery_state='SENDING'",delivery.id);
            }
        } catch(ApiException error) {
            if(claimed[0]!=null) db.update("""
                    UPDATE noddsay.password_reset_requests SET delivery_state='FAILED',code_mac=NULL,proof_hash=NULL,proof_expires_at=NULL
                    WHERE request_id=? AND delivery_state<>'CONSUMED'
                    """,claimed[0]);
            // No address, code, proof, SMTP exception or account-existence detail in the response/log.
            LOG.warn("PASSWORD_RESET_DELIVERY_FAILED code={}",error.code());
        }
        return claimed[0]!=null;
    }

    Proof verify(String address,String code) {
        String email=input.email(address);
        if(code==null || !code.matches("[0-9]{6}")) throw invalidCode();
        String mac=codeMac(email,code);
        var result=tx.execute(status -> {
            var rows=db.query("""
                    SELECT request_id,email,requested_at,code_mac,failures,delivery_state FROM noddsay.password_reset_requests
                    WHERE email=? FOR UPDATE
                    """,(r,i)->new Challenge(r.getObject(1,UUID.class),r.getString(2),r.getTimestamp(3).toInstant(),r.getString(4),r.getInt(5),r.getString(6)),email);
            if(rows.isEmpty()) return null;
            var row=rows.getFirst(); Instant now=clock.instant();
            if(!Set.of("SENDING","SENT").contains(row.state) || row.mac==null || row.failures>=5 || !now.isBefore(row.requested.plus(TTL))) return null;
            if(!MessageDigest.isEqual(row.mac.getBytes(StandardCharsets.US_ASCII),mac.getBytes(StandardCharsets.US_ASCII))) {
                db.update("UPDATE noddsay.password_reset_requests SET failures=failures+1 WHERE email=?",email);
                return null; // Persist incorrect guesses before returning an error.
            }
            String token=AuthTokens.generate("pr_"); Instant expiry=now.plus(TTL);
            db.update("""
                    UPDATE noddsay.password_reset_requests SET delivery_state='VERIFIED',code_mac=NULL,proof_hash=?,proof_expires_at=? WHERE email=?
                    """,AuthTokens.hash(token),Timestamp.from(expiry),email);
            return new Proof(token,expiry);
        });
        if(result==null) throw invalidCode();
        return result;
    }

    void complete(String token,String newPassword) {
        if(token==null || !token.matches("pr_[A-Za-z0-9_-]{43}")) throw invalidProof();
        String password=AuthInput.password(newPassword);
        // Password hashing is expensive; do it outside the transaction and reject bogus proofs first.
        if(!Boolean.TRUE.equals(db.queryForObject("SELECT EXISTS(SELECT 1 FROM noddsay.password_reset_requests WHERE proof_hash=? AND proof_expires_at>?)",
                Boolean.class,AuthTokens.hash(token),Timestamp.from(clock.instant())))) throw invalidProof();
        String hash=passwords.encode(password);
        tx.executeWithoutResult(status -> {
            var rows=db.query("""
                    SELECT email,user_id,credential_version,proof_expires_at FROM noddsay.password_reset_requests WHERE proof_hash=? FOR UPDATE
                    """,(r,i)->new Object[]{r.getString(1),r.getObject(2,UUID.class),r.getLong(3),r.getTimestamp(4).toInstant()},AuthTokens.hash(token));
            if(rows.isEmpty() || !clock.instant().isBefore((Instant)rows.getFirst()[3])) throw invalidProof();
            var row=rows.getFirst();
            int updated=db.update("""
                    UPDATE noddsay.accounts SET password_hash=?,credential_version=credential_version+1
                    WHERE user_id=? AND email=? AND credential_version=? AND enabled AND password_hash IS NOT NULL
                    """,hash,row[1],row[0],row[2]);
            if(updated!=1) throw invalidProof();
            db.update("""
                    UPDATE noddsay.password_reset_requests SET delivery_state='CONSUMED',code_mac=NULL,proof_hash=NULL,proof_expires_at=NULL WHERE email=?
                    """,row[0]);
        });
    }

    private void requireConfigured() { mail.requireConfigured(); if(secret.length<32) throw SignupMailer.unavailable(); }
    private String codeMac(String email,String code) {
        if(secret.length<32) throw SignupMailer.unavailable();
        try {
            Mac mac=Mac.getInstance("HmacSHA256"); mac.init(new SecretKeySpec(secret,"HmacSHA256"));
            return HexFormat.of().formatHex(mac.doFinal(("password-reset\n"+email+"\n"+code).getBytes(StandardCharsets.UTF_8)));
        } catch(GeneralSecurityException error) { throw new IllegalStateException(error); }
    }
    private static ApiException invalidCode() { return new ApiException(422,"EMAIL_VERIFICATION_INVALID","인증번호가 올바르지 않거나 만료되었습니다."); }
    private static ApiException invalidProof() { return new ApiException(422,"PASSWORD_RESET_VERIFICATION_REQUIRED","이메일 인증 시간이 지났어요. 다시 인증해주세요."); }
}
