package com.noddsay.backend.game;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.sql.Timestamp;
import java.time.*;
import java.util.*;
import java.util.zip.*;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.*;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.*;

@Service
public class DeveloperGameplayService {
    private final GameSupport g;
    private final com.noddsay.backend.auth.DeveloperAccessService access;
    public DeveloperGameplayService(GameSupport g,com.noddsay.backend.auth.DeveloperAccessService access) { this.g=g; this.access=access; }
    public record Filter(String since,String until,String mapId,String version,String mode,String state) {}
    public void requireDeveloper(UUID id) {
        access.requireDeveloper(id);
    }
    private Instant time(String value,Instant fallback) {
        try { return value==null || value.isBlank()?fallback:OffsetDateTime.parse(value).toInstant(); }
        catch(DateTimeException e) {throw error(400,"INVALID_DATE_FILTER");}
    }
    private List<Map<String,Object>> filtered(Filter f,Instant now) {
        Instant since=time(f.since(),now.minusSeconds(7*86400)),until=time(f.until(),now.plusSeconds(300));
        if(!since.isBefore(until))throw error(400,"INVALID_DATE_FILTER");
        var sql=new StringBuilder("SELECT coalesce(f.user_id,l.user_id) user_id,coalesce(f.event_id,l.event_id) event_id, f.body-'itemEvents'-'collisionEvents'-'rules' AS final_body,l.body AS live_body,greatest(l.received_at,f.received_at) received_at,CASE WHEN c.event_id IS NULL THEN NULL ELSE jsonb_build_object('clientVersion',c.client_version,'mapId',c.map_id,'durationMs',c.duration_ms,'camera',c.summary->'camera','perf',c.summary->'perf','seats',c.summary->'seats','requests',c.summary->'requests')::text END camera_body FROM noddsay.gameplay_logs f FULL JOIN noddsay.gameplay_live_sessions l USING(user_id,event_id) LEFT JOIN noddsay.camera_log_summaries c ON c.user_id=coalesce(f.user_id,l.user_id) AND c.event_id=coalesce(f.event_id,l.event_id) AND c.map_id <> 'Tutorial' WHERE coalesce(f.body,l.body)->>'mapId' IS DISTINCT FROM 'Tutorial' AND (coalesce(f.body,l.body)->>'startedAt')::timestamptz >= ? AND (coalesce(f.body,l.body)->>'startedAt')::timestamptz < ?");
        var args=new ArrayList<Object>(List.of(Timestamp.from(since),Timestamp.from(until)));
        String[] names={"mapId","clientVersion","inputMode"};String[] values={f.mapId(),f.version(),f.mode()};
        for(int i=0;i<names.length;i++)if(values[i]!=null && !values[i].isBlank()) { if(values[i].length()>128)throw error(400,"INVALID_FILTER");sql.append(" AND coalesce(f.body,l.body)->>'").append(names[i]).append("' = ?");args.add(values[i]); }
        if(f.state()!=null && !f.state().isBlank() && !Set.of("PLAYING","PAUSED","STALE","FINISHED","INTERRUPTED").contains(f.state()))throw error(400,"INVALID_FILTER");
        sql.append(" ORDER BY received_at DESC,coalesce(f.user_id,l.user_id),coalesce(f.event_id,l.event_id) LIMIT 5001");
        var rows=g.db.query(sql.toString(),(r,i)->{var row=game(r.getObject("user_id",UUID.class),r.getObject("event_id",UUID.class),r.getString("final_body"),r.getString("live_body"),r.getTimestamp("received_at").toInstant(),now);String camera=r.getString("camera_body");row.put("cameraCollected",camera!=null);row.put("_camera",camera==null?null:g.parse(camera));return row;},args.toArray());
        if(rows.size()>5000)throw error(422,"NARROW_DATE_RANGE");
        return rows.stream().filter(r->f.state()==null || f.state().isBlank() || f.state().equals(r.get("state"))).toList();
    }
    private Map<String,Object> game(UUID user,UUID id,String finalJson,String liveJson,Instant received,Instant now) {
        JsonNode result=finalJson==null?null:g.parse(finalJson),live=liveJson==null?null:g.parse(liveJson),meta=result!=null?result:live;
        String state=result!=null?(Set.of("INTERRUPTED","ABORTED").contains(result.path("endReason").asText())?"INTERRUPTED":"FINISHED"):live.path("state").asText();
        if(Set.of("PLAYING","PAUSED").contains(state) && received.isBefore(now.minusSeconds(15)))state="STALE";
        return object("userId",user,"eventId",id,"mapId",meta.path("mapId").asText(),"mapName",meta.path("mapName").asText(),"mapVersion",meta.path("mapVersion").asText(),"clientVersion",meta.path("clientVersion").asText(),"inputMode",meta.path("inputMode").asText(),"startedAt",meta.path("startedAt").asText(),"receivedAt",received,"state",state,"elapsedMs",result!=null?result.path("playDurationMs").asLong():live.path("elapsedMs").asLong(),"live",live,"result",result,"teamNames",List.of(object("teamId",1,"teamName",teamName(result,live,1)),object("teamId",2,"teamName",teamName(result,live,2))));
    }
    @Transactional(readOnly=true,isolation=Isolation.REPEATABLE_READ)
    public Object list(Filter filter,int offset,int limit) {
        if(offset<0 || limit<1 || limit>100)throw error(400,"INVALID_PAGE");
        var now=g.now();var all=filtered(filter,now);var stats=new LinkedHashMap<String,Map<String,Object>>();
        for(var game:all) {
            String key=game.get("mapId")+":"+game.get("mapVersion")+":"+game.get("clientVersion");
            var s=stats.computeIfAbsent(key,k->object("mapName",game.get("mapName"),"mapVersion",game.get("mapVersion"),"clientVersion",game.get("clientVersion"),"games",0L,"telemetryGames",0L,"motionGames",0L,"finishedTeams",0L,"totalTeams",0L,"finishTimeTotalMs",0L,"forward",0L,"backward",0L,"recognized",0L,"timedOut",0L));
            add(s,"games",1);var result=(JsonNode)game.get("result");var live=(JsonNode)game.get("live");
            if(result!=null)for(var t:result.path("teams")) {add(s,"totalTeams",1);if(t.path("completed").asBoolean()) {add(s,"finishedTeams",1);add(s,"finishTimeTotalMs",t.path("finishTimeMs").asLong());}}
            if(live!=null) {add(s,"telemetryGames",1);if(live.path("motionCollected").asBoolean())add(s,"motionGames",1);for(var seat:live.path("seats")) {add(s,"forward",seat.path("forward").asLong());add(s,"backward",seat.path("backward").asLong());}for(var request:live.path("requests")) {if(CameraGameplayMetrics.listening(request))continue;add(s,"recognized",request.path("recognized").asLong());add(s,"timedOut",request.path("timedOut").asLong());}}
        }
        for(var s:stats.values()) {long n=(long)s.get("finishedTeams");s.put("averageFinishMs",n==0?null:(double)(long)s.get("finishTimeTotalMs")/n);}
        return object("serverTime",now,"total",all.size(),"activeCount",all.stream().filter(r->Set.of("PLAYING","PAUSED").contains(r.get("state"))).count(),"games",all.subList(Math.min(offset,all.size()),Math.min(offset+limit,all.size())).stream().map(DeveloperGameplayService::publicGame).toList(),"stats",stats.values(),"camera",CameraGameplayMetrics.aggregate(all.stream().map(row->(JsonNode)row.get("_camera")).filter(Objects::nonNull).toList()));
    }
    private static Map<String,Object> publicGame(Map<String,Object> source) {
        var result=new LinkedHashMap<>(source);result.remove("_camera");return result;
    }
    private static String teamName(JsonNode result,JsonNode live,int id) {
        String name=GameplayTeamNames.name(result,id);return name!=null?name:GameplayTeamNames.name(live,id);
    }
    private static String teamName(Map<String,Object> game,int id) {
        return teamName((JsonNode)game.get("result"),(JsonNode)game.get("live"),id);
    }
    private static void add(Map<String,Object> m,String key,long value) {m.put(key,(long)m.get(key)+value);}
    @Transactional(readOnly=true,isolation=Isolation.REPEATABLE_READ)
    public Object detail(UUID user,UUID id) {
        var finals=g.db.queryForList("SELECT body::text,received_at FROM noddsay.gameplay_logs WHERE user_id=? AND event_id=?",user,id);
        var lives=g.db.queryForList("SELECT body::text,received_at FROM noddsay.gameplay_live_sessions WHERE user_id=? AND event_id=?",user,id);
        if(finals.isEmpty() && lives.isEmpty())throw error(404,"GAME_NOT_FOUND");
        var received=(Timestamp)(lives.isEmpty()?finals:lives).getFirst().get("received_at");
        if(!finals.isEmpty() && ((Timestamp)finals.getFirst().get("received_at")).after(received))received=(Timestamp)finals.getFirst().get("received_at");
        var game=game(user,id,finals.isEmpty()?null:(String)finals.getFirst().get("body"),lives.isEmpty()?null:(String)lives.getFirst().get("body"),received.toInstant(),g.now());
        if("Tutorial".equals(game.get("mapId")))throw error(404,"GAME_NOT_FOUND");
        game.put("teams",g.db.queryForList("SELECT * FROM noddsay.gameplay_team_results WHERE user_id=? AND event_id=? ORDER BY team_id",user,id));
        var camera=g.db.queryForList("SELECT summary::text,log_key,raw_expires_at FROM noddsay.camera_log_summaries WHERE user_id=? AND event_id=? AND map_id <> 'Tutorial'",user,id);
        game.put("cameraCollected",!camera.isEmpty());game.put("camera",camera.isEmpty()?null:g.parse((String)camera.getFirst().get("summary")));
        var rawExpiresAt=camera.isEmpty()?null:((Timestamp)camera.getFirst().get("raw_expires_at")).toInstant();
        String logKey=camera.isEmpty()?null:(String)camera.getFirst().get("log_key");
        game.put("rawExpiresAt",rawExpiresAt);
        game.put("cameraLogAvailable",rawExpiresAt!=null && rawExpiresAt.isAfter(g.now()) && logKey!=null && !logKey.isBlank());
        return game;
    }
    @Transactional(readOnly=true,isolation=Isolation.REPEATABLE_READ)
    public byte[] csv(Filter filter) {
        var now=g.now();var games=filtered(filter,now);
        var files=new LinkedHashMap<String,StringBuilder>();
        files.put("games.csv",csvHeader("user_id,event_id,map_name,map_version,client_version,input_mode,started_at,state,last_received_at,elapsed_ms,motion_collected,team1_name,team2_name,camera_collected"));
        files.put("seats.csv",csvHeader("user_id,event_id,slot,forward,backward,rejected_stunned,rejected_cooldown,rejected_airborne,rejected_course_blocked,rejected_escape_held,present,team_name"));
        files.put("motion_requests.csv",csvHeader("user_id,event_id,motion,target,target_id,asked,recognized,timed_out,cancelled,pending,team_name,listening_window"));
        files.put("team_results.csv",csvHeader("user_id,event_id,team_id,completed,finish_time_ms,result,wings_use_count,siren_use_count,lightning_arrow_use_count,counter_success_count,obstacle_collision_count,terrain_collision_count,team_name"));
        files.put("item_events.csv",csvHeader("user_id,event_id,event_id_item,elapsed_ms,actor_team,target_team,item_id,event_type,related_use_id,actor_team_name,target_team_name"));
        files.put("collision_events.csv",csvHeader("user_id,event_id,collision_id,elapsed_ms,team_id,category,target_code,target_name,team_name"));
        files.put("game_rules.csv",csvHeader("user_id,event_id,rule_name,value"));
        files.put("camera.csv",csvHeader("user_id,event_id,client_version,map_id,duration_ms,camera_fps,infer_ms,game_fps,camera_down_ms,slot,present_ratio,lost_count,forward_sec,backward_sec,none_sec,flips,sustained_backward,team_name"));
        files.put("camera_requests.csv",csvHeader("user_id,event_id,motion,target,target_id,asked,recognized,timed_out,cancelled,tracking_lost_timeouts,median_ms,p90_ms,team_name,listening_window"));
        for(var game:games) {
            Object u=game.get("userId"),id=game.get("eventId");var live=(JsonNode)game.get("live");
            row(files.get("games.csv"),u,id,game.get("mapName"),game.get("mapVersion"),game.get("clientVersion"),game.get("inputMode"),game.get("startedAt"),game.get("state"),game.get("receivedAt"),game.get("elapsedMs"),live==null?null:live.path("motionCollected").asBoolean(),teamName(game,1),teamName(game,2),game.get("cameraCollected"));
            if(live!=null) {
                for(var s:live.path("seats"))row(files.get("seats.csv"),u,id,s.get("slot"),s.get("forward"),s.get("backward"),s.path("rejected").get("STUNNED"),s.path("rejected").get("COOLDOWN"),s.path("rejected").get("AIRBORNE"),s.path("rejected").get("COURSE_BLOCKED"),s.path("rejected").get("ESCAPE_HELD"),s.get("present"),teamName(game,(s.path("slot").asInt()+1)/2));
                for(var r:live.path("requests"))row(files.get("motion_requests.csv"),u,id,r.get("motion"),r.get("target"),r.get("targetId"),r.get("asked"),r.get("recognized"),r.get("timedOut"),r.get("cancelled"),r.get("pending"),teamName(game,"team".equals(r.path("target").asText())?r.path("targetId").asInt():(r.path("targetId").asInt()+1)/2),CameraGameplayMetrics.listening(r));
            }
            for(var t:g.db.queryForList("SELECT * FROM noddsay.gameplay_team_results WHERE user_id=? AND event_id=? ORDER BY team_id",u,id))row(files.get("team_results.csv"),u,id,t.get("team_id"),t.get("completed"),t.get("finish_time_ms"),t.get("result"),t.get("wings_use_count"),t.get("siren_use_count"),t.get("lightning_arrow_use_count"),t.get("counter_success_count"),t.get("obstacle_collision_count"),t.get("terrain_collision_count"),teamName(game,((Number)t.get("team_id")).intValue()));
            var camera=(JsonNode)game.get("_camera");
            if(camera!=null) {
                var c=camera.path("camera");var perf=camera.path("perf");
                for(var seat:camera.path("seats"))row(files.get("camera.csv"),u,id,camera.get("clientVersion"),camera.get("mapId"),camera.get("durationMs"),c.get("fps"),perf.get("inferMsAvg"),perf.get("gameFpsAvg"),c.get("cameraDownMs"),seat.get("slot"),seat.get("presentRatio"),seat.get("lostCount"),seat.path("rowSeconds").get("forward"),seat.path("rowSeconds").get("backward"),seat.path("rowSeconds").get("none"),seat.get("forwardToBackwardFlips"),seat.get("sustainedBackwardCount"),teamName(game,(seat.path("slot").asInt()+1)/2));
                for(var request:camera.path("requests"))row(files.get("camera_requests.csv"),u,id,request.get("motion"),request.get("target"),request.get("targetId"),request.get("asked"),request.get("recognized"),request.get("timedOut"),request.get("cancelled"),request.get("trackingLostTimeouts"),request.get("medianMs"),request.get("p90Ms"),teamName(game,"team".equals(request.path("target").asText())?request.path("targetId").asInt():(request.path("targetId").asInt()+1)/2),CameraGameplayMetrics.listening(request));
            }
            var finals=g.db.queryForList("SELECT body::text FROM noddsay.gameplay_logs WHERE user_id=? AND event_id=?",u,id);
            if(!finals.isEmpty()) {
                var b=g.parse((String)finals.getFirst().get("body"));
                for(var e:b.path("itemEvents"))row(files.get("item_events.csv"),u,id,e.get("id"),e.get("elapsedMs"),e.get("actorTeam"),e.get("targetTeam"),e.get("itemId"),e.get("eventType"),e.get("relatedUseId"),teamName(game,e.path("actorTeam").asInt()),teamName(game,e.path("targetTeam").asInt()));
                for(var e:b.path("collisionEvents"))row(files.get("collision_events.csv"),u,id,e.get("id"),e.get("elapsedMs"),e.get("teamId"),e.get("category"),e.get("targetCode"),e.get("targetName"),teamName(game,e.path("teamId").asInt()));
                for(String key:b.path("rules").propertyNames())row(files.get("game_rules.csv"),u,id,key,b.path("rules").get(key));
            }
        }
        try {var bytes=new ByteArrayOutputStream();try(var zip=new ZipOutputStream(bytes,StandardCharsets.UTF_8)) {
            for(var file:files.entrySet()) {zip.putNextEntry(new ZipEntry(file.getKey()));zip.write(file.getValue().toString().getBytes(StandardCharsets.UTF_8));zip.closeEntry();}
            zip.putNextEntry(new ZipEntry("export.json"));zip.write(g.encode(object("exportedAt",now,"filter",filter,"games",games.size(),"scope","All matching input modes; missing telemetry is not zero; times are milliseconds.")).getBytes(StandardCharsets.UTF_8));zip.closeEntry();
        }return bytes.toByteArray();}catch(IOException e) {throw new UncheckedIOException(e);}
    }
    private static StringBuilder csvHeader(String header) {return new StringBuilder("\ufeff").append(header).append("\r\n");}
    static void row(StringBuilder out,Object... values) {
        for(int i=0;i<values.length;i++) {if(i>0)out.append(',');Object v=values[i];String s=v==null?"":v instanceof JsonNode n?n.isNull()?"":n.isString()?n.asText():n.toString():v.toString();
            String trim=s.stripLeading();if(!trim.isEmpty() && "=+-@".indexOf(trim.charAt(0))>=0 || s.startsWith("\t") || s.startsWith("\r"))s="'"+s;
            out.append('"').append(s.replace("\"","\"\"")).append('"');}out.append("\r\n");
    }
}
