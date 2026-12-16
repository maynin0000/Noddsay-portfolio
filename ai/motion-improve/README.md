# 모션 인식 자동 개선 파이프라인(1차)

운영 경기 관절 로그를 시험지로 써서, 한 사람 동작 기준값(`MoveRules` 상수)의 후보를 매일 밤 시험하고, 나아진 후보만 승인 대기에 올린다.
튜토리얼 노 젓기 지시 로그가 쌓이면 노 젓기 모델(`rowing-model.json`)도 같은 방식으로 다시 학습 · 비교한다(아래 '노 젓기 모델 재학습').
사람이 승인하면 브랜치와 GitLab MR을 만든다. **자동 배포 · 자동 머지는 없다.** 설계: [motion-auto-improve-plan.md](../../docs/development/motion-auto-improve-plan.md)

승인 원본은 둘 중 하나다(동시에 쓰지 않음, 아래 '승인 원본').
- **서버**(`config.json` `server.url`): 개발자가 웹 대시보드(`/dev-dashboard?tab=motion-candidates`)에서 승인 · 거절, 이 PC는 후보 올리기 · MR 예약 · 링크 기록만.
- **PC 파일**(`server.url` 비움): `Logs/motion-improve/approvals.json`, `approve` · `reject` 명령.

Python 표준 라이브러리만 쓴다(3.10 이상). 작업 폴더는 `Logs/motion-improve`(git 제외, `MOTION_IMPROVE_HOME`로 바꿈).

기존 Windows 예약 작업은 새 스크립트 경로가 적용되도록 아래 등록 명령을 같은 작업 이름과 기존 옵션으로 한 번 다시 실행한다. 기존 설정과 승인 기록은 저장소 루트의 `Logs/motion-improve/`에서 계속 읽는다.

## 흐름

```
nightly
 1. 승인된 후보 → 브랜치 + MR (mr)              서버: approved · 끊긴 mr_pending / PC 파일: 'approved'이고 MR 없는 것
 2. 새 로그 받기 · 인식률 리포트                  ai/reports/camera-recognition-report.py (NODDSAY_SSH_KEY 있을 때)
 3. 기준 벤치 → 근접 점수로 후보 (propose)        Unity 배치 1번, runs/<시각>/candidates.txt · plan.json
 4. 후보 벤치 (bench)                            Unity 배치 1번, runs/<시각>/replay.json · replay.html
 5. 채택 규칙 → 승인 대기 등록 (judge)            runs/<시각>/result.json · report.md → 서버(또는 approvals.json)
 6. 노 젓기 모델 재학습 (rowing)                  튜토리얼 지시가 충분할 때만, Unity 배치 1번, runs/<시각>/rowing/
```

## 명령

```bash
python -I -X utf8 ai/motion-improve/motion_improve.py nightly
python -I -X utf8 ai/motion-improve/motion_improve.py list
python -I -X utf8 ai/motion-improve/motion_improve.py approve "CrocDx=0.6" --by <담당자>
python -I -X utf8 ai/motion-improve/motion_improve.py reject "CrocDx=0.64" --reason "노 젓다 악어박수로 켜짐"
python -I -X utf8 ai/motion-improve/motion_improve.py mr            # 미리 보기 파일만(Logs/motion-improve/mr-preview)
python -I -X utf8 ai/motion-improve/motion_improve.py mr --create   # 진짜 브랜치 · 푸시 · MR
python -I -X utf8 ai/motion-improve/test_motion_improve.py          # 검사(Unity 필요 없음)
```

단계별로 돌릴 때: `propose`(새 실행 폴더) → `bench`(가장 최근 실행) → `judge`. Unity 에디터를 켜 둔 채 시험하려면
에디터 메뉴 **noddsay > Motion > Replay Camera Logs**로 만든 `replay.json`을 `propose --base-json`, `bench --replay-json`으로 넘긴다.

## 후보를 만드는 법

- 기준 벤치의 근접 점수(놓친 요청마다 가장 가까웠던 장면에서 가장 모자란 조건)를 동작 · 조건별로 모은다.
- 조건마다 "이 실패가 이 조건을 넘으려면 기준이 얼마여야 하나"를 구하고, 지금 값에서 30%(|값| < 0.1이면 0.03) 안의 것만 쓴다. 더 멀면 사람이 안 했을 가능성이 크다.
- 그중 1/3 · 2/3 · 전부를 통과시키는 값을 후보로 한다(0.01 단위). 동작마다 실패가 많은 조건 2개, 전체 12개까지.
- 빼는 조건: `BowHip`(뼈대 타당성 필터 — 풀면 가짜 숙이기가 '개선'으로 보임), 기준값 칸이 없는 조건, 모든 동작에 걸리는 `WinMs` · `Share` · `StillMs`.
- **거절된 값과 같거나 그보다 더 많이 바꾼 값은 다시 제안하지 않는다.** 이미 승인 · MR 단계인 값도 뺀다.

## 채택 규칙(모두 통과해야 승인 대기)

| 규칙 | 기본값(config.json `gate`) |
| --- | --- |
| 탐색 날짜에서 대상 동작 성공률 +5%p 이상(대상 요청 10개 이상) | `minGainPp` 5, `minTargetRequests` 10 |
| 다른 동작 성공 수가 하나도 줄지 않음(전체 날짜) | – |
| 요청 없을 때 켜진 시간(오인식 의심, 모든 동작 분당 초)이 늘지 않음 | `offTolerancePerMin` 0 |
| 탐색에 안 쓴 날짜(검증 날짜)에서도 대상 동작 성공률이 오름 | `holdoutMinGainPp` 0 |
| 노 젓기 전진 시간이 1% 넘게 줄지 않고 뒤집힘이 늘지 않음(설계에 더한 안전장치 — 노 젓기는 늘 인식돼야 함) | `rowForwardDropPct` 1 |

검증 날짜는 **동작마다** 정한다: 가장 최근 날짜부터 그 동작의 놓친 요청이 3개(`holdout.minMisses`) 이상 찰 때까지 떼어 내고, 그 날짜의 근접 점수는 후보 값을 찾을 때 쓰지 않는다.
검증 날짜를 뗄 수 없는 동작(놓친 요청이 한 날짜에만 있음)의 후보는 통과할 수 없다.

## 승인 원본: 서버(웹 대시보드에서 승인)

서버 계약: [motion-improve-api.md](../../docs/development/motion-improve-api.md)(PC API 4개 · 웹 API 2개, 백엔드 S15P31A206-288).

```jsonc
// Logs/motion-improve/config.json
"server": { "url": "https://k15a206.p.ssafy.io", "tokenEnv": "MOTION_IMPROVE_PC_TOKEN" }   // develop 시험 API는 https://k15a206.p.ssafy.io/dev
```

- 기계 토큰: 서버 `.env`와 이 PC의 사용자 환경 변수 `MOTION_IMPROVE_PC_TOKEN`에 같은 무작위 값. 저장소 · 작업 폴더 · 로그에 쓰지 않는다.
  `server.url`은 있는데 토큰이 없거나 서버가 안 받으면 **PC 파일로 돌아가지 않고** 승인 단계만 건너뛴다(벤치 · 결과 파일은 그대로, 다음 밤에 다시).
- 5단계(judge): 통과한 후보를 `PUT …/pc/candidates/{후보 키}`로 올린다. 새 후보 revision 0, 대기 중인 같은 후보는 지금 revision으로 고침(같은 내용이면 그대로),
  승인 · 거절 · MR 단계면 안 올림, 서버에서 거절된 값과 같거나 더 많이 바꾼 값도 안 올림(후보 만들기도 서버 거절 기록을 봄). 본문: 수치 요약 · 채택 규칙 5줄 · 전후 표 · 놓친 요청(최대 60개, 64 KiB 안).
- 1단계(mr --create): 서버 `approved` 목록을 다 받은 뒤 후보마다
  1. develop의 지금 값이 후보를 만든 값과 같은지 먼저 확인(다르면 예약 안 함 — 예약 뒤엔 웹에서 거절을 못 해서. 웹에서 거절하면 됨)
  2. 예약 ID(claimId)와 고정 브랜치 `feature/<jiraKey>-auto-<대상>-<서버 ID 앞 8자리>`를 `Logs/motion-improve/mr-claims.json`에 먼저 저장
  3. `mr-claim` 예약(409면 건너뜀) → 같은 브랜치 MR이 GitLab에 있으면(열림 · 닫힘 · 병합) 그것, 없으면 새로 → `…/mr`에 링크 기록
- 끊겼을 때: 다음 밤에 `mr_pending` 목록 중 이 PC의 예약 기록과 claimId가 같은 것을 같은 브랜치 · 같은 MR로 이어서 기록한다. 이 PC 기록에 없는 예약은 건드리지 않는다.
- `list`는 서버 목록을 보여 준다. `approve` · `reject`는 서버 모드에서 막힌다(웹에서).
- 웹 화면에서 승인자 이름(`decidedByName`)이 MR 본문 '…가 승인'에 들어간다.

## 승인 파일(`Logs/motion-improve/approvals.json`, 서버를 안 쓸 때)

`server.url`을 비웠을 때의 승인 위치. 후보 하나:

```json
{"id": "CrocDx=0.6", "target": "CrocClap", "targetLabel": "악어박수", "changes": {"CrocDx": 0.6}, "current": {"CrocDx": 0.5},
 "status": "pending", "reason": "", "proposedAt": "…", "decidedAt": null, "decidedBy": null, "run": "runs/20261114-231409", "mr": null,
 "summary": {"searchGainPp": 4.8, "holdoutGainPp": 7.0, "offDeltaPerMin": 0.26, "search": {…}, "holdout": {…}}}
```

`status`: `pending`(대기) · `approved`(승인) · `rejected`(거절, `reason` 필수) · `mr_created`(MR 생성됨, `mr`에 링크). 손으로 고쳐도 되지만 `approve` · `reject` 명령을 쓰는 게 안전하다.

## MR 만들기

- `mr --create`(또는 `nightly --create-mr`)는 승인된 후보마다: `origin/develop`에서 임시 worktree(`Logs/motion-improve/worktrees`) → `MoveRules.cs`의 그 상수 하나만 바꿈(지금 값이 후보를 만든 값과 다르면 멈춤) → 커밋 `fix(motion): … (Jira 키)` → 푸시 → MR(본문: 전후 수치표 · 채택 규칙, git-convention 4.2 순서) → 승인 파일에 MR 링크.
- 사용자 작업 폴더 · 브랜치는 건드리지 않는다. 머지는 사람이 리뷰 후 한다.
- 필요한 것: 환경 변수 `GITLAB_TOKEN`(api 권한, 저장소 · 작업 폴더에 쓰지 않음), `config.json`의 `gitlab.jiraKey`(MR 제목 · 커밋에 쓸 Story), 이 PC의 git 푸시 권한.

## 설정(`Logs/motion-improve/config.json`, 없으면 기본값)

[config.example.json](config.example.json)을 복사해 고친다. 주요 칸: `logDirs`(기본 `Logs/camera-report/prod`), `fixedDirs`(고정 시험지 — 날짜와 상관없이 늘 넣음), `days`(최근 며칠, 기본 14),
`project`(벤치를 돌릴 Unity 프로젝트 — 비우면 이 저장소의 `unity/`), `updateProject`(따로 둔 벤치 폴더면 벤치 전에 `origin/develop`으로 맞춤), `unity`(Unity.exe, 비우면 `ProjectVersion.txt`의 Hub 경로).

## 밤 작업 등록(Windows 작업 스케줄러)

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File ai/motion-improve/register-task.ps1 -At 03:00
```

- 지금 사용자로, 로그인해 있을 때 매일 03:00에 `nightly.ps1`을 돈다(놓치면 켜진 뒤 바로). 기록: `Logs/motion-improve/nightly.log`, 실행마다 `runs/<시각>/timing.json`.
- **절전**: 작업은 '절전 중이면 깨워서 실행'(`-WakeToRun`)이고, 도는 동안은 `motion_improve.py`가 절전 · 대기 모드를 막는다(`keep_awake`).
  Windows 전원 설정상 깨우기는 **충전기를 꽂았을 때만** 된다. 2026-11-16에는 PC가 잠든 사이 멈춰 실제 1~2분 작업이 101분 걸렸다 —
  배치 시간이 Unity 안 계산보다 5분 넘게 길면 기록에 '절전 · 대기 모드였던 것 같아요'가 남는다.
- **최신 대기(Modern Standby) 노트북**은 깨우기 타이머로 잠깐 깨어도 곧바로 다시 대기로 들어가, 작업이 멈췄다가 아침에 PC를 켤 때 이어서 돈다(2026-11-17: 03:30 시작 → 08:58 이어짐).
  시간 제한은 20시간(멈춰 있던 시간까지 세서 3시간이면 아침에 끊겼다). 정말 새벽에 돌리려면 Windows 설정에서 '전원 연결 시 절전 안 함'으로 둔다.
- 운영 로그 받기는 Windows 기본 ssh라 **키 파일을 내 계정만 읽을 수 있어야 한다**(`icacls <키> /inheritance:r /grant:r "%USERNAME%:R"`). 아니면 'bad permissions'로 받기를 건너뛴다.
- MR까지 자동으로 만들려면 `-CreateMr`를 붙이고 `GITLAB_TOKEN` · `jiraKey`를 준비한다. 없으면 MR 미리 보기만 만든다.
- 운영 로그를 받으려면 사용자 환경 변수 `NODDSAY_SSH_KEY`(키 파일 경로). 없으면 받아 둔 로그로 돈다.
- **Unity 에디터가 이 프로젝트를 열고 있으면 배치 벤치가 못 돈다**(밤 작업이 멈추고 기록에 남김). 퇴근할 때 에디터를 닫거나, 벤치 전용 worktree를 두고 `config.json`에 `"project": "C:/…/S15P31A206-bench", "updateProject": true`.
- 확인 · 바로 돌리기 · 지우기: `Get-ScheduledTaskInfo -TaskName noddsay-motion-improve`, `Start-ScheduledTask -TaskName noddsay-motion-improve`, `Unregister-ScheduledTask -TaskName noddsay-motion-improve`.

## 노 젓기 모델 재학습

정답은 **튜토리얼에서 게임이 지시한 방향**이다. 게임이 카메라 로그에 `RREQ,자리,Forward|Backward,창ms` … `RREQEND,자리,방향,done|timeout|skip|cancel`을 남기면
(형식: [인수인계](../../docs/development/motion-auto-improve-handoff.md) 3), 밤 작업 6단계가 알아서 돈다. 그전에는 "지시 로그가 아직 없어 건너뜀"만 남긴다.

```
기준 벤치(3단계)가 같이 하는 것
  · 지시 구간 채점: 지시 1초 뒤 ~ 끝, 게임 판정기(섞기 · 후진 0.9 세 번 연속 그대로)가 지시한 방향 · 반대 · 안 함 · 못 봄이었던 시간
  · 학습용 창: 지시 0.5초 뒤부터의 1.2초 창(게임과 같은 RowingFeatures, 0.1초마다) → runs/<시각>/base/rowing-windows.json
6단계 rowing
  1. 날짜 나누기: 가장 최근 날짜부터 지시 6개 이상 = 검증 날짜(학습에 안 씀), 나머지 = 학습 날짜(지시 20개 · 방향마다 5개 이상 필요)
  2. 창 고르기: 손 위아래 움직임 0.3 이하 · 지금 모델이 반대로 0.9 이상 확신한 창 빼고, 경기 · 방향마다 400개까지 고르게
  3. 학습: 기존 9명 견본 13,955개 + 고른 창 → rowing_forest.py(= learn.mjs trainForest, 나무 40 · 특징 20 · 씨앗 1, 약 3초)
  4. Unity 배치: 같은 로그를 지금 모델 / 새 모델(후보 줄 model=경로)로 다시 채점
  5. 채택 규칙(config.json rowingGate) → 통과하면 승인 대기(kind rowingModel) → 승인되면 MR이 rowing-model.json을 바꿈
```

| 채택 규칙(모두 통과) | 기본값 |
| --- | --- |
| 검증 날짜 지시 맞음 비율(전진 · 후진 평균) +2%p 이상 | `minGainPp` 2 |
| 전진 · 후진 어느 쪽도 1%p 넘게 안 떨어짐 | `maxDirDropPp` 1 |
| 검증 날짜에서 반대 방향 판정 비율이 안 늘어남(앞으로 젓는데 뒤로 = 가장 치명적) | `maxOppositeIncreasePp` 0 |
| 기존 9명 창 정답률이 1%p 넘게 안 떨어짐(잊지 않았나) | `legacyMaxDropPp` 1 |
| 경기 중(지시 구간 밖) 후진 시간 · 뒤집힘이 안 늘고 전진 시간이 1% 넘게 안 줆 | `raceBackwardTolerancePerMin` 0, `rowForwardDropPct` 1 |

- 기존 9명 견본: `Logs/motion-improve/rowing-legacy.json`. 없으면 6단계가 옆의 `ideas-room-lab`에서 만든다(`node ai/motion-improve/lab-rowing.mjs export-legacy --lab <폴더> --out <파일>`, 2초). 녹화를 더하면 지우고 다시 만든다.
- 학습 코드가 맞는지: 같은 견본으로 파이썬이 다시 학습한 모델이 지금 게임 모델과 글자까지 같다(375,190자, `test_motion_improve.py`).
- 노 젓기 판정 숫자(후진 확률 0.9 · 연속 3번 · 움직임 0.3)는 바꾸지 않는다(모델만).
- 시험용 가짜 튜토리얼 로그: `node ai/motion-improve/lab-rowing.mjs fake-tutorial --lab <ideas-room-lab> --out <폴더> --people 3`(9명 녹화를 카메라 로그 + RREQ 줄로 바꿈,
  같은 녹화가 학습 견본에도 있어서 성능 숫자로는 못 씀). `MOTION_IMPROVE_HOME`을 다른 폴더로 두고 그 `config.json`의 `logDirs`를 가짜 로그 폴더로.

## 걸리는 시간(2026-11-14, 이 PC)

| 무엇 | 시간 |
| --- | --- |
| 밤 작업 전체 — 새 경기 없음(캐시) | 43초(로그 받기 3초, Unity 배치 2번 각 20초) |
| Unity 배치 한 번 시작 · 종료 | 약 18초 |
| 재생 한 번(경기 1판 × 기준 1벌) | 약 1.45초 |
| 후보 3개 · 운영 17판, 캐시 없이 | 배치 115초(재생 87번 98초) |
| 밤 작업 전체 — 판정 코드가 바뀐 뒤 첫 밤(캐시 없음, 2026-11-15) | 125초 |
| 노 젓기 6단계(가짜 튜토리얼 3판) | 약 25초(학습 3~4초 + Unity 배치 1번) |

어림: 캐시가 없는 밤은 `40초 + 1.45초 × 경기 수 × (후보 수 + 1)`. 최근 2주 30판 · 후보 12개면 약 10분. 기준 결과는 로그 해시 + 판정기 버전으로 캐시해 새 경기만 다시 돈다.
