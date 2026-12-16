package com.noddsay.backend.camera;

import com.noddsay.backend.game.GameSupport;
import java.time.OffsetDateTime;
import java.util.HashSet;
import java.util.Set;
import java.util.UUID;
import org.springframework.stereotype.Component;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.error;

/** Validates schema 1 without discarding extension fields. Metrics are computed by Unity. */
@Component
public class CameraSummary {
    public static final int MAX_BYTES = 16 * 1024;
    private final GameSupport g;
    public CameraSummary(GameSupport g) { this.g = g; }

    public JsonNode validate(UUID eventId, byte[] bytes) {
        if (bytes.length > MAX_BYTES) throw error(413, "PAYLOAD_TOO_LARGE");
        JsonNode n;
        try { n = g.json.readTree(bytes); }
        catch (RuntimeException e) { throw invalid(); }
        object(n);
        if (integer(n, "schema", 1, 1) != 1 || !eventId.toString().equals(text(n, "eventId"))) throw invalid();
        for (String field : new String[]{"clientVersion", "mapId", "mapVersion", "rulesVersion"}) text(n, field);
        try { OffsetDateTime.parse(text(n, "startedAt")); }
        catch (java.time.DateTimeException e) { throw invalid(); }
        long duration = integer(n, "durationMs", 0, 86_400_000);
        if (!Set.of("completed", "aborted").contains(text(n, "endReason"))) throw invalid();
        double seconds = duration / 1000.0;
        var camera = object(n.get("camera"));
        text(camera, "name");
        integer(camera, "width", 1, 16384); integer(camera, "height", 1, 16384);
        number(camera, "fps", 0, 1000);
        long frames = integer(camera, "frameCount", 0, Integer.MAX_VALUE);
        integer(camera, "cameraDownMs", 0, duration);
        var perf = object(n.get("perf"));
        number(perf, "inferMsAvg", 0, 86_400_000); number(perf, "gameFpsAvg", 0, 10000);
        var seats = array(n, "seats", 4, 4);
        var slots = new HashSet<Long>();
        for (var seat : seats) {
            object(seat);
            if (!slots.add(integer(seat, "slot", 1, 4))) throw invalid();
            long present = integer(seat, "presentFrames", 0, frames);
            if (frames == 0) requireNull(seat, "presentRatio");
            else if (Math.abs(number(seat, "presentRatio", 0, 1) - (double) present / frames) > 0.0001) throw invalid();
            integer(seat, "lostCount", 0, Integer.MAX_VALUE);
            var times = object(seat.get("rowSeconds"));
            double sum = 0;
            for (var state : new String[]{"forward", "backward", "none"}) sum += number(times, state, 0, seconds + 0.01);
            if (sum > seconds + 0.03) throw invalid();
            var entries = object(seat.get("rowEntries"));
            for (var state : new String[]{"forward", "backward", "none"}) integer(entries, state, 0, Integer.MAX_VALUE);
            long flips = integer(seat, "forwardToBackwardFlips", 0, Integer.MAX_VALUE);
            long sustained = integer(seat, "sustainedBackwardCount", 0, Integer.MAX_VALUE);
            if (flips + sustained > entries.get("backward").longValue()) throw invalid();
        }
        var targets = new HashSet<String>();
        for (var req : array(n, "requests", 0, 128)) {
            object(req);
            String motion = text(req, "motion"), target = text(req, "target");
            if (!Set.of("slot", "team").contains(target)) throw invalid();
            long targetId = integer(req, "targetId", 1, target.equals("slot") ? 4 : 2);
            if (!targets.add(motion + ":" + target + ":" + targetId)) throw invalid();
            long asked = integer(req, "asked", 0, 1_000_000);
            long success = integer(req, "recognized", 0, asked);
            long timeout = integer(req, "timedOut", 0, asked);
            long cancelled = integer(req, "cancelled", 0, asked);
            if (success + timeout + cancelled != asked) throw invalid();
            integer(req, "trackingLostTimeouts", 0, timeout);
            if (success == 0) { requireNull(req, "medianMs"); requireNull(req, "p90Ms"); }
            else if (number(req, "medianMs", 0, duration) > number(req, "p90Ms", 0, duration)) throw invalid();
        }
        var teams = new HashSet<Long>();
        for (var team : array(object(n.get("highlight")), "teams", 2, 2)) {
            object(team);
            if (!teams.add(integer(team, "team", 1, 2))) throw invalid();
            number(team, "clipSeconds", 0, seconds + 0.01);
            integer(team, "smileMoments", 0, Integer.MAX_VALUE);
            number(team, "smileSeconds", 0, seconds + 0.01);
            number(team, "peakSmileScore", 0, 2);
        }
        return n;
    }

    private static JsonNode object(JsonNode n) { if (n == null || !n.isObject()) throw invalid(); return n; }
    private static JsonNode array(JsonNode n, String k, int min, int max) {
        var v = n.get(k);
        if (v == null || !v.isArray() || v.size() < min || v.size() > max) throw invalid();
        return v;
    }
    private static String text(JsonNode n, String k) {
        var v = n.get(k);
        if (v == null || !v.isString() || v.asText().isBlank() || v.asText().length() > 128
                || v.asText().codePoints().anyMatch(Character::isISOControl)) throw invalid();
        return v.asText();
    }
    private static long integer(JsonNode n, String k, long min, long max) {
        var v = n.get(k);
        if (v == null || !v.isIntegralNumber() || !v.canConvertToLong()) throw invalid();
        long value = v.longValue();
        if (value < min || value > max) throw invalid();
        return value;
    }
    private static double number(JsonNode n, String k, double min, double max) {
        var v = n.get(k);
        if (v == null || !v.isNumber()) throw invalid();
        double value = v.doubleValue();
        if (!Double.isFinite(value) || value < min || value > max) throw invalid();
        return value;
    }
    private static void requireNull(JsonNode n, String k) { if (!n.has(k) || !n.get(k).isNull()) throw invalid(); }
    private static com.noddsay.backend.common.ApiException invalid() { return error(400, "INVALID_CAMERA_SUMMARY"); }
}
