package com.noddsay.backend.common;

import java.util.List;
import jakarta.servlet.http.HttpServletRequest;
import org.springframework.dao.DataAccessException;
import org.springframework.http.ResponseEntity;
import org.springframework.http.converter.HttpMessageNotReadableException;
import org.springframework.transaction.TransactionException;
import org.springframework.web.bind.annotation.ExceptionHandler;
import org.springframework.web.bind.annotation.RestControllerAdvice;
import org.springframework.web.HttpMediaTypeNotSupportedException;

@RestControllerAdvice
public class ApiExceptionHandler {
    @ExceptionHandler({org.springframework.web.bind.MissingRequestValueException.class,
            org.springframework.web.method.annotation.MethodArgumentTypeMismatchException.class})
    ResponseEntity<ApiError> invalidParameter(HttpServletRequest request) {
        return response(400,"MALFORMED_REQUEST","필수 헤더 또는 요청 파라미터를 확인하세요.",request);
    }
    @ExceptionHandler(ApiException.class)
    ResponseEntity<ApiError> api(ApiException error, HttpServletRequest request) {
        var response=ResponseEntity.status(error.status());
        if(error.status() == 429) response.header("Retry-After", error.context() == null ? "60"
                : String.valueOf(error.context().getOrDefault("retryAfterSeconds", 60)));
        return response.body(new ApiError(error.code(), error.getMessage(),
                (String) request.getAttribute(RequestIdFilter.ATTRIBUTE), error.details(),error.context()));
    }

    @ExceptionHandler(HttpMessageNotReadableException.class)
    ResponseEntity<ApiError> malformed(HttpServletRequest request) {
        return response(400, "MALFORMED_REQUEST", "JSON 요청 형식이 올바르지 않습니다.", request);
    }

    @ExceptionHandler(HttpMediaTypeNotSupportedException.class)
    ResponseEntity<ApiError> unsupportedMediaType(HttpServletRequest request) {
        return response(415, "UNSUPPORTED_MEDIA_TYPE", "API에 맞는 Content-Type을 사용하세요.", request);
    }

    @ExceptionHandler(org.springframework.web.multipart.MaxUploadSizeExceededException.class)
    ResponseEntity<ApiError> oversizedMultipart(HttpServletRequest request) {
        return response(413, "PAYLOAD_TOO_LARGE", "요청 크기를 줄여주세요.", request);
    }

    @ExceptionHandler(org.springframework.web.multipart.MultipartException.class)
    ResponseEntity<ApiError> invalidMultipart(HttpServletRequest request) {
        return response(400, "MALFORMED_REQUEST", "multipart 요청 형식을 확인하세요.", request);
    }

    @ExceptionHandler({DataAccessException.class, TransactionException.class})
    ResponseEntity<ApiError> unavailable(HttpServletRequest request) {
        // Never serialize SQL exceptions: they may include input values and token hashes.
        return response(503, "SERVICE_UNAVAILABLE", "일시적으로 요청을 처리할 수 없습니다.", request);
    }

    private ResponseEntity<ApiError> response(int status, String code, String message, HttpServletRequest request) {
        return ResponseEntity.status(status).body(new ApiError(code, message,
                (String) request.getAttribute(RequestIdFilter.ATTRIBUTE), List.of()));
    }
}
