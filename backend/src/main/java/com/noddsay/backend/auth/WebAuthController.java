package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import jakarta.servlet.http.*;
import org.springframework.dao.DataAccessException;
import org.springframework.http.HttpStatus;
import org.springframework.transaction.TransactionException;
import org.springframework.web.bind.annotation.*;

@RestController
@RequestMapping("/api/v1/web/auth")
class WebAuthController {
    private final WebSessionService sessions;
    private final WebGoogleService google;
    private final WebAuthPolicy policy;
    WebAuthController(WebSessionService sessions, WebGoogleService google, WebAuthPolicy policy) {
        this.sessions = sessions; this.google = google; this.policy = policy;
    }
    @GetMapping("/session")
    WebSessionService.Snapshot session(HttpServletRequest request, HttpServletResponse response) { return sessions.bootstrap(request, response); }
    @PostMapping("/register") @ResponseStatus(HttpStatus.CREATED)
    WebSessionService.Snapshot register(HttpServletRequest request, HttpServletResponse response, @RequestBody AuthDtos.RegisterRequest body) { return sessions.register(request, response, body); }
    @PostMapping("/login")
    WebSessionService.Snapshot login(HttpServletRequest request, HttpServletResponse response, @RequestBody AuthDtos.LoginRequest body) { return sessions.login(request, response, body); }
    @PostMapping("/logout") @ResponseStatus(HttpStatus.NO_CONTENT)
    void logout(HttpServletRequest request, HttpServletResponse response) { sessions.logout(request, response); }
    @PostMapping("/google/start")
    WebGoogleService.StartResponse start(HttpServletRequest request, @RequestBody WebGoogleService.StartRequest body) { return google.start(request, body); }
    @GetMapping("/google/callback")
    void callback(HttpServletRequest request, HttpServletResponse response, @RequestParam(required = false) String state,
            @RequestParam(required = false) String code, @RequestParam(required = false) String error) {
        // Catch outside the service transactions so failed changes have already rolled back.
        try { google.callback(request, response, state, code, error); }
        catch (ApiException failure) { policy.googleFailure(response, failure.code()); }
        catch (DataAccessException | TransactionException failure) { policy.googleFailure(response, "SERVICE_UNAVAILABLE"); }
    }
    @PostMapping("/google/register") @ResponseStatus(HttpStatus.CREATED)
    WebSessionService.Snapshot googleRegister(HttpServletRequest request, HttpServletResponse response, @RequestBody WebGoogleService.RegisterRequest body) { return google.register(request, response, body); }
    @PostMapping("/google/link")
    WebSessionService.Snapshot link(HttpServletRequest request, @RequestBody WebGoogleService.LinkRequest body) { return google.link(request, body); }
}
