# 개발자 플레이 대시보드

팀명과 카메라 지표가 추가된 최신 계약은 [카메라 대시보드](camera-dashboard.md)를 참조한다. 현재 CSV ZIP은 아래 기존 7종에 camera.csv / camera_requests.csv를 더한 9종이며, 기존 파일 뒤에 팀명 열이 추가된다.

웹 저장소 `noddsaywebpage`의 `/dev-dashboard` 화면에서 실제 입력 모드, 기간, 맵, 빌드 버전, 경기 상태로 조회하고 CSV ZIP을 내려받는다. API와 DB는 기존 `S15P31A206/backend`를 사용한다. 별도의 운영 배포는 이 작업에 포함하지 않는다.

| Story | 저장소 / 브랜치 | 범위 |
| --- | --- | --- |
| S15P31A206-247 | S15P31A206 / `feature/S15P31A206-247-be-dev-dashboard` | V25, 누적 수집, 개발자 조회·집계·CSV |
| S15P31A206-248 | S15P31A206 / `feature/S15P31A206-248-fe-live-telemetry` | Unity 계측·재전송·실제 Play 검증 |
| S15P31A206-249 | noddsaywebpage / `feature/S15P31A206-249-web-dev-dashboard` | 개발자 전용 React 화면 |

게임은 `develop`의 `5c339afa`, 웹은 `origin/develop`의 `69489e9`를 기반으로 검증했다. 웹 원격의 fetch 설정이 master만 갱신하므로 develop ref를 명시적으로 가져와 대시보드 커밋에 반영했다. 기존 사용자의 작업 폴더와 변경 파일은 보존하고 별도 worktree에서 구현했다.

## 접근 방법

1. 기존 웹 로그인으로 로그인한다.
2. `/dev-dashboard`에 접속한다. 로컬 검증 주소는 `http://localhost:5178/dev-dashboard`이다.
3. 개발자로 명시적으로 등록된 계정만 데이터가 보인다. 기본 입력 필터는 **카메라**이며, Unity 자동 Play 검증은 **자동 검증**으로 바꾼다.
4. `상세 보기`에서 네 자리의 전진·후진·입력 거부 및 동작 결과, 팀별 아이템·충돌·최종 결과를 확인한다.
5. `조회 조건으로 CSV 내보내기`는 화면과 같은 필터의 모든 페이지를 내보낸다.

일반 계정은 로그인해도 목록·상세·CSV 모두 403이다. 프런트엔드 경로 숨김에 의존하지 않는다. 운영자는 승인된 계정에 한해 다음 DB 권한을 부여/회수한다. 마이그레이션은 어떤 계정에도 자동 권한을 주지 않는다.

```sql
INSERT INTO noddsay.developer_accounts(user_id)
VALUES ('<승인된 계정 UUID>') ON CONFLICT DO NOTHING;
DELETE FROM noddsay.developer_accounts WHERE user_id = '<회수할 계정 UUID>';
```

등록된 개발자 계정은 다른 계정의 플레이도 조회할 수 있다. 응답은 `no-store`이며 웹 HttpOnly 세션 쿠키와 기존 Origin/요청 제한을 사용한다. 외부 링크만으로 접근 권한이 생기지 않는다.

## 수치의 의미

- **젓기 전진/후진**: `KeyboardRowingBoat.StrokeAccepted`가 발생한 횟수. 사람의 실제 팔 왕복 횟수나 인식 프레임 수가 아니다.
- **입력 거부**: 게임에 도달했지만 기절, 쿨다운, 공중, 코스 제한, 탈출 대기로 적용되지 않은 입력. 카메라 인식 실패와 분리한다.
- **동작 요청**: 실제 라우터 요청의 성공(`recognized`), 시간 초과(`timedOut`), 취소(`cancelled`), 대기(`pending`). `asked = 네 결과 합계`를 서버가 검증한다. 성공률 분모에는 성공+시간 초과만 포함한다.
- **팀 동작**: 팀 단위 요청은 팀에 한 번 집계한다. 자리 2곳에 복제하지 않는다. 단일 요청에 여러 동작이 허용되면 정렬한 동작 목록을 하나의 요청 종류로 기록한다.
- **자리 인식 상태**: 현재 입력 소스의 인식 여부. 자동 검증·키보드는 모의 입력 소스 상태이므로 실제 사람 추적을 의미하지 않는다.
- **미수집**: 이전 빌드의 경기에는 실시간 행이 없으며 자리별 통계를 소급해서 0으로 만들지 않는다. 동작 소스가 없는 경우 요청과 자리 인식은 null이다. 현재 develop의 카메라 진단 기록은 항상 켜져 있다.
- **완주 시간**: 실제 경기 시계의 ms. 미완주는 null/CSV 빈 칸이고 평균 완주 시간에서 제외한다. 팀 완주율 분모에는 종료 결과를 받은 팀만 포함한다.
- **충돌**: 기존 gameplay 로그의 접촉 집계 기준을 그대로 쓴다. 장애물/지형을 구분하며 같은 대상의 연속 접촉은 매 프레임 증가시키지 않는다.

## 저장과 갱신

`RaceSession.EventId` 하나를 경기 결과·실시간 상태·카메라 진단에 공유한다. 소유자는 인증 계정이며 payload의 userId를 신뢰하지 않는다.

Unity는 3초마다 누적 스냅샷을 PUT한다. `noddsay.gameplay_live_sessions`는 `(user_id,event_id)`당 최신 행 하나만 유지한다. 같은 sequence/본문 재전송은 중복 저장하지 않고 낮은 sequence는 무시한다. 같은 sequence의 다른 내용, 감소하는 누적 카운터, 종료된 세션 재개는 거절한다. 64 KiB 상한과 수신 빈도 제한이 있다.

웹도 3초마다 갱신한다. 15초 이상 수신이 없으면 `STALE`(연결 확인 필요)로 표시한다. 이를 완주로 처리하지 않는다. 정상 종료는 `FINISHED`, 명시적 중단과 비정상 종료 복구는 `INTERRUPTED`다. 실시간 상태와 불변 최종 결과는 동일 eventId로 합쳐 표시한다.

Unity의 `persistentDataPath/gameplay-live/<계정>/`에는 현재 `.active`와 전송 대기 종료 `.json`이 남는다. 재시작 시 `.active`를 중단 상태로 복구하고, 원래 계정으로 로그인했을 때만 전송한다. 완료 응답을 받은 종료 파일만 제거한다. 영구 검증 오류는 `.rejected`와 `.reason`으로 보존한다. 원본 영상·이미지·관절 좌표는 이 API로 전송하지 않는다.

## CSV ZIP

| 파일 | 내용 |
| --- | --- |
| games.csv | 계정/경기, 맵·빌드·입력, 시작/마지막 수신, 상태·경과 시간·동작 계측 여부 |
| seats.csv | 자리별 전진·후진·5가지 거부 사유·현재 인식 |
| motion_requests.csv | 자리/팀·요청 동작별 요청·성공·시간 초과·취소·대기 |
| team_results.csv | 팀 완주·시간·승패·아이템별 사용·방어 성공·장애물/지형 충돌 |
| item_events.csv | 아이템 사용·방어 사건과 연결된 사용 ID |
| collision_events.csv | 충돌 시각·팀·장애물/지형·대상 코드/이름 |
| game_rules.csv | 해당 경기의 수치/규칙 스냅샷 |
| export.json | 내보낸 시각·필터·경기 수 |

CSV는 UTF-8 BOM, CRLF, 따옴표 이스케이프 및 수식 주입 방어를 적용한다. 기본 범위는 최근 7일, 최대 5,000경기이며 초과하면 기간을 좁히도록 응답한다. 같은 DB 스냅샷에서 모든 파일을 만든다. 기존 gameplay 전용 CLI CSV 도구도 유지된다.

## 로컬 검증과 배포 순서

로컬 PostgreSQL에 `noddsay_gameplay_dev`와 별도의 테스트 DB를 준비한다. `scripts/review/start-dashboard-review.ps1`은 로컬 API(127.0.0.1:18081)와 Vite(localhost:5178)를 시작한다. JDK 경로는 `-JavaHome`, 웹 worktree는 `-WebPath`, 개발 DB는 `-DbUrl`로 지정할 수 있다. 스크립트 실행 정책이 막히면 사용자가 새 프로세스에만 `-ExecutionPolicy RemoteSigned`를 지정한다. `-RestartApi`는 PID/실행 경로가 이 스크립트의 서버와 일치할 때만 교체하며 웹은 재사용한다.

Unity `GameplayLogPlayReview.RunBatch`는 `NODDSAY_REVIEW_MODE=DASHBOARD`, loopback API, 로컬 검증 계정, 실제 `Stage01_River`/`Stage02_Desert`를 사용한다. 입력은 자동 조작이지만 라우터·보트 물리·아이템·충돌·완주 판정·HTTP·DB는 실제 경로다. 테스트 전용 아이템/충돌 fixture를 사용하며 완주로 순간 이동하지 않는다. 사람 4명의 카메라 동작 품질 검증을 대체하지 않는다.

`unity/Artifacts/Dashboard248`의 Play 원본과 DB, 브라우저에서 다운로드한 ZIP은 다음 도구로 대조한다.

```text
REVIEW_DATABASE_URL=<로컬 검증 DB DSN>
python scripts/review/verify-live-dashboard.py --user-id <검증 계정 UUID> --csv <다운로드 ZIP 경로>
```

배포할 때는 backend/V25를 먼저 적용한 뒤 Unity 클라이언트와 웹을 반영하고 승인된 개발자만 등록한다. 구버전 클라이언트는 기존 종료 로그를 계속 보낼 수 있으나 새 자리별 통계는 수집할 수 없다.
