# 카메라 대시보드 검증 기록 (2026-11-10)

## 환경과 범위

- API: develop `e1ce1996` 기반 S15P31A206-260. JDK 21, 로컬 PostgreSQL 16.14, 기존 V26 DB. 별도 테스트 DB와 리뷰 DB 사용.
- 웹: develop `6b00987` 기반 S15P31A206-262. 로컬 API 18083, Vite 5182.
- 공용 서버는 SELECT로 기존 1.1.1 카메라/결과/실시간 요약 10경기만 읽었다. 운영 DB 변경·서비스 재시작·배포 없음.
- 새 로컬 검증 계정과 새로운 경기 ID로 `review-copy-1.1.1` 버전의 검증본을 만든 뒤 final/live/camera HTTP API에 업로드했다. 두 검증본에만 한글 팀명을 넣어 UI/CSV 연결을 확인했다. 실제 운영 경기의 팀명이 복원된 것은 아니다.
- 원본 JSON·자격 증명은 커밋하지 않는다. 상세 검증 결과는 ignored `Artifacts/Camera260/`에만 남긴다.

## 자동 검사

`mvnw -Pintegration -Dit.test=LiveGameplayIntegrationIT,GameplayLogIntegrationIT,CameraLogIntegrationIT,DeveloperAccessIntegrationIT clean verify` 통과.

- 단위 26건, 통합 32건: 실패/오류 0.
- 가중 평균, null 관측 제외, 0초 경기의 null 비율, 동작 대소문자 정규화, 자리 수와 고유 경기 수 구분.
- Eagle/team 자동 대기 요청의 집계 제외와 원본 CSV 보존.
- 다른 계정의 같은 eventId 미연결, 카메라만 있는 미연결 경기 제외, 목록 1행 제한에서도 전체 집계 유지, 필터 밖 경기 제외.
- 팀명 영속 저장, 구버전 생략 수락, 길이·공백·제어문자 검증, 같은 경기 중 변경 및 final/live 어느 도착 순서든 이름 불일치 거절.
- 개발자 권한/회수, 일반·익명 사용자의 목록/상세/CSV 차단 회귀 테스트 포함.
- 웹 `npm run lint`, `npm run build` 통과. OpenAPI YAML 파싱과 `git diff --check` 통과.

## 실제 요약 · DB · 브라우저 CSV 대조

브라우저에서 빌드 필터 `review-copy-1.1.1`, 입력 카메라로 조회하고 CSV 내보내기를 눌렀다. 다운로드한 ZIP을 Python csv/zipfile로 읽고 로컬 DB를 read-only 트랜잭션으로 읽어 대조했다. 별도 웹 세션으로 받은 목록 API는 limit=1이어도 전체 10경기 집계가 일치했다.

| 파일 | 데이터 행 |
| --- | ---: |
| games.csv | 10 |
| seats.csv | 40 |
| motion_requests.csv | 88 |
| team_results.csv | 20 |
| item_events.csv | 86 |
| collision_events.csv | 402 |
| game_rules.csv | 140 |
| camera.csv | 40 |
| camera_requests.csv | 88 |

9개 CSV + export.json, UTF-8 BOM, 빈 값, 팀명, camera_collected를 확인했다. 카메라 CSV의 모든 측정 열·요청 카운터·경기별 median/p90이 저장 원본과 일치했다. duration 가중 평균과 자리별 비율·분당 횟수는 독립 계산과 일치했다. 가중 카메라 FPS는 약 14.450906, 추론 시간은 약 51.529999ms였다. UI 반올림은 14.5 FPS / 51.5ms다.

브라우저에서 팀명/이름 미수집, 팀별 완주 시간과 미완주, 퀴즈 복합 동작명, 카메라 상세의 경기별 반응 시간, 필터 적용을 확인했다. 별도 로컬 진행 중 fixture는 `카메라 요약 0/1`, 요약 수집 대기, 분모 0 성공률 `—`로 표시됐다. 빈 조회의 `0/0`도 확인했다. 브라우저 콘솔 오류 없음.

## Unity 실제 Play · DB · CSV

사용자가 검증 스크립트를 실행한 뒤 Unity 6000.6.7f1의 실제 `Stage01_River` Play 검증이 PASS로 종료됐다. 최초 임포트 이후 실제 이동·물리·아이템·완주 판정·HTTP 전송 경로를 사용했다. 입력은 AUTOMATED_TEST이며, 위 카메라 요약 복제 검증과 별도다.

- 완주 경기: 한강 노젓기 / 사막 탐험대, 팀별 69,595ms / 75,750ms. 경기 중 UI 이름을 바꿔도 실시간/최종 로그의 시작 당시 이름 유지.
- 다음 중단 경기: 다음 경기 이름 / 사막 탐험대, 2,030ms 후 ABORTED → 대시보드 INTERRUPTED. 양쪽 finishTimeMs null.
- 총 적용 젓기 419회(전진 415 + 후진 4), 동작 성공 29 / 시간 초과 1, 아이템 사건 17건, 충돌 10건.
- 브라우저에서 실제 플레이 중 상태와 자리별 수치 갱신을 확인하고, 종료 후 빌드 1.1.0 / 자동 검증 조건으로 두 경기를 다운로드했다.
- `verify-live-dashboard.py --stage Stage01_River` PASS: 두 경기의 Unity final/live 원본 JSON과 DB 전체 본문이 같고, CSV의 경기/팀명/자리별 횟수/요청/팀별 완주 시간/충돌/사건 행 수가 일치한다.

ignored 증거: Unity worktree의 `Artifacts/TeamName261/Stage01_River.log`, `Artifacts/Dashboard248/Stage01_River/*.expected.json`, `Artifacts/Dashboard248/verification.json`. API worktree의 `Artifacts/Camera260/`에 실제 브라우저 화면 및 카메라 검증 결과를 보관했다.

사람 4명의 새로운 카메라 플레이 품질 테스트와 shadow/near/raw-latency 확장 검증은 이번 범위에 포함하지 않는다. MR/PR은 검토용으로 생성만 하고 승인·병합하지 않는다.
