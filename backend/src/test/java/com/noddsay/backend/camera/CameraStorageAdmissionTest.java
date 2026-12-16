package com.noddsay.backend.camera;

import java.util.concurrent.*;
import org.junit.jupiter.api.Test;
import static org.assertj.core.api.Assertions.*;

class CameraStorageAdmissionTest {
    @Test void fullCapacityFailsImmediatelyAndClosingTwiceDoesNotLeakPermits() {
        var gate=new CameraStorageAdmission(1,0,100);
        var permit=gate.enter();
        assertThatThrownBy(gate::enter).hasMessage("CAMERA_STORAGE_BUSY");
        permit.close();permit.close();
        try(var next=gate.enter()) { assertThatThrownBy(gate::enter).hasMessage("CAMERA_STORAGE_BUSY"); }
    }

    @Test void timeoutAndInterruptReleaseQueueCapacity() throws Exception {
        var gate=new CameraStorageAdmission(1,1,50);
        try(var active=gate.enter()) {
            assertThatThrownBy(gate::enter).hasMessage("CAMERA_STORAGE_BUSY");
            assertThatThrownBy(gate::enter).hasMessage("CAMERA_STORAGE_BUSY");
        }
        var waitingGate=new CameraStorageAdmission(1,1,10000);
        try(var active=waitingGate.enter();var workers=Executors.newVirtualThreadPerTaskExecutor()) {
            var started=new CountDownLatch(1);
            var worker=workers.submit(() -> {
                started.countDown();Thread.currentThread().interrupt();
                assertThatThrownBy(waitingGate::enter).hasMessage("CAMERA_STORAGE_BUSY");
                assertThat(Thread.interrupted()).isTrue();
            });
            assertThat(started.await(1,TimeUnit.SECONDS)).isTrue();worker.get(1,TimeUnit.SECONDS);
        }
        try(var next=waitingGate.enter()) { assertThat(next).isNotNull(); }
    }
}
