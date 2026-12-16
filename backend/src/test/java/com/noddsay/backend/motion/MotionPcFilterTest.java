package com.noddsay.backend.motion;

import com.noddsay.backend.common.ApiErrorWriter;
import org.junit.jupiter.api.Test;
import org.springframework.mock.web.*;
import static org.assertj.core.api.Assertions.*;
import static org.mockito.Mockito.*;

class MotionPcFilterTest {
    @Test void disabledTokenFailsClosedWithoutCallingController() throws Exception {
        var errors=mock(ApiErrorWriter.class);var filter=new MotionPcFilter("",errors);
        var request=new MockHttpServletRequest("GET",MotionPcFilter.PREFIX+"candidates");request.setServletPath(MotionPcFilter.PREFIX+"candidates");
        var response=new MockHttpServletResponse();var chain=new MockFilterChain();
        filter.doFilter(request,response,chain);
        verify(errors).write(eq(request),eq(response),eq(503),eq("MOTION_PC_DISABLED"),anyString());
        assertThat(chain.getRequest()).isNull();assertThat(response.getHeader("Cache-Control")).isEqualTo("no-store");
    }
}
