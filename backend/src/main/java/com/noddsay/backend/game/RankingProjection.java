package com.noddsay.backend.game;

import java.util.UUID;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Component;

/**
 * Maintains noddsay.ranking_best_records, the read model behind the public ranking.
 * Both operations recompute from gameplay_logs, so repeating them is harmless.
 */
@Component
public class RankingProjection {
    private final JdbcTemplate db;

    public RankingProjection(JdbcTemplate db) { this.db = db; }

    /** Recomputes one account's best runs on one map. Must run inside a transaction. */
    public void refresh(UUID userId, String mapId) {
        db.queryForList("SELECT noddsay.refresh_ranking_best(?, ?)", userId, mapId);
    }

    /** Recomputes every account and map in one transaction; returns the number of ranking rows. */
    public long rebuildAll() {
        return db.queryForObject("SELECT noddsay.rebuild_ranking_best()", Long.class);
    }
}
