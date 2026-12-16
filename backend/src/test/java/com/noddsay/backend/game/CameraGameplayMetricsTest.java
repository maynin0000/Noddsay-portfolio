package com.noddsay.backend.game;

import java.util.*;
import org.junit.jupiter.api.Test;
import tools.jackson.databind.json.JsonMapper;
import tools.jackson.databind.node.ObjectNode;
import static org.assertj.core.api.Assertions.*;
import static com.noddsay.backend.game.GameSupport.object;

class CameraGameplayMetricsTest {
    final JsonMapper json=new JsonMapper();
    ObjectNode summary(int seconds,int fps,Double present) {
        return (ObjectNode)json.valueToTree(object("clientVersion","test","durationMs",seconds*1000,
                "camera",object("fps",fps,"cameraDownMs",1000),"perf",object("inferMsAvg",fps,"gameFpsAvg",fps),
                "seats",List.of(object("slot",1,"presentRatio",present,"lostCount",2,"rowSeconds",object("forward",seconds/2.,"backward",0,"none",seconds/4.),"forwardToBackwardFlips",1,"sustainedBackwardCount",0)),
                "requests",List.of(object("motion","BOW","target","slot","targetId",1,"asked",5,"recognized",2,"timedOut",1,"cancelled",2,"trackingLostTimeouts",1,"medianMs",1000,"p90Ms",5000),
                        object("motion","Bow","target","slot","targetId",2,"asked",2,"recognized",1,"timedOut",0,"cancelled",1,"trackingLostTimeouts",0,"medianMs",2000,"p90Ms",2000),
                        object("motion","Eagle","target","team","targetId",1,"asked",100,"recognized",1,"timedOut",99,"cancelled",0))));
    }
    @Test void weightedMeansDistinctGamesAndListeningWindows() {
        var result=json.valueToTree(CameraGameplayMetrics.aggregate(List.of(summary(60,20,1.),summary(180,40,null))));
        var health=result.path("byVersion").get(0);var motion=result.path("motions").get(0);var seat=result.path("seats").get(0);
        assertThat(health.path("cameraFps").asDouble()).isEqualTo(35);
        assertThat(health.path("minutes").asDouble()).isEqualTo(4);
        assertThat(motion.path("motion").asText()).isEqualTo("Bow");
        assertThat(motion.path("games").asInt()).isEqualTo(2); // two slots do not count as two games
        assertThat(motion.path("asked").asInt()).isEqualTo(14);
        assertThat(motion.path("successRate").asDouble()).isEqualTo(.75);
        assertThat(motion.path("medianMs").isNull()).isTrue(); // never average the per-game medians
        assertThat(result.path("listeningWindows").path("asked").asInt()).isEqualTo(200);
        assertThat(seat.path("presentRatio").asDouble()).isEqualTo(1);
        assertThat(seat.path("presentMinutes").asDouble()).isEqualTo(1);
        assertThat(seat.path("lostPerMin").asDouble()).isEqualTo(1);
        assertThat(seat.path("forwardShare").asDouble()).isEqualTo(.5);
        assertThat(seat.path("noneShare").asDouble()).isEqualTo(.25);
    }
    @Test void zeroDurationAndAbsentSummaryDoNotCreateMeasurements() {
        var zero=summary(0,0,null);zero.putArray("requests");
        var result=json.valueToTree(CameraGameplayMetrics.aggregate(List.of(zero)));
        assertThat(result.path("byVersion").get(0).path("cameraFps").isNull()).isTrue();
        assertThat(result.path("seats").get(0).path("forwardShare").isNull()).isTrue();
        assertThat(result.path("listeningWindows").path("successRate").isNull()).isTrue();
        assertThat(json.valueToTree(CameraGameplayMetrics.aggregate(List.of())).path("seats").size()).isZero();
    }
}
