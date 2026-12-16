package com.noddsay.backend.auth;

import java.sql.ResultSet;
import java.sql.SQLException;
import java.sql.Timestamp;
import java.time.Instant;
import java.util.Optional;
import java.util.UUID;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Repository;

@Repository
class AuthRepository {
    private static final String ACCOUNT_SELECT = """
            SELECT a.user_id, a.email, a.password_hash, a.enabled, a.created_at, a.display_name, a.credential_version
            FROM noddsay.accounts a
            """;
    private final JdbcTemplate jdbc;

    AuthRepository(JdbcTemplate jdbc) { this.jdbc = jdbc; }

    record Account(AuthDtos.User user, String passwordHash, boolean enabled, long credentialVersion) {
        @Override public String toString() { return "Account[redacted]"; }
    }
    record Session(UUID id, UUID userId, Instant expiresAt, Instant revokedAt, long credentialVersion) {}
    record Access(AuthDtos.Principal principal, Instant expiresAt, Instant sessionExpiresAt,
                  Instant revokedAt, boolean enabled) {}

    boolean insertAccount(UUID id, String email, String passwordHash, String displayName, Instant now) {
        return jdbc.update("""
                INSERT INTO noddsay.accounts (user_id, email, password_hash, display_name, created_at) VALUES (?, ?, ?, ?, ?)
                ON CONFLICT (email) DO NOTHING
                """, id, email, passwordHash, displayName, Timestamp.from(now)) == 1;
    }

    Optional<Account> accountByEmail(String email) {
        return jdbc.query(ACCOUNT_SELECT + " WHERE a.email = ?", AuthRepository::account, email).stream().findFirst();
    }

    Account accountById(UUID id) {
        return jdbc.queryForObject(ACCOUNT_SELECT + " WHERE a.user_id = ?", AuthRepository::account, id);
    }

    Account lockAccount(UUID id) {
        return jdbc.queryForObject(ACCOUNT_SELECT + " WHERE a.user_id = ? FOR NO KEY UPDATE", AuthRepository::account, id);
    }

    void insertSession(UUID id, UUID userId, Instant now, Instant expiry, long version) {
        jdbc.update("""
                INSERT INTO noddsay.auth_sessions (session_id, user_id, created_at, expires_at, credential_version) VALUES (?, ?, ?, ?, ?)
                """, id, userId, Timestamp.from(now), Timestamp.from(expiry), version);
    }

    void insertTokens(UUID sessionId, String accessHash, Instant accessExpiry, String refreshHash) {
        jdbc.update("INSERT INTO noddsay.access_tokens (token_hash, session_id, expires_at) VALUES (?, ?, ?)",
                accessHash, sessionId, Timestamp.from(accessExpiry));
        jdbc.update("INSERT INTO noddsay.refresh_tokens (token_hash, session_id) VALUES (?, ?)", refreshHash, sessionId);
    }

    Optional<UUID> sessionIdByRefresh(String hash) {
        return jdbc.query("SELECT session_id FROM noddsay.refresh_tokens WHERE token_hash = ?",
                (row, index) -> row.getObject("session_id", UUID.class), hash).stream().findFirst();
    }

    Session lockSession(UUID id) {
        return jdbc.queryForObject("""
                SELECT s.*, CASE WHEN s.credential_version=a.credential_version THEN s.revoked_at ELSE CURRENT_TIMESTAMP END AS invalidated_at
                FROM noddsay.auth_sessions s JOIN noddsay.accounts a USING(user_id) WHERE s.session_id=? FOR UPDATE OF s
                """,
                (row, index) -> new Session(id, row.getObject("user_id", UUID.class), instant(row, "expires_at"),
                        instant(row, "invalidated_at"), row.getLong("credential_version")), id);
    }

    boolean refreshConsumed(String hash) {
        return Boolean.TRUE.equals(jdbc.queryForObject(
                "SELECT consumed_at IS NOT NULL FROM noddsay.refresh_tokens WHERE token_hash = ?", Boolean.class, hash));
    }

    void consumeRefresh(String hash, Instant now) {
        jdbc.update("UPDATE noddsay.refresh_tokens SET consumed_at = ? WHERE token_hash = ?", Timestamp.from(now), hash);
    }

    void revoke(UUID sessionId, Instant now) {
        jdbc.update("UPDATE noddsay.auth_sessions SET revoked_at = COALESCE(revoked_at, ?) WHERE session_id = ?",
                Timestamp.from(now), sessionId);
    }

    Optional<Access> access(String hash) {
        return jdbc.query("""
                SELECT a.user_id, a.enabled, s.session_id, s.revoked_at,
                       s.expires_at AS session_expires_at, k.expires_at
                FROM noddsay.access_tokens k JOIN noddsay.auth_sessions s USING (session_id)
                JOIN noddsay.accounts a USING (user_id)
                WHERE k.token_hash = ? AND s.credential_version=a.credential_version
                """, (row, index) -> new Access(new AuthDtos.Principal(row.getObject("user_id", UUID.class),
                        row.getObject("session_id", UUID.class)),
                        instant(row, "expires_at"), instant(row, "session_expires_at"), instant(row, "revoked_at"),
                        row.getBoolean("enabled")), hash).stream().findFirst();
    }

    private static Account account(ResultSet row, int index) throws SQLException {
        return new Account(new AuthDtos.User(row.getObject("user_id", UUID.class), row.getString("email"), instant(row, "created_at"), row.getString("display_name")),
                row.getString("password_hash"), row.getBoolean("enabled"), row.getLong("credential_version"));
    }

    private static Instant instant(ResultSet row, String column) throws SQLException {
        Timestamp value = row.getTimestamp(column);
        return value == null ? null : value.toInstant();
    }
}
