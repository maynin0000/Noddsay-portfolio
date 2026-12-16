# 팀명 · 카메라 진단 대시보드

S15P31A206-260(API) / 261(Unity 팀명) / 262(웹). 기존 `/dev-dashboard`와 개발자 권한을 그대로 사용한다.

## 저장 및 조회

- Unity가 경기 시작 시 `MatchSession.GetTeamName(0/1)`을 복사해 `teams[].teamName`에 저장한다. 같은 이름을 실시간 누적 스냅샷과 최종 결과에 사용하고, 경기 중 UI 이름을 바꿔도 해당 경기 기록은 바뀌지 않는다. 새 경기는 새 이름을 복사한다.
- 팀명은 선택 필드다. 생략/null은 미수집이며 계정 닉네임이나 다른 경기 이름으로 채우지 않는다. 유효한 이름은 앞뒤 공백·제어문자 없이 UTF-16 길이 1~12이다. 경기 중 변경 또는 final/live 이름 불일치는 409 `SESSION_METADATA_CHANGED`다.
- 기존 JSONB 본문에 저장하므로 새 DB 마이그레이션은 없다. SQL view `gameplay_team_results` 구조는 유지한다. 개발자 API의 `teamNames`와 CSV는 final→live 순서로 이름을 읽는다.
- 카메라 요약은 `(user_id,event_id)`가 정확히 일치할 때만 연결한다. 시각/맵 유사성으로 연결하지 않는다. 1.0.0처럼 별도 ID로 저장된 과거 요약은 미연결 상태로 남는다.
- 목록 행은 `cameraCollected`만 추가한다. 전체 요약은 상세 응답 `camera`에만 포함한다. 내부 집계용 `_camera`는 응답에 노출하지 않는다. DB에서도 현재 집계에 필요한 기본 필드만 투영한다.
- 실시간 플레이 통계는 기존처럼 3초마다 갱신한다. 카메라 요약은 경기 종료 후 업로드되므로 진행 중 인식률로 오해하지 않도록 구분한다.

## 집계 규칙

목록 최상위 `camera`는 현재 필터에 해당하는 **모든 페이지**를 집계한다(기존 상한 5,000경기). 누락 요약과 null 관측은 가중치에 포함하지 않는다.

| 필드 | 계산 |
| --- | --- |
| games | 연결된 카메라 요약 수 |
| motions | `(motion,target)`별 고유 경기 수 및 asked/recognized/timedOut/cancelled/trackingLostTimeouts 합; 동일 지표를 byVersion에도 제공 |
| successRate | recognized / (recognized + timedOut); 분모 0이면 null |
| listeningWindows | Eagle + team 요청 별도 합계. 대소문자 차이 허용. 카메라 동작 통계와 기존 상단/맵별 실시간 성공률에서 제외 |
| byVersion | clientVersion별 games, minutes; cameraFps/inferMs/gameFps는 durationMs 가중 평균; 끊김은 총 초 / 경기 수 |
| seats.presentRatio | 자리별 durationMs 가중 평균. presentMinutes는 null 아닌 값의 가중치(분) |
| seats.lostPerMin / flipsPerMin / sustainedBackwardPerMin | 해당 횟수 합 / 경기 시간 합(분) |
| seats.forwardShare / backwardShare / noneShare | 해당 판정 시간 합 / 경기 시간 합(초) |

알려진 동작 코드의 대소문자는 같은 종류로 합치고 퀴즈 조합은 유지한다. 알 수 없는 새 코드는 버리지 않는다. 요청 성공률은 영상 정답 대비 정확도가 아니며 뒤집힘은 오판 의심 지표다. 젓기 판정 시간 비율은 게임에 적용된 젓기 횟수와 다르며, 미관측 구간 때문에 세 비율의 합이 100%보다 작을 수 있다.

전체 반응 시간 medianMs/p90Ms는 null, latencySamples는 0이다. 경기별 중앙값을 평균하지 않는다. 상세/CSV에서 해당 경기의 medianMs/p90Ms는 확인할 수 있다. `shadow`, `near`, raw `latency` 집계는 카메라 담당의 확장 계약이 준비된 뒤 별도 작업한다. 기존 업로드가 보관하는 확장 필드는 변경하지 않는다.

## CSV

UTF-8 BOM CSV 9종 + `export.json`. 기존 열 순서를 유지하고 뒤에 다음 열을 추가한다.

| 파일 | 추가 내용 |
| --- | --- |
| games.csv | team1_name, team2_name, camera_collected |
| seats.csv / team_results.csv / collision_events.csv | team_name |
| motion_requests.csv | team_name, listening_window |
| item_events.csv | actor_team_name, target_team_name |
| camera.csv (신규) | 경기·자리별 duration_ms, camera_fps, infer_ms, game_fps, camera_down_ms, present_ratio, lost_count, forward_sec, backward_sec, none_sec, flips, sustained_backward, team_name |
| camera_requests.csv (신규) | 요청별 원본 횟수, 추적 소실 시간 초과, 해당 경기 median_ms/p90_ms, team_name, listening_window |

자동 대기 요청도 원본 CSV에는 남기며 `listening_window=true`로 표시한다. 카메라가 없는 경기는 `camera_collected=false`, 두 신규 파일에는 행이 없다. null/미수집 이름은 빈 칸이다. 기존 CSV 수식·따옴표 방어와 권한 검사, 일관된 DB 스냅샷을 유지한다.

## 반영 순서

사용자가 MR/PR을 검토·병합한다. API 260 → Unity 261 / 웹 262 순으로 반영한다. **새 Unity를 구 API에 먼저 연결하면 teamName 미지원으로 업로드가 거절될 수 있으므로 API부터 배포한다.** 새 DB migration이나 운영 계정 권한 변경은 없다. 새 팀명은 261이 포함된 Unity 빌드부터 수집하고 과거 이름은 복원하지 않는다. 현재 카메라 요약은 API·웹 변경만으로 조회 가능하다.

검증 결과는 `camera-dashboard-verification.md`를 참조한다. 운영 배포와 MR/PR 승인·병합은 이 작업에서 수행하지 않는다.
