package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.sql.Date;
import java.time.Clock;
import java.time.Duration;
import java.time.ZoneId;
import java.util.Map;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Component;
import org.springframework.transaction.annotation.Propagation;
import org.springframework.transaction.annotation.Transactional;
import org.springframework.transaction.support.TransactionSynchronization;
import org.springframework.transaction.support.TransactionSynchronizationManager;

@Component
class EmailDailyQuota {
    private static final Logger LOG = LoggerFactory.getLogger(EmailDailyQuota.class);
    private final JdbcTemplate db;
    private final Clock clock;
    private final int dailyLimit;
    private final int warningThreshold;
    private final ZoneId zone;

    EmailDailyQuota(JdbcTemplate db, Clock clock,
            @Value("${app.mail.daily-limit:300}") int dailyLimit,
            @Value("${app.mail.quota-time-zone:Asia/Seoul}") String timeZone) {
        if (dailyLimit < 1) throw new IllegalArgumentException("Email daily limit must be positive");
        this.db = db;
        this.clock = clock;
        this.dailyLimit = dailyLimit;
        this.warningThreshold = Math.toIntExact(Math.ceilDiv(dailyLimit * 8L, 10L));
        this.zone = ZoneId.of(timeZone);
    }

    // Preflight for eligible password-reset accounts, after account-state validation.
    // The worker still reserves atomically before SMTP; this check alone never consumes a slot.
    void requireAvailable() {
        var now = clock.instant();
        var day = now.atZone(zone).toLocalDate();
        var counts = db.query("SELECT attempts FROM noddsay.email_daily_quotas WHERE quota_date=?", (r,i)->r.getInt(1), Date.valueOf(day));
        if (!counts.isEmpty() && counts.getFirst() >= dailyLimit) throw limited(now);
    }

    private ApiException limited(java.time.Instant now) {
        var resetAt = now.atZone(zone).toLocalDate().plusDays(1).atStartOfDay(zone).toInstant();
        long retryAfter = Math.max(1L, Math.ceilDiv(Duration.between(now, resetAt).toMillis(), 1000L));
        return new ApiException(429, "EMAIL_DAILY_LIMIT_REACHED", "오늘의 메일 발송 한도에 도달했습니다. 잠시 후 다시 시도해주세요.")
                .withContext(Map.of("retryAfterSeconds", retryAfter));
    }

    // Commit the reservation together with the per-address rate limit and new code.
    // SMTP runs after commit, so failures or process termination never refund a slot.
    @Transactional(propagation = Propagation.MANDATORY)
    public void reserve() {
        var now = clock.instant();
        var day = now.atZone(zone).toLocalDate();
        var date = Date.valueOf(day);
        var counts = db.query("""
                INSERT INTO noddsay.email_daily_quotas (quota_date, attempts) VALUES (?, 1)
                ON CONFLICT (quota_date) DO UPDATE
                SET attempts = email_daily_quotas.attempts + 1
                WHERE email_daily_quotas.attempts < ?
                RETURNING attempts
                """, (row, index) -> row.getInt("attempts"), date, dailyLimit);
        if (counts.isEmpty()) {
            throw limited(now);
        }

        int attempts = counts.getFirst();
        int warning = db.update("""
                UPDATE noddsay.email_daily_quotas SET warning_emitted = true
                WHERE quota_date = ? AND NOT warning_emitted AND attempts >= ?
                """, date, warningThreshold);
        if (warning == 1) {
            TransactionSynchronizationManager.registerSynchronization(new TransactionSynchronization() {
                @Override public void afterCommit() {
                    LOG.warn("EMAIL_DAILY_QUOTA_WARNING date={} zone={} attempts={} limit={}",
                            day, zone, attempts, dailyLimit);
                }
            });
        }
    }
}
