package com.noddsay.backend.auth;

import jakarta.servlet.http.*;
import java.util.UUID;
import org.springframework.http.HttpStatus;
import org.springframework.web.bind.annotation.*;

@RestController
class DesktopLaunchController {
    private final DesktopLaunchService launches;
    DesktopLaunchController(DesktopLaunchService launches) { this.launches = launches; }
    @PostMapping("/api/v1/web/game-launches") @ResponseStatus(HttpStatus.CREATED)
    DesktopLaunchService.Created create(HttpServletRequest request) { return launches.create(request); }
    @GetMapping("/api/v1/web/game-launches/{id}")
    DesktopLaunchService.Status status(HttpServletRequest request, @PathVariable UUID id) { return launches.status(request, id); }
    @PostMapping("/api/v1/web/game-launches/{id}/approve")
    DesktopLaunchService.Status approve(HttpServletRequest request, @PathVariable UUID id, @RequestBody DesktopLaunchService.ApproveRequest body) { return launches.approve(request, id, body); }
    @PostMapping("/api/v1/web/game-launches/{id}/cancel") @ResponseStatus(HttpStatus.NO_CONTENT)
    void cancel(HttpServletRequest request, @PathVariable UUID id) { launches.cancel(request, id); }
    @PostMapping("/api/v1/auth/desktop/launches/{id}/bind")
    DesktopLaunchService.Status bind(HttpServletResponse response, @PathVariable UUID id, @RequestBody DesktopLaunchService.BindRequest body) {
        response.setHeader("Cache-Control", "no-store"); return launches.bind(id, body);
    }
    @PostMapping("/api/v1/auth/desktop/launches/{id}/exchange")
    AuthDtos.AuthSession exchange(HttpServletResponse response, @PathVariable UUID id, @RequestBody DesktopLaunchService.ExchangeRequest body) {
        response.setHeader("Cache-Control", "no-store"); return launches.exchange(id, body);
    }
}
