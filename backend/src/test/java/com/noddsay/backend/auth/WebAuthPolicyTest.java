package com.noddsay.backend.auth;

import org.junit.jupiter.api.Test;
import org.springframework.mock.web.*;
import static org.assertj.core.api.Assertions.*;

class WebAuthPolicyTest {
    @Test void productionCookieIsHostOnlySecureAndHttpOnlyWhileHttpIsRestrictedToLoopbackDevelopment() {
        var policy = new WebAuthPolicy("https://game.example", true);
        var response = new MockHttpServletResponse(); policy.cookie(response, "test", java.time.Duration.ofDays(7));
        assertThat(response.getHeader("Set-Cookie")).contains("__Host-noddsay-web=test", "Secure", "HttpOnly", "SameSite=Lax", "Max-Age=604800", "Path=/").doesNotContain("Domain=");
        assertThat(new WebAuthPolicy("http://localhost:5173", false).cookieName()).isEqualTo("noddsay-web-dev");
        for (String origin : new String[]{"https://game.example/", "https://game.example/path", "https://evil@game.example", "https://game.example?query", "http://game.example", "null"})
            assertThatThrownBy(() -> new WebAuthPolicy(origin, true)).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new WebAuthPolicy("https://game.example", false)).isInstanceOf(IllegalArgumentException.class);
    }
    @Test void rejectsDuplicateOriginCrossSiteMetadataAndDuplicateSessionCookies() {
        var policy = new WebAuthPolicy("https://game.example", true); var request = new MockHttpServletRequest();
        request.addHeader("Origin", "https://game.example"); request.addHeader("Origin", "https://evil.example");
        assertThatThrownBy(() -> policy.checkOrigin(request, true)).isInstanceOf(com.noddsay.backend.common.ApiException.class);
        request.removeHeader("Origin"); request.addHeader("Origin", "https://game.example"); request.addHeader("Sec-Fetch-Site", "cross-site");
        assertThatThrownBy(() -> policy.checkOrigin(request, true)).isInstanceOf(com.noddsay.backend.common.ApiException.class);
        request.setCookies(new jakarta.servlet.http.Cookie(policy.cookieName(), "a"), new jakarta.servlet.http.Cookie(policy.cookieName(), "b"));
        assertThatThrownBy(() -> policy.cookie(request)).isInstanceOf(com.noddsay.backend.common.ApiException.class);
    }
}
