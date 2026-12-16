# 모션 개선 후보 API · 튜토리얼 로그 연동 (S15P31A206-288)

이 문서와 OpenAPI는 `feature/S15P31A206-288-ai-motion-auto-improve`의
`motion-auto-improve-handoff.md` 1번 초안을 보완한 서버 계약이다.
PC의 벤치·학습·GitLab MR 생성은 PC 담당 코드가 실행한다. 서버는 후보와 사람의 결정을 저장하며 GitLab 호출·머지·배포를 하지 않는다.

## 초안에서 달라진 부분

- 테이블 마이그레이션은 **V29**. V28은 S15P31A206-287 카메라 저장 예약에 배정돼 있다. V28 변경을 먼저 통합·배포하고 V29를 적용한다. V29가 먼저 적용된 DB에 나중에 V28을 넣기 위해 `outOfOrder`를 켜지 않는다.
- `candidateKey`는 `CrocDx=0.6` 같은 PC 후보 키, 응답 `id`는 DB UUID다. 업로드 본문의 `id`만 기존 PC 파일과 호환되는 후보 키를 받는다.
- `kind=threshold|rowingModel`과 `changes`, `current`, `summary`, `rules`, `table`, `failures`를 JSON으로 보존한다. 숫자 기준값과 모델 경로·해시 모두 지원한다. `kind` 생략 시 threshold.
- **expectedRevision**: 새 후보 업로드 0, 기존 후보 수정·승인·거절·MR 예약은 조회한 revision을 보낸다. 다른 사람이 변경했으면 409이며 새 수치를 검토해야 한다.
- MR 생성 예약 API 1개를 추가해 총 **PC 4개, 웹 2개**다. 승인 목록 조회만으로 MR을 만들지 않는다.

## 인증과 크기

PC는 `X-Motion-Improve-Token: <MOTION_IMPROVE_PC_TOKEN>`을 전송한다. 서버는 고정 시간 비교를 사용한다. 미설정 503, 누락·불일치 401. 일반 게임 계정 토큰이나 웹 쿠키는 이를 대체하지 못한다. PC 토큰은 브라우저·저장소·로그에 넣지 않는다.

웹은 기존 쿠키 세션을 쓰며 개발자 또는 관리자만 접근한다. 일반 계정은 403, 비로그인은 401이다. 결정 요청에는 같은 Origin과 CSRF 토큰도 필요하다. 권한 회수는 다음 결정 요청에 반영된다. 모든 응답은 `Cache-Control: no-store`.

PC 요청 전체(실패 사례 포함)의 UTF-8 크기는 최대 64 KiB이며 chunked도 제한한다. 웹 결정 요청은 기존 웹 요청 한도 16 KiB. 페이지는 20개, page는 0부터, status를 지정하지 않은 웹 목록은 대기 먼저·최근 수정 순서다.

## 상태와 재전송

| 현재 상태 | 허용 작업 |
| --- | --- |
| 없음 | expectedRevision=0으로 업로드 → pending, revision=1 |
| pending | 같은 내용 재전송은 revision 유지. 수정은 expectedRevision 일치 시 revision+1. 승인 또는 사유 있는 거절 |
| approved | 후보 내용 수정 금지. MR 예약 또는 MR 예약 전 거절 |
| rejected | 내용·결정 수정 금지. 동일 결정자·이전 revision·동일 사유의 재전송만 변경 없이 반환 |
| mr_pending | 예약한 claimId로 MR 링크 기록. 다른 예약·거절·내용 수정 금지 |
| mr_created | 모든 변경 금지. 같은 claimId/url/iid/branch 재전송만 200, 다른 링크는 409 |

승인한 후보 내용은 고정된다. 여러 PC가 동시에 업로드하거나 여러 개발자가 같은 revision을 결정해도 변경은 한 번만 반영된다. 후보를 삭제하거나 원본 경기·카메라 로그를 변경하는 API는 없다.

## PC 연동 순서

1. `PUT /api/v1/motion-improve/pc/candidates/{key}`에 후보와 expectedRevision을 보낸다. 최초 0. 응답의 candidateKey/id/revision을 보관한다. 기존 pending 수치를 갱신할 때는 목록에서 현재 revision을 확인한다. 업로드 `status`는 무시된다.
2. `GET /api/v1/motion-improve/pc/candidates?status=approved&page=0`으로 승인 목록을 받는다. 목록 전체 페이지를 먼저 모은 후 처리한다. 처리 중 페이지를 이동하면 상태 변경 때문에 항목을 건너뛸 수 있다.
3. 작업별 UUID claimId와 결정적인 source branch를 PC 디스크에 먼저 저장한다. 예: `feature/S15P31A206-288-auto-<candidate UUID>`.
4. `POST /api/v1/motion-improve/pc/candidates/{key}/mr-claim`에 `{expectedRevision, claimId}`를 보낸다. 성공한 PC만 GitLab 작업을 시작한다. 409이면 MR을 만들지 않고 목록을 다시 확인한다.
5. 고정 source branch로 이미 존재하는 **열린/닫힌/병합된 MR 모두**를 확인한다. 기존 MR이 있으면 새로 만들지 않고 해당 링크를 사용한다. PC 작업 프로세스도 동일 작업 파일에 잠금을 걸어 중복 실행을 막는다.
6. MR 생성 후 `POST /api/v1/motion-improve/pc/candidates/{key}/mr`에 `{claimId, url, iid, branch}`를 보낸다. url은 설정된 프로젝트의 `/-/merge_requests/{iid}`와 정확히 일치해야 한다.

### 실패 복구

- HTTP 응답이 유실되면 같은 본문으로 재전송한다. MR 예약은 동일 claimId로 재요청할 수 있다.
- `status=mr_pending` 목록에서 중단된 예약을 조회할 수 있다. claimId는 PC 응답에만 나온다.
- MR 생성 성공 뒤 링크 저장이 실패하면 **기존 MR을 찾아 같은 링크를 재전송**한다.
- 예약은 자동 만료되지 않는다. 외부 GitLab 요청이 성공했는지 모르는 상태에서 다른 PC가 새 MR을 만들거나 웹이 거절하지 못하게 하기 위함이다. 장기 중단은 PC 실행 기록과 GitLab 상태를 대조하고 같은 예약으로 복구한다.
- 서버는 GitLab 상태를 직접 조회하지 않는다. PC가 알려준 링크가 실제 존재하는지 확인하는 책임은 PC에 있다.

## 웹

- `/dev-dashboard/motion-improve`: 상태별 후보·전후 수치·채택 규칙·실패 사례·결정자·결정 시각·MR 링크.
- 목록 API: `GET /api/v1/web/developer/motion-improve/candidates?status=&page=0` (전체는 status 파라미터 생략).
- 결정 API: `POST /api/v1/web/developer/motion-improve/candidates/{id}/decision`.
- 승인 `{decision:"approve", expectedRevision:1}`, 거절 `{decision:"reject", expectedRevision:1, reason:"검증 데이터 부족"}`.
- 409이면 기존 결정 버튼을 닫고 최신 목록을 다시 불러온다. 자동으로 새 revision에 승인을 재시도하지 않는다.

### 웹 PR #22 연동 확정 계약 (2026-11-16)

웹 화면은 기존 `/dev-dashboard?tab=motion-candidates`를 사용한다. 임시 `motion-improvement-candidates`, `/approve`, `/reject` 경로는 사용하지 않는다.
조회 응답은 `{items, total, page, limit}`이고 limit은 20이다. 필터는 소문자 `pending|approved|rejected|mr_pending|mr_created`이며 전체는 status를 생략한다.

| 화면 | 확정 응답 필드 |
| --- | --- |
| 후보 식별 | `id`(UUID), `candidateKey`(PC 키), `revision`(결정에 반드시 그대로 전송) |
| 제목 | `review.title` |
| 지표 | `review.metrics[]`: `label`, `before`, `after`, `unit`, `beforeText`, `afterText`, `differenceText` |
| 채택 규칙 | `review.rules[]`: `key`, `label`, `passed`, `value` — 항상 5줄 |
| 이전·추가 규칙 | `review.additionalRules[]` — 알려지지 않은 키도 버리지 않음 |
| 놓친 요청 | `review.missedRequests[]`: `id`, `description`, `details` |
| 거절 사유 / MR 링크 | `reason` / `mr.url` (`mr`은 링크 기록 전 null) |
| 검토자·시각 | `decidedBy`, `decidedByName`, `decidedAt` |

`review`는 **웹 목록·결정 응답에만** 추가하는 읽기 전용 표현이다. PC 응답과 업로드 형식, 저장 payload, payload_hash, 원본 로그는 변경하지 않는다.
숫자와 단위는 기존 table 셀에서 명확히 분리되는 경우만 제공한다. 복합 문자열·호환되지 않는 단위는 숫자값이 null이며 원문 `beforeText/afterText/differenceText`를 표시한다. `unit=null`은 단위 미수집이며 무단위나 0을 의미하지 않는다.
숫자 셀의 단위가 없고 항목명이 `분당 초` 또는 `뒤집힘`을 포함하면 각각 `초/분`, `회`로 해석한다. 임의의 단위를 추측하거나 성능 개선 여부를 재판정하지 않는다.

규칙 키는 threshold에서 `searchGain`, `othersNoDrop`, `offNoIncrease`, `holdoutGain`, `rowing`, rowingModel에서 `holdoutGain`, `holdoutNoDirDrop`, `holdoutOpposite`, `legacy`, `race` 순서다.
PC는 해당 종류의 5개 결과를 올린다. 기존 일부 규칙만 있는 후보도 보존·조회하며, 없거나 중복된 키는 `passed=null`로 표시한다. 미수집을 통과/실패로 간주하지 않는다. 이 보완으로 기존 승인 정책을 바꾸지는 않는다.
실패 요청 ID는 `후보 UUID:failure:원본 배열 인덱스`로 같은 revision에서 안정적이고 중복되지 않는다. description은 경기·날짜·요청·자리·조건·측정값·기준값 중 수집된 정보를 조합한다. 원본 객체는 details에 그대로 보존한다. 전체 경기 UUID가 없는 과거 자료도 삭제하거나 임의로 보충하지 않는다.

승인·거절 예시(경로의 ID는 PC 키가 아닌 응답 UUID):

```http
POST /api/v1/web/developer/motion-improve/candidates/28800000-0000-4000-8000-000000000001/decision
Content-Type: application/json
Origin: <WEB_ORIGIN과 정확히 같은 웹 주소>
X-CSRF-Token: <GET /api/v1/web/auth/session의 csrfToken>
Cookie: <브라우저가 기존 웹 세션 쿠키를 전송>

{"decision":"approve","expectedRevision":1}
```

거절 본문은 `{"decision":"reject","expectedRevision":1,"reason":"검증 날짜의 요청 수 부족"}`이다. CSRF 토큰은 세션 응답에서 받아 메모리에만 유지하고 브라우저는 same-origin 쿠키를 보낸다. PC 기계 토큰은 웹에 넣지 않는다.

| 상황 | 응답 |
| --- | --- |
| 비로그인 / 일반 계정 | 401 / 403 |
| 잘못된 Origin 또는 CSRF | 403 |
| 거절 사유 누락·공백·2,000자 초과 | 400 `REJECTION_REASON_REQUIRED` |
| 다른 사람이 결정했거나 PC가 갱신한 이전 revision | 409 `CANDIDATE_CHANGED` |
| 고정된 상태에 새로운 변경 시도 | 409 `CANDIDATE_IMMUTABLE` |
| 동일 결정자의 동일 결정·사유·직전 revision 재전송 | 200, 추가 변경 없음 |

승인 후 최신 revision으로 MR 예약 전 거절하는 것은 허용한다. MR 예약이 먼저 끝나면 거절은 409다. `mr_pending`은 MR 생성 작업 중이며 링크가 아직 없으므로 승인으로 표시하거나 다시 승인하지 않는다.

실행 가능한 샘플은 [PC 업로드 JSON](../../backend/src/test/resources/motion-candidate-upload.json), [웹 목록 응답 JSON](../../backend/src/test/resources/motion-candidate-web-page.json)에 있다. 가상 데이터이며 운영 경기·사용자 자료가 아니다. OpenAPI에도 목록·승인 응답 및 승인·거절 요청 예시가 포함돼 있다.
검증 환경·명령·브랜치와 통합 순서는 [웹 연동 검증 안내](motion-candidate-contract-verification.md)를 따른다.

## 튜토리얼 호환

`mapId=Tutorial`, `mapVersion=rulesVersion=local`, seats 4개, requests 빈 배열, highlight teams 2개를 기존 카메라 API로 받는다. raceEventId는 요약 JSON과 CSV #meta에 문자열/null로 보존한다. 서버는 연결 경기의 존재를 강제하지 않으므로 튜토리얼이 먼저 도착해도 된다.

튜토리얼 eventId는 경기와 별도 UUID. 첫 업로드 전에 raceEventId를 확정한다. null로 업로드한 뒤 같은 eventId의 raceEventId를 바꾸면 해시가 달라져 409다. 기존 미수집 필드와 원본 gzip은 변경하지 않는다.

대시보드 목록·통계·상세 카메라 지표·CSV는 Tutorial을 제외한다. `camera-recognition-report.py`는 **리포트 생성 단계에서만** 제외하므로 다운로드·캐시의 튜토리얼 데이터는 학습용으로 유지한다.

분당 10회 제한은 PC별이 아닌 계정별 업로드 시도 수이며 중복·실패도 포함한다. 튜토리얼+경기는 보통 2회지만 공유 계정 PC, 튜토리얼 반복, 오프라인 재전송이 몰리면 429가 가능하다. 현재 제한은 유지한다. 클라이언트는 Retry-After와 지수 백오프를 따르고 같은 계정의 업로드를 분산한다. 기본 디스크 한도 10 GiB, 최소 여유 5 GiB, 원본 최대 90일은 동일하다. 실제 사용량을 확인한 후 운영자가 조정한다.

## 검증 명령

독립 테스트 PostgreSQL의 DB_URL/DB_USERNAME/DB_PASSWORD만 설정한다.

```powershell
cd backend
./mvnw.cmd -Pintegration "-Dit.test=MotionImproveIntegrationIT,MotionImproveMigrationIntegrationIT,CameraLogIntegrationIT,LiveGameplayIntegrationIT,DeveloperAccessIntegrationIT" verify
cd ..
python scripts/validate-api-contract.py
python ai/reports/test_camera_report_tutorial.py
```

Windows에서 JVM 소켓 초기화가 실패하면 테스트 프로세스의 `JAVA_TOOL_OPTIONS=-Djava.net.preferIPv4Stack=true`를 설정한다.
