package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.time.Clock;
import java.time.Duration;
import java.util.List;
import java.util.Map;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.http.client.SimpleClientHttpRequestFactory;
import org.springframework.security.oauth2.jwt.*;
import org.springframework.stereotype.Component;
import org.springframework.util.LinkedMultiValueMap;
import org.springframework.web.client.*;

@Component
final class GoogleOidcClient implements GoogleIdentityClient {
    static final String TOKEN_URL = "https://oauth2.googleapis.com/token";
    private final String clientId;
    private final String secret;
    private final RestTemplate http;
    private final JwtDecoder decoder;
    private final Clock clock;
    private final AuthInput input;

    @Autowired
    GoogleOidcClient(@Value("${app.auth.google.client-id:}") String clientId,
            @Value("${app.auth.google.client-secret:}") String secret, Clock clock, AuthInput input) {
        this(clientId, secret, httpClient(), null, clock, input);
    }

    GoogleOidcClient(String clientId, String secret, RestTemplate http, JwtDecoder decoder, Clock clock, AuthInput input) {
        if (!clientId.isEmpty() && !clientId.matches("[A-Za-z0-9_-]+\\.apps\\.googleusercontent\\.com")) {
            throw new IllegalArgumentException("Google OAuth client ID must end with .apps.googleusercontent.com");
        }
        this.clientId = clientId;
        this.secret = secret;
        this.http = http;
        this.decoder = decoder != null ? decoder : NimbusJwtDecoder
                .withJwkSetUri("https://www.googleapis.com/oauth2/v3/certs").restOperations(http).build();
        this.clock = clock;
        this.input = input;
    }

    @Override public String clientId() {
        if (clientId.isEmpty()) throw new ApiException(503, "GOOGLE_NOT_CONFIGURED", "Google 로그인이 아직 준비되지 않았습니다. 이메일 로그인을 이용해주세요.");
        return clientId;
    }

    @Override public Identity exchange(String code, String verifier, String redirectUri, String nonce) {
        var form = new LinkedMultiValueMap<String, String>();
        form.add("client_id", clientId());
        if (!secret.isEmpty()) form.add("client_secret", secret);
        form.add("grant_type", "authorization_code");
        form.add("code", code);
        form.add("code_verifier", verifier);
        form.add("redirect_uri", redirectUri);
        try {
            Map<?, ?> response = http.postForObject(TOKEN_URL, form, Map.class);
            if (response == null || !(response.get("id_token") instanceof String token)) throw invalid();
            return verify(token, nonce);
        } catch (HttpClientErrorException error) {
            // Do not relay provider response bodies (codes, tokens, client configuration) to users or logs.
            throw invalid();
        } catch (RestClientException error) {
            throw new ApiException(503, "GOOGLE_UNAVAILABLE", "Google 인증에 연결할 수 없습니다. 다시 로그인해주세요.");
        }
    }

    Identity verify(String token, String nonce) {
        try {
            Jwt jwt = decoder.decode(token); // RS256 signature, trusted fixed JWKS, standard time checks.
            var claims = jwt.getClaims();
            var now = clock.instant();
            if (!("https://accounts.google.com".equals(claims.get("iss")) || "accounts.google.com".equals(claims.get("iss")))
                    || !List.of(clientId()).equals(jwt.getAudience())
                    || (claims.containsKey("azp") && !clientId.equals(claims.get("azp")))
                    || jwt.getExpiresAt() == null || !now.isBefore(jwt.getExpiresAt())
                    || jwt.getIssuedAt() == null || jwt.getIssuedAt().isAfter(now.plusSeconds(60))
                    || !nonce.equals(claims.get("nonce"))
                    || jwt.getSubject() == null || !jwt.getSubject().matches("[\\x21-\\x7E]{1,255}")) throw invalid();
            if (!(Boolean.TRUE.equals(claims.get("email_verified")) || "true".equals(claims.get("email_verified")))
                    || !(claims.get("email") instanceof String email)) {
                throw new ApiException(422, "GOOGLE_EMAIL_UNAVAILABLE", "확인된 Google 이메일이 필요합니다.");
            }
            return new Identity(jwt.getSubject(), input.email(email));
        } catch (JwtException | IllegalArgumentException error) {
            throw invalid();
        }
    }

    private static ApiException invalid() { return new ApiException(401, "GOOGLE_AUTH_INVALID", "Google 인증을 다시 진행해주세요."); }
    private static RestTemplate httpClient() {
        var factory = new SimpleClientHttpRequestFactory();
        factory.setConnectTimeout(Duration.ofSeconds(5));
        factory.setReadTimeout(Duration.ofSeconds(10));
        return new RestTemplate(factory);
    }
}
