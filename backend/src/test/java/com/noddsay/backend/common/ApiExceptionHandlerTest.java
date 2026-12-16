package com.noddsay.backend.common;

import org.junit.jupiter.api.Test;
import org.springframework.mock.web.MockHttpServletRequest;
import static org.assertj.core.api.Assertions.*;

class ApiExceptionHandlerTest {
    @Test void progressRateLimitProvidesRetryDelayWithoutRequestData() {
        var request=new MockHttpServletRequest();
        request.setAttribute(RequestIdFilter.ATTRIBUTE,"test-request");
        var response=new ApiExceptionHandler().api(new ApiException(429,"RATE_LIMITED","rate limited"),request);
        assertThat(response.getStatusCode().value()).isEqualTo(429);
        assertThat(response.getHeaders().getFirst("Retry-After")).isEqualTo("60");
        assertThat(response.getBody().requestId()).isEqualTo("test-request");
    }
}
