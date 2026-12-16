# 개발 분석용 경기 로그

S15P31A206-125 / 221 / 222. 업적 진행도와 별개로 원본을 보존한다. 클라이언트 보고값이며 경쟁 기록 검증용이 아니다.

Story 267부터 `inputMode=CAMERA` 로그의 팀명·완주 시간은 공개 [맵별 완주 랭킹](local4-api-contract.md#맵별-완주-랭킹-story-267)에도 표시된다. 계정·이메일·userId는 공개하지 않는다.

Story 279의 팀명 보정·개발 기록 제외는 공개 랭킹 조회에만 적용한다. 원본 경기 로그 및 개발자 대시보드·CSV는 변경하지 않으며, [랭킹 보정 규칙](../development/ranking-policy.md)에 따라 별도로 집계한다.

## 콘텐츠 등록

`V23__authored_game_content.sql`은 실제 `Stage01_River`, `Stage02_Desert`와 `GameRules.asset`에서 생성했다.
새 DB 및 기존 DB에 서버 시작 시 Flyway가 한 번 적용한다. 재시작으로 중복 삽입되지 않는다.
강은 START → 실제 체크포인트 1/2/3 → FINISH, 사막은 START → FINISH(실제 중간 체크포인트가 없음)다.
아이템은 wings(4초 비행), siren(3초 기절), lightning-arrow(5초 방어 창)이며 USE는 EAGLE,
번개 COUNTER는 HULA/SURPRISE/PATMAT/FUSION/TADA다. 날개 속도 등 자세한 값은 경기별 rules에 저장한다.

`python scripts/generate-game-content.py --check`로 원본/등록 파일의 차이를 검사한다.
이미 적용한 V23을 수정하지 않는다. 다음 콘텐츠 변경은 버전을 올리고 새 마이그레이션에서 maps/items와
`gameplay_content_versions`에 버전 정보를 추가한다. 과거 버전을 삭제하지 않아 오프라인 로그 재시도를 받는다.
Unity는 배포에 포함된 `Resources/gameplay-content.json`과 Stage/GameRules의 서버 ID를 사용한다.
게임을 진행하기 위해 원격 카탈로그 조회를 강제하지 않는다.

## 수집·전송

`PUT /api/v1/users/me/gameplay-logs/{eventId}` — Bearer 로그인 필요, JSON 최대 2 MiB, 계정별 신규 경기 분당 60건.
소유자는 토큰에서 결정한다. 본문 userId는 거부한다. 같은 계정+UUID+동일 내용은 200 duplicate,
같은 UUID의 다른 본문은 409 IDEMPOTENCY_CONFLICT. 여러 계정의 UUID 공간은 독립적이다.
본문 schema=1, mapId/mapName/mapVersion/rulesVersion/clientVersion, startedAt/endedAt(오프셋 포함),
inputMode(CAMERA/KEYBOARD/AUTOMATED_TEST), playDurationMs/pausedDurationMs, endReason,
winnerTeam(1/2 또는 null), teams(정확히 두 팀), rules(숫자 스냅샷), itemEvents, collisionEvents를 받는다.
종료 이유는 COMPLETED/GRACE_TIMEOUT/TIME_LIMIT/ABORTED/INTERRUPTED다.
팀에는 teamId, characterIds(두 슬롯, 직접 씬 실행 시 null 허용), completed, finishTimeMs, result(WIN/LOSS/DRAW/DNF)가 있다.
현재 게임의 정확한 동시 도착은 기존 규칙에 따라 1팀 승리다. 미완주는 finishTimeMs=null이다.

- 경기 시계는 `RaceSession.Elapsed`와 `FinishTime`을 사용한다. 결과 화면과 동일한 Time.time 기반이며 일시정지를 제외한다.
- pausedDurationMs는 실제 경과 시간과 게임 시계의 차이(일시정지 및 timeScale 영향)를 기록한다. 검증은 timeScale=1이다.
- 아이템 사용은 효과 적용·소비가 성공한 `Used` 이벤트만 기록한다. 방어는 원래 번개 USE ID에 연결한다.
- 한 노트북 로그인 계정 아래 두 팀·네 슬롯을 기록한다. 실명을 수집하거나 팀 공동 모션을 특정 개인에게 귀속하지 않는다.
- 경기 중 5초마다, 아이템/충돌 때 즉시 `.active` 스냅샷을 갱신한다. 정상 종료/중단은 `.json` 대기열로 바꾼다.
- 앱 재시작은 남은 active를 마지막 스냅샷 시점의 INTERRUPTED 경기로 복구한다. 종료 직전 최대 5초는 복구되지 않을 수 있다.
- 위치: `Application.persistentDataPath/gameplay-logs/<계정 UUID>/`. 로그인하지 않은 개발 플레이는 `local/`에만 저장하며 나중에 다른 계정에 귀속하지 않는다.
- 전송은 현재 로그인한 원래 계정의 파일만 처리한다. 실패는 디스크에 보존하고 재시도한다. 성공 영수증 확인 후 PC 사본을 지운다.
- 400/409/413/422 또는 깨진 JSON은 `.json.rejected`와 사유 파일로 보존하고 이후 경기 전송을 계속한다. 개발자가 원인을 수정한 뒤 `.rejected` 접미사를 제거해 재전송할 수 있다. 네트워크/서버 실패와 429는 자동 재시도한다.
- 서버의 원본 JSONB는 계정 삭제 전까지 유지한다. 계정 삭제 시 CASCADE 삭제한다. 자동 TTL은 두지 않는다.
- 카메라 영상·얼굴·토큰·이메일은 경기 로그에 넣지 않는다. 기존 카메라 진단 로그와 저장 범위가 다르다.

## 충돌 정의

`collisionEvents`에는 id, elapsedMs, teamId, category(OBSTACLE/TERRAIN), targetCode, targetName이 있다.
물리 충돌의 수평 접촉, 숙이지 않은 통나무 접촉, 악어에게 잡힘, 사막의 실제 경계 보정/장애물 충돌 판정에 연결한다.
강바닥에 떠 있거나 착지하는 수직 접촉, 아이템 상자 획득, 다른 팀 보트 접촉은 이 횟수에서 제외한다.
연속 콜라이더 접촉은 팀+대상별 하나의 충돌 구간으로 센다. 150ms 이상 접촉 판정이 없었다가 다시 닿으면 새 구간이다.
통나무/악어/상자·바위는 OBSTACLE, 강둑/벽/코스 경계는 TERRAIN이다. 알려지지 않은 일반 수평 지형 접촉은 TERRAIN이다.
물체 코드는 씬 내 계층·sibling index에서 생성한 안정적인 해시다. 구조를 바꾼 맵은 mapVersion도 올려야 한다.
복합 콜라이더는 통나무 컴포넌트 및 가까운 authored Chest/Rock/Boulder/Bank/Wall/Boundary 부모로 묶는다.
수치는 물리 엔진 OnCollisionStay 호출 횟수가 아니라 위 정의의 접촉 구간 수다.

## 조회와 CSV

PostgreSQL에서 `noddsay.gameplay_session_summary`, `gameplay_team_results`, `gameplay_item_timeline`,
`gameplay_collision_timeline`, `gameplay_rule_snapshots`를 조회한다. 개발자 DB 권한으로 사용하며 공개 다운로드 API는 없다.

```sql
SELECT * FROM noddsay.gameplay_session_summary ORDER BY received_at DESC LIMIT 50;
SELECT * FROM noddsay.gameplay_item_timeline WHERE event_id='<경기 UUID>' ORDER BY elapsed_ms;
SELECT * FROM noddsay.gameplay_collision_timeline WHERE event_id='<경기 UUID>' ORDER BY elapsed_ms;
```

```powershell
python -m pip install -r scripts/review/gameplay-requirements.txt
$env:PGHOST='127.0.0.1'
$env:PGPORT='5432'
$env:PGDATABASE='noddsay'
$env:PGUSER='조회 권한이 있는 DB 계정'
# PGPASSWORD는 로컬 보안 환경에서 설정한다. 명령줄·저장소에 비밀번호를 넣지 않는다.
python scripts/review/export-gameplay-csv.py --output ./Artifacts/gameplay-export
python scripts/review/export-gameplay-csv.py --output ./Artifacts/one-game --event-id '경기 UUID' --stats-mode ALL
```

리모트 DB는 기존 SSH 터널 등 승인된 개발자 접속 경로를 이용한다. 위 명령은 연결된 DB를 읽기 전용 트랜잭션으로 조회한다.
`--since 2026-11-06T00:00:00+09:00 --until 2026-11-07T00:00:00+09:00`로 시작 시각 구간을 제한한다.
원본은 모든 inputMode, 집계는 기본 CAMERA만 포함한다. 개발 검증은 --stats-mode AUTOMATED_TEST 또는 ALL로 명시한다.

| 파일 | 단위 |
| --- | --- |
| games.csv | 경기 1줄: 계정/맵/버전/시각/입력/종료/승자 |
| team_results.csv | 경기당 2줄: 캐릭터/완주/시간/승패/아이템 사용/방어 성공/장애물·지형 충돌 횟수 |
| item_events.csv | 실제 사용·방어 사건 1줄, related_use_id로 원래 사용에 연결 |
| collision_events.csv | 접촉 구간 1줄, 팀/대상/유형/발생 시점 |
| game_rules.csv | 경기·규칙 항목 1줄, 실제 적용 수치 스냅샷 |
| map_stats.csv | 맵·버전별 경기/팀 수, 팀 완주율, 완주 시간 평균/중앙값/p90, 팀당 충돌 평균 |
| item_stats.csv | 맵·버전·아이템별 사용 수/경기당 사용/사용한 팀 승률/방어 성공·실패 |
| collision_stats.csv | 맵·버전·대상별 충돌 수와 영향을 받은 팀-경기 수 |

모든 파일은 동일한 DB 스냅샷, UTF-8 BOM, RFC CSV 따옴표/쉼표 처리, ms, 시간대 포함 날짜를 사용한다.
Excel 수식으로 실행될 수 있는 문자열에는 작은따옴표를 붙인다. null은 빈 칸이다.
집계에서 미완주 시간은 평균/분위수에서 제외한다. 방어율은 성공/(성공+실패)이며 경기 종료로 미해결된 공격은 제외한다.
아이템 사용 팀 승률의 분모는 중복 사용 횟수가 아니라 그 아이템을 사용한 팀-경기 수다. 인과 효과를 뜻하지 않는다.
export.json에 필터/입력 모드/행 수/내보낸 시각을 함께 기록한다.

## 실제 Unity 검증 실행

`Noddsay.Editor.GameplayLogPlayReview.RunBatch`는 실제 Bootstrap/Frontend/맵을 Play 모드로 실행한다.
NODDSAY_REVIEW_API는 loopback만 허용하며, 로컬 검증 계정의 NODDSAY_REVIEW_EMAIL/PASSWORD와
NODDSAY_REVIEW_STAGE(Stage01_River 또는 Stage02_Desert)를 프로세스 환경으로 전달한다.
실제 입력 라우터·보트 이동·물리·아이템 효과·도착 판정을 거치며 로그 JSON을 직접 꾸며 업로드하지 않는다.
아이템 인벤토리와 임시 벽/바위는 재현 가능한 테스트 fixture이고 입력 모드는 AUTOMATED_TEST다.
`unity/Artifacts/Gameplay222/<맵>/`에 화면·전송 전 기대 JSON·검증 상태를 남긴다. 실제 카메라 4인 플레이 검증과 구분한다.

Unity 종료 후 같은 PG* 환경에서 `python scripts/review/verify-gameplay-review.py`를 실행하면
두 맵의 정상 종료/중단 기록을 DB 원본 JSON 및 CSV 8종과 대조한다. 결과는
`unity/Artifacts/Gameplay222/verified-csv/verification.json`과 경기 UUID별 폴더에 남는다.

응답 유실 검증은 별도 로컬 서버 `python scripts/review/gameplay-review-proxy.py`(127.0.0.1:18082)를 띄우고
NODDSAY_REVIEW_API=http://127.0.0.1:18082/api/v1, NODDSAY_REVIEW_MODE=RESILIENCE로 같은 Unity 진입점을 실행한다.
이 모드는 2초 일시정지 후 중단하며, 프록시는 DB에 이미 저장된 최초 영수증을 503으로 바꾼다.
디스크 보존→재전송→duplicate 영수증→파일 제거를 확인한다. 프록시는 로컬 18081 서버만 연결하고
토큰·요청 본문은 기록하지 않는다. 결과는 `unity/Artifacts/Gameplay222/Resilience/`에 남긴다.
# 실시간 개발자 대시보드

자리별 젓기·동작 요청과 웹 CSV는 [개발자 대시보드 안내](../development/developer-dashboard.md)를 참고한다. 기존 불변 경기 결과 API와 함께 같은 경기 ID로 연결한다.
