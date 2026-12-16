package com.noddsay.backend.motion;

import com.noddsay.backend.auth.WebSessionService;
import jakarta.servlet.http.HttpServletRequest;
import org.springframework.web.bind.annotation.*;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.uuid;

@RestController
public class MotionImproveController {
    private final MotionImproveService service;
    private final WebSessionService sessions;
    public MotionImproveController(MotionImproveService service,WebSessionService sessions) { this.service=service;this.sessions=sessions; }
    @PutMapping("/api/v1/motion-improve/pc/candidates/{key}")
    Object put(@PathVariable String key,@RequestBody JsonNode body) { return service.put(key,body); }
    @GetMapping("/api/v1/motion-improve/pc/candidates")
    Object pcList(@RequestParam(defaultValue="approved") String status,@RequestParam(defaultValue="0") int page) { return service.pcList(status,page); }
    @PostMapping("/api/v1/motion-improve/pc/candidates/{key}/mr-claim")
    Object claim(@PathVariable String key,@RequestBody JsonNode body) { return service.claim(key,body); }
    @PostMapping("/api/v1/motion-improve/pc/candidates/{key}/mr")
    Object mr(@PathVariable String key,@RequestBody JsonNode body) { return service.recordMr(key,body); }
    @GetMapping("/api/v1/web/developer/motion-improve/candidates")
    Object list(HttpServletRequest request,@RequestParam(required=false) String status,@RequestParam(defaultValue="0") int page) {
        return service.webList(sessions.context(request),status,page);
    }
    @PostMapping("/api/v1/web/developer/motion-improve/candidates/{id}/decision")
    Object decide(HttpServletRequest request,@PathVariable String id,@RequestBody JsonNode body) { return service.decide(sessions.context(request),uuid(id),body); }
}
