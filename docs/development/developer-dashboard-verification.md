# 개발자 대시보드 검증 기록 — 2026-11-09

Unity 6000.6.7f1의 실제 Play 모드 → loopback HTTP API → PostgreSQL → React 화면 → 브라우저 CSV 다운로드를 대조했다. 입력은 AUTOMATED_TEST이며 실제 사람 4명의 카메라 인식 테스트가 아니다. 테스트 아이템 재고·충돌 물체를 사용하되 실제 라우터·물리·효과·완주 판정을 통과했다.

## 실제 경기

| 맵 | 경기 ID | 종료 사유 | 팀 1 / 팀 2 완주 시간 | 적용된 젓기 | 동작 성공 / 시간 초과 | 충돌 |
| --- | --- | --- | --- | --- | --- | --- |
| 포세이돈의 물장난 | `048011d0-63c9-46d9-8fa4-0b9c0c38bfdc` | ABORTED | DNF / DNF | 0 | 0 / 0 | 0 |
| 포세이돈의 물장난 | `1aa0e21b-f2eb-4ed7-9673-533cad8ab3fc` | COMPLETED | 83.374s / 80.097s | 369 | 36 / 13 | 9 |
| 사막 | `5fbc7f8d-8fdc-46cb-b02d-5718109db820` | ABORTED | DNF / DNF | 0 | 0 / 0 | 0 |
| 사막 | `c59fa32e-97b7-4267-b6f6-3dc7d2f5c21b` | GRACE_TIMEOUT | 97.649s / DNF | 695 | 12 / 5 | 3 |

최종 4경기의 Unity 스냅샷 전체 JSON과 DB의 원본 JSON이 일치했다. 브라우저에서 내보낸 CSV 7종과 export.json의 경기 수, 자리별 전진·후진·거부 횟수, 동작 요청 집계, 팀 완주 시간·미완주 null, 장애물/지형 충돌 집계, 아이템·충돌·규칙 행 수를 대조해 PASS를 확인했다. 총 젓기 1,064회(전진 1,056 + 후진 8), 동작 성공 48 / 시간 초과 18이다.

강 경기에서 PLAYING → PAUSED → PLAYING → FINISHED 상태를 DB 관측 파일로 확인했다. 두 중도 종료는 INTERRUPTED로 표시되고 네 팀 모두 완주 시간이 null이다. 강 첫 자동 조작 시도는 체크포인트를 놓쳐 실패했고 중단했으며, 다음 실행에서 로컬 대기열이 INTERRUPTED로 복구되어 저장된 것도 확인했다. 실패 시도는 위 최종 4경기 및 CSV 범위에서 제외했다. 검증용 조작기는 날개 사용을 늦추고 체크포인트를 놓치면 게임의 정상 SOS 기능으로 되돌아가도록 수정했다. 완주 판정을 강제로 부여하지 않았다.

사막은 1팀이 완주했고 2팀은 15초 유예 후 미완주로 종료됐다. 이 null 값을 평균 완주 시간에 포함하지 않는 것도 확인했다.

## 검사

- Backend: LiveGameplayIntegrationIT 6 + GameplayLogIntegrationIT 4, 실패 0. 인증·개발자 권한·권한 회수·동시 재전송·역순·종료 고정·STALE·카운터 검증·용량 제한·CSV BOM/수식 방어·과거 미수집 포함.
- OpenAPI: 42 operations, 114 examples, 17 rejected inputs, sample flow와 문서 링크 검사 PASS.
- Unity API 순수 C# 검사: 142 checks PASS.
- MotionSignal: 139 checks 중 기존 Crocodile 인식 관련 8개 실패. 원본 develop도 137 checks 중 동일한 8개 실패이며 신규 요청 생명주기 검사 2개는 통과했다. 이 기존 실패를 이번 변경의 통과로 처리하지 않았다.
- Unity: 두 맵의 Play 실행과 종료 전송 완료, 컴파일 오류 없음. 한 사막 실행은 Unity/Mono 네이티브 소켓 초기화에서 종료되어 새 실행으로 재검증했다.
- Web: 최종 origin/develop 69489e9 기반에서 lint, TypeScript/Vite build PASS. 로그인한 개발자 화면·필터·자리별 상세·실시간 갱신·중단 표시·CSV 버튼을 실제 Chrome에서 확인했다.

## 증거와 재현

로컬 `Artifacts/Dashboard248/`에 각 Stage의 status.txt, *.expected.json, *.live.expected.json, progress.png, finish.png, live-observations.jsonl, verification.json, gameplay-export.zip과 화면 캡처를 보관했다. 원본 계정 정보와 자격 증명은 커밋하지 않는다. `scripts/review/verify-live-dashboard.py`로 DB와 다운로드 ZIP을 다시 대조할 수 있다.

CSV SHA-256: `3c015e7d38109d1eca67829f2bc7cff5878ee0d8413c96075ba86def663b3fc1`.

Backend MR !147을 먼저 반영해야 한다. Unity 브랜치는 이 API 변경을 선행 의존성으로 포함하므로 !147 반영 이후 Unity MR에는 Unity 변경만 남는다. 웹은 사용자가 지정한 maynin0000/noddsaywebpage 포크의 feature/S15P31A206-249-web-dev-dashboard에 저장했다. 운영 배포·develop 병합·실제 사람 카메라 검증은 수행하지 않았다.
