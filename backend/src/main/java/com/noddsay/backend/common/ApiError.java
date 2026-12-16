package com.noddsay.backend.common;

import java.util.List;

public record ApiError(String code, String message, String requestId, List<FieldError> details,
        @com.fasterxml.jackson.annotation.JsonInclude(com.fasterxml.jackson.annotation.JsonInclude.Include.NON_NULL) java.util.Map<String,Object> context) {
    public ApiError(String code,String message,String requestId,List<FieldError> details) { this(code,message,requestId,details,null); }
    public record FieldError(String field, String reason) {}
}
