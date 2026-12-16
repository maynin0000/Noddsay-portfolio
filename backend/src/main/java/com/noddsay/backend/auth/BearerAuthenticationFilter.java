package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiErrorWriter;
import com.noddsay.backend.common.ApiException;
import jakarta.servlet.FilterChain;
import jakarta.servlet.ServletException;
import jakarta.servlet.http.HttpServletRequest;
import jakarta.servlet.http.HttpServletResponse;
import java.io.IOException;
import java.util.Collections;
import java.util.List;
import java.util.Set;
import org.springframework.dao.DataAccessException;
import org.springframework.security.authentication.UsernamePasswordAuthenticationToken;
import org.springframework.security.core.context.SecurityContextHolder;
import org.springframework.web.filter.OncePerRequestFilter;

public class BearerAuthenticationFilter extends OncePerRequestFilter {
    public static final Set<String> PUBLIC_AUTH_PATHS = Set.of("/api/v1/auth/register", "/api/v1/auth/login",
            "/api/v1/auth/refresh", "/api/v1/auth/logout", "/api/v1/auth/google/start",
            "/api/v1/auth/google/exchange", "/api/v1/auth/google/register");
    private final AuthService auth;
    private final ApiErrorWriter errors;

    public BearerAuthenticationFilter(AuthService auth, ApiErrorWriter errors) {
        this.auth = auth;
        this.errors = errors;
    }

    @Override
    protected boolean shouldNotFilter(HttpServletRequest request) {
        String path = request.getServletPath();
        if ("POST".equals(request.getMethod()) && path.matches("/api/v1/auth/desktop/launches/[^/]+/(bind|exchange)")) return true;
        return path.startsWith(com.noddsay.backend.motion.MotionPcFilter.PREFIX) || path.startsWith(WebAuthPolicy.PREFIX) || ("POST".equals(request.getMethod()) && PUBLIC_AUTH_PATHS.contains(path))
                || ("GET".equals(request.getMethod()) && Set.of("/actuator/health", "/actuator/health/liveness",
                        "/actuator/health/readiness", "/api/v1/client-releases/latest", "/api/v1/rankings").contains(path));
    }

    @Override
    protected void doFilterInternal(HttpServletRequest request, HttpServletResponse response, FilterChain chain)
            throws IOException, ServletException {
        var headers = Collections.list(request.getHeaders("Authorization"));
        if (!headers.isEmpty()) {
            String header = headers.getFirst();
            try {
                if (headers.size() != 1 || !header.regionMatches(true, 0, "Bearer ", 0, 7)) {
                    throw new ApiException(401, "AUTHENTICATION_REQUIRED", "인증이 필요합니다.");
                }
                var principal = auth.authenticate(header.substring(7));
                var context = SecurityContextHolder.createEmptyContext();
                context.setAuthentication(UsernamePasswordAuthenticationToken.authenticated(principal, null, List.of()));
                SecurityContextHolder.setContext(context);
            } catch (ApiException error) {
                errors.write(request, response, error.status(), error.code(), error.getMessage());
                return;
            } catch (DataAccessException error) {
                errors.write(request, response, 503, "SERVICE_UNAVAILABLE", "일시적으로 요청을 처리할 수 없습니다.");
                return;
            }
        }
        chain.doFilter(request, response);
    }
}
