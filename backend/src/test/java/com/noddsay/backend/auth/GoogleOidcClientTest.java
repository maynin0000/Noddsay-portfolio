package com.noddsay.backend.auth;

import com.nimbusds.jose.*;
import com.nimbusds.jose.crypto.RSASSASigner;
import com.nimbusds.jose.jwk.gen.RSAKeyGenerator;
import com.nimbusds.jwt.*;
import com.noddsay.backend.common.ApiException;
import jakarta.validation.Validation;
import java.time.*;
import java.util.*;
import org.junit.jupiter.api.Test;
import org.springframework.security.oauth2.jwt.NimbusJwtDecoder;
import org.springframework.web.client.RestTemplate;
import org.springframework.test.web.client.MockRestServiceServer;
import org.springframework.http.MediaType;
import org.springframework.http.HttpMethod;
import static org.springframework.test.web.client.match.MockRestRequestMatchers.*;
import static org.springframework.test.web.client.response.MockRestResponseCreators.*;
import static org.assertj.core.api.Assertions.*;

class GoogleOidcClientTest {
    static final String CLIENT = "test.apps.googleusercontent.com";
    private final com.nimbusds.jose.jwk.RSAKey key = new RSAKeyGenerator(2048).generate();
    private final Instant now = Instant.now();
    private final GoogleOidcClient google = new GoogleOidcClient(CLIENT, "", new RestTemplate(),
            NimbusJwtDecoder.withPublicKey(key.toRSAPublicKey()).build(), Clock.fixed(now, ZoneOffset.UTC),
            new AuthInput(Validation.buildDefaultValidatorFactory().getValidator()));
    GoogleOidcClientTest() throws Exception {}

    private JWTClaimsSet.Builder claims() {
        return new JWTClaimsSet.Builder().issuer("https://accounts.google.com").audience(CLIENT).subject("google-subject-123")
                .issueTime(Date.from(now)).expirationTime(Date.from(now.plusSeconds(300)))
                .claim("nonce", "expected-nonce").claim("email", "RowER@example.com").claim("email_verified", true);
    }
    private String signed(JWTClaimsSet claims) throws Exception {
        var jwt = new SignedJWT(new JWSHeader(JWSAlgorithm.RS256), claims); jwt.sign(new RSASSASigner(key)); return jwt.serialize();
    }
    @Test void acceptsSignedIdentityAndNormalizesEmail() throws Exception {
        assertThat(google.verify(signed(claims().build()), "expected-nonce"))
                .isEqualTo(new GoogleIdentityClient.Identity("google-subject-123", "rower@example.com"));
        assertThat(google.verify(signed(claims().issuer("accounts.google.com").build()), "expected-nonce").subject()).isEqualTo("google-subject-123");
    }
    @Test void rejectsWrongIssuerAudienceAuthorizedPartyNonceExpiryAndIssuedAt() throws Exception {
        var invalid = List.of(claims().issuer("https://attacker.example").build(), claims().audience("other").build(),
                claims().audience(List.of(CLIENT, "other")).build(), claims().claim("azp", "other").build(),
                claims().claim("nonce", "different").build(), claims().expirationTime(Date.from(now.minusSeconds(1))).build(),
                claims().expirationTime(null).build(), claims().issueTime(null).build(),
                claims().issueTime(Date.from(now.plusSeconds(120))).build(), claims().subject("").build());
        for (var value : invalid) {
            String token = signed(value);
            assertThatThrownBy(() -> google.verify(token, "expected-nonce")).isInstanceOf(ApiException.class)
                    .extracting(e -> ((ApiException)e).code()).isEqualTo("GOOGLE_AUTH_INVALID");
        }
    }
    @Test void rejectsForgedAndUnsignedTokensAndMissingVerifiedEmail() throws Exception {
        var other = new RSAKeyGenerator(2048).generate();
        var forged = new SignedJWT(new JWSHeader(JWSAlgorithm.RS256), claims().build()); forged.sign(new RSASSASigner(other));
        assertThatThrownBy(() -> google.verify(forged.serialize(), "expected-nonce")).isInstanceOf(ApiException.class);
        assertThatThrownBy(() -> google.verify(new PlainJWT(claims().build()).serialize(), "expected-nonce")).isInstanceOf(ApiException.class);
        String unverified = signed(claims().claim("email_verified", false).build());
        assertThatThrownBy(() -> google.verify(unverified, "expected-nonce")).isInstanceOf(ApiException.class)
                .extracting(e -> ((ApiException)e).code()).isEqualTo("GOOGLE_EMAIL_UNAVAILABLE");
    }
    @Test void unconfiguredProviderDoesNotBreakEmailAuthentication() {
        var disabled = new GoogleOidcClient("", "", Clock.systemUTC(), new AuthInput(Validation.buildDefaultValidatorFactory().getValidator()));
        assertThatThrownBy(disabled::clientId).isInstanceOf(ApiException.class)
                .extracting(e -> ((ApiException)e).code()).isEqualTo("GOOGLE_NOT_CONFIGURED");
    }
    @Test void exchangesCodeAsFormAndVerifiesTheReturnedSignedToken() throws Exception {
        var http = new RestTemplate();
        var server = MockRestServiceServer.bindTo(http).build();
        var form = new org.springframework.util.LinkedMultiValueMap<String, String>();
        form.add("client_id", CLIENT); form.add("client_secret", "test-secret"); form.add("grant_type", "authorization_code");
        form.add("code", "code/with+symbols"); form.add("code_verifier", "a".repeat(43)); form.add("redirect_uri", "http://127.0.0.1:49152/oauth2/callback/");
        server.expect(requestTo(GoogleOidcClient.TOKEN_URL)).andExpect(method(HttpMethod.POST)).andExpect(content().formData(form))
                .andRespond(withSuccess("{\"id_token\":\"" + signed(claims().build()) + "\",\"access_token\":\"unused-provider-token\"}", MediaType.APPLICATION_JSON));
        var client = new GoogleOidcClient(CLIENT, "test-secret", http, NimbusJwtDecoder.withPublicKey(key.toRSAPublicKey()).build(),
                Clock.fixed(now, ZoneOffset.UTC), new AuthInput(Validation.buildDefaultValidatorFactory().getValidator()));
        assertThat(client.exchange("code/with+symbols", "a".repeat(43), "http://127.0.0.1:49152/oauth2/callback/", "expected-nonce").subject()).isEqualTo("google-subject-123");
        server.verify();
    }
    @Test void providerErrorBodyNeverLeaksToTheApiError() throws Exception {
        var http = new RestTemplate(); var server = MockRestServiceServer.bindTo(http).build();
        server.expect(requestTo(GoogleOidcClient.TOKEN_URL)).andRespond(withBadRequest().body("secret-provider-details"));
        var client = new GoogleOidcClient(CLIENT, "", http, NimbusJwtDecoder.withPublicKey(key.toRSAPublicKey()).build(),
                Clock.fixed(now, ZoneOffset.UTC), new AuthInput(Validation.buildDefaultValidatorFactory().getValidator()));
        assertThatThrownBy(() -> client.exchange("code", "a".repeat(43), "http://127.0.0.1:49152/oauth2/callback/", "expected-nonce"))
                .isInstanceOf(ApiException.class).hasMessageNotContaining("secret-provider-details");
        server.verify();
    }
}
