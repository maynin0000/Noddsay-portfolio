# noddsay 로컬 4인 API 계약

2026-10-30 사용자 흐름과 Story 127~134의 구현 기준이다. 배포 완료를 의미하지 않는다. 상세 스키마와 예시는 [OpenAPI](openapi.yaml), Unity 연결은 [로컬 4인 안내](../development/unity-local4-api.md)를 따른다.

## 사용자 흐름과 소유권

한 계정으로 로그인한 노트북 한 대가 카메라/웹캠 하나에서 4명을 인식한다. 네 플레이어는 매 판 캐릭터를 선택하며 별도 사용자·팀·방을 만들지 않는다. 캐릭터 해금과 업적은 로그인 계정 전체가 공유한다.

회원가입/로그인 → 계정 홈 → 1P~4P 캐릭터 및 맵 선택 → 카메라·모션 확인 → 로컬 플레이 → 우승팀·사진 결과 화면.
다시하기는 선택을 유지하고 카메라 확인으로, 돌아가기는 캐릭터 선택으로 간다.

## 활성 API 34개

기본 경로는 `/api/v1`. 게임 API는 Bearer access token, 아래 웹 API는 쿠키·CSRF를 사용한다. [웹 연동 안내](../development/web-auth-guide.md)를 따른다.

| 요청 | 목적 | 인증 |
| --- | --- | --- |
| `POST /auth/register` | 이메일·비밀번호·displayName과 가입 증표로 자체 가입 | 공개 |
| `POST /auth/login` | 계정과 Access/Refresh 발급 | 공개 |
| `POST /auth/refresh` | Refresh 회전과 Access 재발급 | 공개 |
| `POST /auth/logout` | 해당 Refresh의 로그인 세션 폐기 | 공개, 본문 토큰 필요 |
| `POST /auth/google/start` | 브라우저 로그인 시작, PKCE/loopback | 공개 |
| `POST /auth/google/exchange` | 일회용 code 교환, 로그인 또는 가입 티켓 | 공개 |
| `POST /auth/google/register` | 가입 티켓과 displayName으로 Google 가입 | 공개 |
| `POST /auth/google/link` | 비밀번호 재확인 후 기존 계정에 Google 연결 | 필요 |
| `GET /users/me` | 현재 계정 정보 | 필요 |
| `GET /maps` | 활성 맵과 체크포인트 목록 | 필요 |
| `GET /maps/{mapId}` | 현재 활성 맵 상세 | 필요 |
| `GET /characters` | 활성 캐릭터·해금 조건·내 해금 여부 | 필요 |
| `GET /items` | 활성 아이템·효과·대상·사용/방어 모션 규칙 | 필요 |
| `GET /motions` | 모션 코드와 설명 정의 | 필요 |
| `GET /users/me/achievements` | 활성 업적과 내 진행도·달성 시점 | 필요 |
| `PUT /users/me/progress-events/{eventId}` | 한 판 요약의 업적 집계·해금 | 필요 |
| `PUT /users/me/gameplay-logs/{eventId}` | 개발용 경기·아이템·충돌 기록 저장 ([계약·CSV 조회](gameplay-logs.md)) | 필요 |
| `PUT /users/me/gameplay-live/{eventId}` | 누적 실시간 경기 스냅샷 | Bearer |
| `GET /web/developer/games` | 필터·페이지·맵/버전 집계 | 개발자 쿠키 |
| `GET /web/developer/games/{userId}/{eventId}` | 자리별 젓기·동작·최종 결과 상세 | 개발자 쿠키 |
| `GET /web/developer/games/{userId}/{eventId}/camera-log` | 개발자 전용 경기 카메라 원본 gzip 다운로드. no-store, 기록/파일 없음 404, 만료/원본 없음 410 | 개발자 쿠키 |
| `GET /web/developer/games.csv.zip` | 동일 조회 조건 전체 CSV ZIP | 개발자 쿠키 |
| `PUT /users/me/camera-logs/{eventId}` | 사용자 선택 카메라 진단 요약·gzip 원본 수집 | 필요 |
| `GET /client-releases/latest` | 공개된 활성 설치 파일 정보 | 공개 |
| `GET /rankings` | `mapId`·`limit`로 활성 맵 버전의 카메라 경기 완주 기록 Top N ([맵별 완주 랭킹](#맵별-완주-랭킹-story-267)) | 공개 |

### 웹 인증 API

| 요청 | 목적 | 인증 |
| --- | --- | --- |
| `GET /web/auth/session` | 웹 세션 확인 및 익명 CSRF 컨텍스트 발급 | 익명 부트스트랩 가능 |
| `POST /web/auth/email-verifications` | 6자리 가입 인증번호 발송·재발송. 기본 하루 전체 300통, 한도 소진 시 429 | 쿠키·Origin·CSRF |
| `POST /web/auth/email-verifications/verify` | 이메일·번호 확인 후 5분짜리 일회용 signupToken 발급 | 쿠키·Origin·CSRF |
| `POST /web/auth/password-resets` | 비밀번호 재설정 발송 대기열 접수 202. 미가입 404·활성 Google 전용 409·비활성 403, 공통 하루 300통 한도 | 익명 쿠키·Origin·CSRF |
| `POST /web/auth/password-resets/verify` | 6자리 번호 확인 후 5분짜리 verificationToken 발급 | 익명 쿠키·Origin·CSRF |
| `POST /web/auth/password-resets/complete` | verificationToken·newPassword로 비밀번호 변경 및 기존 웹·앱 세션 무효화 | 익명 쿠키·Origin·CSRF |
| `POST /web/auth/register` | 유효한 signupToken으로 이메일 가입과 웹 로그인 | 쿠키·Origin·CSRF |
| `POST /web/auth/login` | 이메일 웹 로그인 및 쿠키 회전 | 쿠키·Origin·CSRF |
| `POST /web/auth/logout` | 웹 세션과 진행 중인 인증 폐기 | 쿠키·Origin·CSRF |
| `POST /web/auth/google/start` | 브라우저에 연결된 Google Web OAuth 시작 | 쿠키·Origin·CSRF |
| `GET /web/auth/google/callback` | Google callback: 성공·실패 모두 고정 완료 페이지로 303 이동, 실패는 error 코드 전달. 미연결 subject의 동일 이메일은 가입 대기 전에 거부 | 쿠키·state |
| `POST /web/auth/google/register` | 검증된 Google 신원으로 표시 이름 등록 및 웹 로그인 | 쿠키·Origin·CSRF |
| `POST /web/auth/google/link` | 기존 계정 비밀번호 확인 후 Google 명시적 연결 | 쿠키·Origin·CSRF |

### 웹에서 Unity 실행 인증 인계

[연동 순서와 담당 경계](../development/web-unity-handoff.md)를 따른다. 실행 요청 ID만으로는 로그인할 수 없다.

| 요청 | 목적 | 인증 |
| --- | --- | --- |
| `POST /web/game-launches` | 로그인한 브라우저의 앱 실행 요청 생성 | 자기 웹 세션·POST는 CSRF |
| `GET /web/game-launches/{id}` | 자기 브라우저의 실행 상태와 확인 코드 조회 | 자기 웹 세션·POST는 CSRF |
| `POST /web/game-launches/{id}/approve` | 앱 코드 비교 후 사용자가 승인 | 자기 웹 세션·POST는 CSRF |
| `POST /web/game-launches/{id}/cancel` | 자기 브라우저의 실행 요청 취소 | 자기 웹 세션·POST는 CSRF |
| `POST /auth/desktop/launches/{id}/bind` | Unity가 생성한 PKCE challenge 연결 | 앱 PKCE + 원래 웹 세션 승인 |
| `POST /auth/desktop/launches/{id}/exchange` | PKCE 및 웹 승인 후 일회용 앱 세션 발급 | 앱 PKCE + 원래 웹 세션 승인 |


### 모션 개선 후보 (Story 288)

[상태·동시성·PC 연동 계약](../development/motion-improve-api.md). 아래 경로는 공통 `/api/v1` 접두사를 사용한다.

| 요청 | 목적 | 인증 |
| --- | --- | --- |
| `PUT /motion-improve/pc/candidates/{key}` | 개선 후보 업로드 | 전용 PC 기계 토큰 |
| `GET /motion-improve/pc/candidates` | PC 후보 목록 | 전용 PC 기계 토큰 |
| `POST /motion-improve/pc/candidates/{key}/mr-claim` | MR 생성 시작 예약 | 전용 PC 기계 토큰 |
| `POST /motion-improve/pc/candidates/{key}/mr` | MR 링크 기록 | 전용 PC 기계 토큰 |
| `GET /web/developer/motion-improve/candidates` | 개발자 후보 목록 | 개발자 쿠키·쓰기는 Origin/CSRF |
| `POST /web/developer/motion-improve/candidates/{id}/decision` | 개선 후보 승인·거절 | 개발자 쿠키·쓰기는 Origin/CSRF |

## 인증 계약

```json
{"email":"player@example.com","password":"Example_password_123!","displayName":"로컬 플레이어"}
```

- 응답 User: `userId`(UUID), `email`, `displayName`, `createdAt`. 팀 필드는 반환하지 않는다.
- 표시 이름은 NFC 정규화·앞뒤 공백 제거 후 2~40 code point, 제어/format 문자 금지, 중복 허용.
- 과도기 `teamName` 요청 별칭은 종전 2~10자 한글·영문·숫자·밑줄 형식으로만 받고 표시 이름에 저장한다. 팀 생성/조회는 없다. 두 이름을 함께 보내면 정규화 후 같아야 한다. 새 Unity DTO는 displayName만 전송한다.
- 이메일 가입은 [인증번호 발송·확인](../development/signup-email-verification.md) 후 같은 이메일의 일회용 signupToken이 있어야 가능하다. 이메일 정규화 후 유일. 비밀번호는 12~128 code point이며 자르거나 공백을 제거하지 않는다. Google 전용 계정의 password_hash는 null이다.
- 기본 Access 15분, 로그인 세션 절대 수명 7일. 무작위 opaque token을 발급하고 PostgreSQL에는 SHA-256 해시만 저장한다. Refresh 재사용 시 해당 세션 전체 폐기. 다른 로그인 세션에는 영향 없다.
- 같은 이메일의 Google 계정을 자동 연결하지 않는다. 기존 계정 로그인 및 비밀번호 재확인으로 명시적 연결한다.
- [비밀번호 찾기](../development/password-reset.md)는 이메일 가입 계정만 지원한다. 변경 성공 시 계정 credential version을 증가시켜 기존 웹·Access/Refresh 세션과 그 세션에서 인계된 앱 로그인을 무효화한다. Google 연결은 유지하며 자동 로그인하지 않는다.
- 인증 요청은 기본 IP당 분당 60회, 본문 16 KiB. `server.forward-headers-strategy: native` 유지. 프록시는 신뢰 범위와 X-Forwarded-For 덮어쓰기를 함께 구성해야 한다.
- Google 설정 및 실제 동의 화면 검증은 [Google 안내](../development/google-login-guide.md)를 참고한다.

## 콘텐츠와 로컬 처리

- mapId/characterId/itemId/motionId/achievementId는 카탈로그 문자열 코드, checkpointId/userId/eventId는 UUID다. 맵은 mapId당 현재 버전 하나를 제공한다.
- 맵은 `mapVersion`과 `rulesVersion`을 함께 내려주며, 체크포인트에는 UUID·code·sequence·type·nextCheckpointCodes가 있다. 실제 분기/도착 판정은 Unity가 수행한다.
- 기본 캐릭터는 별도 소유 행 없이 해금 상태다. 추가 해금만 user_characters에 저장한다. 현재 6종 기본 캐릭터 ID와 Unity assetKey를 맞췄다.
- 네 슬롯은 현재 선택창 정책에 따라 서로 다른 해금 캐릭터를 고른다. 캐릭터 선택 자체를 서버에 저장하지 않는다.
- 아이템·모션은 정의 조회만 서버에서 한다. 카메라 프레임, 인식 결과, 실시간 이동/아이템 효과, 팀 판정은 로컬이다.
- 로그인한 앱의 카메라 입력 경기는 늘 수집한다(2026-11-06 변경, 처음 합의는 기본 OFF, 끄기 설정 없음). 경기 중 판정 숫자·통계만 진단 API로 전송한다. 영상·사진·관절 배열은 전송하지 않는다. 원본은 최대 90일, 서버 반납 후 미보존, 열람은 SSH로 제한한다.
- 카메라·AI 모듈은 4개 안정된 슬롯과 연결 상태를 지속적으로 브리지에 보고해야 한다. UI가 임의로 연결 성공을 만들지 않는다.
- 사진은 매 판 최대 1장, PNG 최대 10 MiB, 메모리 보관. 결과 화면에서 명시적 저장 시에만 사용자 사진 폴더에 기록하고 결과 이탈/재시작/계정 전환 때 임시 메모리를 지운다. 서버 사진 API/테이블은 없다.

## 업적 요약과 재시도

```json
{"mapId":"aegean-delivery","mapVersion":"1.0.0","rulesVersion":"1.0.0","completed":true,"itemUses":[{"itemId":"example-item","count":1}],"itemCounters":[]}
```

예시는 배포 데이터가 아니다. 실제 등록된 활성 콘텐츠만 사용할 수 있다.

- 플레이 시작마다 UUID eventId 한 번 생성. 저장 실패 시 같은 ID와 본문을 재전송한다. 새로운 판은 새로운 ID를 사용한다.
- 서버는 `(user_id,event_id)` 영수증으로 중복 집계/지급을 막는다. 같은 ID·다른 본문은 409 IDEMPOTENCY_CONFLICT. 수락된 요청 재전송은 콘텐츠 변경 후에도 최초 응답을 반환한다.
- 기존 영수증이 없는 요청은 현재 활성 맵/아이템과 버전을 검증한다. 비활성 맵/아이템 422, 버전 불일치 409 CONTENT_VERSION_MISMATCH.
- 한 계정의 새 요약은 분당 60건, 본문 16 KiB. itemUses/itemCounters 각각 최대 100종, 동일 배열 안 itemId 중복 금지, 각 count 1~1000, 배열별 총합 최대 10000.
- 업적 종류: COMPLETED_PLAY(완주), ITEM_USE(아이템 사용), ITEM_COUNTER(방해 파훼). condition은 선택적 mapId/itemId 필터이며 완주 업적에는 itemId를 쓰지 않는다.
- 계정 잠금 아래 진행도·달성·캐릭터 해금·영수증을 한 트랜잭션으로 저장한다. 진행도는 목표에서 멈추며 첫 달성 시점을 유지한다.
- 영수증에는 요청 해시와 응답만 저장한다. 랭킹·승패·프레임·사진·경기 로그를 이 영수증에 쌓지 않는다. 사용자 선택 진단 로그는 별도 [카메라 진단 계약](camera-logs.md)과 테이블/EC2 볼륨으로 보관한다. 영수증은 임의 TTL로 삭제하지 않는다. 계정 삭제 시 함께 삭제된다.
- Unity의 미전송 요약은 메모리 최대 20판. 수락될 때까지 보존하고 앱 종료/로그아웃 시 삭제하며 화면에 안내한다. 영구 오프라인 동기화는 지원하지 않는다.
- 서버는 클라이언트가 보고한 횟수를 집계한다. 서버 권위의 부정행위 검증이나 경쟁 랭킹용 증명은 아니다.

## 맵별 완주 랭킹 (Story 267)

시작 화면과 결과 화면([Story 244](https://ssafy.atlassian.net/browse/S15P31A206-244))에서 보여 주는 표시용 랭킹이다. 새 기록 저장 API는 없고, 이미 수집 중인 [경기 로그](gameplay-logs.md)를 읽어 계산한다.

```http
GET /api/v1/rankings?mapId=tropical-river&limit=10
```

```json
{"mapId":"tropical-river","mapName":"포세이돈의 물장난","mapVersion":"1.0.0","rulesVersion":"1.0.0",
 "asOf":"2026-11-13T02:00:00Z",
 "entries":[{"rank":1,"teamName":"번개팀","finishTimeMs":140000,"recordedAt":"2026-11-13T01:58:12.345Z","eventId":"5f0c…"}]}
```

- 로그인 없이 조회한다. Authorization 헤더는 읽지 않으므로 만료된 토큰을 보내도 401이 되지 않는다. 응답에 계정·이메일·userId는 넣지 않는다.
- 대상: 요청한 맵의 **현재 활성** mapVersion·rulesVersion과 같은 경기 로그, `inputMode=CAMERA`, 완주(`completed=true`)했고 보정 후 팀명이 있는 팀, 활성 계정의 기록. 키보드·자동 테스트 경기, 미완주, 보정 대상이 아닌 팀명 없는 이전 버전 로그, 이전 맵 버전 기록, 비활성 계정 기록은 제외한다.
- Story 279: 별도 `ranking_team_name_overrides`에서 확인된 계정·전체 경기 ID·팀 ID와 맵·완주 시간이 일치할 때만 BLG·황덕의 표시명을 보정한다. 원본 경기 JSON·해시·접수 시각은 보존한다. 정확한 대상과 검증은 [랭킹 보정 운영 기록](../development/ranking-policy.md)을 참고한다.
- 보정 후 팀명이 정확히 `개발자`인 팀은 항상 제외한다. 같은 계정 또는 같은 경기의 다른 팀은 독립적으로 판정한다.
- `received_at <= 2026-11-13T00:59:57Z`(한국시간 11월 13일 09:59:57)인 팀 기록 중 `tropical-river`는 **138050ms 미만**, `desert-oasis`는 **135362ms 미만**만 제외한다. 같은 완주 기록과 기준 시각 이후 신기록은 유지하며 다른 맵에는 이 시간 기준을 적용하지 않는다. 클라이언트 시작·종료 시각은 이 조건에 사용하지 않는다.
- **표시명 보정 → 제외 → 계정·팀명별 최고 기록 선택 → 순위·limit 적용** 순서다. 제외된 최고 기록 대신 다음 유효 기록이 집계된다.
- 같은 계정에서 같은 팀명(대소문자·공백 그대로 비교)으로 여러 번 완주하면 가장 빠른 기록 하나만 쓴다. 다른 계정의 같은 팀명은 서로 다른 팀이다.
- 정렬: finishTimeMs 오름차순 → 서버 수신 시각(recordedAt) 오름차순. 같은 시간이면 먼저 서버에 도착한 기록이 앞이다. rank는 1부터 빈틈없이 매긴다. 기간은 전체 기간만 제공한다.
- `limit` 기본 10, 1~100. `eventId`는 Unity가 만든 경기 로그 UUID라서 결과 화면에서 방금 끝난 경기를 강조할 때 쓴다. 경기 로그 업로드가 끝나기 전에는 방금 경기가 목록에 없을 수 있다.
- 오류: mapId·limit 누락/숫자 아님 400 MALFORMED_REQUEST, mapId 형식·limit 범위 422 VALIDATION_FAILED, 없거나 비활성 맵 404 RESOURCE_NOT_FOUND, IP당 분당 `RANKING_REQUESTS_PER_MINUTE`(기본 600) 초과 429 RATE_LIMITED + Retry-After.
- 경기 로그는 클라이언트 보고값이다. 서버가 실제 플레이를 증명하지 않으므로 보상·경쟁 기록의 근거로 쓰지 않는다. 팀명은 경기 시작 때 입력한 값 또는 승인된 표시명 보정값으로 공개된다.

## 종료한 API와 DB 이관

기존 rooms/races/leaderboards 전체와 맵의 versions 상세 경로는 인증·본문·DB 처리 전에 410 FEATURE_RETIRED를 반환한다. 기존 방 4개·판 4개·로그 2개·결과 2개·랭킹 1개 및 맵 버전 조회 1개를 종료했다. 결과 검증 워커와 Unity의 기존 호출 코드도 제거했다. 새 랭킹은 이전 앱의 업데이트 신호를 유지하도록 `/leaderboards`가 아닌 `/rankings` 경로로 제공한다.

Flyway V1~V11 이력은 변경하지 않았다. V12는 계정 표시 이름을 기존 팀 이름에서 이관하고, V13은 기존 maps를 legacy_maps로 보존한 뒤 현재 카탈로그를 구성한다. V14~V16은 캐릭터/아이템/모션/업적/영수증을 추가한다. 기존 teams/rooms/races/로그/결과/idempotency 데이터는 물리 삭제하지 않으며 활성 서버 코드에서 읽거나 쓰지 않는다.

기존 DB를 보존한 채 새 서버·Unity 앱을 함께 배포해야 한다. 종료 API를 사용하는 이전 앱은 계속 플레이할 수 없다. 운영 배포는 별도 release/버전 태그 절차로 진행한다.

## 콘텐츠 등록과 검증 한계

실제 맵 sceneKey와 체크포인트, 게임 아이템/모션 코드, 업적 조건, 배포 파일은 담당자가 확정한 데이터로 등록해야 한다. 현재 초기 맵은 비활성, 아이템/모션/업적은 비어 있을 수 있다. 검증되지 않은 샘플을 운영 콘텐츠로 활성화하지 않는다. 등록·배포 절차는 Story 125와 연계한다.

자동 검사는 OpenAPI 예시, 인증/권한/중복/이관 및 Unity HTTP 계층을 검증한다. 실제 Google 계정 로그인, 4명 카메라 추적, 실제 게임 판정, 공식 Unity 6000.6.7f1 전체 빌드·사용자 플레이 검증은 별도다.

## 개발자 권한 관리 (Story 251)

| 요청 | 접근 및 용도 |
| --- | --- |
| `GET /web/developer/access` | 로그인한 계정의 조회/관리 권한 |
| `GET /web/developer/members` | 관리자만 정확한 이메일 검색 및 권한 보유자 목록 |
| `POST /web/developer/members/{userId}` | 관리자만 CSRF/Origin 검증 후 개발자 부여·회수 |
| `GET /web/developer/access-events` | 관리자만 변경 이력 조회 |

초기 관리자 지정·보호 규칙은 [개발자 권한 관리](../development/developer-access.md)를 따른다.
