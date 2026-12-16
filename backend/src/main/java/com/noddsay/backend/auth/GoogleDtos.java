package com.noddsay.backend.auth;

import java.time.Instant;

public final class GoogleDtos {
    private GoogleDtos() {}
    public record StartRequest(String redirectUri, String codeChallenge) {}
    public record StartResponse(String attemptToken, String authorizationUrl, String state, Instant expiresAt) {
        @Override public String toString() { return "GoogleStart[redacted]"; }
    }
    public record ExchangeRequest(String attemptToken, String state, String code, String codeVerifier) {
        @Override public String toString() { return "GoogleExchange[redacted]"; }
    }
    public record ExchangeResponse(String status, AuthDtos.AuthSession session, String registrationToken,
                                   String email, Instant expiresAt) {
        @Override public String toString() { return "GoogleLogin[redacted]"; }
    }
    public record RegisterRequest(String registrationToken, String teamName, String displayName) {
        public RegisterRequest(String registrationToken, String teamName) { this(registrationToken, teamName, null); }
        @Override public String toString() { return "GoogleRegister[redacted]"; }
    }
    public record LinkRequest(String registrationToken, String password) {
        @Override public String toString() { return "GoogleLink[redacted]"; }
    }
}
