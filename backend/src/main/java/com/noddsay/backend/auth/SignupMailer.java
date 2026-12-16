package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import org.springframework.beans.factory.ObjectProvider;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.mail.MailException;
import org.springframework.mail.SimpleMailMessage;
import org.springframework.mail.javamail.JavaMailSender;
import org.springframework.stereotype.Component;

@Component
class SignupMailer {
    private final ObjectProvider<JavaMailSender> senders;
    private final String host, from;

    SignupMailer(ObjectProvider<JavaMailSender> senders, @Value("${spring.mail.host:}") String host,
            @Value("${app.auth.signup.from:}") String from) {
        this.senders = senders; this.host = host; this.from = from;
    }

    void requireConfigured() {
        if (senders.getIfAvailable() == null || host.isBlank() || from.isBlank()) throw unavailable();
    }

    void send(String email, String code) {
        send(email, "노디세이 회원가입 인증번호", "인증번호는 " + code + " 입니다. 5분 안에 가입 화면에 입력해주세요.");
    }

    void sendPasswordReset(String email, String code) {
        send(email, "노디세이 비밀번호 재설정 인증번호", "인증번호는 " + code + " 입니다. 요청 후 5분 안에 비밀번호 찾기 화면에 입력해주세요.");
    }

    private void send(String email, String subject, String text) {
        requireConfigured();
        var sender = senders.getObject();
        var message = new SimpleMailMessage();
        message.setFrom(from); message.setTo(email);
        message.setSubject(subject);
        message.setText(text + "\n직접 요청하지 않았다면 무시해주세요.");
        try { sender.send(message); }
        catch (MailException failure) { throw unavailable(); } // SMTP errors may contain addresses or credentials.
    }

    static ApiException unavailable() {
        return new ApiException(503, "EMAIL_DELIVERY_UNAVAILABLE", "인증 메일을 보낼 수 없습니다. 잠시 후 다시 시도해주세요.");
    }
}
