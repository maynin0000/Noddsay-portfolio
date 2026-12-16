package com.noddsay.backend.auth;

import org.springframework.http.HttpStatus;
import org.springframework.security.core.annotation.AuthenticationPrincipal;
import org.springframework.web.bind.annotation.*;

@RestController
@RequestMapping("/api/v1/auth/google")
final class GoogleAuthController {
    private final GoogleAuthService google;
    GoogleAuthController(GoogleAuthService google) { this.google = google; }
    @PostMapping("/start")
    GoogleDtos.StartResponse start(@RequestBody GoogleDtos.StartRequest request) { return google.start(request); }
    @PostMapping("/exchange")
    GoogleDtos.ExchangeResponse exchange(@RequestBody GoogleDtos.ExchangeRequest request) { return google.exchange(request); }
    @PostMapping("/register")
    @ResponseStatus(HttpStatus.CREATED)
    AuthDtos.AuthSession register(@RequestBody GoogleDtos.RegisterRequest request) { return google.register(request); }
    @PostMapping("/link")
    AuthDtos.User link(@AuthenticationPrincipal AuthDtos.Principal principal, @RequestBody GoogleDtos.LinkRequest request) { return google.link(principal, request); }
}
