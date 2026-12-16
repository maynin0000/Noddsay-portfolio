package com.noddsay.backend.auth;

import jakarta.servlet.http.HttpServletRequest;
import org.springframework.http.HttpStatus;
import org.springframework.web.bind.annotation.*;

@RestController
@RequestMapping("/api/v1/web/auth/email-verifications")
class SignupVerificationController {
    private final WebSessionService sessions;
    private final SignupEmailVerification verification;
    SignupVerificationController(WebSessionService sessions, SignupEmailVerification verification) {
        this.sessions = sessions; this.verification = verification;
    }

    record Send(String email) {}
    record Verify(String email, String code) {
        @Override public String toString() { return "Verify[redacted]"; }
    }

    @PostMapping @ResponseStatus(HttpStatus.NO_CONTENT)
    void send(HttpServletRequest request, @RequestBody Send body) {
        anonymous(request);
        verification.send(body.email());
    }

    @PostMapping("/verify")
    SignupEmailVerification.Proof verify(HttpServletRequest request, @RequestBody Verify body) {
        anonymous(request);
        return verification.verify(body.email(), body.code());
    }

    private void anonymous(HttpServletRequest request) {
        var session = sessions.context(request);
        if (session == null) throw WebSessionService.unauthenticated();
        WebSessionService.requireAnonymous(session);
    }
}
