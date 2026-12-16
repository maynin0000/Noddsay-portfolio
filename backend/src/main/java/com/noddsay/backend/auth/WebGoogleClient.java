package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.time.Clock;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;

/** Separate credentials prevent switching the web client ID from breaking installed legacy clients. */
@Component
class WebGoogleClient {
    private final GoogleOidcClient delegate;
    private final boolean configured;
    WebGoogleClient(@Value("${app.auth.web.google-client-id:}") String id,
            @Value("${app.auth.web.google-client-secret:}") String secret, Clock clock, AuthInput input) {
        delegate = new GoogleOidcClient(id, secret, clock, input);
        configured = !id.isBlank() && !secret.isBlank();
    }
    String clientId() {
        if (!configured) throw new ApiException(503, "GOOGLE_WEB_NOT_CONFIGURED", "웹 Google 로그인이 아직 준비되지 않았습니다.");
        return delegate.clientId();
    }
    GoogleIdentityClient.Identity exchange(String code, String verifier, String redirect, String nonce) {
        clientId(); return delegate.exchange(code, verifier, redirect, nonce);
    }
}
