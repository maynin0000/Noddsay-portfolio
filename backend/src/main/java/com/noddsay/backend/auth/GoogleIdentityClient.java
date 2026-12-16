package com.noddsay.backend.auth;

interface GoogleIdentityClient {
    String clientId();
    Identity exchange(String code, String verifier, String redirectUri, String nonce);
    record Identity(String subject, String email) {
        @Override public String toString() { return "GoogleIdentity[redacted]"; }
    }
}
