package com.noddsay.backend.game;

import java.util.UUID;
import com.noddsay.backend.auth.AuthDtos.Principal;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.transaction.annotation.Transactional;
import static org.assertj.core.api.Assertions.*;

@SpringBootTest
@Transactional
class CharacterCatalogIntegrationIT {
    @Autowired GameSupport g;
    @Autowired CharacterCatalog catalog;
    @Test void unlocksAreScopedToAccountAndInactiveCharactersStayHidden() {
        UUID owner = UUID.randomUUID(), other = UUID.randomUUID();
        g.db.update("INSERT INTO noddsay.accounts(user_id,email,display_name) VALUES (?,?,'테스트')",owner,owner+"@example.com");
        String id = "locked-"+UUID.randomUUID();
        g.db.update("INSERT INTO noddsay.characters(character_id,name,asset_key,active) VALUES (?,'해금 캐릭터',?,true)",id,id);
        g.db.update("INSERT INTO noddsay.user_characters(user_id,character_id,unlock_source) VALUES (?,?,'ADMIN')",owner,id);
        var mine = g.node(catalog.list(new Principal(owner,null))).get("characters");
        var theirs = g.node(catalog.list(new Principal(other,null))).get("characters");
        assertThat(mine.findValues("unlocked").stream().filter(v -> v.asBoolean()).count())
            .isEqualTo(theirs.findValues("unlocked").stream().filter(v -> v.asBoolean()).count()+1);
        g.db.update("UPDATE noddsay.characters SET active=false WHERE character_id=?",id);
        assertThat(g.encode(catalog.list(new Principal(owner,null)))).doesNotContain(id);
    }
}
