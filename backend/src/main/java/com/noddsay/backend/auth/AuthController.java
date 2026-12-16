package com.noddsay.backend.auth;

import org.springframework.http.HttpStatus;
import org.springframework.security.core.annotation.AuthenticationPrincipal;
import org.springframework.web.bind.annotation.*;

@RestController
@RequestMapping("/api/v1")
public class AuthController {
    private final AuthService auth;
    public AuthController(AuthService auth) { this.auth = auth; }

    @PostMapping("/auth/register")
    @ResponseStatus(HttpStatus.CREATED)
    AuthDtos.User register(@RequestBody AuthDtos.RegisterRequest request) { return auth.register(request); }

    @PostMapping("/auth/login")
    AuthDtos.AuthSession login(@RequestBody AuthDtos.LoginRequest request) { return auth.login(request); }

    @PostMapping("/auth/refresh")
    AuthDtos.AuthSession refresh(@RequestBody AuthDtos.RefreshRequest request) { return auth.refresh(request); }

    @PostMapping("/auth/logout")
    @ResponseStatus(HttpStatus.NO_CONTENT)
    void logout(@RequestBody AuthDtos.RefreshRequest request) { auth.logout(request); }

    @GetMapping("/users/me")
    AuthDtos.User me(@AuthenticationPrincipal AuthDtos.Principal principal) { return auth.me(principal); }
}
