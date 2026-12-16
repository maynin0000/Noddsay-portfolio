package com.noddsay.backend.game;
import com.noddsay.backend.common.ApiErrorWriter;
import jakarta.servlet.*;
import jakarta.servlet.http.*;
import java.io.*;
import org.springframework.web.filter.OncePerRequestFilter;
public class GameRequestFilter extends OncePerRequestFilter {
    private final ApiErrorWriter errors;
    public GameRequestFilter(ApiErrorWriter errors) { this.errors=errors; }
    @Override protected boolean shouldNotFilter(HttpServletRequest r) { return !(r.getServletPath().startsWith("/api/v1/users/me/progress-events/") || r.getServletPath().startsWith("/api/v1/users/me/gameplay-logs/") || r.getServletPath().startsWith("/api/v1/users/me/gameplay-live/")) || !"PUT".equals(r.getMethod()); }
    @Override protected void doFilterInternal(HttpServletRequest r,HttpServletResponse response,FilterChain chain) throws IOException,ServletException {
        int limit=r.getServletPath().startsWith("/api/v1/users/me/gameplay-logs/") ? 2*1024*1024 : r.getServletPath().startsWith("/api/v1/users/me/gameplay-live/") ? 65536 : 16384;
        if(r.getContentLengthLong()>limit) { errors.write(r,response,413,"PAYLOAD_TOO_LARGE","요청 크기를 줄여주세요.");return; }
        byte[] bytes=r.getInputStream().readNBytes(limit+1);
        if(bytes.length>limit) { errors.write(r,response,413,"PAYLOAD_TOO_LARGE","요청 크기를 줄여주세요.");return; }
        chain.doFilter(new HttpServletRequestWrapper(r) {
            @Override public ServletInputStream getInputStream() {
                var input=new ByteArrayInputStream(bytes);
                return new ServletInputStream() {
                    @Override public int read() { return input.read(); }
                    @Override public int read(byte[] b,int o,int n) { return input.read(b,o,n); }
                    @Override public boolean isFinished() { return input.available()==0; }
                    @Override public boolean isReady() { return true; }
                    @Override public void setReadListener(ReadListener l) { throw new UnsupportedOperationException(); }
                };
            }
        },response);
    }
}
