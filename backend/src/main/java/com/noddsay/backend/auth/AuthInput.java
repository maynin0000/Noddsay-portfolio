package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiError;
import com.noddsay.backend.common.ApiException;
import java.text.Normalizer;
import java.util.List;
import java.util.Locale;
import jakarta.validation.Validator;
import jakarta.validation.constraints.Email;
import jakarta.validation.constraints.NotBlank;
import jakarta.validation.constraints.Size;
import org.springframework.stereotype.Component;

@Component
final class AuthInput {
    private final Validator validator;
    AuthInput(Validator validator) { this.validator = validator; }
    private record EmailValue(@NotBlank @Email @Size(max = 254) String value) {}

    String email(String input) {
        String value = input == null ? "" : input.strip().toLowerCase(Locale.ROOT);
        if (!validator.validate(new EmailValue(value)).isEmpty()) {
            throw invalid("email", "올바른 이메일을 254자 이내로 입력해주세요.");
        }
        return value;
    }

    static String team(String input) {
        String value = input == null ? "" : Normalizer.normalize(input, Normalizer.Form.NFC).strip();
        if (length(value) < 2 || length(value) > 10 || !value.matches("[가-힣A-Za-z0-9_]+")) {
            throw invalid("teamName", "팀명은 한글·영문·숫자·밑줄로 2~10자여야 합니다.");
        }
        return value;
    }

    static String displayName(String displayName, String legacyTeam) {
        if (displayName == null) return team(legacyTeam);
        String value = Normalizer.normalize(displayName, Normalizer.Form.NFC).strip();
        if (!validUnicode(value) || length(value) < 2 || length(value) > 40
                || value.codePoints().anyMatch(c -> Character.isISOControl(c) || Character.getType(c) == Character.FORMAT)) {
            throw invalid("displayName", "표시 이름은 제어 문자 없는 2~40자여야 합니다.");
        }
        if (legacyTeam != null && !value.equals(team(legacyTeam))) {
            throw invalid("displayName", "표시 이름과 이전 팀명 필드를 함께 보내면 동일해야 합니다.");
        }
        return value;
    }

    static String password(String value) {
        if (value == null || length(value) < 12 || length(value) > 128 || !validUnicode(value)) {
            throw invalid("password", "비밀번호는 12~128 Unicode code point여야 합니다.");
        }
        return value; // No trimming, normalization or truncation of a password.
    }

    static String refreshToken(String value) {
        if (value == null || length(value) < 32 || length(value) > 2048 || !validUnicode(value)) {
            throw invalid("refreshToken", "토큰은 32~2048자여야 합니다.");
        }
        return value;
    }

    static int length(String value) { return value.codePointCount(0, value.length()); }

    private static boolean validUnicode(String value) {
        return value.codePoints().noneMatch(c -> c >= 0xD800 && c <= 0xDFFF);
    }

    static ApiException invalid(String field, String reason) {
        return new ApiException(422, "VALIDATION_FAILED", "입력값을 확인해주세요.",
                List.of(new ApiError.FieldError(field, reason)));
    }
}
