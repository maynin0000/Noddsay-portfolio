package com.noddsay.backend.game;

import com.noddsay.backend.auth.AuthDtos.Principal;
import org.springframework.security.core.annotation.AuthenticationPrincipal;
import org.springframework.web.bind.annotation.*;
import tools.jackson.databind.JsonNode;

@RestController
public class GameplayLogController {
    private final GameplayLogService service;
    public GameplayLogController(GameplayLogService service) { this.service=service; }
    @PutMapping("/api/v1/users/me/gameplay-logs/{eventId}")
    Object submit(@AuthenticationPrincipal Principal principal,@PathVariable String eventId,@RequestBody JsonNode body) {
        return service.submit(principal,GameSupport.uuid(eventId),body);
    }
}
