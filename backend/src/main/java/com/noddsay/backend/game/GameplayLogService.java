package com.noddsay.backend.game;

import com.noddsay.backend.auth.AuthDtos.Principal;
import java.sql.Timestamp;
import java.time.OffsetDateTime;
import java.util.*;
import org.springframework.stereotype.Service;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.*;

@Service
public class GameplayLogService {
    private static final long DAY=86_400_000;
    private final GameSupport g;
    private final RankingUpdates rankings;
    public GameplayLogService(GameSupport g, RankingUpdates rankings) { this.g=g; this.rankings=rankings; }

    public Object submit(Principal p, UUID id, JsonNode body) {
        String hash=g.hash(body);
        return g.write(p,()->{
            var old=g.db.queryForList("SELECT body_hash FROM noddsay.gameplay_logs WHERE user_id=? AND event_id=?",p.userId(),id);
            if(!old.isEmpty()) {
                if(!hash.equals(old.getFirst().get("body_hash"))) throw error(409,"IDEMPOTENCY_CONFLICT");
                return object("eventId",id,"stored",false,"duplicate",true);
            }
            if(g.db.queryForObject("SELECT count(*) FROM noddsay.gameplay_logs WHERE user_id=? AND received_at>?",Long.class,p.userId(),Timestamp.from(g.now().minusSeconds(60)))>=60) throw error(429,"RATE_LIMITED");
            validate(body);
            var live=g.db.queryForList("SELECT body::text FROM noddsay.gameplay_live_sessions WHERE user_id=? AND event_id=?",p.userId(),id);
            if(!live.isEmpty())GameplayTeamNames.unchanged(g.parse((String)live.getFirst().get("body")),body,true);
            g.db.update("INSERT INTO noddsay.gameplay_logs(user_id,event_id,body_hash,body) VALUES (?,?,?,?::jsonb)",p.userId(),id,hash,g.encode(body));
            // Same transaction as the log: either the ranking row (inline) or its outbox event (kafka) commits with it.
            if(body.get("inputMode").asText().equals("CAMERA")) rankings.recorded(p.userId(),id,body.get("mapId").asText());
            return object("eventId",id,"stored",true,"duplicate",false);
        });
    }

    private void validate(JsonNode b) {
        fields(b,"schema","clientVersion","mapId","mapName","mapVersion","rulesVersion","startedAt","endedAt","inputMode","playDurationMs","pausedDurationMs","endReason","winnerTeam","rules","teams","itemEvents","collisionEvents");
        integer(b,"schema",1,1); text(b,"clientVersion"); text(b,"mapName");
        String map=text(b,"mapId"),version=text(b,"mapVersion"),rulesVersion=text(b,"rulesVersion");
        if(g.db.queryForList("SELECT 1 FROM noddsay.gameplay_content_versions WHERE map_id=? AND map_version=? AND rules_version=?",map,version,rulesVersion).isEmpty()) throw error(409,"CONTENT_VERSION_MISMATCH");
        choice(b,"inputMode","CAMERA","KEYBOARD","AUTOMATED_TEST");
        String reason=choice(b,"endReason","COMPLETED","ABORTED","TIME_LIMIT","GRACE_TIMEOUT","INTERRUPTED");
        long duration=integer(b,"playDurationMs",0,DAY),paused=integer(b,"pausedDurationMs",0,DAY);
        try {
            var start=OffsetDateTime.parse(text(b,"startedAt")).toInstant();
            var end=OffsetDateTime.parse(text(b,"endedAt")).toInstant();
            long wall=end.toEpochMilli()-start.toEpochMilli();
            if(wall<0 || wall>2*DAY || duration+paused>wall+5000 || start.isAfter(g.now().plusSeconds(300))) throw invalid();
        } catch(java.time.DateTimeException e) { throw invalid(); }
        int winner=b.path("winnerTeam").isNull() || b.get("winnerTeam")==null ? 0 : (int)integer(b,"winnerTeam",1,2);
        JsonNode teams=array(b,"teams",2); if(teams.size()!=2) throw invalid();
        var seenTeams=new HashSet<Long>(); var finishes=new HashMap<Long,Long>();
        for(var t:teams) {
            fields(t,"teamId","teamName","characterIds","completed","finishTimeMs","result");
            GameplayTeamNames.validate(t);
            long team=integer(t,"teamId",1,2); if(!seenTeams.add(team)) throw invalid();
            var chars=array(t,"characterIds",2); if(chars.size()!=2) throw invalid();
            for(var ch:chars) if(!ch.isNull() && (!ch.isString() || ch.asText().length()>64 || ch.asText().isBlank())) throw invalid();
            if(!t.path("completed").isBoolean()) throw invalid();
            boolean complete=t.get("completed").asBoolean();
            String result=choice(t,"result","WIN","LOSS","DRAW","DNF");
            if(complete) {
                long at=integer(t,"finishTimeMs",0,duration); finishes.put(team,at);
                if(!result.equals(winner==0?"DRAW":winner==team?"WIN":"LOSS")) throw invalid();
            } else if(!t.path("finishTimeMs").isNull() || !result.equals("DNF")) throw invalid();
        }
        if(winner!=0 && (!finishes.containsKey((long)winner) || finishes.values().stream().anyMatch(v->v<finishes.get((long)winner)))) throw invalid();
        if(reason.equals("COMPLETED") && finishes.size()!=2) throw invalid();
        if(reason.equals("GRACE_TIMEOUT") && finishes.size()!=1) throw invalid();
        var rules=b.get("rules");
        if(rules==null || !rules.isObject() || rules.size()==0 || rules.size()>64) throw invalid();
        for(String key:rules.propertyNames()) {
            var value=rules.get(key);
            if(!key.matches("[a-zA-Z][a-zA-Z0-9_]{0,63}") || !value.isNumber() || !Double.isFinite(value.doubleValue()) || value.doubleValue()<0 || value.doubleValue()>DAY) throw invalid();
        }
        var events=array(b,"itemEvents",2000); var ids=new HashSet<UUID>(); var uses=new HashMap<String,JsonNode>(); var resolved=new HashSet<String>();
        var known=new HashMap<String,String>();
        for(var item:g.db.queryForList("SELECT item_id,target_type FROM noddsay.items")) known.put((String)item.get("item_id"),(String)item.get("target_type"));
        for(var e:events) {
            fields(e,"id","relatedUseId","elapsedMs","actorTeam","targetTeam","itemId","itemName","eventType","effectType","effectDurationMs");
            String eid=text(e,"id"); if(!ids.add(uuid(eid))) throw invalid();
            long at=integer(e,"elapsedMs",0,duration),actor=integer(e,"actorTeam",1,2),target=integer(e,"targetTeam",1,2);
            String item=text(e,"itemId"),type=choice(e,"eventType","USE","COUNTER_SUCCESS","COUNTER_FAILED");
            if(!known.containsKey(item)) throw error(422,"ITEM_NOT_AVAILABLE");
            text(e,"itemName"); text(e,"effectType"); integer(e,"effectDurationMs",0,DAY);
            if(type.equals("USE")) {
                if(!e.path("relatedUseId").isNull()) throw invalid();
                if((known.get(item).equals("SELF_TEAM"))!=(actor==target)) throw invalid();
                uses.put(eid,e);
            } else {
                String related=text(e,"relatedUseId"); var use=uses.get(related);
                if(!item.equals("lightning-arrow") || use==null || !resolved.add(related) || !item.equals(use.get("itemId").asText()) || actor!=use.get("targetTeam").asLong() || target!=use.get("actorTeam").asLong() || at<use.get("elapsedMs").asLong()) throw invalid();
            }
        }
        for(var e:array(b,"collisionEvents",10000)) {
            fields(e,"id","elapsedMs","teamId","category","targetCode","targetName");
            if(!ids.add(uuid(text(e,"id")))) throw invalid();
            integer(e,"elapsedMs",0,duration); integer(e,"teamId",1,2);
            choice(e,"category","OBSTACLE","TERRAIN"); text(e,"targetCode");text(e,"targetName");
        }
    }
    private static JsonNode array(JsonNode b,String key,int max) { var n=b.get(key); if(n==null || !n.isArray() || n.size()>max) throw invalid(); return n; }
    private static String choice(JsonNode b,String key,String... options) { String value=text(b,key);if(!Set.of(options).contains(value)) throw invalid();return value; }
    private static com.noddsay.backend.common.ApiException invalid() { return error(422,"VALIDATION_FAILED"); }
}
