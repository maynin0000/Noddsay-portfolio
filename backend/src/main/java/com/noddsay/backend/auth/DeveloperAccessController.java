package com.noddsay.backend.auth;

import jakarta.servlet.http.HttpServletRequest;
import org.springframework.web.bind.annotation.*;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.*;

@RestController
@RequestMapping("/api/v1/web/developer")
public class DeveloperAccessController {
    private final DeveloperAccessService access;
    private final WebSessionService sessions;
    public DeveloperAccessController(DeveloperAccessService access,WebSessionService sessions) {
        this.access=access;this.sessions=sessions;
    }
    @GetMapping("/access")
    Object access(HttpServletRequest request) {
        return access.access(sessions.principal(sessions.context(request),false).userId());
    }
    @GetMapping("/members")
    Object members(HttpServletRequest request,@RequestParam(required=false) String email,
                   @RequestParam(defaultValue="0") int offset,@RequestParam(defaultValue="20") int limit) {
        return access.members(sessions.context(request),email,offset,limit);
    }
    @PostMapping("/members/{userId}")
    Object change(HttpServletRequest request,@PathVariable String userId,@RequestBody JsonNode body) {
        fields(body,"developer","expectedDeveloper");
        if(!body.path("developer").isBoolean() || !body.path("expectedDeveloper").isBoolean()) throw error(422,"VALIDATION_FAILED");
        return access.change(sessions.context(request),uuid(userId),body.path("developer").asBoolean(),body.path("expectedDeveloper").asBoolean());
    }
    @GetMapping("/access-events")
    Object events(HttpServletRequest request,@RequestParam(defaultValue="0") int offset,@RequestParam(defaultValue="20") int limit) {
        return access.events(sessions.context(request),offset,limit);
    }
}
