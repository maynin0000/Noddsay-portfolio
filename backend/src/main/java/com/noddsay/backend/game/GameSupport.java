package com.noddsay.backend.game;

import com.noddsay.backend.auth.AuthDtos.Principal;
import com.noddsay.backend.common.ApiException;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.time.Clock;
import java.time.Instant;
import java.util.*;
import java.util.function.Supplier;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Component;
import org.springframework.transaction.support.TransactionTemplate;
import tools.jackson.databind.JsonNode;
import tools.jackson.databind.ObjectMapper;

@Component
public class GameSupport {
    public final JdbcTemplate db;
    public final ObjectMapper json;
    private final TransactionTemplate tx;
    private final Clock clock;
    public GameSupport(JdbcTemplate db, ObjectMapper json, TransactionTemplate tx, Clock clock) {
        this.db=db; this.json=json; this.tx=tx; this.clock=clock;
    }
    public Instant now() { return clock.instant(); }
    public <T> T write(Principal p, Supplier<T> action) {
        return tx.execute(status -> {
            // Match AuthService's session-first lock order so logout cannot race an achievement update.
            var sessions=db.queryForList("select revoked_at,expires_at from noddsay.auth_sessions where session_id=? and user_id=? for update",p.sessionId(),p.userId());
            if(sessions.isEmpty() || sessions.getFirst().get("revoked_at")!=null || !((java.sql.Timestamp)sessions.getFirst().get("expires_at")).toInstant().isAfter(now()))
                throw error(401,"AUTHENTICATION_REQUIRED");
            var enabled=db.queryForObject("select enabled from noddsay.accounts where user_id=? for update",Boolean.class,p.userId());
            if(!Boolean.TRUE.equals(enabled)) throw error(403,"ACCOUNT_DISABLED");
            return action.get();
        });
    }
    public <T> T transaction(Supplier<T> action) { return tx.execute(status -> action.get()); }
    public JsonNode node(Object value) { return json.valueToTree(value); }
    public String encode(Object value) { return json.writeValueAsString(value); }
    public JsonNode parse(String value) { return json.readTree(value); }
    public String canonical(JsonNode n) {
        if(n==null || n.isNull()) return "null";
        if(n.isNumber()) return n.decimalValue().stripTrailingZeros().toPlainString();
        if(n.isArray()) { var parts=new ArrayList<String>(); n.forEach(v->parts.add(canonical(v))); return "["+String.join(",",parts)+"]"; }
        if(n.isObject()) { var parts=new ArrayList<String>(); var names=new TreeSet<>(n.propertyNames()); for(var k:names) parts.add(encode(k)+":"+canonical(n.get(k))); return "{"+String.join(",",parts)+"}"; }
        return encode(n);
    }
    public String hash(JsonNode node) { return sha(canonical(node)); }
    public static String sha(String s) {
        try { return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(s.getBytes(StandardCharsets.UTF_8))); }
        catch(java.security.NoSuchAlgorithmException e) { throw new IllegalStateException(e); }
    }
    public static ApiException error(int status,String code) { return new ApiException(status,code,code); }
    public static UUID uuid(String value) {
        try { if(value==null || !value.matches("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")) throw new IllegalArgumentException(); return UUID.fromString(value); }
        catch(IllegalArgumentException e) { throw error(400,"INVALID_UUID"); }
    }
    public static Map<String,Object> object(Object... pairs) {
        var map=new LinkedHashMap<String,Object>(); for(int i=0;i<pairs.length;i+=2) map.put((String)pairs[i],pairs[i+1]); return map;
    }
    public static void fields(JsonNode n,String... allowed) {
        if(n==null || !n.isObject()) throw error(422,"VALIDATION_FAILED");
        var keys=Set.of(allowed); for(var name:n.propertyNames()) if(!keys.contains(name)) throw error(400,"MALFORMED_REQUEST");
    }
    public static String text(JsonNode n,String key) {
        var v=n.get(key); if(v==null || !v.isString() || v.asText().isBlank() || v.asText().length()>128) throw error(422,"VALIDATION_FAILED"); return v.asText();
    }
    public static long integer(JsonNode n,String key,long min,long max) {
        var v=n.get(key); if(v==null || !v.isNumber()) throw error(422,"VALIDATION_FAILED");
        try { long x=v.decimalValue().longValueExact();if(x<min || x>max) throw error(422,"VALIDATION_FAILED");return x; }
        catch(ArithmeticException failure) { throw error(422,"VALIDATION_FAILED"); }
    }
}
