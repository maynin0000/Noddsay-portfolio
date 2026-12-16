package com.noddsay.backend.game;
import java.net.URI;
import java.sql.Timestamp;
import java.util.*;
import org.springframework.web.bind.annotation.*;
import static com.noddsay.backend.game.GameSupport.*;
@RestController @RequestMapping("/api/v1/client-releases/latest")
public class ReleaseController {
    private final GameSupport g;
    public ReleaseController(GameSupport g) { this.g=g; }
    @GetMapping Object latest(@RequestParam String platform,@RequestParam String architecture) {
        if(!Set.of("WINDOWS","MACOS").contains(platform) || !Set.of("X64","ARM64").contains(architecture)) throw error(422,"VALIDATION_FAILED");
        var rows=g.db.queryForList("select * from noddsay.client_releases where platform=? and architecture=? and active and published_at<=? order by string_to_array(version,'.')::numeric[] desc,published_at desc limit 1",platform,architecture,Timestamp.from(g.now()));
        if(rows.isEmpty()) throw error(404,"RELEASE_NOT_FOUND");var r=rows.getFirst();
        try { var uri=URI.create(r.get("download_url").toString());if(!"https".equals(uri.getScheme()) || uri.getHost()==null || uri.getUserInfo()!=null || uri.getFragment()!=null) throw new IllegalArgumentException(); }
        catch(IllegalArgumentException failure) { throw error(503,"SERVICE_UNAVAILABLE"); }
        return object("platform",platform,"architecture",architecture,"version",r.get("version"),"downloadUrl",r.get("download_url"),"sha256",r.get("sha256"),"sizeBytes",r.get("size_bytes"),"publishedAt",((Timestamp)r.get("published_at")).toInstant());
    }
}
