package com.noddsay.backend;

import java.sql.DriverManager;
import java.util.UUID;
import org.flywaydb.core.Flyway;
import org.junit.jupiter.api.Test;
import static org.assertj.core.api.Assertions.*;

/** Uses a uniquely named, disposable database; never cleans the configured application database. */
class Local4MigrationIntegrationIT {
    @Test void upgradePreservesLegacyAccountsTokensIdentitiesAndMapVersions() throws Exception {
        String url=System.getenv("DB_URL"), user=System.getenv("DB_USERNAME"), password=System.getenv("DB_PASSWORD");
        assertThat(url).as("Integration tests require an explicit DB_URL for a dedicated test PostgreSQL").isNotBlank();
        String database="local4_migration_"+UUID.randomUUID().toString().replace("-","");
        String testUrl=url.replaceFirst("/[^/?]+(\\?.*)?$","/"+database);
        try(var admin=DriverManager.getConnection(url,user,password);var ddl=admin.createStatement()) {
            ddl.execute("CREATE DATABASE "+database);
            try {
                Flyway.configure().dataSource(testUrl,user,password).defaultSchema("public")
                        .locations("classpath:db/migration").target("11").load().migrate();
                String owner=UUID.randomUUID().toString(), orphan=UUID.randomUUID().toString(), session=UUID.randomUUID().toString();
                try(var connection=DriverManager.getConnection(testUrl,user,password);var sql=connection.createStatement()) {
                    sql.execute("INSERT INTO noddsay.accounts(user_id,email,password_hash) VALUES ('"+owner+"','migration@example.com','preserved-password-hash'),('"+orphan+"','google-only@example.com',NULL)");
                    sql.execute("INSERT INTO noddsay.teams VALUES (gen_random_uuid(),'"+owner+"','기존팀','기존팀')");
                    sql.execute("INSERT INTO noddsay.auth_sessions VALUES ('"+session+"','"+owner+"',now(),now()+interval '7 days',NULL)");
                    sql.execute("INSERT INTO noddsay.access_tokens VALUES ('"+"a".repeat(64)+"','"+session+"',now()+interval '15 minutes')");
                    sql.execute("INSERT INTO noddsay.refresh_tokens VALUES ('"+"b".repeat(64)+"','"+session+"',NULL)");
                    sql.execute("INSERT INTO noddsay.external_identities VALUES ('GOOGLE','unchanged-subject','"+orphan+"',now())");
                }
                var latest=Flyway.configure().dataSource(testUrl,user,password).defaultSchema("public")
                        .locations("classpath:db/migration").load();
                int expectedMigrations=latest.info().all().length;
                latest.migrate();
                assertThat(latest.info().pending()).isEmpty();
                try(var connection=DriverManager.getConnection(testUrl,user,password);var sql=connection.createStatement()) {
                    try(var rows=sql.executeQuery("SELECT display_name,password_hash FROM noddsay.accounts WHERE user_id='"+owner+"'")) {
                        assertThat(rows.next()).isTrue(); assertThat(rows.getString(1)).isEqualTo("기존팀");
                        assertThat(rows.getString(2)).isEqualTo("preserved-password-hash");
                    }
                    try(var rows=sql.executeQuery("SELECT display_name,password_hash FROM noddsay.accounts WHERE user_id='"+orphan+"'")) {
                        assertThat(rows.next()).isTrue(); assertThat(rows.getString(1)).isEqualTo("플레이어_"+orphan.substring(0,8));
                        assertThat(rows.getString(2)).isNull();
                    }
                    try(var rows=sql.executeQuery("SELECT count(*) FROM noddsay.access_tokens a JOIN noddsay.refresh_tokens r USING(session_id) JOIN noddsay.auth_sessions s USING(session_id) WHERE a.token_hash='"+"a".repeat(64)+"' AND r.token_hash='"+"b".repeat(64)+"' AND s.revoked_at IS NULL")) {
                        rows.next(); assertThat(rows.getInt(1)).isEqualTo(1);
                    }
                    try(var rows=sql.executeQuery("SELECT count(*) FROM noddsay.external_identities WHERE subject='unchanged-subject' AND user_id='"+orphan+"'")) {
                        rows.next(); assertThat(rows.getInt(1)).isEqualTo(1);
                    }
                    try(var rows=sql.executeQuery("SELECT count(*) FROM noddsay.maps m JOIN noddsay.legacy_maps l USING(map_id,map_version) WHERE m.map_id='aegean-delivery' AND NOT m.active")) {
                        rows.next(); assertThat(rows.getInt(1)).isEqualTo(1);
                    }
                    try(var rows=sql.executeQuery("SELECT count(*) FROM noddsay.map_checkpoints WHERE map_id='aegean-delivery'")) {
                        rows.next(); assertThat(rows.getInt(1)).isEqualTo(2);
                    }
                    try(var rows=sql.executeQuery("SELECT count(*) FROM public.flyway_schema_history WHERE success")) {
                        rows.next(); assertThat(rows.getInt(1)).isEqualTo(expectedMigrations);
                    }
                }
            } finally {
                // The name is generated above from a fixed prefix and hexadecimal UUID, never supplied externally.
                ddl.execute("DROP DATABASE "+database);
            }
        }
    }
}
