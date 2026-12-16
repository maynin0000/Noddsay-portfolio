package com.noddsay.backend.game;

import java.util.Objects;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.error;

/** Optional snapshots of the names entered for this race, never account display names. */
final class GameplayTeamNames {
    private GameplayTeamNames() {}

    static String validate(JsonNode team) {
        var n = team.get("teamName");
        if (n == null || n.isNull()) return null; // Older clients remain valid.
        if (!n.isString()) throw error(422, "VALIDATION_FAILED");
        String value = n.asText();
        if (value.isBlank() || value.length() > 12 || !value.equals(value.strip())
                || value.codePoints().anyMatch(c -> Character.isISOControl(c) || c >= 0xD800 && c <= 0xDFFF))
            throw error(422, "VALIDATION_FAILED");
        return value;
    }

    static String name(JsonNode body, int id) {
        if (body == null) return null;
        for (var team : body.path("teams")) if (team.path("teamId").asInt() == id) {
            var n = team.get("teamName");
            return n != null && n.isString() ? n.asText() : null;
        }
        return null;
    }

    static void unchanged(JsonNode previous, JsonNode next, boolean allowLegacy) {
        for (int id = 1; id <= 2; id++) {
            String before = name(previous, id), after = name(next, id);
            if (allowLegacy && (before == null || after == null)) continue;
            if (!Objects.equals(before, after)) throw error(409, "SESSION_METADATA_CHANGED");
        }
    }
}
