> **이전 온라인 MVP 문서**: 2026-10-30 로컬 4인 전환에서 변경된 인증·방·경기·랭킹 내용은 [현재 API 계약](local4-api-contract.md)이 우선한다. 이 문서는 이전 구현/이관 참조용이다.

# 1차 MVP API 및 이벤트 계약

- Story: [S15P31A206-94](https://ssafy.atlassian.net/browse/S15P31A206-94)
- 버전: `0.4.0-draft`, 2026-10-28. **기존 21개 API·Unity 호출 계층은 develop 병합 완료. Google 로그인 4개 API를 추가하며, 설정·검증 범위는 [Google 로그인 안내](../development/google-login-guide.md)를 따른다.**
- 요구사항 기준: [다운로드형 Unity 앱 MVP 범위](../planning/mvp-scope.md)
- HTTP 계약: [openapi.yaml](openapi.yaml), OpenAPI 3.0.3
- 기반: `develop` `378ad8b`에서 시작한 기능 브랜치 묶음. `StrokeEvent.cs`는 1차 로컬 이벤트 계약으로 수정했다. [호출 안내](../development/unity-api-guide.md)와 [MR 인계표](../development/api-integration-handoff.md)를 따른다.

## 확정한 백엔드 구성 (2026-10-26)

### Google 로그인 추가 (Story 126)

| API | 인증 | 역할 |
| --- | --- | --- |
| `POST /auth/google/start` | 공개 | loopback 주소·S256 challenge를 받아 5분짜리 시도와 브라우저 URL 발급 |
| `POST /auth/google/exchange` | 공개 | 일회용 시도·state·인가 코드·verifier 검증, 기존 계정 세션 또는 10분짜리 최초 가입 티켓 반환 |
| `POST /auth/google/register` | 가입 티켓 | 최초 팀명으로 계정·팀·Google 연결 생성 및 기존 형식의 AuthSession 발급 |
| `POST /auth/google/link` | Bearer + 기존 비밀번호 재확인 | Google 가입 티켓을 현재 이메일 계정에 명시적으로 연결 |

기존 이메일 가입·로그인 계약은 유지한다. Google의 `sub`가 식별 기준이며 동일 이메일 자동 병합은 하지 않는다. 최초 가입 티켓은 게임 접근 권한이 없다. Google 설정이 비어 있으면 시작 요청만 `503 GOOGLE_NOT_CONFIGURED`로 응답하고 이메일 인증은 계속 제공한다. 요청 본문 16 KiB·IP당 분당 60회 인증 제한에 위 4개 요청도 포함된다. 필드·응답 분기·오류는 OpenAPI를 기준으로 한다.

사용자 승인으로 **Java 21 + Spring Boot(Spring MVC) + PostgreSQL**, 하나의 서버 내부에서 기능별 모듈을 분리하는 구성을 채택했다. Redis 없이 인증·게임 상태·멱등 응답·로그·검증 작업·랭킹을 PostgreSQL에 보관한다.

| 구간 | 포트·주소 | 적용 |
| --- | --- | --- |
| 로컬 Unity → API | `http://localhost:8080/api/v1` | 개발 환경 |
| 외부 Unity → HTTPS 진입점 | TCP 443 | 운영 인증서·도메인 설정 후 사용 |
| HTTPS 진입점 → Spring Boot | 내부 TCP 8080 | 외부에 직접 공개하지 않음 |
| Spring Boot → PostgreSQL | 내부 TCP 5432 | 운영 DB는 내부망에서만 접속 |

서버 기반 [S15P31A206-95](https://ssafy.atlassian.net/browse/S15P31A206-95)와 인증 [S15P31A206-114](https://ssafy.atlassian.net/browse/S15P31A206-114)를 이어 방·맵·판·로그·결과·랭킹·릴리스 API를 구현했다. 드라이버·Flyway·Security 버전은 Spring Boot dependency management를 따른다. 아래 v0 제한값은 개발 기본값으로 적용했으며 실제 게임 품질 기준과 콘텐츠 등록은 팀 확인이 필요하다.

## 1. 흐름과 책임

```mermaid
sequenceDiagram
    participant U as Unity 앱
    participant A as 로컬 카메라·AI
    participant S as 메인 API 서버
    U->>S: 회원가입 → 로그인
    S-->>U: 계정·팀·Access/Refresh 토큰
    U->>A: 카메라 확인·2인 자리 유지
    A-->>U: 미리보기·인식 상태 (로컬)
    U->>S: 방 생성 → 맵 목록 조회
    U->>S: 선택한 맵·규칙 버전으로 판 생성
    S-->>U: READY 판·제출 토큰
    U->>U: 씬 로딩·준비·카운트다운
    U->>S: 판 시작
    S-->>U: RUNNING·제출 마감 시각
    U->>U: 응답 수신 후 로컬 레이스 시계 시작
    A-->>U: 스트로크·제스처·인식 상태
    U->>U: 배 이동·체크포인트·완주
    U->>S: 로그 배치 업로드 → 결과 제출
    S-->>U: 202 PENDING (접수)
    U->>S: 결과 상태 조회
    S-->>U: ACCEPTED / HELD / REJECTED
    U->>S: 맵·규칙·기간별 랭킹 조회
```

화면 하단 미리보기와 모션 처리는 로컬이다. `POST /races/{raceId}/start` 성공 응답을 받은 뒤 레이스 경과 시간을 0으로 시작하고 조작을 허용한다. 응답 전에는 출발하지 않는다. 게임 로직·물리·완주 판정은 Unity가 수행하며 서버는 기록의 일관성과 제출 자격을 검증한다.

## 2. 공통 규칙

| 항목 | 계약 |
| --- | --- |
| Base URL | 배포 주소 + `/api/v1`. OpenAPI의 `api.example.invalid`는 실행할 서버가 아닌 자리표시자다. |
| 전송 | HTTPS, UTF-8 JSON, 필드 `camelCase`, enum `UPPER_SNAKE_CASE` |
| 식별자 | 사용자·팀·방·판·결과는 서버가 발급한 UUID. 맵 ID는 공개 slug. |
| 시각 | 서버 시각은 RFC 3339 UTC 문자열. 경과 시간은 정수 밀리초. |
| 인증 | 기본 `Authorization: Bearer <accessToken>`. 공개 API는 OpenAPI에서 `security: []`. |
| 소유권 | 방·판·로그·결과는 로그인 계정 소유만 접근. 다른 소유자의 ID와 존재하지 않는 ID는 모두 404. |
| 성공 | 각 응답 DTO를 그대로 반환. 204는 본문 없음. 202는 검증 완료가 아닌 접수 완료. |
| 오류 | `{code, message, requestId, details: [{field, reason}]}`. 선택적 `context`에 본인 roomId/raceId 또는 missingBatchIndices를 제공. 클라이언트는 `code`로 분기하고 모르는 코드는 일반 오류로 처리. |
| 진단 | 모든 응답에 `X-Request-Id`. 토큰·비밀번호·원본 영상은 애플리케이션 로그에 기록하지 않음. |
| 호환성 | 응답의 모르는 필드는 무시. 요청의 모르는 필드는 422. URL major version 또는 스키마 버전으로 호환성 변경 관리. |

금액이나 실제 물리 힘을 나타내는 필드는 없다. `intensity01`은 로컬에서 보정한 동작 강도일 뿐 추진력 확정값이 아니다. 순위 시간은 부동소수 초가 아닌 `durationMs`를 사용한다.

## 3. API 목록

모든 경로 앞에 `/api/v1`을 붙인다. 상세 필수 필드·상한·응답 예시는 OpenAPI를 따른다.

| 기능 | 메서드·경로 | 성공 | 핵심 규칙 |
| --- | --- | --- | --- |
| 설치 파일 정보 | `GET /client-releases/latest` | 200 | 공개. `platform`, `architecture`별 다운로드 URL·버전·SHA-256. 해당 빌드가 없으면 404. |
| 회원가입 | `POST /auth/register` | 201 | 공개. 이메일·비밀번호·팀명. 가입 후 별도 로그인. |
| 로그인 | `POST /auth/login` | 200 | 공개. 계정 정보와 Access/Refresh 토큰. |
| 토큰 갱신 | `POST /auth/refresh` | 200 | 공개 경로지만 Refresh 토큰 필수. 토큰 회전. |
| 로그아웃 | `POST /auth/logout` | 204 | Refresh 토큰으로 해당 로그인 세션 폐기. 반복 호출도 204. |
| 내 정보 | `GET /users/me` | 200 | 계정·팀 반환. |
| 선택 가능 맵 | `GET /maps` | 200 | 활성 맵의 ID·버전·규칙·체크포인트 목록. |
| 특정 맵 버전 | `GET /maps/{mapId}/versions/{mapVersion}` | 200 | 활성 여부를 포함한 불변 버전 정보. |
| 방 생성 | `POST /rooms` | 201 | 계정당 OPEN 방 하나. `Idempotency-Key` 필수. |
| 현재 방 복구 | `GET /rooms/current` | 200 | `{room: null}` 또는 현재 OPEN 방. |
| 방 조회 | `GET /rooms/{roomId}` | 200 | 방 상태·활성 판 ID. |
| 방 종료 | `DELETE /rooms/{roomId}` | 204 | 물리 삭제가 아닌 CLOSED 전환. 활성 판 중단. |
| 판 생성·맵 선택 확정 | `POST /rooms/{roomId}/races` | 201 | 맵·규칙·클라이언트 버전 검증. READY 판과 제출 토큰 발급. |
| 판 조회 | `GET /races/{raceId}` | 200 | 상태·고정 맵·버전·마감 시각. 제출 토큰은 노출하지 않음. |
| 판 시작 | `POST /races/{raceId}/start` | 200 | READY → RUNNING. 시작 재시도로 시간을 연장하지 않음. |
| 판 중단 | `POST /races/{raceId}/abort` | 200 | READY/RUNNING → ABORTED. 중복 중단 허용. |
| 로그 배치 업로드 | `PUT /races/{raceId}/log-batches/{batchIndex}` | 200 | 인덱스별 불변 배치. 같은 내용 재전송 허용. |
| 업로드 상태 복구 | `GET /races/{raceId}/log-batches` | 200 | 접수된 인덱스·이벤트 수 목록. 원본 로그 공개 조회 아님. |
| 결과 접수 | `POST /races/{raceId}/result` | 202 | Bearer + `X-Race-Token` + `Idempotency-Key`. 로그를 동결하고 검증 예약. |
| 결과 상태 조회 | `GET /races/{raceId}/result` | 200 | 검증 상태와 서버 계산 통계. 미제출 판은 404. |
| 랭킹 조회 | `GET /leaderboards` | 200 | 공개. 맵·맵 버전·규칙 버전·기간별 상위 목록. 유효한 Bearer가 있으면 내 주변 순위도 반환. |

맵 선택은 READY 판 생성 시 서버에 확정한다. 다른 맵으로 바꾸려면 READY 판을 중단하고 새 판을 생성한다. 앱의 씬·리소스에 서버가 제공한 맵 버전이 없으면 다운로드 안내 후 시작을 막는다. 맵 바이너리를 이 API에서 전송하지 않는다.

## 4. 인증과 팀

- v0 제안을 인증 개발 기본값으로 적용: 계정 하나와 팀 하나가 1:1. 2P는 회원 계정이 아닌 로컬 슬롯이며 같은 계정의 기록에 참여한다. 운영 정책 최종 승인과 구분한다.
- 이메일은 앞뒤 공백 제거·소문자 변환 후 고유 비교한다. 이메일 local-part까지 소문자로 다루는 것은 이번 서비스의 명시적인 가입 정책 제안이다.
- 팀명은 NFC 정규화·앞뒤 공백 제거 후 2~10 Unicode code point, 한글·영문·숫자·밑줄만 허용한다. 고유 키 비교는 영문 대소문자를 구분하지 않는다. 길이는 C# UTF-16 `Length`와 다를 수 있다. 금칙어 목록은 운영 정책으로 별도 확정한다.
- 비밀번호는 12~128 code point 제안. 잘라내거나 trim·대소문자 변환하지 않는다. 서버는 비밀번호 전용 해시로 보관한다. 이메일 또는 비밀번호가 틀린 로그인은 같은 `INVALID_CREDENTIALS`를 반환한다.
- Access 토큰 15분, Refresh·로그인 세션은 로그인 시점부터 절대 7일을 개발 기본값으로 적용한다. 환경변수로 조정하며 갱신으로 세션 수명을 연장하지 않는다. 실제 만료는 응답의 `expiresAt`을 따른다. 갱신은 한 번에 하나만 수행하며 Refresh 토큰은 매번 교체한다. 폐기된 토큰 재사용 시 그 로그인 세션의 토큰 묶음을 폐기한다. 이전 Access는 자신의 만료 전까지 유효하되 세션 폐기 시 함께 차단한다.
- 갱신 응답 유실로 새 토큰을 받지 못하면 기존 Refresh 토큰을 반복 재시도하지 않고 재로그인한다. 다른 API에서 401이면 갱신 한 번 후 같은 멱등 키·본문으로 한 번 재전송한다.
- 로그아웃은 해당 토큰 묶음의 Access/Refresh를 즉시 무효화하고 그 로그인 세션에서 만든 OPEN 방을 종료한다. 세션 식별·폐기 상태를 인증 검증에서 확인한다. 다른 로그인 세션의 방은 종료하지 않는다.
- Story 96의 동기 `AuthSessionRevoked` 처리로 세션 무효화와 해당 OPEN 방 종료·미접수 판 중단을 같은 트랜잭션에서 실행한다.
- 인증 POST는 본문 최대 16 KiB, IP별 합산 분당 60회 개발 기본값(설정 가능)이며 초과 시 413 또는 429/Retry-After를 반환한다. 프록시 환경의 IP 구분·제한 적용은 [인증 안내](../development/auth-guide.md)의 운영 연결 조건을 따른다.
- Refresh 토큰은 OS 보안 저장소, Access 토큰은 가능하면 메모리에 보관한다. PlayerPrefs·Git·로그에 평문 비밀을 저장하지 않는다.
- 후속 구현인 [회원가입 이메일 인증](../development/signup-email-verification.md)과 [비밀번호 재설정](../development/password-reset.md)은 최신 계약을 따른다. 팀명 변경·탈퇴 API는 이 흐름에 포함하지 않는다.

## 5. 방·판 상태와 식별자

| 개체 | 수명과 의미 |
| --- | --- |
| `userId`, `teamId` | 인증 계정과 랭킹 소유권. 요청 본문에서 임의 소유자를 받지 않고 인증 정보로 결정. |
| `roomId` | 한 계정의 플레이 세션. 다시하기에 재사용. OPEN / CLOSED. |
| `raceId` | 한 번의 플레이 시도. 맵·맵 버전·규칙 버전·클라이언트 버전을 생성 시 고정. |
| `submissionToken` | 서버가 생성한 충분한 엔트로피의 불투명 토큰. 생성 응답에만 제공하고 결과 제출 시 사용. 인증 토큰과 별개. |
| `resultId` | race당 최대 하나인 결과. 검증 상태와 랭킹을 연결. |

```mermaid
stateDiagram-v2
    [*] --> READY: 판 생성
    READY --> RUNNING: 시작 성공
    READY --> ABORTED: 중단·방 종료
    READY --> EXPIRED: 준비 만료
    RUNNING --> FINISHED: 결과 접수·로그 동결
    RUNNING --> ABORTED: 중단·방 종료
    RUNNING --> EXPIRED: 제출 마감 경과
```

- OPEN 방은 계정당 하나, READY/RUNNING 판은 방당 하나. 동시 요청도 DB 제약·트랜잭션으로 보장한다. 충돌하면 409와 기존 소유자 자신의 방/판 ID를 반환한다.
- `room.currentRaceId`는 활성 판만 가리킨다. FINISHED/ABORTED/EXPIRED 시 null. 검증 중인 이전 결과가 있어도 새 판을 만들 수 있다.
- `room.expiresAt`은 활성 판이 없을 때의 만료다. 활성 판이 있으면 판 마감까지 방을 유지한다. 판 종료 시 방 유효 시간을 갱신한다. 조회·랭킹 폴링만으로 방 만료를 연장하지 않는다.
- READY 판은 `readyExpiresAt` 전에 시작해야 한다. RUNNING은 `submissionDeadline` 전에 결과 제출이 접수되어야 한다. 정각 이상은 만료로 처리하며 백그라운드 정리 지연과 무관하게 요청 트랜잭션에서 검사한다.
- 시작 시 서버 `startedAt`과 `submissionDeadline = startedAt + raceTimeoutMs + submissionGraceMs`를 저장한다. 앱은 성공 응답 수신 시 단조 증가 시계를 0으로 시작한다. 서버 시각은 플레이 타이머 기준이 아니다.
- `durationMs`에는 인식 끊김·긴급 탈출·프레임 정지 시간이 포함된다. 게임 pause로 랭킹 시계를 멈추지 않는다. 앱 재시작으로 로컬 시계·로그가 유실되면 진행 중 판을 이어서 랭킹에 등록하지 않고 중단 후 새 판을 만든다.
- 방 종료·로그아웃·판 중단은 아직 접수하지 않은 결과를 막는다. 이미 접수한 결과의 검증·랭킹은 방을 닫아도 유지한다.
- `FINISHED`는 제출 종료이며 검증 통과가 아니다. 결과 상태는 별도로 `PENDING → ACCEPTED / HELD / REJECTED`. HELD의 운영 검토 후 ACCEPTED/REJECTED 변경은 감사 기록과 함께 후속 운영 기능에서 수행한다.

## 6. 로그·결과·중복 제출

### 로그 계약

원본 영상·사진·전체 관절 배열을 업로드하지 않는다. v0 서버 로그는 `STROKE`, `TRACKING`, `CHECKPOINT`, `RESET` 이벤트만 받는다. 준비·보정·UI 제스처는 로컬 이벤트이며 모든 인식 프레임을 로그로 보내지 않는다.

- 레이스 전체에서 `sequence`는 0부터 연속 증가한다. 두 플레이어 이벤트를 Unity의 한 큐에서 합친 순서다.
- `elapsedMs`는 레이스 시작 후 정수 밀리초이며 sequence 순서로 감소하지 않는다. 같은 프레임·같은 시각은 허용한다.
- `STROKE`: 슬롯 1/2, 전진/후진, 보정 강도·신뢰도. 슬롯 1은 왼쪽 노, 슬롯 2는 오른쪽 노. 서버가 위치나 실제 사람 신원을 판별했다고 간주하지 않는다.
- `TRACKING`: 슬롯별 인식 LOST/RESTORED. 상태 변화만 보낸다.
- `CHECKPOINT`: 맵 버전에 정의된 checkpoint ID. 마지막 항목은 결승선이다. RESET 후 이미 방문한 checkpoint 재방문을 허용하되 필수 checkpoint를 건너뛸 수 없다.
- `RESET`: 긴급 탈출 또는 코스 이탈, 복귀 checkpoint ID. 출발점 복귀는 `START`.
- 배치 인덱스는 0부터 연속. 배치 최대 500 이벤트·256 KiB, 판당 최대 64배치는 v0 상한 제안이다. 전송 순서는 달라도 최종 검증은 batchIndex·sequence 순으로 수행한다.
- 업로드는 RUNNING 동안과 제출 마감 전에 한다. 게임 중 모아서 보내거나 완주 후 한꺼번에 보내도 되며 실시간 업로드를 배 이동의 조건으로 삼지 않는다.
- 같은 race/batchIndex의 같은 JSON 값은 200 재응답, 다른 내용은 `409 LOG_BATCH_CONFLICT`. JSON 키 순서와 숫자의 동등 표현은 무시하되 배열 순서는 보존한다. 서버가 정규화한 내용의 SHA-256을 접수증으로 반환한다.
- 결과가 접수되면 로그 변경을 금지한다. 이미 있는 동일 배치 재요청은 접수증을 반환하되 새 인덱스나 다른 내용은 409. 데이터 보존은 삭제 정책까지이며 멱등 재전송 때문에 보존 기간을 늘리지 않는다.

### 결과 예시

아래 판·토큰·UUID는 예시다. 실제 값은 생성 응답을 사용한다.

```http
POST /api/v1/races/33333333-3333-4333-8333-333333333333/result
Authorization: Bearer <accessToken>
X-Race-Token: <submissionToken>
Idempotency-Key: 77777777-7777-4777-8777-777777777777
Content-Type: application/json
```

```json
{
  "durationMs": 103420,
  "logBatchCount": 1
}
```

```json
{
  "resultId": "44444444-4444-4444-8444-444444444444",
  "raceId": "33333333-3333-4333-8333-333333333333",
  "status": "PENDING",
  "submittedAt": "2026-10-26T04:02:00Z"
}
```

1. 현재 인증 계정의 판인지와 제출 토큰을 확인한다.
2. 이미 접수한 동일 결과는 최초 202 응답을 재사용한다. 다른 내용은 409. 이 재응답은 방 종료·판 마감 후에도 가능하며 새로운 기록을 만들지 않는다.
3. 첫 제출이라면 RUNNING·기한·형식과 배치 0..N-1 존재를 검사한다. 로그 누락·개수 오류는 409/422로 반환하고 제출 토큰을 소비하지 않는다.
4. 한 트랜잭션에서 race당 하나인 결과 생성, 로그 동결, 제출 토큰 소비, FINISHED 전환, 검증 작업 예약을 보장한다. 검증 작업은 결과 ID로 멱등 처리한다.
5. 202 후 `/result`를 조회한다. `Retry-After`를 따르며 완료까지 2~10초 간격으로 백오프한다. 검증 중 화면을 닫아도 결과는 유지된다.

### 멱등성과 재시도

`POST /rooms`, 판 생성, 판 시작, 결과 제출은 UUID 형식 `Idempotency-Key`가 필수다. 범위는 **인증 계정 + HTTP 메서드 + 실제 경로 + 키**이며 같은 키와 다른 JSON 값은 409다. 인증·소유권을 확인한 뒤 원래 상태 검사를 반복하기 전에 기존 성공 응답을 복원한다. 동시 처리 중이면 409 `REQUEST_IN_PROGRESS`와 `Retry-After`를 반환한다.

키·성공 응답 보관은 최소 24시간 제안이다. 토큰을 포함한 판 생성 응답은 암호화 보관한다. 보관 기간 밖에서도 판당 결과 하나·로그 배치 불변 제약은 유지한다. 결과 제출의 동일성은 저장된 결과·본문·토큰 해시로 확인한다. 시작 재호출은 새 startedAt을 만들지 않는다. 방/판 생성의 보관 기간이 지난 불명확한 재시도는 `GET /rooms/current`와 판 조회로 복구한 뒤 새 동작을 결정한다.

네트워크 단절·408·429·5xx는 **동일 키·동일 본문**으로 재시도한다. 429의 `Retry-After`를 우선한다. 409는 code에 따라 복구하고 무한 재시도하지 않는다. 클라이언트는 결과 접수 전까지 로그를 보존하되 응답 유실 시 새 판 ID로 같은 기록을 제출하지 않는다.

## 7. 서버 검증과 랭킹

### 검증 단계

| 단계 | 처리 |
| --- | --- |
| 요청 거부 | 인증·권한·토큰·JSON·로그 누락·만료는 HTTP 오류. 결과 미생성. |
| REJECTED | sequence 누락, 경과 시간 역전/범위 초과, checkpoint 누락·순서 위반, 불가능한 맵/규칙 관계 등 명백한 계약 위반. |
| HELD | 비정상 스트로크 주기·인식 품질·서버 시간 대비 의심 기록 등 검토가 필요한 사례. 랭킹 제외. |
| ACCEPTED | 계약과 합의한 검증 규칙 통과. 서버 계산 통계와 기록을 랭킹에 반영. |

서버는 제출된 최종 시간·싱크율만 신뢰하지 않는다. 스트로크 수와 싱크율은 로그에서 계산한다. v0 싱크율 제안은 `2 × pairedStrokes / totalStrokes`이며 0개면 0이다. 전진 스트로크끼리, 후진 스트로크끼리 각각 elapsedMs·sequence 순으로 정렬하여 두 슬롯의 큐 맨 앞을 비교한다. 차이가 `syncWindowMs` 이하면 한 쌍으로 소비하고, 아니면 더 이른 한 이벤트를 미짝으로 소비한다. 각 이벤트는 최대 한 쌍에만 사용하고 멈춤은 스트로크로 세지 않는다. 반대 방향은 짝짓지 않는다.

`durationMs <= raceTimeoutMs`, 마지막 checkpoint 시각 <= durationMs, 모든 로그 시각 <= durationMs를 확인한다. 서버 수신 경과 시간보다 클라이언트 duration이 긴 모순에는 측정 오차 허용값을 적용하여 검증한다. 네트워크 지연만으로 빠른 기록을 확정하거나 유효 시간을 보정해주지 않는다. 미확정 임계값은 아래 검토 목록에서 정한다.

**이 검증은 이벤트·시간의 일관성 검사다.** 클라이언트와 로그를 함께 변조하는 공격, 실제 두 사람이 있었는지, 물리 경로 전체의 정당성까지 보증하지 않는다. 서버 물리 재시뮬레이션·영상 재생 방지 모델·스켈레톤 검토는 별도 검증 범위이며 구현하지 않은 기능을 치팅 방지 완료로 표시하지 않는다.

### 랭킹 규칙

- `mapId + mapVersion + rulesVersion + period`별 보드. 다른 맵·규칙 버전의 시간을 한 보드에 섞지 않는다.
- ACCEPTED만 포함한다. 팀 이름이 아닌 불변 `teamId`를 식별자로 사용하고 한 팀의 해당 기간 최고 기록만 유지한다.
- 우선순위: `durationMs ASC → syncRate DESC → submittedAt ASC → resultId 사전순`. 팀 최고 기록 선택도 같은 기준이며 최종 순위는 1부터 중복 없는 순번이다.
- `DAILY`, `WEEKLY`, `ALL_TIME`. 기간 경계는 **Asia/Seoul**, 일간 00:00~다음날 00:00, 주간 월요일 00:00~다음 월요일 00:00, 시작 포함·끝 제외다.
- 기간 귀속은 **첫 결과 접수의 서버 submittedAt**이다. 검증이 다음날 끝나도 원래 기간으로 반영한다. 클라이언트 시각·검증 완료 시각을 사용하지 않는다.
- `date=YYYY-MM-DD`는 서울 달력 날짜. 생략 시 서울 오늘, 주간은 해당 날짜가 속한 주, ALL_TIME에 date를 보내면 400이다. 응답 `periodStart`/`periodEnd`는 UTC이며 ALL_TIME은 null이다.
- 상위 `limit`개(기본 3, 최대 100)와 인증된 팀의 `myEntry`, 앞뒤 2팀의 `neighbors`를 **동일 DB 스냅샷**에서 반환한다. 상위 목록과 주변 목록이 겹칠 수 있으며 UI는 teamId로 중복 제거한다. 본인 기록이 없거나 익명 조회면 `myEntry: null`, `neighbors: []`.
- 기본은 결과 검증 완료 후 GET, 랭킹 화면이 열려 있을 때 5초 폴링 제안. 실시간 push는 이번 HTTP 계약의 필수 조건이 아니다. `asOf`는 조회 스냅샷 시각이다.
- 결과의 ACCEPTED와 랭킹 반영은 같은 트랜잭션 또는 같은 권위 데이터 조회로 일관성을 보장한다. ACCEPTED인데 집계 지연으로 기록이 누락되는 방식을 사용하려면 별도 상태 계약이 필요하다.

## 8. 로컬 이벤트 계약

이 절은 HTTP endpoint가 아니다. 프로세스 내부 호출인지 로컬 IPC인지는 AI 통합 검증 후 정한다. 원격 WebSocket 주소를 기본값으로 두지 않는다. OpenAPI의 `x-local-events`에 타입 스키마를 연결했다.

공통: `schemaVersion: 1`, `sequence`, `capturedAtMs`, `playerSlot: 1|2`. `capturedAtMs`는 **공유된 단조 증가 시계의 밀리초**다. 별도 AI 프로세스는 동일 epoch/offset을 합의하고 변환한다. UNIX 시각이나 서로 다른 프로세스 시작 시각을 그대로 섞지 않는다. Unity가 입력을 모아 판별 `elapsedMs`와 업로드 sequence로 바꾼다. 준비 구간 이벤트는 판 로그에 포함하지 않는다.

| 이벤트 | 필드 | 소비자 |
| --- | --- | --- |
| `motion.stroke` | direction, intensity01, confidence01 | Gameplay 입력. 보정 강도와 추진력의 관계는 맵 rulesVersion에서 결정. |
| `motion.tracking` | state=TRACKED/LOST, confidence01 | UI·게임 입력 차단/복귀. 미인식 시 새로운 stroke를 생성하지 않음. |
| `motion.gesture` | gesture=READY/CONFIRM/ESCAPE, phase=STARTED/ENDED | 준비·확인·긴급 탈출. 유지 시간·두 사람 동시 조건은 Unity가 평가. |

```json
{
  "schemaVersion": 1,
  "sequence": 42,
  "capturedAtMs": 51234,
  "playerSlot": 1,
  "direction": "FORWARD",
  "intensity01": 0.8,
  "confidence01": 0.95
}
```

`motion.stroke` 예시이며 이벤트 이름은 전달 채널에서 지정한다. 1P/2P를 포즈 추정 결과 배열 순서로 재배정하지 않는다. 로컬 카메라에 두 사람이 잡혔다는 사실은 서버가 검증한 신원 정보가 아니다. 같은 슬롯의 중복/과거 sequence는 버리고 상태 복구 시 슬롯을 유지한다. 초기 AI sequence와 업로드용 race sequence는 별개다.

## 9. 주요 오류와 클라이언트 처리

| HTTP | 대표 code | 처리 |
| --- | --- | --- |
| 400 | MALFORMED_REQUEST, INVALID_PERIOD_DATE | JSON/쿼리 형식 수정. |
| 401 | INVALID_CREDENTIALS, ACCESS_TOKEN_EXPIRED, REFRESH_TOKEN_INVALID | 로그인 안내 또는 토큰 갱신. |
| 403 | RACE_TOKEN_INVALID, ACCOUNT_DISABLED | 토큰 확인 또는 계정 안내. 새 키로 우회 제출하지 않음. |
| 404 | RESOURCE_NOT_FOUND, RESULT_NOT_SUBMITTED, RELEASE_NOT_FOUND | 대상·접수 상태 확인. |
| 409 | ACTIVE_ROOM_EXISTS, ACTIVE_RACE_EXISTS, INVALID_RACE_STATE | 본인 방·판 조회 후 계속/중단 선택. |
| 409 | MAP_VERSION_MISMATCH, RULES_VERSION_MISMATCH | 맵 목록 갱신·앱 버전 확인. |
| 409 | IDEMPOTENCY_CONFLICT, LOG_BATCH_CONFLICT, RESULT_CONFLICT | 같은 동작에 다른 내용을 보내지 않음. |
| 409 | LOG_BATCHES_MISSING, REQUEST_IN_PROGRESS | 누락 배치 전송 후 재제출 / Retry-After 후 같은 키 재시도. |
| 410 | ROOM_EXPIRED, RACE_EXPIRED | 만료된 방·판 새로 생성. 기존 시간·기록 재사용 금지. |
| 413 | PAYLOAD_TOO_LARGE | 업로드 전에 배치를 상한 이하로 분할. 이미 접수한 배치는 수정하지 않음. |
| 422 | VALIDATION_FAILED, CLIENT_VERSION_UNSUPPORTED | 필드 오류 안내 또는 앱 업데이트. |
| 429 | RATE_LIMITED | Retry-After 후 재시도. |
| 503 | SERVICE_UNAVAILABLE | 동일 키로 백오프 재시도. |

## 10. v0 제안값과 미정 사항

사용자 흐름은 94번 요구사항을 따른다. 아래는 **계약 검토용 제안값**이며 팀·AI 측정 결과로 변경할 수 있다. 실제 구현은 서버 응답·맵 버전의 값을 사용하며 Unity에 별도 상수를 복사하지 않는다.

| 항목 | v0 제안/결정 필요 |
| --- | --- |
| 계정·팀 | 1:1, 2P 추가 로그인 없음, 가입 시 팀명 고유 |
| 토큰 | Access 15분 / Refresh 7일, 회전·재사용 탐지 |
| 방 유휴 만료 / READY 유효 시간 | 30분 / 5분 |
| 레이스 타임아웃 / 제출 유예 | 맵별 300000ms / 30000ms 예시. 인증 갱신·로그 업로드도 기한 내 완료. |
| 로그 제한 | 배치 500 이벤트·256 KiB, 판당 64배치 |
| 서버 HTTP·타이밍 허용 오차 | 지원 네트워크에서 측정 후 확정. 임계값 없이 임의 거절하지 않음. |
| 싱크 시간·추진력·리셋 | map.rulesVersion으로 고정. 기존 0.25초·15초/20초 등은 예시이고 팀 확정 필요. |
| 결과·로그 보관 | 보관 기간·삭제·탈퇴 처리·HELD 검토 책임자 합의 필요. |
| 설치 파일 | OS·CPU·최소 버전·배포 URL·서명/체크섬 관리 담당 확정 필요. API 예시는 실제 배포가 아님. |

## 11. 구현 인수 시나리오

아래 항목은 구현의 인수 조건이다. 실제 통과한 자동 검증과 미검증 영역은 [MR 인계표](../development/api-integration-handoff.md)의 검증 기록에서 구분한다.

1. 가입 → 로그인 → 카메라 확인 → 방 → 맵 → 판 → 시작 → 로그 → 제출 → 검증 → 랭킹까지 같은 계정·판 ID로 연결된다.
2. 카메라 권한 거부·1인 미인식은 로컬에서 시작을 막고, 서버 요청만으로 카메라 확인 완료를 증명했다고 표시하지 않는다.
3. 다른 계정의 방·판·로그·결과는 조회·변경할 수 없다.
4. 같은 멱등 키의 동시/응답 유실 재시도에도 방·판·결과가 중복 생성되지 않는다. 다른 본문은 충돌한다.
5. 잘못된 제출 토큰, 시작 전 제출, 만료, 누락 로그, 로그 역전·checkpoint 누락, 동결 후 변경을 구분 처리한다.
6. READY 맵 변경은 중단·새 판 생성으로 처리하고, 한 판의 맵·규칙·클라이언트 버전은 바뀌지 않는다.
7. 서버 오류·토큰 만료 후 결과 재전송은 같은 기록을 복구한다. 앱 재시작으로 시계가 유실된 판은 랭킹용으로 이어가지 않는다.
8. HELD/REJECTED/PENDING은 랭킹에서 제외된다. 동점·최고 기록 갱신·맵 버전 분리·자정과 월요일 경계를 검증한다.
9. 결과 접수 후 방을 닫아도 검증이 완료되며, 같은 방 다시하기는 새 raceId를 쓴다.
10. 원본 영상·비밀번호·토큰이 서버 로그·업로드에 포함되지 않는다.

## 12. 명세 검증

OpenAPI는 [공식 3.0.3 사양](https://spec.openapis.org/oas/v3.0.3)에 맞춰 작성한다. 저장소의 `scripts/validate-api-contract.py`는 문서 구조·참조·명세 예시와 흐름의 식별자/시간 일관성을 검증한다. API 서버 구현·네트워크 호출·Unity 빌드는 실행하지 않는다.

```bash
python -m pip install -r tests/api-contract-requirements.txt
python scripts/validate-api-contract.py
```

2026-10-26 검증: Python 3.14, OpenAPI validators 0.9.0에서 **21개 operation, 예시 62개, 거부해야 할 입력 9개, 예시 흐름의 ID·시각·통계, 로컬 링크 26개**를 확인했다. `git diff --check`도 통과했다. 이벤트 예시는 계약 설명용 합성 데이터이며 실제 카메라·게임 물리·서버의 검증 결과가 아니다.

검토 후 URL·필드·게임 정책이 바뀌면 Markdown·OpenAPI·예시를 같은 MR에서 수정한다. Story 완료에는 담당자 검토와 MR 병합도 필요하다.


## 로컬 4인 계정 전환 (S15P31A206-127)

신규 자체 가입은 `email`, `password`, `displayName`, Google 가입은 `registrationToken`, `displayName`을 보낸다.
표시 이름은 NFC·trim 후 2~40 Unicode code point이고 제어/format 문자는 금지하며 중복을 허용한다.
이메일 유일성과 비밀번호·토큰 정책은 유지한다. 계정 응답에 `displayName`이 추가된다.
이전 `teamName` 단독 가입은 임시 호환 경로로 팀을 만들지만 새 `displayName` 가입은 팀을 만들지 않는다.
두 필드를 함께 보내면 정규화한 값이 같아야 하며 새 가입 경로로 처리한다.
`teamId`/`teamName` 응답은 nullable·deprecated이다. 팀 없는 계정의 기존 방 생성은 409 `LEGACY_TEAM_REQUIRED`다.
V12는 기존 팀명을 표시 이름으로 이관하고 팀 없는 기존 계정에는 `플레이어_`와 UUID 앞 8자를 사용한다.


## 현재 맵 카탈로그 (S15P31A206-128)

- `GET /maps`: 활성 현재 맵 목록. 각 항목은 mapId/mapVersion/name/sceneKey/rulesVersion/active/updatedAt/checkpoints.
- `GET /maps/{mapId}`: 활성 현재 맵 상세. 없거나 비활성이면 404.
- 체크포인트는 checkpointId(UUID), checkpointCode, sequence, type, nextCheckpointCodes. sequence/code 순서로 정렬한다.
- 기존 버전 API는 전환 기간에만 legacy_maps에서 읽는다. 현재 maps는 map_id당 한 행이다.
- V13은 이전 버전 전체를 legacy_maps에 보존하고 활성 우선·가장 높은 숫자 버전을 현재 맵으로 이관한다. 알 수 없는 버전 형식은 임의 선택하지 않고 마이그레이션을 중단한다.
- 새 맵과 체크포인트는 한 트랜잭션으로 등록하고 Unity sceneKey·모든 다음 코드·규칙 버전을 확인한 뒤 active=true로 바꾼다. 실제 자료 등록은 Story125와 연계한다.


## 캐릭터 카탈로그 (S15P31A206-129)

- `GET /characters`: 인증 계정의 활성 캐릭터와 unlocked/unlockedAt/unlockCondition을 반환한다.
- 모든 로컬 슬롯은 로그인 계정의 해금 상태를 공유하며 userId 입력으로 다른 계정의 해금을 조회하지 않는다.
- 기본 캐릭터는 isDefault=true로 허용하며 user_characters 행을 별도로 생성하지 않는다. 추가 지급은 (user_id,character_id) PK로 중복을 막는다.
- 기존 Unity 선택창의 6개 ID를 그대로 기본 캐릭터로 등록했다. assetKey는 CharacterOption.id와 매칭한다.
- 새 업적·해금 캐릭터의 조건은 콘텐츠 담당자가 확정해서 등록한다. 아직 정의되지 않은 목표값을 운영에 활성화하지 않는다.


## 아이템·모션 정의 (S15P31A206-130)

- `GET /items`: 활성 아이템과 motionRules. purpose=USE는 사용 동작, COUNTER는 방해 해제 동작.
- `GET /motions`: motionId/motionCode/name/description 정의. 영상·관절 좌표·프레임 이력은 전송하지 않는다.
- durationMs=null은 시간제 효과가 아닌 경우다. 실제 지속 시간·효과·motionCode는 Unity/AI 담당자가 합의한 값을 DB에 등록한다.
- 미확정 아이템·동작은 자동 시드하지 않는다. 빈 목록도 정상 응답이다. 실시간 효과 적용과 동작 판정은 로컬 담당이다.


## 업적 집계와 해금 (S15P31A206-131)

- `GET /users/me/achievements`: 활성 업적 정의·진행도·최초 달성 시각. 미집계 진행도는 0이다.
- `PUT /users/me/progress-events/{eventId}`: 로컬 한 판의 요약을 한 번 제출한다. eventId는 플레이 시작 시 생성하는 UUID다.
- 본문: mapId, mapVersion, rulesVersion, completed, itemUses[{itemId,count}], itemCounters[{itemId,count}]. 다른 계정 ID, 점수, 영상·사진, 위치·모션 프레임은 받지 않는다.
- COMPLETED_PLAY는 completed=true마다 1, ITEM_USE/ITEM_COUNTER는 각각의 합계를 집계한다. condition은 mapId/itemId만 허용하며 COMPLETED_PLAY에 itemId를 사용할 수 없다.
- 계정 행을 잠가 여러 세션의 동시 요청을 직렬화한다. 업적 진행도·해금·처리 영수증은 하나의 트랜잭션으로 저장한다. 진행도는 목표값에서 멈추고 최초 달성·해금 시각은 유지한다.
- 같은 계정/eventId/본문은 처음 응답을 그대로 반환한다. 다른 본문이면 409 IDEMPOTENCY_CONFLICT. 응답 유실 재시도는 카탈로그가 바뀌어도 처리된다. 다른 신규 eventId는 새 플레이로 취급하므로 클라이언트가 재시도 때 ID를 바꾸면 안 된다.
- progress_receipts는 계정/eventId/본문 해시/최초 응답/처리 시각만 저장한다. 경기 기록 조회 API가 없으며 원본 플레이 요약도 저장하지 않는다. 계정 삭제 외 자동 만료는 없다.
- 제한: 본문 16KiB, 배열별 100개·중복 itemId 금지·항목당 1~1000·배열별 합계 10000, 계정별 신규 제출 분당 60개. 두 아이템 배열은 빈 배열 허용.
- 신규 요청은 활성 맵·아이템과 현재 맵/규칙 버전을 검증한다. 구버전은 409 CONTENT_VERSION_MISMATCH, 비활성/없는 콘텐츠는 422다.
- 이 로컬 게임의 요약은 클라이언트가 보고한 값이다. 서버가 실제 카메라 플레이를 증명하거나 부정행위를 판별하는 기능은 아니다. 재화·경쟁 랭킹 보상으로 확대하면 별도 검증 설계가 필요하다.
