package com.noddsay.backend.auth;

import com.noddsay.backend.common.*;
import jakarta.servlet.*;
import jakarta.servlet.http.*;
import java.io.IOException;
import org.springframework.dao.DataAccessException;
import org.springframework.web.filter.OncePerRequestFilter;

public final class WebAuthFilter extends OncePerRequestFilter {
    private final WebSessionService sessions;
    private final WebAuthPolicy policy;
    private final ApiErrorWriter errors;
    private final AuthRateLimiter limiter;
    private final WebRequestLimits webLimits;
    public WebAuthFilter(WebSessionService sessions, WebAuthPolicy policy, ApiErrorWriter errors,
            AuthRateLimiter limiter, WebRequestLimits webLimits) {
        this.sessions = sessions; this.policy = policy; this.errors = errors; this.limiter = limiter; this.webLimits = webLimits;
    }
    @Override protected boolean shouldNotFilter(HttpServletRequest request) { return !request.getServletPath().startsWith(WebAuthPolicy.PREFIX); }
    @Override protected void doFilterInternal(HttpServletRequest request, HttpServletResponse response, FilterChain chain) throws IOException, ServletException {
        response.setHeader("Cache-Control", "no-store"); response.setHeader("Referrer-Policy", "no-referrer");
        try {
            if ("GET".equals(request.getMethod())) {
                if (policy.isGoogleCallback(request)) {
                    // The OAuth callback completes authentication, so it belongs to the write budget.
                    if (!limiter.allow(request.getRemoteAddr())) throw WebRequestLimits.limited(limiter.retryAfterSeconds());
                    webLimits.write(sessions.requestLimitKey(request));
                } else {
                    webLimits.readIp(request.getRemoteAddr());
                    policy.checkOrigin(request, false);
                    webLimits.read(sessions.requestLimitKey(request), request.getRemoteAddr());
                }
            } else {
                policy.checkOrigin(request, true);
                sessions.csrf(request);
                if ("POST".equals(request.getMethod())) webLimits.write(sessions.requestLimitKey(request));
            }
        } catch (ApiException error) {
            if (error.status() == 429) response.setHeader("Retry-After", error.context() == null ? "60"
                    : String.valueOf(error.context().getOrDefault("retryAfterSeconds", 60)));
            if (policy.isGoogleCallback(request)) policy.googleFailure(response, error.code());
            else errors.write(request, response, error.status(), error.code(), error.getMessage());
            return;
        }
        catch (DataAccessException error) { errors.write(request, response, 503, "SERVICE_UNAVAILABLE", "일시적으로 요청을 처리할 수 없습니다."); return; }
        chain.doFilter(request, response);
    }
}
