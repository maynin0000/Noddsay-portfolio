package com.noddsay.backend.game;

import com.noddsay.backend.auth.*;
import com.noddsay.backend.camera.CameraLogService;
import jakarta.servlet.http.*;
import org.springframework.http.*;
import org.springframework.security.core.annotation.AuthenticationPrincipal;
import org.springframework.web.bind.annotation.*;
import tools.jackson.databind.JsonNode;

@RestController
public class DeveloperGameplayController {
    private final LiveGameplayService live;
    private final DeveloperGameplayService dashboard;
    private final WebSessionService sessions;
    private final CameraLogService cameraLogs;
    public DeveloperGameplayController(LiveGameplayService live,DeveloperGameplayService dashboard,WebSessionService sessions,CameraLogService cameraLogs) {this.live=live;this.dashboard=dashboard;this.sessions=sessions;this.cameraLogs=cameraLogs;}
    @PutMapping("/api/v1/users/me/gameplay-live/{eventId}")
    Object update(@AuthenticationPrincipal AuthDtos.Principal principal,@PathVariable String eventId,@RequestBody JsonNode body) {return live.submit(principal,GameSupport.uuid(eventId),body);}
    private void authorize(HttpServletRequest request,HttpServletResponse response) {
        response.setHeader("Cache-Control","no-store");
        dashboard.requireDeveloper(sessions.principal(sessions.context(request),false).userId());
    }
    @GetMapping("/api/v1/web/developer/games")
    Object games(HttpServletRequest request,HttpServletResponse response,@RequestParam(required=false) String since,@RequestParam(required=false) String until,@RequestParam(required=false) String mapId,@RequestParam(required=false) String version,@RequestParam(required=false) String mode,@RequestParam(required=false) String state,@RequestParam(defaultValue="0") int offset,@RequestParam(defaultValue="50") int limit) {
        authorize(request,response);return dashboard.list(new DeveloperGameplayService.Filter(since,until,mapId,version,mode,state),offset,limit);
    }
    @GetMapping("/api/v1/web/developer/games/{userId}/{eventId}")
    Object detail(HttpServletRequest request,HttpServletResponse response,@PathVariable String userId,@PathVariable String eventId) {
        authorize(request,response);return dashboard.detail(GameSupport.uuid(userId),GameSupport.uuid(eventId));
    }
    @GetMapping("/api/v1/web/developer/games/{userId}/{eventId}/camera-log")
    ResponseEntity<byte[]> cameraLog(HttpServletRequest request,HttpServletResponse response,@PathVariable String userId,@PathVariable String eventId) {
        authorize(request,response);
        var user=GameSupport.uuid(userId);var event=GameSupport.uuid(eventId);
        byte[] bytes=cameraLogs.download(user,event);
        return ResponseEntity.ok().contentType(MediaType.parseMediaType("application/gzip"))
            .contentLength(bytes.length).cacheControl(CacheControl.noStore())
            .header("Content-Disposition","attachment; filename=\"camera-log-"+event+".csv.gz\"").body(bytes);
    }
    @GetMapping("/api/v1/web/developer/games.csv.zip")
    ResponseEntity<byte[]> csv(HttpServletRequest request,HttpServletResponse response,@RequestParam(required=false) String since,@RequestParam(required=false) String until,@RequestParam(required=false) String mapId,@RequestParam(required=false) String version,@RequestParam(required=false) String mode,@RequestParam(required=false) String state) {
        authorize(request,response);return ResponseEntity.ok().contentType(MediaType.parseMediaType("application/zip")).header("Content-Disposition","attachment; filename=\"gameplay-export.zip\"").body(dashboard.csv(new DeveloperGameplayService.Filter(since,until,mapId,version,mode,state)));
    }
}
