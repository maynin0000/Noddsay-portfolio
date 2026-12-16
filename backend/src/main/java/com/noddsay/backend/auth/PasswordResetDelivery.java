package com.noddsay.backend.auth;

import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Configuration;
import org.springframework.scheduling.annotation.EnableScheduling;
import org.springframework.scheduling.annotation.Scheduled;

@Configuration
@EnableScheduling
@ConditionalOnProperty(name="app.auth.password-reset.worker-enabled",havingValue="true",matchIfMissing=true)
class PasswordResetDelivery {
    private final PasswordResetService reset;
    PasswordResetDelivery(PasswordResetService reset) { this.reset=reset; }
    @Scheduled(fixedDelay=1000)
    void deliver() { for(int i=0;i<10 && reset.deliverNext();i++) { /* bound each poll */ } }
}
