package com.noddsay.backend.auth;

import com.noddsay.backend.common.ApiException;
import java.util.*;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

@Service
public class DeveloperAccessService {
    private final JdbcTemplate db;
    private final WebSessionService sessions;
    private final AuthInput input;
    public DeveloperAccessService(JdbcTemplate db, WebSessionService sessions, AuthInput input) {
        this.db=db; this.sessions=sessions; this.input=input;
    }
    public record Access(boolean canViewDashboard, boolean canManageDevelopers) {}
    public record Member(UUID userId, String email, String displayName, boolean enabled,
                         boolean developer, boolean manager) {}
    public record Page<T>(List<T> items, long total, int offset, int limit) {}
    public record Change(Member member, boolean changed) {}
    public record Event(long id, UUID actorUserId, String actorEmail, UUID targetUserId,
                        String targetEmail, String action, java.time.Instant createdAt) {}

    public Access access(UUID userId) {
        boolean manager=Boolean.TRUE.equals(db.queryForObject(
                "SELECT EXISTS(SELECT 1 FROM noddsay.developer_access_managers WHERE user_id=?)",Boolean.class,userId));
        boolean developer=manager || Boolean.TRUE.equals(db.queryForObject(
                "SELECT EXISTS(SELECT 1 FROM noddsay.developer_accounts WHERE user_id=?)",Boolean.class,userId));
        return new Access(developer,manager);
    }
    public void requireDeveloper(UUID userId) {
        if (!access(userId).canViewDashboard()) throw failure(403,"DEVELOPER_REQUIRED");
    }
    private UUID requireManager(WebSessionService.Context context, boolean lock) {
        UUID actor=sessions.principal(context,lock).userId();
        if (db.queryForList("SELECT user_id FROM noddsay.developer_access_managers WHERE user_id=?"
                +(lock?" FOR SHARE":""),actor).isEmpty()) throw failure(403,"DEVELOPER_MANAGER_REQUIRED");
        return actor;
    }
    private static void page(int offset,int limit) {
        if(offset<0 || offset>100000 || limit<1 || limit>50) throw failure(400,"INVALID_PAGE");
    }
    private static final String MEMBERS="""
            SELECT a.user_id,a.email,a.display_name,a.enabled,
                   d.user_id IS NOT NULL OR m.user_id IS NOT NULL AS developer,
                   m.user_id IS NOT NULL AS manager
            FROM noddsay.accounts a LEFT JOIN noddsay.developer_accounts d USING(user_id)
            LEFT JOIN noddsay.developer_access_managers m USING(user_id)
            """;
    private static Member member(java.sql.ResultSet r,int n) throws java.sql.SQLException {
        return new Member(r.getObject("user_id",UUID.class),r.getString("email"),r.getString("display_name"),
                r.getBoolean("enabled"),r.getBoolean("developer"),r.getBoolean("manager"));
    }
    @Transactional(readOnly=true,isolation=org.springframework.transaction.annotation.Isolation.REPEATABLE_READ)
    public Page<Member> members(WebSessionService.Context context,String email,int offset,int limit) {
        requireManager(context,false);page(offset,limit);
        // Empty search lists existing privileged members. Exact email lookup never enumerates all accounts.
        boolean search=email!=null && !email.isBlank();
        String where=search?" WHERE a.email=?":" WHERE d.user_id IS NOT NULL OR m.user_id IS NOT NULL";
        var args=new ArrayList<Object>();if(search)args.add(input.email(email));
        long total=db.queryForObject("SELECT count(*) FROM ("+MEMBERS+where+") members",Long.class,args.toArray());
        args.add(limit);args.add(offset);
        return new Page<>(db.query(MEMBERS+where+" ORDER BY a.email,a.user_id LIMIT ? OFFSET ?",DeveloperAccessService::member,args.toArray()),total,offset,limit);
    }
    @Transactional
    public Change change(WebSessionService.Context context,UUID target,boolean developer,boolean expectedDeveloper) {
        UUID actor=requireManager(context,true);
        var accounts=db.queryForList("SELECT enabled FROM noddsay.accounts WHERE user_id=? FOR UPDATE",target);
        if(accounts.isEmpty())throw failure(404,"ACCOUNT_NOT_FOUND");
        Member before=db.queryForObject(MEMBERS+" WHERE a.user_id=?",DeveloperAccessService::member,target);
        // The web only manages viewer grants; managers cannot remove themselves or another manager.
        if(before.manager())throw failure(409,"MANAGER_ACCOUNT_PROTECTED");
        if(developer && !before.enabled())throw failure(409,"ACCOUNT_DISABLED");
        if(before.developer()==developer)return new Change(before,false);
        if(before.developer()!=expectedDeveloper)throw failure(409,"ACCESS_CHANGED");
        if(developer)db.update("INSERT INTO noddsay.developer_accounts(user_id) VALUES (?)",target);
        else db.update("DELETE FROM noddsay.developer_accounts WHERE user_id=?",target);
        db.update("INSERT INTO noddsay.developer_access_events(actor_user_id,target_user_id,action) VALUES(?,?,?)",
                actor,target,developer?"DEVELOPER_GRANTED":"DEVELOPER_REVOKED");
        return new Change(db.queryForObject(MEMBERS+" WHERE a.user_id=?",DeveloperAccessService::member,target),true);
    }
    @Transactional(readOnly=true,isolation=org.springframework.transaction.annotation.Isolation.REPEATABLE_READ)
    public Page<Event> events(WebSessionService.Context context,int offset,int limit) {
        requireManager(context,false);page(offset,limit);
        long total=db.queryForObject("SELECT count(*) FROM noddsay.developer_access_events",Long.class);
        var rows=db.query("""
                SELECT e.*,a.email actor_email,t.email target_email FROM noddsay.developer_access_events e
                LEFT JOIN noddsay.accounts a ON a.user_id=e.actor_user_id
                LEFT JOIN noddsay.accounts t ON t.user_id=e.target_user_id
                ORDER BY e.created_at DESC,e.id DESC LIMIT ? OFFSET ?
                """,(r,n)->new Event(r.getLong("id"),r.getObject("actor_user_id",UUID.class),r.getString("actor_email"),
                        r.getObject("target_user_id",UUID.class),r.getString("target_email"),r.getString("action"),
                        r.getTimestamp("created_at").toInstant()),limit,offset);
        return new Page<>(rows,total,offset,limit);
    }
    private static ApiException failure(int status,String code) { return new ApiException(status,code,code); }
}
