package com.noddsay.backend.game;

import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;
import static com.noddsay.backend.game.GameSupport.*;

@Service
public class ItemMotionCatalog {
    private final GameSupport g;
    public ItemMotionCatalog(GameSupport g) { this.g = g; }

    @Transactional(readOnly = true, isolation = org.springframework.transaction.annotation.Isolation.REPEATABLE_READ)
    public Object items() {
        return object("items", g.db.query("SELECT * FROM noddsay.items WHERE active ORDER BY item_id", (r,i) -> object(
            "itemId",r.getString("item_id"),"name",r.getString("name"),"effectType",r.getString("effect_type"),
            "targetType",r.getString("target_type"),"durationMs",r.getObject("duration_ms"),"active",true,
            "motionRules",g.db.query("""
                SELECT r.motion_id,m.motion_code,r.purpose FROM noddsay.item_motion_rules r
                JOIN noddsay.motions m USING (motion_id) WHERE r.item_id=? ORDER BY r.purpose,r.motion_id
                """, (rule,n) -> object("motionId",rule.getString("motion_id"),"motionCode",rule.getString("motion_code"),
                    "purpose",rule.getString("purpose")),r.getString("item_id")))));
    }

    public Object motions() {
        return object("motions",g.db.query("SELECT * FROM noddsay.motions ORDER BY motion_id",(r,i) -> object(
            "motionId",r.getString("motion_id"),"motionCode",r.getString("motion_code"),
            "name",r.getString("name"),"description",r.getString("description"))));
    }
}
