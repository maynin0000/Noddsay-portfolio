package com.noddsay.backend.camera;

import com.noddsay.backend.auth.AuthDtos.Principal;
import jakarta.servlet.http.HttpServletRequest;
import jakarta.servlet.http.Part;
import java.io.IOException;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;
import org.springframework.security.core.annotation.AuthenticationPrincipal;
import org.springframework.web.bind.annotation.*;
import static com.noddsay.backend.game.GameSupport.*;

@RestController
public class CameraLogController {
    private final CameraLogService service;
    public CameraLogController(CameraLogService service) { this.service = service; }

    @PutMapping(value = "/api/v1/users/me/camera-logs/{eventId}", consumes = MediaType.MULTIPART_FORM_DATA_VALUE)
    public ResponseEntity<?> upload(@AuthenticationPrincipal Principal principal, @PathVariable String eventId,
            HttpServletRequest request) throws jakarta.servlet.ServletException, IOException {
        service.checkRate(principal);
        try (var permit = service.admit()) {
            var id = uuid(eventId);
            Part summary = null, log = null;
            for (Part part : request.getParts()) {
                switch (part.getName()) {
                    case "summary" -> { if (summary != null) throw error(400, "MALFORMED_REQUEST"); summary = part; }
                    case "log" -> { if (log != null) throw error(400, "MALFORMED_REQUEST"); log = part; }
                    default -> throw error(400, "MALFORMED_REQUEST");
                }
            }
            if (summary == null) throw error(400, "MALFORMED_REQUEST");
            var result = service.storeAdmitted(principal, id, read(summary, "application/json", CameraSummary.MAX_BYTES),
                    log == null ? null : read(log, "application/gzip", CameraLogStorage.MAX_BYTES));
            return ResponseEntity.status(result.created() ? 201 : 200)
                    .body(object("stored", result.stored(), "duplicate", result.duplicate(), "logStored", result.logStored()));
        }
    }

    private byte[] read(Part part, String mime, int max) throws IOException {
        try {
            if (part.getContentType() == null || !MediaType.valueOf(mime).isCompatibleWith(MediaType.parseMediaType(part.getContentType())))
                throw error(415, "UNSUPPORTED_MEDIA_TYPE");
        } catch (IllegalArgumentException e) { throw error(415, "UNSUPPORTED_MEDIA_TYPE"); }
        if (part.getSize() > max) throw error(413, "PAYLOAD_TOO_LARGE");
        try (var in = part.getInputStream()) {
            byte[] bytes = in.readNBytes(max + 1);
            if (bytes.length > max) throw error(413, "PAYLOAD_TOO_LARGE");
            return bytes;
        }
    }
}
