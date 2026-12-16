package com.noddsay.backend.auth;

import java.time.Instant;
import java.util.UUID;

public final class AuthDtos {
    private AuthDtos() {}

    public record RegisterRequest(String email, String password, String teamName, String displayName, String signupToken) {
        @Override public String toString() { return "RegisterRequest[redacted]"; }
    }
    public record LoginRequest(String email, String password) {
        @Override public String toString() { return "LoginRequest[redacted]"; }
    }
    public record RefreshRequest(String refreshToken) {
        @Override public String toString() { return "RefreshRequest[redacted]"; }
    }
    public record User(UUID userId, String email, Instant createdAt, String displayName) {}
    public record AuthSession(User user, String tokenType, String accessToken, Instant accessTokenExpiresAt,
            String refreshToken, Instant refreshTokenExpiresAt) {
        @Override public String toString() { return "AuthSession[redacted]"; }
    }
    public record Principal(UUID userId, UUID sessionId) {}
}
