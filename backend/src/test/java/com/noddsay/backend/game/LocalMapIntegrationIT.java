package com.noddsay.backend.game;

import java.util.UUID;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.transaction.annotation.Transactional;
import com.noddsay.backend.common.ApiException;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest
@Transactional
class LocalMapIntegrationIT {
    @Autowired GameSupport g;
    @Autowired LocalMapCatalog catalog;

    @Test void onlyActiveMapsExposeOrderedBranchingCheckpoints() {
        String id = "test-" + UUID.randomUUID();
        g.db.update("INSERT INTO noddsay.maps(map_id,map_version,name,scene_key,rules_version) VALUES (?,'1.0.0','테스트','TestScene','1.0.0')", id);
        assertThatThrownBy(() -> catalog.get(id)).isInstanceOf(ApiException.class);
        g.db.update("INSERT INTO noddsay.map_checkpoints(map_id,checkpoint_code,sequence,type,next_checkpoint_codes) VALUES (?,'START',0,'START','[\"LEFT\",\"FINISH\"]'),(?,'LEFT',1,'BRANCH','[\"FINISH\"]'),(?,'FINISH',2,'FINISH','[]')",id,id,id);
        g.db.update("UPDATE noddsay.maps SET active=true WHERE map_id=?",id);
        var map = g.node(catalog.get(id));
        assertThat(map.get("sceneKey").asText()).isEqualTo("TestScene");
        assertThat(map.at("/checkpoints/0/checkpointCode").asText()).isEqualTo("START");
        assertThat(map.at("/checkpoints/0/nextCheckpointCodes").size()).isEqualTo(2);
        assertThat(map.at("/checkpoints/2/nextCheckpointCodes").size()).isZero();
        g.db.update("UPDATE noddsay.map_checkpoints SET next_checkpoint_codes='[\"missing\"]' WHERE map_id=? AND checkpoint_code='LEFT'",id);
        assertThatThrownBy(() -> catalog.get(id)).isInstanceOf(ApiException.class).hasMessage("CONTENT_CONFIGURATION_INVALID");
    }
}
