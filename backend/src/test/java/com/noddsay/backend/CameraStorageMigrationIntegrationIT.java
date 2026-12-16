package com.noddsay.backend;

import java.sql.*;
import java.util.UUID;
import org.flywaydb.core.Flyway;
import org.junit.jupiter.api.Test;
import static org.assertj.core.api.Assertions.*;

class CameraStorageMigrationIntegrationIT {
    @Test void upgradeFromV27OnlyAddsReservationsAndPreservesEveryExistingReceipt() throws Exception {
        String url=System.getenv("DB_URL"),user=System.getenv("DB_USERNAME"),password=System.getenv("DB_PASSWORD");
        assertThat(url).as("Use a dedicated local integration database").isNotBlank();
        String database="camera_migration_"+UUID.randomUUID().toString().replace("-","");
        String testUrl=url.replaceFirst("/[^/?]+(\\?.*)?$","/"+database);
        try(var admin=DriverManager.getConnection(url,user,password);var ddl=admin.createStatement()) {
            ddl.execute("CREATE DATABASE "+database);
            try {
                Flyway.configure().dataSource(testUrl,user,password).defaultSchema("public").locations("classpath:db/migration").target("27").load().migrate();
                String owner=UUID.randomUUID().toString(),before;
                try(var c=DriverManager.getConnection(testUrl,user,password);var s=c.createStatement()) {
                    s.execute("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES ('"+owner+"','camera-migration@example.test','keep-this-hash','기존 계정')");
                    // Live raw, expired raw, summary-only, and already cleaned-up raw receipts.
                    for(int i=0;i<4;i++) {
                        String event=UUID.randomUUID().toString(),sha="a".repeat(64);
                        String key=i<2 ? "'"+owner+"/"+event+"/"+sha+".csv.gz'" : "NULL";
                        String bytes=i==2 ? "NULL" : "321",rawSha=i==2 ? "NULL" : "'"+sha+"'";
                        s.execute("INSERT INTO noddsay.camera_log_summaries(user_id,event_id,created_at,raw_expires_at,client_version,map_id,map_version,rules_version,duration_ms,camera_name,summary,summary_sha256,log_key,log_bytes,log_sha256) VALUES ('"
                            +owner+"','"+event+"',now()-interval '100 days',now()+interval '"+(i%2==0 ? "1 day" : "-1 day")+"','old-build','tropical-river','1','1',120000,'original camera','{\"unknownFutureMetric\":42}','"+sha+"',"+key+","+bytes+","+rawSha+")");
                    }
                    before=snapshot(s);
                }
                var flyway=Flyway.configure().dataSource(testUrl,user,password).defaultSchema("public").locations("classpath:db/migration").target("28").load();
                assertThat(flyway.migrate().migrationsExecuted).isEqualTo(1);
                assertThat(flyway.migrate().migrationsExecuted).isZero();
                try(var c=DriverManager.getConnection(testUrl,user,password);var s=c.createStatement()) {
                    assertThat(snapshot(s)).isEqualTo(before);
                    try(var r=s.executeQuery("SELECT count(*) FROM noddsay.camera_storage_reservations")) { r.next();assertThat(r.getInt(1)).isZero(); }
                }
            } finally { ddl.execute("DROP DATABASE "+database); }
        }
    }
    String snapshot(Statement s) throws SQLException {
        try(var rows=s.executeQuery("SELECT jsonb_agg(to_jsonb(c) ORDER BY event_id)::text FROM noddsay.camera_log_summaries c")) {
            rows.next();return rows.getString(1);
        }
    }
}
