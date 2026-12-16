package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import jakarta.servlet.http.HttpServletRequest;
import jakarta.servlet.http.HttpServletResponse;
import java.net.URI;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.time.Duration;
import java.util.Collections;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.http.ResponseCookie;
import org.springframework.stereotype.Component;

@Component
public final class WebAuthPolicy {
    public static final String PREFIX = "/api/v1/web/";
    private final String origin;
    private final boolean secure;
    public WebAuthPolicy(@Value("${app.auth.web.origin:https://k15a206.p.ssafy.io}") String origin,
            @Value("${app.auth.web.secure-cookie:true}") boolean secure) {
        URI uri = URI.create(origin);
        boolean local = "http".equals(uri.getScheme()) && ("localhost".equals(uri.getHost()) || "127.0.0.1".equals(uri.getHost()));
        if (uri.getHost() == null || uri.getRawUserInfo() != null || uri.getRawQuery() != null || uri.getRawFragment() != null
                || !uri.getRawPath().isEmpty() || !("https".equals(uri.getScheme()) || local)
                || (!secure && !local)) throw new IllegalArgumentException("WEB_ORIGIN must be an exact HTTPS origin (HTTP only for local development)");
        this.origin = origin; this.secure = secure;
    }
    public String origin() { return origin; }
    public String callback() { return origin + PREFIX + "auth/google/callback"; }
    public String completion() { return origin + "/auth/google/complete"; }
    boolean isGoogleCallback(HttpServletRequest request) {
        return "GET".equals(request.getMethod()) && (PREFIX + "auth/google/callback").equals(request.getServletPath());
    }
    void googleFailure(HttpServletResponse response, String code) {
        // Only server-generated error codes belong here, never Google's raw error/error_description.
        String callbackCode = "AUTHENTICATION_REQUIRED".equals(code) ? "GOOGLE_FLOW_EXPIRED" : code;
        response.setHeader("Cache-Control", "no-store");
        response.setHeader("Referrer-Policy", "no-referrer");
        response.setStatus(303);
        response.setHeader("Location", completion() + "?error=" + URLEncoder.encode(callbackCode, StandardCharsets.UTF_8));
    }
    public String cookieName() { return secure ? "__Host-noddsay-web" : "noddsay-web-dev"; }
    public String cookie(HttpServletRequest request) {
        String value = null;
        if (request.getCookies() != null) for (var cookie : request.getCookies()) {
            if (!cookieName().equals(cookie.getName())) continue;
            if (value != null) throw denied();
            value = cookie.getValue();
        }
        return value;
    }
    public void cookie(HttpServletResponse response, String value, Duration age) {
        response.addHeader("Set-Cookie", ResponseCookie.from(cookieName(), value).path("/")
                .secure(secure).httpOnly(true).sameSite("Lax").maxAge(age).build().toString());
    }
    public void checkOrigin(HttpServletRequest request, boolean required) {
        var values = Collections.list(request.getHeaders("Origin"));
        if ((required && values.isEmpty()) || values.size() > 1 || (!values.isEmpty() && !origin.equals(values.getFirst()))
                || "cross-site".equals(request.getHeader("Sec-Fetch-Site"))) throw denied();
    }
    static ApiException denied() { return new ApiException(403, "WEB_REQUEST_FORBIDDEN", "웹사이트에서 다시 요청해주세요."); }
}
