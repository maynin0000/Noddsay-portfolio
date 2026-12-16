package com.noddsay.backend.motion;

import java.math.BigDecimal;
import java.util.*;
import java.util.regex.Pattern;
import tools.jackson.databind.JsonNode;
import static com.noddsay.backend.game.GameSupport.object;

/** Read-only web projection. Never rewrites the PC evidence or its content hash. */
final class MotionCandidateReview {
    private MotionCandidateReview() {}
    private static final String[][] THRESHOLD_RULES = {
        {"searchGain", "탐색 날짜 성공률 개선"}, {"othersNoDrop", "다른 동작 성공 수 유지"},
        {"offNoIncrease", "요청 없는 인식 증가 제한"}, {"holdoutGain", "검증 날짜 성공률 개선"},
        {"rowing", "노 젓기 성능 유지"}
    };
    private static final String[][] ROWING_RULES = {
        {"holdoutGain", "검증 날짜 지시 인식 개선"}, {"holdoutNoDirDrop", "전진·후진 인식 유지"},
        {"holdoutOpposite", "반대 방향 판정 증가 제한"}, {"legacy", "기존 검증 성능 유지"},
        {"race", "경기 중 노 젓기 성능 유지"}
    };
    private static final Pattern VALUE = Pattern.compile(
        "^([+-]?(?:\\d+(?:\\.\\d+)?|\\.\\d+))\\s*(%p|%|초/분|회/분|초|회|ms|s)?(?:\\s*\\(\\d+/\\d+\\))?$");
    private record Measurement(BigDecimal value, String unit) {}

    static Map<String,Object> from(JsonNode payload, String id, String key) {
        var metrics = new ArrayList<Object>();
        for (var row : payload.path("table")) {
            String label = row.path(0).asText(), beforeText = row.path(1).asText(), afterText = row.path(2).asText();
            var before = measurement(beforeText, label); var after = measurement(afterText, label);
            boolean incompatible = before.value()!=null && after.value()!=null && !Objects.equals(before.unit(),after.unit());
            metrics.add(object("label",label,"before",incompatible?null:before.value(),"after",incompatible?null:after.value(),
                "unit",incompatible?null:before.unit()!=null?before.unit():after.unit(),
                "beforeText",beforeText,"afterText",afterText,"differenceText",row.path(3).asText()));
        }
        var definitions = payload.path("kind").asText().equals("rowingModel") ? ROWING_RULES : THRESHOLD_RULES;
        var rules = new ArrayList<Object>(); var known = new HashSet<String>();
        for (var definition : definitions) {
            known.add(definition[0]); JsonNode found = null; int count = 0;
            for (var rule : payload.path("rules")) if (rule.path("key").asText().equals(definition[0])) { found=rule; count++; }
            // Legacy incomplete/duplicate evidence must not be displayed as a pass or silently collapsed.
            rules.add(count==1 ? rule(found) : object("key",definition[0],"label",definition[1],"passed",null,
                "value",count==0?"미수집":"중복 규칙 — 원본 확인 필요"));
        }
        var additionalRules = new ArrayList<Object>();
        for (var rule : payload.path("rules")) if (!known.contains(rule.path("key").asText())) additionalRules.add(rule(rule));
        var failures = new ArrayList<Object>(); int index = 0;
        for (var failure : payload.path("failures")) {
            var parts = new ArrayList<String>();
            for (var field : new String[][]{{"game","경기"},{"date","날짜"},{"request","요청"},{"slot","자리"},
                    {"cond","조건"},{"value","측정값"},{"threshold","기준값"}}) {
                var value = failure.path(field[0]);
                if (value.isString() || value.isNumber()) parts.add(field[1]+" "+value.asText());
            }
            failures.add(object("id",id+":failure:"+index,"description",parts.isEmpty()?"요청 "+(index+1)+" · 세부정보 미수집":String.join(" · ",parts),
                "details",failure)); index++;
        }
        return object("title",payload.path("targetLabel").asText()+" · "+key,"metrics",metrics,
            "rules",rules,"additionalRules",additionalRules,"missedRequests",failures);
    }
    private static Map<String,Object> rule(JsonNode rule) {
        return object("key",rule.path("key").asText(),"label",rule.path("text").asText(),
            "passed",rule.path("ok").asBoolean(),"value",rule.path("value").asText());
    }
    private static Measurement measurement(String text, String label) {
        var matcher = VALUE.matcher(text.strip());
        if (!matcher.matches()) return new Measurement(null,null);
        String unit = matcher.group(2);
        if (unit==null && label.contains("분당 초")) unit="초/분";
        if (unit==null && label.contains("뒤집힘")) unit="회";
        return new Measurement(new BigDecimal(matcher.group(1)),unit);
    }
}
