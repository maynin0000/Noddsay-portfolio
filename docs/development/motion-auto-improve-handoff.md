# 모션 인식 자동 개선 — 백엔드 · 웹 · 게임 인수인계

[설계](motion-auto-improve-plan.md)의 1차(PC 혼자 도는 부분)는 끝났다: 재생 벤치 배치 실행, 후보 만들기 · 채택 규칙, **PC의 승인 파일**, MR 만들기, 밤 작업.
2차는 승인 위치를 PC 파일에서 개발자 대시보드로 옮기고, 노 젓기 정답(튜토리얼 지시)을 모으는 것이다. 이 문서는 각 담당에게 필요한 것 · API 계약 초안 · 완료 기준을 적는다.
초안이므로 이름 · 경로 · 인증 방식은 각 담당이 바꿔도 된다. 바꾸면 이 문서와 `docs/api/openapi.yaml`을 같이 고친다.

> **2026-11-16 현황**: 백엔드는 이 초안을 다듬어 [motion-improve-api.md](motion-improve-api.md)(V29, PC 4 · 웹 2, revision · MR 예약)로 develop에 구현했고,
> PC(`ai/motion-improve`)는 그 계약에 맞춰 연결했다(`config.json` `server.url`). 웹은 PR #22. 게임 튜토리얼 로그는 S15P31A206-284 브랜치.
> 남은 것: 운영 배포(V28 → V29 순서) · 서버와 PC에 같은 `MOTION_IMPROVE_PC_TOKEN` · 284 MR. **아래 1 · 2의 초안보다 motion-improve-api.md가 기준이다.**

## 전체 흐름(2차)

```
[팀 PC 밤 작업]                         [서버]                          [웹 /dev-dashboard]
 1. 승인 목록 조회 ───────────────────▶ GET  …/pc/candidates?status=approved
    승인된 후보 → 브랜치 + GitLab MR
    MR 링크 기록 ───────────────────▶ POST …/pc/candidates/{key}/mr
 2. 새 로그 받기 · 리포트
 3. 기준 벤치 → 후보 → 후보 벤치
 4. 채택 규칙 통과 후보 올리기 ─────▶ PUT  …/pc/candidates/{key}   ──▶ 후보 카드(대기)
                                                                      사람이 [승인] / [거절(사유)]
                                        POST …/developer/…/decision ◀──
```

- 서버는 **상태만** 저장한다(대기 · 승인 · 거절 · MR 생성됨 + MR 링크). GitLab을 부르지 않고 GitLab 토큰도 두지 않는다.
- 지금(1차) PC는 같은 내용을 `Logs/motion-improve/approvals.json`에 쓴다. 아래 JSON 모양은 이 파일의 후보 하나와 같게 맞췄다(PC 쪽은 저장 위치만 바꾸면 됨).

## 1. 백엔드(S15P31A206 `backend/`)

### 요청 사항

1. 마이그레이션 `V28__motion_improve_candidates.sql`(지금 마지막은 V27)
2. PC용 API 3개 + 개발자 웹용 API 2개(아래)
3. `docs/api/openapi.yaml`에 경로 · 스키마 추가, `scripts/validate-api-contract.py` 통과
4. 서버 `.env`에 PC 인증 값(아래 '인증') 추가 방법을 `docs/development/server-guide.md`에 적기

### 테이블 초안

```sql
CREATE TABLE noddsay.motion_improve_candidates (
    id              uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    candidate_key   text NOT NULL UNIQUE,           -- 'CrocDx=0.6' (조건=후보 값). 같은 값은 한 행
    target          text NOT NULL,                  -- 요청 코드, 여러 개면 '+': 'CrocClap', 'DodgeLeft+DodgeRight'
    changes         jsonb NOT NULL,                 -- {"CrocDx": 0.6}
    current_values  jsonb NOT NULL,                 -- {"CrocDx": 0.5}
    status          text NOT NULL CHECK (status IN ('pending','approved','rejected','mr_created')),
    reason          text NOT NULL DEFAULT '',       -- 거절 사유(거절 때 필수)
    run_id          text NOT NULL,                  -- PC 실행 이름 '20261114-231409'
    judge_version   text NOT NULL,                  -- 판정 코드 · 모델 해시(벤치가 냄)
    metrics         jsonb NOT NULL,                 -- 전후 수치표 · 채택 규칙 결과(아래 예시), 64KiB 이하
    failures        jsonb NOT NULL DEFAULT '[]',    -- 놓친 요청 목록(경기 · 날짜 · 요청 · 자리 · 조건 · 값)
    proposed_at     timestamptz NOT NULL,
    updated_at      timestamptz NOT NULL,
    decided_at      timestamptz,
    decided_by      uuid REFERENCES noddsay.accounts(user_id) ON DELETE SET NULL,
    mr_url          text, mr_iid integer, mr_branch text, mr_created_at timestamptz
);
CREATE INDEX ON noddsay.motion_improve_candidates (status, updated_at DESC);
```

### 상태 규칙

| 지금 | 할 수 있는 것 | 누가 |
| --- | --- | --- |
| (없음) | 올리기 → 대기 | PC |
| 대기 | 다시 올리기(수치만 새로), 승인, 거절(사유 필수) | PC / 개발자 |
| 승인 | MR 기록 → MR 생성됨, 거절(MR 전이면) | PC / 개발자 |
| 거절 | 바꿀 수 없음. PC가 같은 키를 다시 올리면 409 `REJECTED` | – |
| MR 생성됨 | 바꿀 수 없음 | – |

PC는 거절된 값과 **같거나 더 많이 바꾼 값**을 다시 제안하지 않는다(PC가 판단). 서버는 같은 키만 막으면 된다.

### API 초안

PC용(아래 '인증'의 기계 토큰, 웹 세션 아님):

| 메서드 · 경로 | 본문 / 응답 |
| --- | --- |
| `PUT /api/v1/motion-improve/pc/candidates/{candidateKey}` | 본문 = 아래 후보 JSON(`status` 무시, 서버가 정함). 200 + 저장된 후보. 거절 · MR 생성됨이면 409 |
| `GET /api/v1/motion-improve/pc/candidates?status=approved` | 승인됐고 MR이 없는 후보 목록 |
| `POST /api/v1/motion-improve/pc/candidates/{candidateKey}/mr` | `{"url","iid","branch"}` → 상태 MR 생성됨. 승인 상태가 아니면 409 |

개발자 웹용(기존 웹 세션 + `DeveloperAccessService.requireDeveloper`, 일반 계정 403):

| 메서드 · 경로 | 본문 / 응답 |
| --- | --- |
| `GET /api/v1/web/developer/motion-improve/candidates?status=&page=` | 최신순 목록(기본: 대기 먼저). `Cache-Control: no-store` |
| `POST /api/v1/web/developer/motion-improve/candidates/{id}/decision` | `{"decision":"approve"}` 또는 `{"decision":"reject","reason":"…"}`. 결정한 사람 = 세션 계정 |

`candidateKey`에는 `=` · `.` · `-`가 들어간다(경로 조각에 그대로 써도 됨). 웹은 `id`(uuid)를 쓴다.

후보 JSON(PC가 올리는 것, `approvals.json`의 후보 하나와 같은 모양):

```json
{
  "id": "CrocDx=0.6",
  "target": "CrocClap",
  "targetLabel": "악어박수",
  "changes": {"CrocDx": 0.6},
  "current": {"CrocDx": 0.5},
  "run": "runs/20261114-231409",
  "judgeVersion": "c8452beb2f25",
  "summary": {
    "searchGainPp": 4.8, "holdoutGainPp": 7.0, "offDeltaPerMin": 0.26,
    "search":  {"dates": ["2026-11-11"], "base": [25, 51], "cand": [28, 52], "gainPp": 4.8},
    "holdout": {"dates": ["2026-11-12", "2026-11-13"], "base": [24, 31], "cand": [27, 32], "gainPp": 7.0}
  },
  "rules": [
    {"key": "searchGain", "ok": false, "text": "탐색 날짜 악어박수 성공률 +5%p 이상 (요청 10개 이상)", "value": "49.0% (25/51) → 53.8% (28/52), +4.8%p"}
  ],
  "table": [["악어박수 성공률 — 탐색 날짜(11-11)", "49.0% (25/51)", "53.8% (28/52)", "+4.8%p"]],
  "failures": [{"game": "b758b58f", "date": "2026-11-11", "request": 41, "slot": 1, "cond": "CrocDx", "value": 0.58, "threshold": 0.5}]
}
```

(서버 칼럼으로는 `id` → `candidate_key`, `current` → `current_values`, `summary` · `rules` · `table` → `metrics`. `rules` · `table` · `failures`는 PC가 올릴 때 붙인다 — 지금 `approvals.json`에는 `summary`까지만 있고 나머지는 같은 실행의 `result.json`에 있다.)

### 인증(초안)

PC 밤 작업은 웹 로그인을 할 수 없어 기계 토큰을 쓴다: 서버 환경 변수 `MOTION_IMPROVE_PC_TOKEN`, PC는 헤더 `X-Motion-Improve-Token`(PC 환경 변수, 저장소에 두지 않음). 서버는 고정 시간 비교, 값이 비어 있으면 PC API 전체 503. 기존 개발자 계정 토큰을 쓰는 방식이 더 맞으면 바꿔도 된다(PC 스크립트만 맞추면 됨).

### 완료 기준

- 빈 DB · 지금 운영 DB 복사본 모두에서 V28이 적용된다(다른 테이블 · 권한을 건드리지 않음)
- 상태 규칙 표대로만 바뀐다: 거절 · MR 생성됨은 PC가 덮어쓰지 못하고(409), 사유 없는 거절은 400
- 일반 계정은 웹 API 403, 토큰 없는 PC 호출은 401, 응답은 `no-store`, 본문 64KiB 넘으면 413
- `openapi.yaml` 갱신, `python scripts/validate-api-contract.py` 통과, 컨트롤러 · 서비스 테스트 통과

## 2. 웹(`noddsaywebpage` `/dev-dashboard`)

### 요청 사항

`/dev-dashboard`에 **인식 개선 후보** 탭(또는 구역). 개발자만 보인다(기존 대시보드와 같은 권한).

후보 카드 하나에:

- 제목: 대상 동작 + 바뀌는 기준 — 예) "악어박수 · 두 손 좌우 차이 0.5 → 0.6"
- 상태 배지: 대기 · 승인 · 거절(사유) · MR 생성됨(MR 링크, 새 창)
- **전후 수치표**: `table`(항목 | 지금 기준 | 후보 | 차이). 차이는 좋아짐 · 나빠짐 색으로
- **채택 규칙** 5줄: ✅ / ❌ + 값(`rules`)
- 탐색 날짜 · 검증 날짜, 판정기 버전, 실행 이름
- 놓친 요청 목록(`failures`, 접어 두기): 경기 · 날짜 · 자리 · 조건 · 값. 관절 재생 보기는 나중(지금은 목록만)
- 버튼: [승인], [거절] → 사유 입력 필수. 결정 뒤 누가 언제 했는지 표시

PC 화면 문구로 쓸 설명(카드 위 한 줄): "운영 경기 관절 로그를 지금 기준 / 후보 기준으로 다시 채점했어요. 성공률은 게임 요청 성공률이라 영상 정답 대비 정확도는 아니에요. 승인하면 다음 밤 작업이 MR을 올려요(자동 배포 없음)."

### 완료 기준

- 일반 계정 · 비로그인은 탭이 안 보이고 API도 403
- 승인 · 거절이 바로 반영되고, 거절은 사유 없이 못 누름, 결정된 카드는 버튼이 없음
- MR 생성됨 카드에서 MR 링크가 열림
- 휴대폰 폭에서 표가 가로로 스크롤되고 화면 밖으로 넘치지 않음
- 기존 대시보드 목록 · CSV 내보내기 그대로

## 3. 게임(Unity) — 튜토리얼 노 젓기 지시 + 카메라 로그 새 줄

노 젓기 모델을 다시 학습하려면 "이때 앞으로(뒤로) 저었다"는 정답이 필요하다. 게임이 지시한 구간을 정답으로 쓴다. **게임 흐름이 바뀌므로 기획 확인 후** 진행한다.

PC 쪽은 다 돼 있다(2026-11-15): 아래 줄이 들어간 로그가 서버에 올라오면 밤 작업이 지시 구간을 게임 판정 그대로 채점하고, 모델을 다시 학습 · 비교해 승인 대기에 올린다.
그래서 **줄 형식을 아래와 똑같이** 맞춰 주면 된다(읽는 곳: `CameraLogReplay` RREQ · RREQEND, `CameraReplayBench.RowingWindows`).

### 요청 사항

1. 튜토리얼(`NodleihiFlow.Stage.cs`의 튜토리얼 단계)에 노 젓기 지시 두 단계: "앞으로 3번 저어 보세요" → "뒤로 3번 저어 보세요"
   - 단계마다 끝나는 조건(3번 인식 또는 시간 다 됨, 예: 8초)과 건너뛰기는 기획이 정한다
2. 지시하는 동안 카메라 로그에 관절 줄(`P` · `J`)이 남아야 한다. 지금 카메라 로그는 경기(출발 뒤) 기준이라 튜토리얼 전용 로그를 같은 방식으로 따로 올린다(아래 '올리는 방식')
3. 새 줄 두 개(`docs/api/camera-logs.md`의 줄 표에 추가, 쓰는 곳은 `CameraLogFormat` · `CameraMotionLog`):

| 줄 | 칸 | 뜻 |
| --- | --- | --- |
| `RREQ` | `자리,방향,창ms` | 노 젓기 지시 시작. 방향 = `Forward` 또는 `Backward`, 창 = 지시 최대 시간 |
| `RREQEND` | `자리,방향,끝` | 지시 끝. 끝 = `done`(지시 횟수를 채움) · `timeout` · `skip`(건너뜀) · `cancel`(화면 나감) |

예: `12.345,RREQ,1,Forward,8000` … `18.910,RREQEND,1,Forward,done`. 첫 칸은 다른 줄과 같은 시각(초, `P` 줄과 같은 시계). 자리마다 한 줄씩(4명이면 4줄).

- 자리 = 플레이어 자리 1~4(`J` 줄 자리와 같음). 방향 글자는 `Forward` · `Backward` 그대로(대소문자 포함).
- 같은 자리에 끝 줄 없이 새 `RREQ`가 오면 앞 지시는 그 시각에 끝난 것(`replaced`)으로 보고 채점 · 학습에서 뺀다. `skip` · `cancel`도 뺀다.
- 지시 구간과 그 뒤 2초는 '경기 중 노 젓기' 지표에서 빠진다. 튜토리얼이 경기 로그 안에 있어도 된다.
- **올리는 방식(2026-11-15 게임 담당에게 제안한 B안, 확정되면 이 줄을 고침)**: 튜토리얼 로그는 경기 로그와 따로 올린다. 서버가 (계정, eventId)마다 로그 하나만 받아서(같은 eventId로 다른 내용이면 409)
  튜토리얼 로그는 **새 eventId**, `mapId` = `"Tutorial"`, 경기 eventId는 `raceEventId` 칸(#meta와 summary, 경기를 안 하면 null). summary는 지금 서버 검사를 통과하는 모양(요청 0개)이면 된다.
- `#meta`의 `startedAt`(날짜)이 꼭 있어야 한다(학습 · 검증 날짜를 이것으로 나눔).
- 재생 벤치는 `mapId`가 `Tutorial`인 로그를 지시 채점 · 학습 창에만 쓰고 경기 지표(요청 없을 때 켜짐 · 노 젓기 · 분)에서는 뺀다. 대시보드 · 리포트도 이 값으로 거르면 된다.

- 라벨 정리(지시 뒤 0.5~1초 버리기, 움직임이 거의 없거나 기존 모델과 크게 반대인 구간 빼기)는 PC 파이프라인이 한다. 게임은 지시한 그대로만 적는다.
- `CameraLogReplay` · `ai/reports/camera-recognition-report.py`는 모르는 줄을 건너뛰므로, 새 줄을 더해도 지금 벤치 · 리포트는 그대로다.

### 완료 기준

- 에디터에서 튜토리얼을 지나면 카메라 로그에 자리마다 `RREQ` · `RREQEND` 짝과 그 구간의 `P` · `J` 줄이 있다
- 건너뛰기 · 화면 나감 때도 `RREQEND`(skip · cancel)가 남아 짝이 맞는다
- `camera-logs.md` 줄 표에 형식이 있고, `unity/tests/MotionSignal`과 재생 벤치(`noddsay/Motion/Replay Camera Logs`) 결과가 바뀌지 않는다
- 운영 빌드에서 올라온 로그 하나로 확인(받기: `ai/reports/camera-recognition-report.py --key …`)

## 4. PC 쪽(담당자)이 이어서 할 일

- ~~서버 API가 생기면 승인 파일 읽기 · 쓰기를 API 호출로 바꾸고, 올릴 때 `rules` · `table` · `failures`를 붙인다~~ → 됨(2026-11-16, `config.json` `server.url`).
  운영 배포 · 토큰 설정 뒤 `server.url`을 운영 주소로 바꾸면 된다(그 전엔 PC 파일 모드 그대로)
- ~~튜토리얼 로그가 쌓이면 노 젓기 재학습 · 비교~~ → 됨(2026-11-15). 실제 로그가 오면 첫 결과를 보고 `rowing` 설정(창 고르기 · 채택 규칙 숫자)을 다듬는다
- 노 젓기 판정 숫자(후진 확률 · 연속 장면 수)는 지금 `MoveThresholds`처럼 바꿔 넣는 길이 없다. 자동 후보에 넣으려면 `RowingJudge` 기준값을 재생 벤치에서 바꿀 수 있게 하는 작업이 먼저다
