package com.noddsay.backend.game;

import com.noddsay.backend.auth.AuthDtos.Principal;
import org.springframework.security.core.annotation.AuthenticationPrincipal;
import org.springframework.web.bind.annotation.*;
import tools.jackson.databind.JsonNode;

@RestController
public class AchievementController {
    private final AchievementService service;
    public AchievementController(AchievementService service) { this.service = service; }
    @GetMapping("/api/v1/users/me/achievements")
    Object list(@AuthenticationPrincipal Principal p) { return service.list(p); }
    @PutMapping("/api/v1/users/me/progress-events/{eventId}")
    Object submit(@AuthenticationPrincipal Principal p,@PathVariable String eventId,@RequestBody JsonNode body) {
        return service.submit(p,GameSupport.uuid(eventId),body);
    }
}
