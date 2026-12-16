package com.noddsay.backend.common;

import java.util.UUID;
import org.junit.jupiter.api.Test;
import org.slf4j.MDC;
import org.springframework.mock.web.MockHttpServletRequest;
import org.springframework.mock.web.MockHttpServletResponse;
import jakarta.servlet.ServletException;
import static org.assertj.core.api.Assertions.*;

class RequestIdFilterTest {
    @Test
    void replacesClientIdAndRestoresThreadContextEvenOnFailure() {
        var request = new MockHttpServletRequest();
        request.addHeader(RequestIdFilter.HEADER, "untrusted-client-value");
        var response = new MockHttpServletResponse();
        MDC.put("requestId", "outer-request");
        try {
            assertThatThrownBy(() -> new RequestIdFilter().doFilter(request, response, (req, res) -> {
                assertThat(MDC.get("requestId")).isEqualTo(response.getHeader(RequestIdFilter.HEADER));
                throw new ServletException("expected test failure");
            })).isInstanceOf(ServletException.class);
            assertThatCode(() -> UUID.fromString(response.getHeader(RequestIdFilter.HEADER))).doesNotThrowAnyException();
            assertThat(request.getAttribute(RequestIdFilter.ATTRIBUTE)).isEqualTo(response.getHeader(RequestIdFilter.HEADER));
            assertThat(MDC.get("requestId")).isEqualTo("outer-request");
        } finally {
            MDC.remove("requestId");
        }
    }
}
