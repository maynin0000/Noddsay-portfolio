package com.noddsay.backend.auth;

import jakarta.servlet.http.HttpServletRequest;
import org.springframework.http.HttpStatus;
import org.springframework.web.bind.annotation.*;

@RestController
@RequestMapping("/api/v1/web/auth/password-resets")
class PasswordResetController {
    private final WebSessionService sessions;
    private final PasswordResetService reset;
    PasswordResetController(WebSessionService sessions, PasswordResetService reset) {
        this.sessions = sessions; this.reset = reset;
    }
    record Send(String email) {}
    record Verify(String email, String code) {
        @Override public String toString() { return "Verify[redacted]"; }
    }
    record Complete(String verificationToken, String newPassword) {
        @Override public String toString() { return "Complete[redacted]"; }
    }
    @PostMapping @ResponseStatus(HttpStatus.ACCEPTED)
    void send(HttpServletRequest request, @RequestBody Send body) {
        anonymous(request); reset.send(body.email());
    }
    @PostMapping("/verify")
    PasswordResetService.Proof verify(HttpServletRequest request, @RequestBody Verify body) {
        anonymous(request); return reset.verify(body.email(), body.code());
    }
    @PostMapping("/complete") @ResponseStatus(HttpStatus.NO_CONTENT)
    void complete(HttpServletRequest request, @RequestBody Complete body) {
        anonymous(request); reset.complete(body.verificationToken(), body.newPassword());
    }
    private void anonymous(HttpServletRequest request) {
        var session = sessions.context(request);
        if (session == null) throw WebSessionService.unauthenticated();
        WebSessionService.requireAnonymous(session);
    }
}
