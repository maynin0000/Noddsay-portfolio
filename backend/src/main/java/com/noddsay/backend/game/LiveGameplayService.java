package com.noddsay.backend.game;

import com.noddsay.backend.auth.AuthDtos.Principal;
import java.sql.Timestamp;
import java.time.OffsetDateTime;
import java.util.*;
import org.springframework.stereotype.Service;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.*;

@Service
public class LiveGameplayService {
    private final GameSupport g;
    public LiveGameplayService(GameSupport g) { this.g=g; }

    public Object submit(Principal p, UUID id, JsonNode b) {
        validate(b);
        long sequence=integer(b,"sequence",0,1_000_000);
        return g.write(p,()->{
            var rows=g.db.queryForList("SELECT body::text,received_at FROM noddsay.gameplay_live_sessions WHERE user_id=? AND event_id=?",p.userId(),id);
            if(!rows.isEmpty()) {
                var old=g.parse((String)rows.getFirst().get("body"));
                long previous=old.path("sequence").asLong();
                if(sequence<previous) return object("eventId",id,"sequence",previous,"stored",false);
                if(sequence==previous) {
                    if(!g.hash(old).equals(g.hash(b))) throw error(409,"IDEMPOTENCY_CONFLICT");
                    return object("eventId",id,"sequence",previous,"stored",false);
                }
                if(Set.of("FINISHED","INTERRUPTED").contains(old.path("state").asText())) throw error(409,"SESSION_FINALIZED");
                for(String key:List.of("mapId","mapVersion","rulesVersion","clientVersion","inputMode","startedAt","motionCollected"))
                    if(!Objects.equals(old.get(key),b.get(key))) throw error(409,"SESSION_METADATA_CHANGED");
                GameplayTeamNames.unchanged(old,b,false);
                if(b.path("elapsedMs").asLong()<old.path("elapsedMs").asLong()) throw error(422,"COUNTER_REGRESSION");
                for(int i=0;i<4;i++) {
                    var a=old.path("seats").get(i);var n=b.path("seats").get(i);
                    for(String k:List.of("forward","backward")) if(n.path(k).asLong()<a.path(k).asLong()) throw error(422,"COUNTER_REGRESSION");
                    for(String k:a.path("rejected").propertyNames()) if(n.path("rejected").path(k).asLong()<a.path("rejected").path(k).asLong()) throw error(422,"COUNTER_REGRESSION");
                }
                for(var prior:old.path("requests")) {
                    JsonNode next=null;for(var candidate:b.path("requests")) if(candidate.path("motion").equals(prior.path("motion")) && candidate.path("target").equals(prior.path("target")) && candidate.path("targetId").equals(prior.path("targetId")))next=candidate;
                    if(next==null)throw error(422,"COUNTER_REGRESSION");
                    for(String k:List.of("asked","recognized","timedOut","cancelled"))if(next.path(k).asLong()<prior.path(k).asLong())throw error(422,"COUNTER_REGRESSION");
                }
                var received=((Timestamp)rows.getFirst().get("received_at")).toInstant();
                if(!b.path("state").asText().equals("FINISHED") && received.isAfter(g.now().minusMillis(250))) throw error(429,"RATE_LIMITED");
            } else if(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_live_sessions WHERE user_id=? AND received_at>?",Long.class,p.userId(),Timestamp.from(g.now().minusSeconds(60)))>=30) throw error(429,"RATE_LIMITED");
            if(g.db.queryForList("SELECT 1 FROM noddsay.gameplay_content_versions WHERE map_id=? AND map_version=? AND rules_version=?",b.path("mapId").asText(),b.path("mapVersion").asText(),b.path("rulesVersion").asText()).isEmpty()) throw error(409,"CONTENT_VERSION_MISMATCH");
            var finals=g.db.queryForList("SELECT body::text FROM noddsay.gameplay_logs WHERE user_id=? AND event_id=?",p.userId(),id);
            if(!finals.isEmpty())GameplayTeamNames.unchanged(g.parse((String)finals.getFirst().get("body")),b,true);
            g.db.update("INSERT INTO noddsay.gameplay_live_sessions(user_id,event_id,sequence,received_at,body) VALUES(?,?,?,?,?::jsonb) ON CONFLICT(user_id,event_id) DO UPDATE SET sequence=excluded.sequence,received_at=excluded.received_at,body=excluded.body",p.userId(),id,sequence,Timestamp.from(g.now()),g.encode(b));
            return object("eventId",id,"sequence",sequence,"stored",true);
        });
    }
    private void validate(JsonNode b) {
        fields(b,"schema","sequence","state","startedAt","mapId","mapName","mapVersion","rulesVersion","clientVersion","inputMode","elapsedMs","motionCollected","seats","requests","teams");
        integer(b,"schema",1,1);integer(b,"sequence",0,1_000_000);integer(b,"elapsedMs",0,86_400_000);
        for(String key:List.of("mapId","mapName","mapVersion","rulesVersion","clientVersion")) text(b,key);
        choice(b,"inputMode","CAMERA","KEYBOARD","AUTOMATED_TEST");choice(b,"state","PLAYING","PAUSED","FINISHED","INTERRUPTED");
        try { var start=OffsetDateTime.parse(text(b,"startedAt")).toInstant();if(start.isAfter(g.now().plusSeconds(300)))throw error(422,"INVALID_TIME"); }
        catch(java.time.DateTimeException e) { throw error(422,"INVALID_TIME"); }
        if(!b.path("motionCollected").isBoolean()) throw error(422,"VALIDATION_FAILED");
        var seats=array(b,"seats",4);if(seats.size()!=4)throw error(422,"VALIDATION_FAILED");
        for(int i=0;i<4;i++) {
            var s=seats.get(i);fields(s,"slot","forward","backward","rejected","present");integer(s,"slot",i+1,i+1);
            integer(s,"forward",0,1_000_000);integer(s,"backward",0,1_000_000);
            fields(s.get("rejected"),"STUNNED","COOLDOWN","AIRBORNE","COURSE_BLOCKED","ESCAPE_HELD");
            for(String key:List.of("STUNNED","COOLDOWN","AIRBORNE","COURSE_BLOCKED","ESCAPE_HELD"))integer(s.get("rejected"),key,0,1_000_000);
            var present=s.get("present");if(present==null || (!present.isNull() && !present.isBoolean()) || (!b.path("motionCollected").asBoolean() && !present.isNull()))throw error(422,"VALIDATION_FAILED");
        }
        var requests=b.get("requests");
        if(!b.path("motionCollected").asBoolean()) { if(requests==null || !requests.isNull())throw error(422,"VALIDATION_FAILED"); }
        else {
            var keys=new HashSet<String>();
            for(var r:array(b,"requests",128)) {
                fields(r,"motion","target","targetId","asked","recognized","timedOut","cancelled","pending");
                String motion=text(r,"motion"),target=choice(r,"target","slot","team");long targetId=integer(r,"targetId",1,target.equals("slot")?4:2);
                if(!keys.add(motion+":"+target+":"+targetId))throw error(422,"VALIDATION_FAILED");
                long asked=integer(r,"asked",0,1_000_000),sum=0;
                for(String k:List.of("recognized","timedOut","cancelled","pending"))sum+=integer(r,k,0,1_000_000);
                if(asked!=sum)throw error(422,"VALIDATION_FAILED");
            }
        }
        var teams=array(b,"teams",2);if(teams.size()!=2)throw error(422,"VALIDATION_FAILED");
        for(int i=0;i<2;i++) {
            var t=teams.get(i);fields(t,"teamId","teamName","progress","itemsUsed","obstacleCollisions","terrainCollisions");integer(t,"teamId",i+1,i+1);
            GameplayTeamNames.validate(t);
            var v=t.get("progress");if(v==null || !v.isNumber() || !Double.isFinite(v.doubleValue()) || v.doubleValue()<0 || v.doubleValue()>1)throw error(422,"VALIDATION_FAILED");
            for(String key:List.of("itemsUsed","obstacleCollisions","terrainCollisions"))integer(t,key,0,1_000_000);
        }
    }
    private static JsonNode array(JsonNode n,String key,int max) { var a=n.get(key);if(a==null || !a.isArray() || a.size()>max)throw error(422,"VALIDATION_FAILED");return a; }
    private static String choice(JsonNode n,String key,String... values) { String s=text(n,key);if(!Set.of(values).contains(s))throw error(422,"VALIDATION_FAILED");return s; }
}
