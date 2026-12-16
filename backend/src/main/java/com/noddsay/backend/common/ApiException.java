package com.noddsay.backend.common;

import java.util.List;

public class ApiException extends RuntimeException {
    private final int status;
    private final String code;
    private final List<ApiError.FieldError> details;
    private java.util.Map<String,Object> context;

    public ApiException(int status, String code, String message) {
        this(status, code, message, List.of());
    }

    public ApiException(int status, String code, String message, List<ApiError.FieldError> details) {
        super(message);
        this.status = status;
        this.code = code;
        this.details = List.copyOf(details);
    }

    public int status() { return status; }
    public String code() { return code; }
    public List<ApiError.FieldError> details() { return details; }
    public java.util.Map<String,Object> context() { return context; }
    public ApiException withContext(java.util.Map<String,Object> value) { context=java.util.Map.copyOf(value);return this; }
}
