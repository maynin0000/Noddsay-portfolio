package com.noddsay.backend.game;

import java.util.*;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.object;

/** Aggregates measured summaries only; missing observations never become zero samples. */
final class CameraGameplayMetrics {
    private CameraGameplayMetrics() {}

    static String motion(String value) {
        return String.join("|", Arrays.stream(value.split("\\|", -1)).map(part -> switch (part.toLowerCase(Locale.ROOT)) {
            case "bow" -> "Bow"; case "eagle" -> "Eagle"; case "escapex" -> "EscapeX";
            case "crocclap" -> "CrocClap"; case "circleo" -> "CircleO";
            case "dodgeleft" -> "DodgeLeft"; case "dodgeright" -> "DodgeRight";
            case "peek" -> "Peek"; case "hula" -> "Hula"; case "surprise" -> "Surprise";
            case "patmat" -> "Patmat"; case "fusion" -> "Fusion"; case "tada" -> "Tada";
            default -> part;
        }).toList());
    }

    static boolean listening(JsonNode request) {
        return "Eagle".equals(motion(request.path("motion").asText())) && "team".equals(request.path("target").asText());
    }

    static Map<String,Object> aggregate(List<JsonNode> summaries) {
        var versions = new TreeMap<String, Health>();
        var motions = new TreeMap<String, Motion>();
        var listening = new Counts();
        var seats = new TreeMap<Integer, Seat>();
        for (JsonNode summary : summaries) {
            String version = summary.path("clientVersion").asText();
            double seconds = summary.path("durationMs").asDouble() / 1000.0;
            versions.computeIfAbsent(version, Health::new).add(summary, seconds);
            for (var seat : summary.path("seats")) seats.computeIfAbsent(seat.path("slot").asInt(), Seat::new).add(seat, seconds);
            var seen = new HashSet<String>();
            boolean heard = false;
            for (var request : summary.path("requests")) {
                if (listening(request)) { listening.add(request); heard = true; continue; }
                String name = motion(request.path("motion").asText()), target = request.path("target").asText();
                String key = name + ":" + target;
                var m = motions.computeIfAbsent(key, k -> new Motion(name, target));
                m.counts.add(request);
                var byVersion = m.versions.computeIfAbsent(version, k -> new Counts());
                byVersion.add(request);
                if (seen.add(key)) { m.counts.games++; byVersion.games++; }
            }
            if (heard) listening.games++;
        }
        return object("games", summaries.size(), "motions", motions.values().stream().map(Motion::view).toList(),
                "byVersion", versions.values().stream().map(Health::view).toList(),
                "seats", seats.values().stream().map(Seat::view).toList(), "listeningWindows", listening.view());
    }

    static class Counts {
        long games, asked, recognized, timedOut, cancelled, trackingLostTimeouts;
        void add(JsonNode r) {
            asked += r.path("asked").asLong(); recognized += r.path("recognized").asLong();
            timedOut += r.path("timedOut").asLong(); cancelled += r.path("cancelled").asLong();
            trackingLostTimeouts += r.path("trackingLostTimeouts").asLong();
        }
        Map<String,Object> view() {
            return object("games", games, "asked", asked, "recognized", recognized, "timedOut", timedOut,
                    "cancelled", cancelled, "trackingLostTimeouts", trackingLostTimeouts,
                    "successRate", ratio(recognized, recognized + timedOut));
        }
    }
    private static final class Motion {
        final String motion, target;
        final Counts counts = new Counts();
        final Map<String, Counts> versions = new TreeMap<>();
        Motion(String motion, String target) { this.motion = motion; this.target = target; }
        Map<String,Object> view() {
            var v = counts.view(); v.put("motion", motion); v.put("target", target);
            // Per-race quantiles are not mergeable. Raw latency is an explicitly deferred client contract.
            v.put("medianMs", null); v.put("p90Ms", null); v.put("latencySamples", 0);
            v.put("byVersion", versions.entrySet().stream().map(e -> {var row=e.getValue().view();row.put("clientVersion",e.getKey());return row;}).toList());
            return v;
        }
    }
    private static final class Weighted {
        double total, weight;
        void add(JsonNode value, double seconds) {
            if (seconds > 0 && value != null && value.isNumber() && Double.isFinite(value.asDouble())) {
                total += value.asDouble() * seconds; weight += seconds;
            }
        }
        Double value() { return ratio(total, weight); }
    }
    private static final class Health {
        final String version;
        long games; double seconds, down;
        final Weighted fps = new Weighted(), infer = new Weighted(), game = new Weighted();
        Health(String version) { this.version = version; }
        void add(JsonNode s, double duration) {
            games++; seconds += duration; down += s.path("camera").path("cameraDownMs").asDouble() / 1000;
            fps.add(s.path("camera").get("fps"), duration);
            infer.add(s.path("perf").get("inferMsAvg"), duration);
            game.add(s.path("perf").get("gameFpsAvg"), duration);
        }
        Map<String,Object> view() { return object("clientVersion",version,"games",games,"minutes",seconds/60,
                "cameraFps",fps.value(),"inferMs",infer.value(),"gameFps",game.value(),"cameraDownSecPerGame",ratio(down,games)); }
    }
    private static final class Seat {
        final int slot; long games, lost, flips, sustained;
        double seconds, forward, backward, none;
        final Weighted present = new Weighted();
        Seat(int slot) { this.slot = slot; }
        void add(JsonNode s, double duration) {
            games++; seconds += duration; present.add(s.get("presentRatio"),duration);
            lost += s.path("lostCount").asLong(); flips += s.path("forwardToBackwardFlips").asLong();
            sustained += s.path("sustainedBackwardCount").asLong();
            forward += s.path("rowSeconds").path("forward").asDouble();
            backward += s.path("rowSeconds").path("backward").asDouble();
            none += s.path("rowSeconds").path("none").asDouble();
        }
        Map<String,Object> view() { return object("slot",slot,"games",games,"minutes",seconds/60,"presentRatio",present.value(),
                "presentMinutes",present.weight/60,"lostPerMin",ratio(lost*60,seconds),"forwardShare",ratio(forward,seconds),
                "backwardShare",ratio(backward,seconds),"noneShare",ratio(none,seconds),"flipsPerMin",ratio(flips*60,seconds),
                "sustainedBackwardPerMin",ratio(sustained*60,seconds)); }
    }
    private static Double ratio(double numerator, double denominator) { return denominator > 0 ? numerator / denominator : null; }
}
