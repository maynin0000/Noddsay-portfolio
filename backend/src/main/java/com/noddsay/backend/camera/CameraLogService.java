package com.noddsay.backend.camera;

import com.noddsay.backend.auth.AuthDtos.Principal;
import com.noddsay.backend.game.GameSupport;
import java.sql.Timestamp;
import java.time.Duration;
import java.util.*;
import org.slf4j.LoggerFactory;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.scheduling.annotation.EnableScheduling;
import org.springframework.scheduling.annotation.Scheduled;
import org.springframework.stereotype.Service;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.error;

@Service
@EnableScheduling
public class CameraLogService {
    private final GameSupport g;
    private final CameraSummary summaries;
    private final CameraLogStorage storage;
    private final CameraStorageAdmission admission;
    private final int requestsPerMinute;
    private final boolean cleanupEnabled;
    public record Result(boolean created, boolean stored, boolean duplicate, boolean logStored) {}
    private record Receipt(Result result, String key) {}

    @Autowired
    public CameraLogService(GameSupport g, CameraSummary summaries, CameraLogStorage storage,
            CameraStorageAdmission admission,
            @Value("${app.camera-logs.requests-per-minute:10}") int requestsPerMinute,
            @Value("${app.camera-logs.cleanup-enabled:true}") boolean cleanupEnabled) {
        this.g = g; this.summaries = summaries; this.storage = storage; this.admission = admission;
        this.requestsPerMinute = requestsPerMinute; this.cleanupEnabled = cleanupEnabled;
        if (requestsPerMinute < 1) throw new IllegalArgumentException("Invalid camera rate limit");
    }

    public CameraLogService(GameSupport g, CameraSummary summaries, CameraLogStorage storage,
            int requestsPerMinute, boolean cleanupEnabled) {
        this(g, summaries, storage, new CameraStorageAdmission(4, 128, 10000), requestsPerMinute, cleanupEnabled);
    }

    public void checkRate(Principal p) {
        CameraStorageAdmission.outsideTransaction();
        // A separate committed transaction: failed storage/validation must not refund the attempt.
        boolean allowed = g.write(p, () -> {
            var now = g.now();
            var rows = g.db.queryForList("SELECT window_start,attempts FROM noddsay.camera_log_rate_limits WHERE user_id=?", p.userId());
            if (rows.isEmpty() || !((Timestamp) rows.getFirst().get("window_start")).toInstant().plusSeconds(60).isAfter(now)) {
                g.db.update("INSERT INTO noddsay.camera_log_rate_limits(user_id,window_start,attempts) VALUES (?,?,1) ON CONFLICT(user_id) DO UPDATE SET window_start=excluded.window_start,attempts=1", p.userId(), Timestamp.from(now));
                return true;
            }
            if (((Number) rows.getFirst().get("attempts")).intValue() >= requestsPerMinute) return false;
            g.db.update("UPDATE noddsay.camera_log_rate_limits SET attempts=attempts+1 WHERE user_id=?", p.userId());
            return true;
        });
        if (!allowed) throw error(429, "CAMERA_LOG_RATE_LIMITED");
    }

    public CameraStorageAdmission.Permit admit() { return admission.enter(); }

    /** Direct callers also wait outside DB transactions; HTTP admits before reading multipart bytes. */
    public Result store(Principal p, UUID eventId, byte[] summaryBytes, byte[] raw) {
        try (var permit = admit()) { return storeAdmitted(p, eventId, summaryBytes, raw); }
    }

    Result storeAdmitted(Principal p, UUID eventId, byte[] summaryBytes, byte[] raw) {
        CameraStorageAdmission.outsideTransaction();
        var summary = summaries.validate(eventId, summaryBytes);
        String summarySha = g.hash(summary);
        if (raw == null) {
            // Summary-only uploads do not require the raw-log filesystem to be available.
            return verifyReceipt(g.write(p, () -> {
                var row = summary(p.userId(), eventId);
                validateHashes(row, summarySha, null);
                validateHashes(reservation(p.userId(), eventId), summarySha, null);
                if (row != null) return receipt(row);
                insertSummary(p.userId(), eventId, summary, summarySha);
                return new Receipt(new Result(true, true, false, false), null);
            }));
        }
        String rawSha = storage.validate(eventId, raw);
        return storage.withEventLock(p.userId(), eventId, true, () -> {
            Receipt existing = reserve(p, eventId, summarySha, rawSha, raw.length);
            if (existing != null) return verifyReceipt(existing);
            String key = CameraLogStorage.key(p.userId(), eventId, rawSha);
            try {
                long reservedBytes = g.db.queryForObject("SELECT COALESCE(sum(log_bytes),0) FROM noddsay.camera_storage_reservations", Long.class);
                storage.publish(p.userId(), eventId, rawSha, raw, reservedBytes);
            } catch (RuntimeException failure) {
                // A complete file stays reserved for a retry; a failed write can release its quota.
                try {
                    if (!storage.exists(key)) g.transaction(() -> {
                        lockStorage();
                        return g.db.update("DELETE FROM noddsay.camera_storage_reservations WHERE user_id=? AND event_id=? AND log_key=?", p.userId(), eventId, key);
                    });
                } catch (RuntimeException cleanupFailure) { failure.addSuppressed(cleanupFailure); }
                throw failure;
            }
            // Recheck the session after I/O. Logout/disable during a write must not receive success.
            return g.write(p, () -> {
                lockStorage();
                var pending = reservation(p.userId(), eventId);
                if (pending == null) throw error(503, "CAMERA_STORAGE_UNAVAILABLE");
                validateHashes(pending, summarySha, rawSha);
                var row = summary(p.userId(), eventId);
                validateHashes(row, summarySha, rawSha);
                boolean created = row == null;
                if (created) insertSummary(p.userId(), eventId, summary, summarySha);
                else if (expired(row)) throw error(410, "CAMERA_LOG_EXPIRED");
                g.db.update("UPDATE noddsay.camera_log_summaries SET log_key=?,log_bytes=?,log_sha256=? WHERE user_id=? AND event_id=?",
                    key, raw.length, rawSha, p.userId(), eventId);
                g.db.update("DELETE FROM noddsay.camera_storage_reservations WHERE user_id=? AND event_id=?", p.userId(), eventId);
                return new Result(created, true, false, true);
            });
        }, null);
    }

    /** Developer authorization belongs to the web controller; never keep a DB transaction during file I/O. */
    public byte[] download(UUID user, UUID event) {
        CameraStorageAdmission.outsideTransaction();
        downloadableKey(user, event);
        try (var permit = admit()) {
            return storage.withEventLock(user, event, true, () -> {
                String key = downloadableKey(user, event);
                byte[] bytes = storage.readOriginal(key);
                downloadableKey(user, event); // Do not deliver a log that expired while reading.
                return bytes;
            }, null);
        }
    }
    private String downloadableKey(UUID user, UUID event) {
        var rows = g.db.queryForList("SELECT log_key,raw_expires_at FROM noddsay.camera_log_summaries WHERE user_id=? AND event_id=? AND map_id <> 'Tutorial'", user, event);
        if (rows.isEmpty()) throw error(404, "CAMERA_LOG_NOT_FOUND");
        var row = rows.getFirst();
        String key = (String) row.get("log_key");
        if (expired(row) || key == null || key.isBlank()) throw error(410, "CAMERA_LOG_EXPIRED");
        // Stored keys must still belong to the exact requested owner and event.
        if (!key.startsWith(user + "/" + event + "/")) throw error(503, "CAMERA_STORAGE_UNAVAILABLE");
        return key;
    }

    private Receipt reserve(Principal p, UUID eventId, String summarySha, String rawSha, int bytes) {
        return g.write(p, () -> {
            lockStorage();
            var row = summary(p.userId(), eventId);
            var pending = reservation(p.userId(), eventId);
            validateHashes(row, summarySha, rawSha);
            validateHashes(pending, summarySha, rawSha);
            if (row != null) {
                if (expired(row) && row.get("log_sha256") == null) throw error(410, "CAMERA_LOG_EXPIRED");
                if (expired(row) || row.get("log_key") != null) return receipt(row);
            }
            if (pending == null) {
                long used = g.db.queryForObject("""
                    SELECT (SELECT COALESCE(sum(log_bytes),0) FROM noddsay.camera_log_summaries WHERE log_key IS NOT NULL)
                         + (SELECT COALESCE(sum(log_bytes),0) FROM noddsay.camera_storage_reservations)
                    """, Long.class);
                storage.requireCapacity(used, bytes);
                g.db.update("""
                    INSERT INTO noddsay.camera_storage_reservations(user_id,event_id,summary_sha256,log_sha256,log_key,log_bytes,updated_at)
                    VALUES (?,?,?,?,?,?,?)
                    """, p.userId(), eventId, summarySha, rawSha, CameraLogStorage.key(p.userId(), eventId, rawSha), bytes, Timestamp.from(g.now()));
            } else {
                g.db.update("UPDATE noddsay.camera_storage_reservations SET updated_at=? WHERE user_id=? AND event_id=?", Timestamp.from(g.now()), p.userId(), eventId);
            }
            return null;
        });
    }

    private Map<String, Object> summary(UUID user, UUID event) {
        var rows = g.db.queryForList("SELECT summary_sha256,log_key,log_sha256,raw_expires_at FROM noddsay.camera_log_summaries WHERE user_id=? AND event_id=?", user, event);
        return rows.isEmpty() ? null : rows.getFirst();
    }
    private Map<String, Object> reservation(UUID user, UUID event) {
        var rows = g.db.queryForList("SELECT summary_sha256,log_key,log_sha256,updated_at FROM noddsay.camera_storage_reservations WHERE user_id=? AND event_id=?", user, event);
        return rows.isEmpty() ? null : rows.getFirst();
    }
    private void validateHashes(Map<String, Object> row, String summarySha, String rawSha) {
        if (row != null && (!summarySha.equals(row.get("summary_sha256"))
                || (rawSha != null && row.get("log_sha256") != null && !rawSha.equals(row.get("log_sha256")))))
            throw error(409, "IDEMPOTENCY_CONFLICT");
    }
    private boolean expired(Map<String, Object> row) {
        return !((Timestamp) row.get("raw_expires_at")).toInstant().isAfter(g.now());
    }
    private Receipt receipt(Map<String, Object> row) {
        String key = expired(row) ? null : (String) row.get("log_key");
        return new Receipt(new Result(false, false, true, key != null), key);
    }
    private Result verifyReceipt(Receipt receipt) {
        if (receipt.key() != null && !storage.exists(receipt.key())) throw error(503, "CAMERA_STORAGE_UNAVAILABLE");
        return receipt.result();
    }
    private void insertSummary(UUID user, UUID event, JsonNode summary, String sha) {
        var now = g.now();
        g.db.update("""
            INSERT INTO noddsay.camera_log_summaries
            (user_id,event_id,created_at,raw_expires_at,client_version,map_id,map_version,rules_version,duration_ms,camera_name,summary,summary_sha256)
            VALUES (?,?,?,?,?,?,?,?,?,?,?::jsonb,?)
            """, user, event, Timestamp.from(now), Timestamp.from(now.plus(Duration.ofDays(90))),
            summary.get("clientVersion").asText(), summary.get("mapId").asText(), summary.get("mapVersion").asText(),
            summary.get("rulesVersion").asText(), summary.get("durationMs").longValue(), summary.get("camera").get("name").asText(),
            g.encode(summary), sha);
    }

    private void lockStorage() { g.db.execute("SELECT pg_advisory_xact_lock(215,1)"); }

    @Scheduled(cron = "${app.camera-logs.cleanup-cron:0 20 3 * * *}", zone = "Asia/Seoul")
    public void scheduledCleanup() {
        if (!cleanupEnabled) return;
        try { cleanup(); }
        catch (RuntimeException e) { LoggerFactory.getLogger(getClass()).warn("Camera log cleanup failed; next run will retry"); }
    }

    public int cleanup() {
        CameraStorageAdmission.outsideTransaction();
        var cutoff = g.now().minusSeconds(3600);
        var candidates = new LinkedHashSet<CameraLogStorage.Candidate>();
        var rows = g.db.queryForList("""
            SELECT user_id,event_id,log_key FROM noddsay.camera_log_summaries WHERE raw_expires_at<=? AND log_key IS NOT NULL
            UNION SELECT user_id,event_id,log_key FROM noddsay.camera_storage_reservations WHERE updated_at<?
            """, Timestamp.from(g.now()), Timestamp.from(cutoff));
        for (var row : rows) candidates.add(new CameraLogStorage.Candidate((UUID) row.get("user_id"), (UUID) row.get("event_id"), (String) row.get("log_key"), false));
        try { candidates.addAll(storage.oldFiles(cutoff)); }
        catch (java.io.IOException e) { throw error(503, "CAMERA_STORAGE_UNAVAILABLE"); }
        int deleted = 0;
        for (var candidate : candidates) {
            // The file lock also protects a slow or crashed writer's reservation from stale snapshots.
            deleted += storage.withEventLock(candidate.user(), candidate.event(), false, () -> cleanup(candidate), 0);
        }
        return deleted;
    }

    private int cleanup(CameraLogStorage.Candidate candidate) {
        var row = summary(candidate.user(), candidate.event());
        var pending = reservation(candidate.user(), candidate.event());
        boolean live = row != null && candidate.key().equals(row.get("log_key")) && !expired(row);
        boolean recent = pending != null && !((Timestamp) pending.get("updated_at")).toInstant().isBefore(g.now().minusSeconds(3600));
        if (live || recent) return 0;
        try {
            if (candidate.temporary()) return storage.deleteTemporary(candidate) ? 1 : 0;
            boolean removed = storage.delete(candidate.key());
            int receipts = g.transaction(() -> {
                lockStorage();
                // Retain the hash/size receipt: an expired retry must not resurrect the file.
                int changed = g.db.update("UPDATE noddsay.camera_log_summaries SET log_key=NULL WHERE user_id=? AND event_id=? AND log_key=? AND raw_expires_at<=?",
                    candidate.user(), candidate.event(), candidate.key(), Timestamp.from(g.now()));
                g.db.update("DELETE FROM noddsay.camera_storage_reservations WHERE user_id=? AND event_id=? AND log_key=? AND updated_at<?",
                    candidate.user(), candidate.event(), candidate.key(), Timestamp.from(g.now().minusSeconds(3600)));
                return changed;
            });
            return removed || receipts > 0 ? 1 : 0;
        } catch (java.io.IOException e) { throw error(503, "CAMERA_STORAGE_UNAVAILABLE"); }
    }
}
