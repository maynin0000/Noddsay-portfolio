package com.noddsay.backend.motion;

import java.util.*;
import org.junit.jupiter.api.Test;
import tools.jackson.databind.JsonNode;
import tools.jackson.databind.json.JsonMapper;
import static com.noddsay.backend.game.GameSupport.object;
import static org.assertj.core.api.Assertions.*;

class MotionCandidateReviewTest {
    final JsonMapper json=new JsonMapper();
    JsonNode review(String kind,Object rules,Object table,Object failures) {
        var payload=json.valueToTree(object("kind",kind,"targetLabel","악어박수","rules",rules,"table",table,"failures",failures));
        return json.valueToTree(MotionCandidateReview.from(payload,"candidate-uuid","CrocDx=0.6"));
    }
    Object rule(String key,boolean ok) {return object("key",key,"ok",ok,"text",key+" 규칙","value","측정 결과");}

    @Test void sharedOpenApiAndWebFixtureMatchesServerProjection() throws Exception {
        try(var upload=getClass().getResourceAsStream("/motion-candidate-upload.json");
            var page=getClass().getResourceAsStream("/motion-candidate-web-page.json")) {
            var candidate=json.readTree(page).path("items").path(0);
            var actual=MotionCandidateReview.from(json.readTree(upload),candidate.path("id").asText(),candidate.path("candidateKey").asText());
            assertThat(json.readTree(json.writeValueAsString(actual))).isEqualTo(candidate.path("review"));
        }
    }

    @Test void normalizesBothFiveRuleSetsAndDoesNotInventMissingPasses() {
        for (var kind:List.of("threshold","rowingModel")) {
            var keys=kind.equals("threshold")?List.of("searchGain","othersNoDrop","offNoIncrease","holdoutGain","rowing"):
                List.of("holdoutGain","holdoutNoDirDrop","holdoutOpposite","legacy","race");
            var result=review(kind,keys.stream().map(k->rule(k,!k.equals("holdoutGain"))).toList(),List.of(),List.of());
            assertThat(result.path("rules").size()).isEqualTo(5);
            for(var r:result.path("rules"))assertThat(r.path("passed").asBoolean()).isEqualTo(!r.path("key").asText().equals("holdoutGain"));
        }
        var legacy=review("threshold",List.of(rule("gain",true),rule("searchGain",true),rule("searchGain",false)),List.of(),List.of());
        for(var r:legacy.path("rules"))assertThat(r.path("passed").isNull()).isTrue();
        assertThat(legacy.path("additionalRules").path(0).path("key").asText()).isEqualTo("gain");
    }
    @Test void keepsOriginalTextAndParsesOnlyUnambiguousValuesAndUnits() {
        var rows=List.of(List.of("성공률","50% (1/2)","75% (3/4)","+25%p"),
            List.of("노 젓기 시간","12초","10초","-2초"),List.of("켜짐(분당 초)","0.10","0.20","+0.10"),
            List.of("다른 동작","–","하락 없음","–"),List.of("알 수 없는 단위","10초","20%","?"),
            List.of("단위 미수집","10%","20","?"));
        var metrics=review("threshold",List.of(),rows,List.of()).path("metrics");
        assertThat(metrics.path(0).path("before").asDouble()).isEqualTo(50);
        assertThat(metrics.path(0).path("unit").asText()).isEqualTo("%");
        assertThat(metrics.path(0).path("beforeText").asText()).isEqualTo("50% (1/2)");
        assertThat(metrics.path(1).path("unit").asText()).isEqualTo("초");
        assertThat(metrics.path(2).path("unit").asText()).isEqualTo("초/분");
        for(int i=3;i<6;i++)assertThat(metrics.path(i).path("before").isNull()).isTrue();
        assertThat(metrics.path(3).path("afterText").asText()).isEqualTo("하락 없음");
    }
    @Test void failuresHaveDistinctStableIdsAndPreserveAllOriginalDetails() {
        var failures=List.of(object("game","67fadedd","date","2026-11-13","request",41,"slot",2,"cond","CrocDx","value",0.58,"threshold",0.5,"future",42),Map.of());
        var result=review("threshold",List.of(),List.of(),failures).path("missedRequests");
        assertThat(result.path(0).path("description").asText()).contains("경기 67fadedd","요청 41","자리 2","조건 CrocDx");
        assertThat(result.path(0).path("details").path("future").asInt()).isEqualTo(42);
        assertThat(result.path(1).path("description").asText()).contains("미수집");
        assertThat(result.path(0).path("id")).isNotEqualTo(result.path(1).path("id"));
        assertThat(result).isEqualTo(review("threshold",List.of(),List.of(),failures).path("missedRequests"));
    }
}
