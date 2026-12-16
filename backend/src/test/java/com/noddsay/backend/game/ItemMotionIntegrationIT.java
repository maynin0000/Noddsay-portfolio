package com.noddsay.backend.game;

import java.util.UUID;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.transaction.annotation.Transactional;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest
@Transactional
class ItemMotionIntegrationIT {
    @Autowired GameSupport g;
    @Autowired ItemMotionCatalog catalog;
    @Test void activeItemsExposeUseAndCounterRulesWithoutMotionFrames() {
        String item = "test-"+UUID.randomUUID(), motion = "motion-"+UUID.randomUUID();
        g.db.update("INSERT INTO noddsay.items(item_id,name,effect_type,target_type) VALUES (?,'방해','STUN','OPPONENT_TEAM')",item);
        g.db.update("INSERT INTO noddsay.motions(motion_id,motion_code,name,description) VALUES (?,?,'손 들기','양손을 든다')",motion,motion);
        g.db.update("INSERT INTO noddsay.item_motion_rules VALUES (?,?,'USE'),(?,?,'COUNTER')",item,motion,item,motion);
        assertThat(g.encode(catalog.items())).doesNotContain(item);
        g.db.update("UPDATE noddsay.items SET active=true WHERE item_id=?",item);
        var result = g.node(catalog.items()).get("items");
        var found = java.util.stream.StreamSupport.stream(result.spliterator(),false).filter(n -> n.get("itemId").asText().equals(item)).findFirst().orElseThrow();
        assertThat(found.get("durationMs").isNull()).isTrue();
        assertThat(found.get("motionRules").size()).isEqualTo(2);
        assertThat(g.encode(catalog.motions())).contains(motion).doesNotContain("landmarks", "cameraFrame");
    }
}
