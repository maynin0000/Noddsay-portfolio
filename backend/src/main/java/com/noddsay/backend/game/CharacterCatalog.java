package com.noddsay.backend.game;

import com.noddsay.backend.auth.AuthDtos.Principal;
import org.springframework.stereotype.Service;
import static com.noddsay.backend.game.GameSupport.*;

@Service
public class CharacterCatalog {
    private final GameSupport g;
    public CharacterCatalog(GameSupport g) { this.g = g; }
    public Object list(Principal principal) {
        return object("characters", g.db.query("""
            SELECT c.*, u.unlocked_at, a.name AS achievement_name, a.description AS achievement_description,
                a.metric_code, a.target_value, a.condition, a.active AS achievement_active
            FROM noddsay.characters c
            LEFT JOIN noddsay.user_characters u ON u.character_id=c.character_id AND u.user_id=?
            LEFT JOIN noddsay.achievements a ON a.achievement_id=c.unlock_achievement_id
            WHERE c.active ORDER BY c.character_id
            """, (r,i) -> object("characterId",r.getString("character_id"),"name",r.getString("name"),
                "assetKey",r.getString("asset_key"),"isDefault",r.getBoolean("is_default"),"active",true,
                "unlocked",r.getBoolean("is_default") || r.getTimestamp("unlocked_at") != null,
                "unlockedAt",r.getTimestamp("unlocked_at") == null ? null : r.getTimestamp("unlocked_at").toInstant(),
                "unlockAchievementId",r.getString("unlock_achievement_id"),
                "unlockCondition",r.getString("unlock_achievement_id") == null ? null : object(
                    "name",r.getString("achievement_name"),"description",r.getString("achievement_description"),
                    "metricCode",r.getString("metric_code"),"targetValue",r.getLong("target_value"),
                    "condition",g.parse(r.getString("condition")),"active",r.getBoolean("achievement_active"))),principal.userId()));
    }
}
