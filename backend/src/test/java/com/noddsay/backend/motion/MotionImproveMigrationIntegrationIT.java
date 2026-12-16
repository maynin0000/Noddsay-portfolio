package com.noddsay.backend.motion;

import java.sql.DriverManager;
import java.util.UUID;
import org.flywaydb.core.Flyway;
import org.junit.jupiter.api.Test;
import static org.assertj.core.api.Assertions.*;

class MotionImproveMigrationIntegrationIT {
    @Test void upgradeKeepsExistingCameraAndGameDocumentsAndRawReceipt() throws Exception {
        String url=System.getenv("DB_URL"),user=System.getenv("DB_USERNAME"),password=System.getenv("DB_PASSWORD");
        assertThat(url).startsWith("jdbc:postgresql://127.0.0.1:");
        String database="motion288_migration_"+UUID.randomUUID().toString().replace("-","");
        String testUrl=url.replaceFirst("/[^/?]+(\\?.*)?$","/"+database);
        try(var admin=DriverManager.getConnection(url,user,password);var ddl=admin.createStatement()) {
            ddl.execute("CREATE DATABASE "+database);
            try {
                Flyway.configure().dataSource(testUrl,user,password).defaultSchema("public").locations("classpath:db/migration").target("27").load().migrate();
                String owner=UUID.randomUUID().toString(),event=UUID.randomUUID().toString();
                String key=owner+"/"+event+"/"+"b".repeat(64)+".csv.gz";
                try(var c=DriverManager.getConnection(testUrl,user,password);var s=c.createStatement()) {
                    s.execute("INSERT INTO noddsay.accounts(user_id,email,password_hash,display_name) VALUES('"+owner+"','preserved@example.com','hash','기존 계정')");
                    s.execute("INSERT INTO noddsay.camera_log_summaries(user_id,event_id,created_at,raw_expires_at,client_version,map_id,map_version,rules_version,duration_ms,camera_name,summary,summary_sha256,log_key,log_bytes,log_sha256) VALUES('"+owner+"','"+event+"',now(),now()+interval '90 days','old','tropical-river','1','1',20000,'test','{\"futureMetric\":42}','"+"a".repeat(64)+"','"+key+"',123,'"+"b".repeat(64)+"')");
                    s.execute("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,body) VALUES('"+owner+"','"+event+"','"+"c".repeat(64)+"','{\"teamName\":\"보존 팀\"}')");
                }
                // Optional local V28 directory exercises the two independently reviewed branches together.
                String extra=System.getenv("MOTION_STORAGE_MIGRATION_DIR");
                String[] locations=extra==null?new String[]{"classpath:db/migration"}:new String[]{"classpath:db/migration","filesystem:"+extra};
                Flyway.configure().dataSource(testUrl,user,password).defaultSchema("public").locations(locations).load().migrate();
                try(var c=DriverManager.getConnection(testUrl,user,password);var s=c.createStatement()) {
                    try(var r=s.executeQuery("SELECT summary->>'futureMetric',summary_sha256,log_key,log_bytes,log_sha256 FROM noddsay.camera_log_summaries")) {
                        assertThat(r.next()).isTrue();assertThat(r.getString(1)).isEqualTo("42");assertThat(r.getString(2)).isEqualTo("a".repeat(64));
                        assertThat(r.getString(3)).isEqualTo(key);assertThat(r.getInt(4)).isEqualTo(123);assertThat(r.getString(5)).isEqualTo("b".repeat(64));
                    }
                    try(var r=s.executeQuery("SELECT body->>'teamName',body_hash FROM noddsay.gameplay_logs")) {assertThat(r.next()).isTrue();assertThat(r.getString(1)).isEqualTo("보존 팀");assertThat(r.getString(2)).isEqualTo("c".repeat(64));}
                    try(var r=s.executeQuery("SELECT count(*) FROM noddsay.motion_improve_candidates")) {r.next();assertThat(r.getInt(1)).isZero();}
                    try(var r=s.executeQuery("SELECT success FROM public.flyway_schema_history WHERE version='29'")) {assertThat(r.next()).isTrue();assertThat(r.getBoolean(1)).isTrue();}
                }
            } finally { ddl.execute("DROP DATABASE "+database); }
        }
    }
}
