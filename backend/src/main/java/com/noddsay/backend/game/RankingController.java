package com.noddsay.backend.game;

import jakarta.servlet.http.HttpServletRequest;
import org.springframework.web.bind.annotation.*;

@RestController
@RequestMapping("/api/v1/rankings")
public class RankingController {
    private final RankingService rankings;

    public RankingController(RankingService rankings) { this.rankings = rankings; }

    @GetMapping
    Object top(@RequestParam String mapId, @RequestParam(required = false) Integer limit, HttpServletRequest request) {
        rankings.admit(request.getRemoteAddr());
        return rankings.top(mapId, limit);
    }
}
