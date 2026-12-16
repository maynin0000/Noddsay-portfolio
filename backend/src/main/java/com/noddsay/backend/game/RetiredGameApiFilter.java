package com.noddsay.backend.game;

import com.noddsay.backend.common.ApiErrorWriter;
import jakarta.servlet.FilterChain;
import jakarta.servlet.ServletException;
import jakarta.servlet.http.HttpServletRequest;
import jakarta.servlet.http.HttpServletResponse;
import java.io.IOException;
import org.springframework.web.filter.OncePerRequestFilter;

/** Returns a stable upgrade signal before authentication or any legacy database access. */
public final class RetiredGameApiFilter extends OncePerRequestFilter {
    private final ApiErrorWriter errors;
    public RetiredGameApiFilter(ApiErrorWriter errors) { this.errors = errors; }

    @Override protected boolean shouldNotFilter(HttpServletRequest request) {
        String path = request.getServletPath();
        return !(path.matches("/api/v1/(rooms|races|leaderboards)(/.*)?")
                || path.matches("/api/v1/maps/[^/]+/versions(/.*)?"));
    }

    @Override protected void doFilterInternal(HttpServletRequest request, HttpServletResponse response,
            FilterChain chain) throws IOException, ServletException {
        errors.write(request, response, 410, "FEATURE_RETIRED", "로컬 4인 버전에서 종료된 API입니다. 앱을 업데이트해주세요.");
    }
}
