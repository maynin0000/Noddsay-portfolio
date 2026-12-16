package com.noddsay.backend.auth;

import java.util.HashMap;
import java.util.Locale;
import java.util.Map;
import org.springframework.jdbc.core.JdbcTemplate;

/** Arrange an already-verified address for tests about other features. Issuance itself is tested over HTTP/SMTP. */
public final class SignupProofFixture {
    private SignupProofFixture() {}
    public static String issue(JdbcTemplate db, String email) {
        String token = AuthTokens.generate("su_");
        db.update("""
                INSERT INTO noddsay.signup_email_verifications(email,last_sent_at,window_start,send_count,proof_hash,proof_expires_at)
                VALUES (?,now(),now(),1,?,now()+interval '5 minutes') ON CONFLICT (email)
                DO UPDATE SET proof_hash=excluded.proof_hash,proof_expires_at=excluded.proof_expires_at
                """, email.strip().toLowerCase(Locale.ROOT), AuthTokens.hash(token));
        return token;
    }
    public static Map<String,String> verified(JdbcTemplate db, Map<String,String> body) {
        var result = new HashMap<>(body);
        result.put("signupToken", issue(db, body.get("email")));
        return result;
    }
}
