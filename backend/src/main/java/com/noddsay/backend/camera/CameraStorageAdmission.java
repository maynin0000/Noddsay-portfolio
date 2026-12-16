package com.noddsay.backend.camera;

import java.util.concurrent.Semaphore;
import java.util.concurrent.TimeUnit;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;
import org.springframework.transaction.support.TransactionSynchronizationManager;
import static com.noddsay.backend.game.GameSupport.error;

/** Bounded waiting before reading part byte arrays, validating gzip or starting storage transactions.
 * Servlet multipart spooling and authentication occur earlier and retain their existing limits.
 */
@Component
public class CameraStorageAdmission {
    private final Semaphore running, capacity;
    private final long waitMs;

    public CameraStorageAdmission(@Value("${app.camera-logs.concurrent-uploads:4}") int concurrent,
            @Value("${app.camera-logs.queued-uploads:128}") int queued,
            @Value("${app.camera-logs.admission-wait-ms:10000}") long waitMs) {
        if (concurrent < 1 || concurrent > 32 || queued < 0 || queued > 1024 || waitMs < 1 || waitMs > 15000)
            throw new IllegalArgumentException("Invalid camera admission limits");
        running = new Semaphore(concurrent, true); capacity = new Semaphore(concurrent + queued);
        this.waitMs = waitMs;
    }

    static void outsideTransaction() {
        if (TransactionSynchronizationManager.isActualTransactionActive())
            throw new IllegalStateException("Camera file operations must run outside a database transaction");
    }

    public Permit enter() {
        outsideTransaction();
        if (!capacity.tryAcquire()) throw error(503, "CAMERA_STORAGE_BUSY");
        boolean acquired = false;
        try {
            acquired = running.tryAcquire(waitMs, TimeUnit.MILLISECONDS);
            if (!acquired) throw error(503, "CAMERA_STORAGE_BUSY");
            return new Permit();
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt(); throw error(503, "CAMERA_STORAGE_BUSY");
        } finally { if (!acquired) capacity.release(); }
    }

    public final class Permit implements AutoCloseable {
        private boolean closed;
        private Permit() {}
        @Override public void close() {
            if (!closed) { closed = true; running.release(); capacity.release(); }
        }
    }
}
