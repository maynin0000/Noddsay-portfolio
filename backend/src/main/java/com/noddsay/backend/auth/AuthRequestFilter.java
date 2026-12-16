package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiErrorWriter;
import jakarta.servlet.*;
import jakarta.servlet.http.*;
import java.io.*;
import java.nio.charset.StandardCharsets;
import org.springframework.web.filter.OncePerRequestFilter;

public class AuthRequestFilter extends OncePerRequestFilter {
    private static final int MAX_BYTES = 16 * 1024;
    private final AuthRateLimiter limiter;
    private final ApiErrorWriter errors;

    public AuthRequestFilter(AuthRateLimiter limiter, ApiErrorWriter errors) {
        this.limiter = limiter;
        this.errors = errors;
    }

    @Override
    protected boolean shouldNotFilter(HttpServletRequest request) {
        return !"POST".equals(request.getMethod())
                || !(BearerAuthenticationFilter.PUBLIC_AUTH_PATHS.contains(request.getServletPath())
                     || "/api/v1/auth/google/link".equals(request.getServletPath())
                     || request.getServletPath().startsWith(WebAuthPolicy.PREFIX)
                     || request.getServletPath().startsWith("/api/v1/auth/desktop/launches/"));
    }

    @Override
    protected void doFilterInternal(HttpServletRequest request, HttpServletResponse response, FilterChain chain)
            throws IOException, ServletException {
        if (!limiter.allow(request.getRemoteAddr())) {
            response.setHeader("Retry-After", Long.toString(limiter.retryAfterSeconds()));
            errors.write(request, response, 429, "RATE_LIMITED", "잠시 후 다시 시도해주세요.");
            return;
        }
        if (request.getContentLengthLong() > MAX_BYTES) {
            errors.write(request, response, 413, "PAYLOAD_TOO_LARGE", "인증 요청은 16 KiB 이하여야 합니다.");
            return;
        }
        byte[] bytes = request.getInputStream().readNBytes(MAX_BYTES + 1);
        if (bytes.length > MAX_BYTES) {
            errors.write(request, response, 413, "PAYLOAD_TOO_LARGE", "인증 요청은 16 KiB 이하여야 합니다.");
            return;
        }
        chain.doFilter(new HttpServletRequestWrapper(request) {
            @Override public ServletInputStream getInputStream() {
                var stream = new ByteArrayInputStream(bytes);
                return new ServletInputStream() {
                    @Override public int read() { return stream.read(); }
                    @Override public int read(byte[] b, int off, int len) { return stream.read(b, off, len); }
                    @Override public boolean isFinished() { return stream.available() == 0; }
                    @Override public boolean isReady() { return true; }
                    @Override public void setReadListener(ReadListener listener) { throw new UnsupportedOperationException(); }
                };
            }
            @Override public BufferedReader getReader() { return new BufferedReader(new InputStreamReader(getInputStream(), StandardCharsets.UTF_8)); }
        }, response);
    }
}
