package com.noddsay.backend.motion;

import com.noddsay.backend.common.ApiErrorWriter;
import jakarta.servlet.*;
import jakarta.servlet.http.*;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.Collections;
import org.springframework.web.filter.OncePerRequestFilter;

/** Machine credentials are independent of game accounts and web cookies. */
public final class MotionPcFilter extends OncePerRequestFilter {
    public static final String PREFIX = "/api/v1/motion-improve/pc/";
    public static final int MAX_BYTES = 64 * 1024;
    private final String token;
    private final ApiErrorWriter errors;
    public MotionPcFilter(String token, ApiErrorWriter errors) { this.token=token; this.errors=errors; }
    @Override protected boolean shouldNotFilter(HttpServletRequest request) {
        return !request.getServletPath().startsWith(PREFIX);
    }
    @Override protected void doFilterInternal(HttpServletRequest request,HttpServletResponse response,FilterChain chain)
            throws IOException,ServletException {
        response.setHeader("Cache-Control","no-store");
        var supplied=Collections.list(request.getHeaders("X-Motion-Improve-Token"));
        if(token.isBlank()) { errors.write(request,response,503,"MOTION_PC_DISABLED","PC 연동이 설정되지 않았습니다."); return; }
        if(supplied.size()!=1 || !MessageDigest.isEqual(token.getBytes(StandardCharsets.UTF_8),supplied.getFirst().getBytes(StandardCharsets.UTF_8))) {
            errors.write(request,response,401,"MOTION_PC_AUTHENTICATION_REQUIRED","PC 인증이 필요합니다."); return;
        }
        if(!java.util.Set.of("PUT","POST").contains(request.getMethod())) { chain.doFilter(request,response); return; }
        if(request.getContentLengthLong()>MAX_BYTES) { tooLarge(request,response); return; }
        byte[] bytes=request.getInputStream().readNBytes(MAX_BYTES+1);
        if(bytes.length>MAX_BYTES) { tooLarge(request,response); return; }
        chain.doFilter(new HttpServletRequestWrapper(request) {
            @Override public ServletInputStream getInputStream() {
                var stream=new ByteArrayInputStream(bytes);
                return new ServletInputStream() {
                    @Override public int read() { return stream.read(); }
                    @Override public int read(byte[] b,int off,int len) { return stream.read(b,off,len); }
                    @Override public boolean isFinished() { return stream.available()==0; }
                    @Override public boolean isReady() { return true; }
                    @Override public void setReadListener(ReadListener listener) { throw new UnsupportedOperationException(); }
                };
            }
            @Override public BufferedReader getReader() { return new BufferedReader(new InputStreamReader(getInputStream(),StandardCharsets.UTF_8)); }
        },response);
    }
    private void tooLarge(HttpServletRequest request,HttpServletResponse response) throws IOException {
        errors.write(request,response,413,"PAYLOAD_TOO_LARGE","후보 요청은 64 KiB 이하여야 합니다.");
    }
}
