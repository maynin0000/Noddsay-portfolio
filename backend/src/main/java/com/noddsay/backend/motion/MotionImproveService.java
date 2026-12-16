package com.noddsay.backend.motion;

import com.noddsay.backend.auth.*;
import com.noddsay.backend.game.GameSupport;
import java.sql.Timestamp;
import java.util.*;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.*;
import tools.jackson.databind.JsonNode;
import tools.jackson.databind.node.ObjectNode;
import static com.noddsay.backend.game.GameSupport.*;

@Service
public class MotionImproveService {
    private static final Set<String> STATES=Set.of("pending","approved","rejected","mr_pending","mr_created");
    private final GameSupport g;
    private final WebSessionService sessions;
    private final DeveloperAccessService access;
    private final String projectUrl;
    public MotionImproveService(GameSupport g,WebSessionService sessions,DeveloperAccessService access,
            @Value("${app.motion-improve.gitlab-project-url:https://lab.ssafy.com/s15-final/S15P31A206}") String projectUrl) {
        this.g=g;this.sessions=sessions;this.access=access;this.projectUrl=projectUrl.replaceAll("/+$","");
    }
    private static final String SELECT="""
        SELECT c.*,a.display_name decided_by_name FROM noddsay.motion_improve_candidates c
        LEFT JOIN noddsay.accounts a ON a.user_id=c.decided_by
        """;
    private Map<String,Object> view(Map<String,Object> row,boolean pc) {
        var out=new LinkedHashMap<String,Object>();
        var payload=g.parse(row.get("payload").toString());
        for(var name:payload.propertyNames())out.put(name,payload.get(name));
        out.putAll(object("id",row.get("id"),"candidateKey",row.get("candidate_key"),"revision",row.get("revision"),
                "status",row.get("status"),"reason",row.get("reason"),"proposedAt",instant(row,"proposed_at"),
                "updatedAt",instant(row,"updated_at"),"decidedAt",instant(row,"decided_at"),
                "decidedBy",row.get("decided_by"),"decidedByName",row.get("decided_by_name"),
                "mr",row.get("mr_url")==null?null:object("url",row.get("mr_url"),"iid",row.get("mr_iid"),
                    "branch",row.get("mr_branch"),"createdAt",instant(row,"mr_created_at"))));
        if(pc)out.put("claimId",row.get("claim_id"));
        else out.put("review",MotionCandidateReview.from(payload,row.get("id").toString(),row.get("candidate_key").toString()));
        return out;
    }
    private static Object instant(Map<String,Object> row,String key) { return row.get(key)==null?null:((Timestamp)row.get(key)).toInstant(); }
    private Map<String,Object> find(String key,boolean lock) {
        var rows=g.db.queryForList(SELECT+" WHERE c.candidate_key=?"+(lock?" FOR UPDATE OF c":""),key);
        if(rows.isEmpty())throw error(404,"CANDIDATE_NOT_FOUND");return rows.getFirst();
    }
    private static String string(JsonNode n,String key,int max) {
        var v=n.get(key);
        if(v==null || !v.isString() || v.asText().isBlank() || v.asText().length()>max || v.asText().codePoints().anyMatch(Character::isISOControl))
            throw error(422,"VALIDATION_FAILED");
        return v.asText();
    }
    private static void key(String key) {
        if(key==null || !key.matches("[A-Za-z0-9][A-Za-z0-9_.=+:-]{0,199}"))throw error(422,"INVALID_CANDIDATE_KEY");
    }
    private ObjectNode payload(String key,JsonNode body) {
        fields(body,"id","kind","target","targetLabel","changes","current","run","judgeVersion","summary","rules","table","failures","status","expectedRevision");
        if(!key.equals(string(body,"id",200)))throw error(422,"CANDIDATE_KEY_MISMATCH");
        for(var field:List.of("target","targetLabel","run","judgeVersion"))string(body,field,256);
        String kind=body.has("kind")?string(body,"kind",32):"threshold";
        if(!Set.of("threshold","rowingModel").contains(kind))throw error(422,"VALIDATION_FAILED");
        for(var field:List.of("changes","current","summary"))if(!body.path(field).isObject())throw error(422,"VALIDATION_FAILED");
        if(body.path("changes").isEmpty() || body.path("current").isEmpty())throw error(422,"VALIDATION_FAILED");
        if(kind.equals("rowingModel")) {
            string(body.path("changes"),"rowingModel",512);
            if(!string(body.path("current"),"rowingModelSha",64).matches("[0-9a-f]{64}"))throw error(422,"VALIDATION_FAILED");
        } else {
            for(var values:List.of(body.path("changes"),body.path("current")))
                for(var field:values.propertyNames())if(!values.path(field).isNumber())throw error(422,"VALIDATION_FAILED");
        }
        for(var field:List.of("rules","table","failures"))if(!body.path(field).isArray() || body.path(field).size()>500)throw error(422,"VALIDATION_FAILED");
        for(var rule:body.path("rules")) {
            if(!rule.isObject() || !rule.path("ok").isBoolean())throw error(422,"VALIDATION_FAILED");
            string(rule,"key",128);string(rule,"text",1024);string(rule,"value",1024);
        }
        for(var row:body.path("table")) {
            if(!row.isArray() || row.size()!=4)throw error(422,"VALIDATION_FAILED");
            for(var cell:row)if(!cell.isString() || cell.asText().length()>2048)throw error(422,"VALIDATION_FAILED");
        }
        for(var failure:body.path("failures"))if(!failure.isObject())throw error(422,"VALIDATION_FAILED");
        var result=((ObjectNode)body).deepCopy();result.remove("id");result.remove("expectedRevision");result.remove("status");result.put("kind",kind);
        return result;
    }
    @Transactional
    public Object put(String key,JsonNode body) {
        key(key);var payload=payload(key,body);long expected=integer(body,"expectedRevision",0,Long.MAX_VALUE);
        String hash=g.hash(payload);
        // INSERT's unique conflict waits for a concurrent creator before we lock and compare its revision.
        if(expected==0)g.db.update("""
                INSERT INTO noddsay.motion_improve_candidates(candidate_key,payload,payload_hash,status,proposed_at,updated_at)
                VALUES (?,?::jsonb,?,'pending',?,?) ON CONFLICT(candidate_key) DO NOTHING
                """,key,g.encode(payload),hash,Timestamp.from(g.now()),Timestamp.from(g.now()));
        var before=find(key,true);
        if(!before.get("status").equals("pending"))throw error(409,"CANDIDATE_IMMUTABLE");
        if(before.get("payload_hash").equals(hash))return view(before,true);
        revision(before,expected);
        g.db.update("UPDATE noddsay.motion_improve_candidates SET payload=?::jsonb,payload_hash=?,revision=revision+1,updated_at=? WHERE id=?",
                g.encode(payload),hash,Timestamp.from(g.now()),before.get("id"));
        return view(find(key,false),true);
    }
    private static void revision(Map<String,Object> row,long expected) {
        if(((Number)row.get("revision")).longValue()!=expected)throw error(409,"CANDIDATE_CHANGED");
    }
    @Transactional(readOnly=true,isolation=Isolation.REPEATABLE_READ)
    public Object pcList(String status,int page) { return list(status,page,true); }
    @Transactional(readOnly=true,isolation=Isolation.REPEATABLE_READ)
    public Object webList(WebSessionService.Context context,String status,int page) {
        access.requireDeveloper(sessions.principal(context,false).userId());return list(status,page,false);
    }
    private Object list(String status,int page,boolean pc) {
        if(page<0 || page>5000)throw error(400,"INVALID_PAGE");
        if(status!=null && !STATES.contains(status))throw error(400,"INVALID_CANDIDATE_STATUS");
        String where=status==null?"":" WHERE c.status=?";
        var args=new ArrayList<Object>();if(status!=null)args.add(status);
        long total=g.db.queryForObject("SELECT count(*) FROM noddsay.motion_improve_candidates c"+where,Long.class,args.toArray());
        args.add(page*20);
        var rows=g.db.queryForList(SELECT+where+" ORDER BY CASE WHEN c.status='pending' THEN 0 ELSE 1 END,c.updated_at DESC,c.id LIMIT 20 OFFSET ?",args.toArray());
        return object("items",rows.stream().map(r->view(r,pc)).toList(),"total",total,"page",page,"limit",20);
    }
    @Transactional
    public Object decide(WebSessionService.Context context,UUID id,JsonNode body) {
        UUID actor=sessions.principal(context,true).userId();
        // Grant changes take this account lock too: revocation cannot race a decision.
        g.db.queryForList("SELECT user_id FROM noddsay.accounts WHERE user_id=? FOR UPDATE",actor);
        access.requireDeveloper(actor);
        fields(body,"decision","reason","expectedRevision");
        String decision=string(body,"decision",16);
        if(!Set.of("approve","reject").contains(decision))throw error(400,"INVALID_DECISION");
        String reason="";
        if(decision.equals("reject")) {
            var value=body.path("reason");
            if(!value.isString() || value.asText().isBlank() || value.asText().length()>2000)throw error(400,"REJECTION_REASON_REQUIRED");
            reason=value.asText().strip();
        }
        long expected=integer(body,"expectedRevision",1,Long.MAX_VALUE);
        var rows=g.db.queryForList(SELECT+" WHERE c.id=? FOR UPDATE OF c",id);
        if(rows.isEmpty())throw error(404,"CANDIDATE_NOT_FOUND");var before=rows.getFirst();
        String next=decision.equals("approve")?"approved":"rejected";
        if(before.get("status").equals(next) && actor.equals(before.get("decided_by")) && reason.equals(before.get("reason"))
                && ((Number)before.get("revision")).longValue()==expected+1)return view(before,false);
        revision(before,expected);
        if(!before.get("status").equals("pending") && !(next.equals("rejected") && before.get("status").equals("approved")))
            throw error(409,"CANDIDATE_IMMUTABLE");
        g.db.update("UPDATE noddsay.motion_improve_candidates SET status=?,reason=?,decided_at=?,decided_by=?,updated_at=?,revision=revision+1 WHERE id=?",
                next,reason,Timestamp.from(g.now()),actor,Timestamp.from(g.now()),id);
        return view(find((String)before.get("candidate_key"),false),false);
    }
    @Transactional
    public Object claim(String key,JsonNode body) {
        key(key);fields(body,"expectedRevision","claimId");
        UUID claim=uuid(string(body,"claimId",36));long expected=integer(body,"expectedRevision",1,Long.MAX_VALUE);
        var before=find(key,true);
        if(claim.equals(before.get("claim_id")))return view(before,true);
        revision(before,expected);
        if(!before.get("status").equals("approved"))throw error(409,"CANDIDATE_NOT_APPROVED");
        if(!g.db.queryForList("SELECT id FROM noddsay.motion_improve_candidates WHERE claim_id=?",claim).isEmpty())throw error(409,"CLAIM_CONFLICT");
        try {
            g.db.update("UPDATE noddsay.motion_improve_candidates SET status='mr_pending',claim_id=?,claimed_at=?,updated_at=?,revision=revision+1 WHERE id=?",
                    claim,Timestamp.from(g.now()),Timestamp.from(g.now()),before.get("id"));
        } catch(org.springframework.dao.DuplicateKeyException conflict) { throw error(409,"CLAIM_CONFLICT"); }
        return view(find(key,false),true);
    }
    @Transactional
    public Object recordMr(String key,JsonNode body) {
        key(key);fields(body,"claimId","url","iid","branch");
        UUID claim=uuid(string(body,"claimId",36));long iid=integer(body,"iid",1,Integer.MAX_VALUE);
        String url=string(body,"url",1024),branch=string(body,"branch",240);
        if(!url.equals(projectUrl+"/-/merge_requests/"+iid) || !branch.matches("[A-Za-z0-9][A-Za-z0-9_./-]{0,239}") || branch.contains(".."))throw error(422,"INVALID_MR_LINK");
        var before=find(key,true);
        if(!claim.equals(before.get("claim_id")))throw error(409,"CLAIM_CONFLICT");
        if(before.get("status").equals("mr_created")) {
            if(url.equals(before.get("mr_url")) && iid==((Number)before.get("mr_iid")).longValue() && branch.equals(before.get("mr_branch")))return view(before,true);
            throw error(409,"CANDIDATE_IMMUTABLE");
        }
        if(!before.get("status").equals("mr_pending"))throw error(409,"MR_CLAIM_REQUIRED");
        g.db.update("UPDATE noddsay.motion_improve_candidates SET status='mr_created',mr_url=?,mr_iid=?,mr_branch=?,mr_created_at=?,updated_at=?,revision=revision+1 WHERE id=?",
                url,iid,branch,Timestamp.from(g.now()),Timestamp.from(g.now()),before.get("id"));
        return view(find(key,false),true);
    }
}
