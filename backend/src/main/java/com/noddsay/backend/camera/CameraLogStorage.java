package com.noddsay.backend.camera;

import java.io.*;
import java.nio.ByteBuffer;
import java.nio.channels.FileChannel;
import java.nio.channels.OverlappingFileLockException;
import java.nio.charset.*;
import java.nio.file.*;
import java.security.MessageDigest;
import java.time.Instant;
import java.util.*;
import java.util.function.Supplier;
import java.util.concurrent.Semaphore;
import java.util.concurrent.TimeUnit;
import java.util.zip.GZIPInputStream;
import com.noddsay.backend.game.GameSupport;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;
import static com.noddsay.backend.game.GameSupport.error;

@Component
public class CameraLogStorage {
    public static final int MAX_BYTES = 5 * 1024 * 1024;
    public static final int MAX_EXPANDED_BYTES = 50 * 1024 * 1024;
    public static final String CSV_HEADER = "t,kind,slot,present,verdict,tracking,row,bowHit,nose,torso,scale,upright,moves,pFwd,pBack,pNone,sdy,sdz,smile";
    private static final Semaphore[] LOCAL_LOCKS = java.util.stream.IntStream.range(0, 4096)
            .mapToObj(i -> new Semaphore(1, true)).toArray(Semaphore[]::new);
    private final Path root;
    private final long quotaBytes, minFreeBytes;
    private final GameSupport g;

    public CameraLogStorage(GameSupport g,
            @Value("${app.camera-logs.directory:./var/camera-logs}") String directory,
            @Value("${app.camera-logs.quota-bytes:10737418240}") long quotaBytes,
            @Value("${app.camera-logs.min-free-bytes:5368709120}") long minFreeBytes) {
        this.g = g; this.root = Path.of(directory).toAbsolutePath().normalize();
        this.quotaBytes = quotaBytes; this.minFreeBytes = minFreeBytes;
        if (quotaBytes < MAX_BYTES || minFreeBytes < 0) throw new IllegalArgumentException("Invalid camera storage limits");
    }

    public String validate(UUID eventId, byte[] bytes) {
        if (bytes.length > MAX_BYTES) throw error(413, "PAYLOAD_TOO_LARGE");
        if (bytes.length == 0) throw error(400, "INVALID_CAMERA_LOG");
        try (var in = new GZIPInputStream(new ByteArrayInputStream(bytes))) {
            // Verify CRC/truncation and cap expansion without holding the decompressed log in memory.
            byte[] block = new byte[8192];
            var prefix = new ByteArrayOutputStream();
            int count, total = 0, newlines = 0;
            while ((count = in.read(block)) != -1) {
                total += count;
                if (total > MAX_EXPANDED_BYTES) throw error(413, "CAMERA_LOG_EXPANSION_LIMIT");
                for (int i = 0; i < count && newlines < 2; i++) {
                    prefix.write(block[i]);
                    if (block[i] == '\n') newlines++;
                    if (prefix.size() > 16 * 1024) throw error(400, "INVALID_CAMERA_LOG");
                }
            }
            String[] lines = StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .decode(ByteBuffer.wrap(prefix.toByteArray())).toString().split("\\r?\\n");
            if (lines.length != 2 || !lines[0].startsWith("#meta ") || !lines[1].equals(CSV_HEADER)) throw error(400, "INVALID_CAMERA_LOG");
            var meta = g.parse(lines[0].substring(6));
            if (!meta.isObject() || !meta.path("schema").isIntegralNumber() || !meta.path("schema").canConvertToLong() || meta.path("schema").longValue() != 1
                    || !meta.path("eventId").asText().equals(eventId.toString())) throw error(400, "INVALID_CAMERA_LOG");
            return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(bytes));
        } catch (com.noddsay.backend.common.ApiException e) { throw e; }
        catch (Exception e) { throw error(400, "INVALID_CAMERA_LOG"); }
    }

    public void requireCapacity(long usedBytes, long incomingBytes) {
        if (usedBytes > quotaBytes - incomingBytes) throw error(503, "CAMERA_STORAGE_FULL");
    }

    public static String key(UUID userId, UUID eventId, String sha) {
        return userId + "/" + eventId + "/" + sha + ".csv.gz";
    }

    /** Caller holds the event file lock and a committed capacity reservation, never a DB connection. */
    public String publish(UUID userId, UUID eventId, String sha, byte[] bytes, long reservedBytes) {
        CameraStorageAdmission.outsideTransaction();
        String key = key(userId, eventId, sha);
        Path target = resolve(key), temp = null;
        try {
            Files.createDirectories(root);
            rejectSymlinks(root);
            rejectSymlinks(target.getParent());
            Files.createDirectories(target.getParent());
            if (Files.exists(target, LinkOption.NOFOLLOW_LINKS)) {
                if (Files.isSymbolicLink(target) || !Arrays.equals(Files.readAllBytes(target), bytes)) throw new IOException("Existing log mismatch");
                return key; // Recover a complete file left behind by a crash before DB commit.
            }
            // Include in-flight files, not just this upload. Read free space after the DB snapshot:
            // a completed reservation has already consumed disk; a new one sees our reservation.
            if (usableSpace() - reservedBytes < minFreeBytes) throw error(503, "CAMERA_STORAGE_FULL");
            temp = Files.createTempFile(target.getParent(), "upload-", ".tmp");
            try (var out = new FileOutputStream(temp.toFile())) { out.write(bytes); out.getFD().sync(); }
            Files.move(temp, target, StandardCopyOption.ATOMIC_MOVE);
            // A DB failure leaves the reservation and complete file for an identical retry.
            return key;
        } catch (IOException e) { throw error(503, "CAMERA_STORAGE_UNAVAILABLE"); }
        finally { if (temp != null) try { Files.deleteIfExists(temp); } catch (IOException ignored) { } }
    }

    /** Read at most the upload limit, under the same event lock used by cleanup. */
    public byte[] readOriginal(String key) {
        CameraStorageAdmission.outsideTransaction();
        Path path = resolve(key);
        rejectSymlinksForRead(path);
        try (var in = Files.newInputStream(path, LinkOption.NOFOLLOW_LINKS)) {
            byte[] bytes = in.readNBytes(MAX_BYTES + 1);
            if (bytes.length == 0 || bytes.length > MAX_BYTES) throw error(503, "CAMERA_STORAGE_UNAVAILABLE");
            return bytes;
        } catch (NoSuchFileException e) { throw error(404, "CAMERA_LOG_NOT_FOUND"); }
        catch (IOException e) { throw error(503, "CAMERA_STORAGE_UNAVAILABLE"); }
    }
    private static void rejectSymlinksForRead(Path path) {
        try { rejectSymlinks(path); }
        catch (IOException e) { throw error(503, "CAMERA_STORAGE_UNAVAILABLE"); }
    }

    long usableSpace() throws IOException { return Files.getFileStore(root).getUsableSpace(); }

    public boolean delete(String key) throws IOException {
        CameraStorageAdmission.outsideTransaction();
        Path p = resolve(key); rejectSymlinks(p); return Files.deleteIfExists(p);
    }
    public boolean exists(String key) {
        CameraStorageAdmission.outsideTransaction();
        try { Path p = resolve(key); rejectSymlinks(p); return Files.isRegularFile(p, LinkOption.NOFOLLOW_LINKS); }
        catch (IOException e) { return false; }
    }
    public Path resolve(String key) {
        if (!key.matches("[0-9a-f-]{36}/[0-9a-f-]{36}/[0-9a-f]{64}\\.csv\\.gz")) throw error(503, "CAMERA_STORAGE_UNAVAILABLE");
        Path p = root.resolve(key).normalize();
        if (!p.startsWith(root)) throw error(503, "CAMERA_STORAGE_UNAVAILABLE");
        return p;
    }
    private static void rejectSymlinks(Path path) throws IOException {
        for (Path p = path; p != null; p = p.getParent()) if (Files.isSymbolicLink(p)) throw new IOException("Symlink in storage path");
    }
    /** Fixed stripes avoid unbounded lock files. Never unlink a lock file: waiters share its inode.
     * All API instances accessing this local filesystem must use these locks, including cleanup.
     */
    public <T> T withEventLock(UUID user, UUID event, boolean wait, Supplier<T> action, T busyResult) {
        CameraStorageAdmission.outsideTransaction();
        Path directory = root.resolve(".locks");
        String stripe = GameSupport.sha(user + ":" + event).substring(0, 3);
        Path lockPath = directory.resolve(stripe + ".lock");
        var local = LOCAL_LOCKS[Integer.parseInt(stripe, 16)];
        long deadline = System.nanoTime() + TimeUnit.SECONDS.toNanos(10);
        boolean acquiredLocal = false;
        try {
            // Only one channel per stripe may be open in this JVM. On some OSes, closing a
            // second channel releases the process's lock on the first channel's file too.
            acquiredLocal = wait ? local.tryAcquire(10, TimeUnit.SECONDS) : local.tryAcquire();
            if (!acquiredLocal) {
                if (!wait) return busyResult;
                throw error(503, "CAMERA_STORAGE_BUSY");
            }
            rejectSymlinks(lockPath); Files.createDirectories(directory);
            try (var channel = FileChannel.open(lockPath, StandardOpenOption.CREATE, StandardOpenOption.WRITE, LinkOption.NOFOLLOW_LINKS)) {
                do {
                    java.nio.channels.FileLock lock = null;
                    try { lock = channel.tryLock(); } catch (OverlappingFileLockException ignored) { }
                    if (lock != null) { try (var acquired = lock) { return action.get(); } }
                    if (!wait) return busyResult;
                    if (System.nanoTime() >= deadline) throw error(503, "CAMERA_STORAGE_BUSY");
                    Thread.sleep(10);
                } while (true);
            }
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt(); throw error(503, "CAMERA_STORAGE_BUSY");
        } catch (IOException e) { throw error(503, "CAMERA_STORAGE_UNAVAILABLE"); }
        finally { if (acquiredLocal) local.release(); }
    }

    public record Candidate(UUID user, UUID event, String key, boolean temporary) {}

    /** Return old candidates only; service rechecks their DB ownership under the event lock. */
    public List<Candidate> oldFiles(Instant cutoff) throws IOException {
        CameraStorageAdmission.outsideTransaction();
        if (!Files.exists(root)) return List.of();
        rejectSymlinks(root);
        var candidates = new ArrayList<Candidate>();
        try (var paths = Files.walk(root, 3)) {
            for (var path : paths.filter(p -> Files.isRegularFile(p, LinkOption.NOFOLLOW_LINKS)).toList()) {
                String key = root.relativize(path).toString().replace('\\', '/');
                boolean log = key.matches("[0-9a-f-]{36}/[0-9a-f-]{36}/[0-9a-f]{64}\\.csv\\.gz");
                boolean temp = key.matches("[0-9a-f-]{36}/[0-9a-f-]{36}/upload-[a-zA-Z0-9-]+\\.tmp");
                if (log || temp) {
                    try {
                        if (Files.getLastModifiedTime(path).toInstant().isBefore(cutoff)) {
                            String[] parts = key.split("/");
                            candidates.add(new Candidate(UUID.fromString(parts[0]), UUID.fromString(parts[1]), key, temp));
                        }
                    } catch (NoSuchFileException | IllegalArgumentException ignored) { }
                }
            }
        }
        return candidates;
    }

    public boolean deleteTemporary(Candidate candidate) throws IOException {
        CameraStorageAdmission.outsideTransaction();
        if (!candidate.temporary() || !candidate.key().matches("[0-9a-f-]{36}/[0-9a-f-]{36}/upload-[a-zA-Z0-9-]+\\.tmp"))
            throw error(503, "CAMERA_STORAGE_UNAVAILABLE");
        Path path = root.resolve(candidate.key()).normalize(); rejectSymlinks(path);
        return Files.deleteIfExists(path);
    }
}
