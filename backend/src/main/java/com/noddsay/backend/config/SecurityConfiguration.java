package com.noddsay.backend.config;

import com.noddsay.backend.common.ApiErrorWriter;
import com.noddsay.backend.auth.AuthService;
import com.noddsay.backend.auth.AuthRateLimiter;
import com.noddsay.backend.auth.AuthRequestFilter;
import com.noddsay.backend.auth.BearerAuthenticationFilter;
import com.noddsay.backend.auth.WebAuthFilter;
import com.noddsay.backend.auth.WebAuthPolicy;
import com.noddsay.backend.auth.WebSessionService;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.http.HttpMethod;
import org.springframework.security.config.annotation.web.builders.HttpSecurity;
import org.springframework.security.config.annotation.web.configurers.AbstractHttpConfigurer;
import org.springframework.security.config.http.SessionCreationPolicy;
import org.springframework.security.core.userdetails.UserDetailsService;
import org.springframework.security.core.userdetails.UsernameNotFoundException;
import org.springframework.security.web.SecurityFilterChain;
import org.springframework.security.web.authentication.AnonymousAuthenticationFilter;

@Configuration
public class SecurityConfiguration {
    @Bean
    SecurityFilterChain securityFilterChain(HttpSecurity http, ApiErrorWriter errors, AuthService auth,
            AuthRateLimiter limiter, WebSessionService webSessions, WebAuthPolicy webPolicy,
            com.noddsay.backend.auth.WebRequestLimits webLimits,
            @org.springframework.beans.factory.annotation.Value("${app.motion-improve.pc-token:}") String motionPcToken) throws Exception {
        return http
                .csrf(AbstractHttpConfigurer::disable)
                .formLogin(AbstractHttpConfigurer::disable)
                .httpBasic(AbstractHttpConfigurer::disable)
                .logout(AbstractHttpConfigurer::disable)
                .requestCache(AbstractHttpConfigurer::disable)
                .sessionManagement(session -> session.sessionCreationPolicy(SessionCreationPolicy.STATELESS))
                .addFilterBefore(new BearerAuthenticationFilter(auth, errors), AnonymousAuthenticationFilter.class)
                .addFilterBefore(new com.noddsay.backend.motion.MotionPcFilter(motionPcToken, errors), BearerAuthenticationFilter.class)
                .addFilterBefore(new com.noddsay.backend.game.RetiredGameApiFilter(errors), BearerAuthenticationFilter.class)
                .addFilterBefore(new AuthRequestFilter(limiter, errors), BearerAuthenticationFilter.class)
                .addFilterAfter(new WebAuthFilter(webSessions, webPolicy, errors, limiter, webLimits), AuthRequestFilter.class)
                .addFilterAfter(new com.noddsay.backend.game.GameRequestFilter(errors), BearerAuthenticationFilter.class)
                .authorizeHttpRequests(access -> access
                        .requestMatchers(HttpMethod.GET, "/actuator/prometheus",
                                "/actuator/health", "/actuator/health/liveness",
                                "/actuator/health/readiness").permitAll()
                        .requestMatchers(HttpMethod.POST, BearerAuthenticationFilter.PUBLIC_AUTH_PATHS.toArray(String[]::new)).permitAll()
                        .requestMatchers(HttpMethod.POST, "/api/v1/web/auth/password-resets", "/api/v1/web/auth/password-resets/verify",
                                "/api/v1/web/auth/password-resets/complete").permitAll()
                        // WebAuthFilter enforces exact Origin + synchronizer CSRF. Controllers validate cookie sessions.
                        .requestMatchers(HttpMethod.GET, "/api/v1/web/auth/session", "/api/v1/web/auth/google/callback").permitAll()
                        .requestMatchers(HttpMethod.GET, "/api/v1/web/game-launches/*").permitAll()
                        // Cookie-session and developer grant checked by every dashboard controller action.
                        .requestMatchers(HttpMethod.GET, "/api/v1/web/developer/**").permitAll()
                        // WebAuthFilter checks CSRF/Origin; service checks and locks the manager's session and grant.
                        .requestMatchers(HttpMethod.POST, "/api/v1/web/developer/members/*").permitAll()
                        .requestMatchers(HttpMethod.POST, "/api/v1/web/developer/motion-improve/candidates/*/decision").permitAll()
                        // MotionPcFilter requires a separate machine secret and bounds request bodies.
                        .requestMatchers("/api/v1/motion-improve/pc/**").permitAll()
                        .requestMatchers(HttpMethod.POST, "/api/v1/web/game-launches", "/api/v1/web/game-launches/*/approve",
                                "/api/v1/web/game-launches/*/cancel", "/api/v1/auth/desktop/launches/*/bind", "/api/v1/auth/desktop/launches/*/exchange").permitAll()
                        .requestMatchers(HttpMethod.POST, "/api/v1/web/auth/register", "/api/v1/web/auth/login", "/api/v1/web/auth/logout",
                                "/api/v1/web/auth/email-verifications", "/api/v1/web/auth/email-verifications/verify",
                                "/api/v1/web/auth/google/start", "/api/v1/web/auth/google/register", "/api/v1/web/auth/google/link").permitAll()
                        .requestMatchers(HttpMethod.GET, "/api/v1/users/me").authenticated()
                        .requestMatchers(HttpMethod.GET, "/api/v1/characters").authenticated()
                        .requestMatchers(HttpMethod.GET, "/api/v1/items", "/api/v1/motions").authenticated()
                        .requestMatchers(HttpMethod.GET, "/api/v1/users/me/achievements").authenticated()
                        .requestMatchers(HttpMethod.PUT, "/api/v1/users/me/progress-events/*").authenticated()
                        .requestMatchers(HttpMethod.PUT, "/api/v1/users/me/gameplay-logs/*").authenticated()
                        .requestMatchers(HttpMethod.PUT, "/api/v1/users/me/gameplay-live/*").authenticated()
                        .requestMatchers(HttpMethod.PUT, "/api/v1/users/me/camera-logs/*").authenticated()
                        .requestMatchers(HttpMethod.POST, "/api/v1/auth/google/link").authenticated()
                        .requestMatchers(HttpMethod.GET, "/api/v1/client-releases/latest").permitAll()
                        // Shown before login on the start screen; RankingService applies its own per-IP limit.
                        .requestMatchers(HttpMethod.GET, "/api/v1/rankings").permitAll()
                        .requestMatchers(HttpMethod.GET, "/api/v1/maps", "/api/v1/maps/**").authenticated()
                        // Enable other APIs only when their authorization is implemented.
                        .anyRequest().denyAll())
                .exceptionHandling(exceptions -> exceptions
                        .authenticationEntryPoint((request, response, failure) -> errors.write(request, response,
                                401, "AUTHENTICATION_REQUIRED", "인증이 필요합니다."))
                        .accessDeniedHandler((request, response, failure) -> errors.write(request, response,
                                403, "ACCESS_DENIED", "접근 권한이 없습니다.")))
                .build();
    }

    @Bean
    UserDetailsService userDetailsService() {
        // AuthService owns password verification; do not enable a default Basic/form user.
        return username -> { throw new UsernameNotFoundException("Use the authentication API"); };
    }
}
