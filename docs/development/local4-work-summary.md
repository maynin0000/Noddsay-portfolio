# noddsay 로컬 4인 API 전환 작업 총정리

작성일은 2026-10-30이며, 구현 기준은 `develop` 커밋 `33d201c`다. Story 127~134의 코드·마이그레이션·Unity API 연결·문서·테스트가 MR !53~!60을 통해 develop에 모두 반영됐다. 이 문서는 개발팀이 완료된 범위와 다음 연결 작업을 확인하기 위한 인계 자료다.

백엔드는 **계정·콘텐츠·업적·캐릭터 해금**을 담당하도록 전환했다. Unity에는 **4인 선택과 API 연결 흐름**을 마련했다. 실제 4인 카메라 인식, 캐릭터/배 이동, 아이템 효과, 우승팀 판정까지 구현한 것은 아니며, 이 모듈들은 아래 연결 지점을 사용해야 한다. 운영 배포와 정식 버전 전체 플레이 검증은 남아 있다.

## 사용자 흐름과 서버 역할

노트북 한 대를 TV에 연결하고, 카메라 한 대로 4명이 로컬 플레이한다. 로그인 계정은 하나이며 네 플레이어가 해당 계정의 해금 캐릭터와 업적을 공유한다. 플레이어마다 별도 계정을 만들거나 온라인 방에 들어가지 않는다.

`회원가입 또는 로그인 → 계정 홈 → 1P~4P 캐릭터 및 맵 선택 → 카메라·모션 확인 → 게임 → 우승팀·사진 결과`

- **다시하기:** 캐릭터·맵 선택을 유지한 채 카메라·모션 확인으로 돌아간다.
- **돌아가기:** 캐릭터 선택 화면으로 돌아간다.
- **서버 저장:** 로그인 계정/인증, 콘텐츠 정의, 업적 진행도와 달성, 추가 캐릭터 해금, 중복 집계 방지 영수증.
- **로컬 처리:** 플레이어 슬롯, 캐릭터 선택, 실시간 모션·게임 판정·승패, 결과 사진.
- **제외:** 새 경기 기록·랭킹·프레임 로그·사진의 서버 저장.

## Jira와 Git 작업 이력

[Git 컨벤션](../convention/git-convention.md)과 [Jira 컨벤션](../convention/jira-convention.md)을 확인하고 Story마다 Feature 브랜치와 MR을 만들었다. Story 127~134는 Epic [93](https://ssafy.atlassian.net/browse/S15P31A206-93)에 연결했고 담당자는 차현우로 지정했다. 커밋에는 `type(scope): 내용 (JIRA-KEY)` 형식을 적용했다.

| Story | 작업 | Feature 브랜치 | 주요 구현 커밋 | MR |
| --- | --- | --- | --- | --- |
| [127](https://ssafy.atlassian.net/browse/S15P31A206-127) | 팀 없는 계정 인증 | `feature/S15P31A206-127-be-account-auth` | `8f0b5c8` | [!53](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/53) |
| [128](https://ssafy.atlassian.net/browse/S15P31A206-128) | 맵·체크포인트 | `feature/S15P31A206-128-be-map-catalog` | `d086068` | [!54](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/54) |
| [129](https://ssafy.atlassian.net/browse/S15P31A206-129) | 캐릭터·해금 조회 | `feature/S15P31A206-129-be-character-catalog` | `117136e` | [!55](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/55) |
| [130](https://ssafy.atlassian.net/browse/S15P31A206-130) | 아이템·모션 조회 | `feature/S15P31A206-130-be-item-motion-catalog` | `c6b1de1` | [!56](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/56) |
| [131](https://ssafy.atlassian.net/browse/S15P31A206-131) | 업적 집계·해금·중복 방지 | `feature/S15P31A206-131-be-achievement-progress` | `b79b5f4` | [!57](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/57) |
| [132](https://ssafy.atlassian.net/browse/S15P31A206-132) | Unity 계정·Google UI 연결 | `feature/S15P31A206-132-fe-account-api` | `50df050` | [!58](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/58) |
| [133](https://ssafy.atlassian.net/browse/S15P31A206-133) | Unity 로컬 4인 API 흐름 | `feature/S15P31A206-133-fe-local4-api-flow` | `6ac2842` | [!59](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/59) |
| [134](https://ssafy.atlassian.net/browse/S15P31A206-134) | 온라인 API 종료·최종 계약 | `feature/S15P31A206-134-be-retire-race-api` | `54de162`, 인계 `77bdf06` | [!60](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/60) |

최초 기반은 `develop`의 `c5d68c9`였다. 사용자 요청에 따라 MR 병합을 기다리지 않고 선행 Feature 커밋을 후속 Feature에 반영하여 누적 브랜치로 진행했다. MR 대상은 모두 develop이며 병합 순서는 !53→!54→!55→!56→!57→!58→!59→!60이었다.

**현재는 위 8개 MR이 모두 develop에 반영되어 있어 다시 병합할 필요가 없다.** 에이전트는 구현·커밋·푸시·MR 생성까지만 수행했으며 MR 병합 또는 자동 병합을 실행하지 않았다. Jira에는 검증 결과와 MR 링크를 남겼고, 구현 작업을 넘길 때 상태는 리뷰 대기의 의미로 진행 중을 유지했다. Git 병합과 Jira 완료 처리는 별개이므로 완료 조건 충족 여부는 각 Story에서 확인한다.

이번 총정리 문서는 별도 요청인 [Story 135](https://ssafy.atlassian.net/browse/S15P31A206-135), `feature/S15P31A206-135-docs-local4-handoff`에서 관리한다. 최신 develop `33d201c`에서 분기했으며 기능 코드는 변경하지 않는다.

## 구현한 백엔드 기능

### 계정 인증 전환

자체 이메일/비밀번호 가입과 Google 로그인을 유지하면서, 회원가입과 인증이 팀 테이블에 의존하지 않도록 바꿨다. 새 가입은 `displayName`을 받고 계정 응답은 `userId`, `email`, `displayName`, `createdAt`을 반환한다. 인증 주체는 `userId`와 `sessionId`다.

기존 계정은 팀 이름을 표시 이름으로 이관한다. 팀 없는 예외 계정에도 표시 이름을 채워 로그인 정보를 보존한다. 이전 앱의 `teamName` 요청 필드는 과도기 별칭으로 받지만 팀을 만들지 않는다. 최종 Unity DTO에서는 이 별칭을 보내지 않는다.

Access/Refresh 발급, Refresh 회전과 재사용 감지, 로그아웃에 따른 세션 폐기는 기존 구현을 유지했다. Google의 subject 식별, PKCE·loopback 인증, 기존 이메일 계정에 대한 명시적 연결도 유지하며 새 계정 구조와 UI에 연결했다. Google 로그인 프로토콜 자체를 이번에 처음 만든 것은 아니다.

### 맵과 체크포인트

현재 활성 맵 목록과 상세 조회를 구현했다. 각 맵은 mapId당 현재 버전 하나를 가지며 `mapVersion`, `rulesVersion`, `sceneKey`와 체크포인트 목록을 반환한다. 체크포인트에는 UUID, 코드, 순서, 유형, 다음 체크포인트 코드 배열이 포함된다.

기존 맵 버전들은 `legacy_maps`에 보존한다. 새 카탈로그를 만들 때 활성 버전을 우선하고 숫자 버전 순으로 현재 항목을 선택한다. 다음 체크포인트가 존재하지 않는 잘못된 설정은 오류로 반환한다. 실제 게임의 경로 진행·분기·도착 판정은 Unity 담당이다.

### 캐릭터와 계정별 해금

활성 캐릭터의 이름·assetKey·기본 여부·해금 조건과 현재 계정의 해금 여부를 함께 반환한다. 요청에서 다른 userId를 받아 소유권을 결정하지 않고 인증된 계정을 사용한다.

기본 캐릭터는 별도 소유 행 없이 선택 가능하며, 추가 해금만 `user_characters`에 기록한다. 기존 Unity 선택창의 6종 `wing_band`, `ribbon`, `rope_knot`, `shell_band`, `wave_band`, `sun_medallion`을 기본 캐릭터로 등록했다. 실제 업적 보상 캐릭터와 목표값은 콘텐츠 정책을 정해 추가해야 한다.

### 아이템과 모션 정의

활성 아이템의 효과 종류, 대상, 지속 시간, 사용/방어 모션 규칙 조회를 구현했다. 모션 목록에는 식별 코드와 이름·설명을 제공한다. `item_motion_rules`의 USE/COUNTER가 아이템 사용 동작과 방해 파훼 동작을 구분한다.

이 API는 콘텐츠 정의를 제공한다. 웹캠 프레임 인식, 효과 실행, 사용 성공 여부와 방어 성공 여부를 서버에서 실시간 판정하지 않는다. 실제 아이템·모션 데이터는 임의로 생성하지 않았다.

### 업적 집계와 해금 지급

현재 계정의 업적 진행도를 조회하고, 한 판의 완료 여부·아이템 사용/파훼 횟수 요약을 받아 집계한다. 종류는 COMPLETED_PLAY, ITEM_USE, ITEM_COUNTER이며 업적 조건에는 선택적으로 mapId/itemId 필터를 둔다.

계정 단위 잠금 안에서 진행도, 첫 달성 시점, 해금 지급, 처리 영수증을 한 트랜잭션으로 반영한다. 진행도는 목표값에서 멈추고 이미 지급한 해금을 중복 삽입하지 않는다.

한 판의 eventId를 재시도에도 그대로 사용한다. 같은 계정·eventId·본문이면 최초 응답을 반환하고, 같은 ID에 다른 본문이면 409 IDEMPOTENCY_CONFLICT를 반환한다. 이미 수락된 요청의 재시도는 이후 콘텐츠가 변경되어도 재집계하지 않는다. 새 요청은 현재 활성 맵/아이템과 버전을 검사한다.

중복 방지를 위해 `progress_receipts`를 추가했다. 요청 전체나 경기 로그 대신 요청 해시·처리 응답을 저장한다. 독립적인 TTL 삭제로 오래된 요청이 다시 집계되지 않도록 영수증을 유지한다. 집계는 클라이언트가 보고한 요약을 바탕으로 하므로 경쟁 랭킹용 부정행위 검증 수단은 아니다.

## 구현한 Unity 연결

### 로그인과 공통 세션

- `AppSession`이 HTTP 클라이언트, 인증 세션, Google 로그인 클라이언트, 로컬 게임 API 상태를 소유한다. 이전 `NoddsayClientSession`은 이 공통 상태를 참조한다.
- 자체 가입·로그인·계정 홈을 displayName 계약에 연결했다. 일부 `TeamNameView` 등 이름은 기존 씬 직렬화 연결을 위해 남겼지만 화면과 데이터 의미는 계정 홈이다.
- Google 버튼에서 브라우저 인증을 시작하고 첫 가입 시 표시 이름·동의를 받는다. 기존 이메일 계정과 연결하려면 이메일 로그인 후 비밀번호를 다시 확인한다. 카카오/싸피 로그인 버튼은 숨겼다.
- 로그인 유지가 켜져 있으면 Refresh token을 Windows DPAPI로 저장하고, 꺼져 있으면 메모리에만 보관한다. PlayerPrefs에는 설정값만 저장한다.
- 계정 전환/로그아웃 이후 이전 요청의 늦은 응답이 다른 계정 캐시를 덮지 않도록 인증 세션 경계를 확인한다.

### 캐릭터 선택부터 결과까지

- 기존 2자리 캐릭터 선택 화면을 런타임에 4자리로 확장하고 새 씬 빌더도 4자리로 수정했다.
- 서버가 반환한 해금 여부·활성 여부·로컬 assetKey 일치 여부로 선택을 제한한다. 현재 구현은 서로 다른 해금 캐릭터 4종을 선택하는 정책이다.
- 맵/캐릭터/아이템/모션/업적을 조회하여 계정별 캐시에 보관한다. 없는 `03_MapSelect` 씬에 의존하지 않도록 기본 맵 선택·카메라 확인·결과 패널을 마련했다.
- 활성 맵이 없거나 sceneKey가 Build Settings에 없으면 게임을 시작하지 않는다. 카메라 연결과 정확히 4개의 추적 슬롯을 확인해야 시작할 수 있다.
- 매 판 새 eventId를 생성하며, 업적 저장 실패 시 동일 본문으로 재시도한다. 미저장 요약은 최대 20판까지 메모리에 보관하고 화면에 저장 대기와 재시도를 표시한다.
- 결과에서 다시하기/돌아가기 흐름을 연결하고 저장 응답의 해금 결과를 캐시에 반영한다.

### 사진

플레이 중 최초 PNG 한 장을 메모리로 받아 결과 화면에서 미리보기와 저장을 제공한다. 사용자가 저장 버튼을 눌렀을 때만 Windows 사진 폴더의 `Noddsay` 아래에 PNG를 기록한다. 서버로 업로드하지 않는다.

다시하기, 돌아가기, 결과 씬 이탈, 계정 전환 때 임시 바이트와 텍스처를 해제한다. 사용자가 이미 다운로드한 파일은 유지한다. 실제 카메라에서 사진을 촬영하는 모듈은 `CapturePhoto`를 호출해야 한다.

## 활성 API와 종료 API

활성 API는 **17개**, 공통 접두사는 `/api/v1`이다. 요청·응답 스키마와 예시는 [API 계약](../api/local4-api-contract.md) 및 [OpenAPI](../api/openapi.yaml)가 기준이다.

| 영역 | 활성 요청 |
| --- | --- |
| 자체 인증 | `POST /auth/register`, `POST /auth/login`, `POST /auth/refresh`, `POST /auth/logout` |
| Google 인증 | `POST /auth/google/start`, `POST /auth/google/exchange`, `POST /auth/google/register`, `POST /auth/google/link` |
| 내 계정 | `GET /users/me` |
| 맵 | `GET /maps`, `GET /maps/{mapId}` |
| 캐릭터 | `GET /characters` |
| 아이템과 모션 | `GET /items`, `GET /motions` |
| 업적 | `GET /users/me/achievements`, `PUT /users/me/progress-events/{eventId}` |
| 설치 파일 | `GET /client-releases/latest` |

기존 **방 4개·판 4개·로그 2개·결과 2개·랭킹 1개·맵 버전 조회 1개**, 총 14개 작업을 종료했다. rooms/races/leaderboards 경로와 `/maps/{mapId}/versions/{mapVersion}`은 410 FEATURE_RETIRED를 반환한다.

기존 Controller/Service, 결과 검증 워커, 로그인 종료 시 방을 닫던 이벤트, 이전 경기 전용 필터 처리와 Unity의 Room/Race/Log/Result/Leaderboard API·DTO·GameSessionClient·RaceLogBuffer를 제거했다. 인증과 앱 릴리스 조회는 유지했다. `GAME_RESPONSE_KEY` 및 이전 경기 판정용 환경변수도 현재 구성에서 제거했다.

## DB 변경과 보존

### 마이그레이션

기존 Flyway V1~V11 파일과 적용 이력은 변경하지 않고 다음을 추가했다.

| 버전 | 변경 |
| --- | --- |
| V12 | accounts.display_name 추가, 기존 팀 이름 또는 계정별 대체 이름 이관 |
| V13 | 기존 maps를 legacy_maps로 보존, 현재 maps 및 map_checkpoints 구성 |
| V14 | achievements·characters·user_characters, 기본 캐릭터 6종 |
| V15 | items·motions·item_motion_rules |
| V16 | user_achievements·progress_receipts |

### 현재 사용하는 테이블

| 영역 | 테이블 | 역할 |
| --- | --- | --- |
| 계정 | accounts, external_identities | 자체/Google 계정, 표시 이름, 외부 subject 연결 |
| 인증 | auth_sessions, access_tokens, refresh_tokens | 로그인 세션, 토큰 해시, 만료와 Refresh 재사용 감지 |
| Google 일회용 흐름 | google_login_attempts, google_registration_tickets | PKCE/state/nonce·콜백 검증과 가입 티켓 |
| 맵 | maps, map_checkpoints | 현재 맵 버전, sceneKey, 체크포인트 연결 |
| 캐릭터 | characters, user_characters | 정의와 추가 해금 소유 |
| 아이템과 모션 | items, motions, item_motion_rules | 효과·대상·동작 정의·사용/파훼 연결 |
| 업적 | achievements, user_achievements | 조건과 계정별 진행도·달성 |
| 중복 방지 | progress_receipts | 동일 요약 재전송의 집계/지급 방지 |
| 배포 정보 | client_releases | 게시된 활성 설치 파일 정보 |

사용자 ERD의 16개 테이블에 중복 방지 영수증 1개를 더한 구조이며, 기존 앱 배포 정보 테이블까지 포함하면 활성 서버 기능에서 사용하는 테이블은 18개다. 기존 보존 테이블은 이 수에 포함하지 않는다.

`teams`, `rooms`, `races`, `race_log_batches`, `race_results`, `idempotency`, `legacy_maps`는 물리 삭제하지 않았다. 최종 활성 서버 코드에서 이를 조회·기록하거나 경기 결과 워커를 실행하지 않는다. 운영 DB의 데이터를 삭제하거나 운영 서버에 마이그레이션을 직접 적용한 작업도 없다.

mapId/characterId/itemId/motionId/achievementId는 문자열 콘텐츠 코드이며 userId/checkpointId/eventId는 UUID다. mapId를 UUID로 바꾸는 제안은 이번 구현에 적용하지 않았다.

## 현재 정책과 제한값

| 항목 | 값 또는 동작 |
| --- | --- |
| 표시 이름 | NFC·앞뒤 공백 정리 후 2~40 code point, 중복 허용, 제어/format 문자 금지 |
| 비밀번호 | 12~128 code point, 임의 정규화·공백 제거·잘림 없음 |
| Access 수명 | 기본 15분 |
| 로그인 세션 수명 | 기본 절대 7일, Refresh 회전으로 무한 연장하지 않음 |
| 토큰 저장 | 무작위 opaque token, DB에는 SHA-256 해시, Redis 사용 안 함 |
| 인증 요청 제한 | 기본 IP당 분당 60회 |
| 인증 및 업적 본문 | 최대 16 KiB |
| 새 업적 요약 | 계정당 분당 60건, 429 응답에 Retry-After 제공 |
| 아이템 요약 | 사용/파훼 배열 각각 최대 100종, 항목당 1~1000회, 배열별 총합 10000회 |
| Unity 저장 대기 | 메모리에 최대 20판, 앱 종료/로그아웃 시 미저장 내용 소멸 안내 |
| 카메라 시작 조건 | 연결됨·4개 슬롯, 마지막 상태 보고 후 2초 이내 |
| 사진 | 한 판 최초 1장, PNG 최대 10 MiB, 결과 화면에서만 저장 |
| 캐릭터 선택 | 현재 서로 다른 해금 캐릭터 4종 |

## 서버 구성에서 유지한 내용

Java 21, Spring Boot 4.1.2(Spring MVC), PostgreSQL, Flyway와 기존 Docker 실행 구성을 유지했다. 운영 구성의 DB 버전은 PostgreSQL 18.6이며 이번 자동 검사에는 별도 PostgreSQL 16.15를 사용했다.

API 내부 포트는 기본 8080, DB 내부 포트는 5432, 운영 외부 HTTPS는 443이다. 테스트 전용 바인딩 18081/55432를 운영 포트로 변경한 것이 아니다. DB·스키마·기본 계정 이름은 noddsay다.

`server.forward-headers-strategy: native`는 유지되어 있다. Nginx의 X-Forwarded-For 덮어쓰기와 실제 프록시 신뢰 범위가 함께 맞아야 IP 제한이 기대대로 적용된다. 이 작업에서 운영 Nginx 배포를 수행하지 않았다.

## 검증 결과

아래 수치는 134까지의 최종 코드 검사 결과다. 이 총정리 문서 작성 때문에 서버·카메라를 다시 검증한 것으로 해석하지 않는다.

| 검사 | 결과 | 확인 범위 |
| --- | --- | --- |
| Java 단위 | 11개 통과 | 인증 요청, Google 검증 지원 코드, 요청 ID, 제한 응답 등 |
| PostgreSQL 통합 | 35개 통과 | 인증·회전·권한·콘텐츠·업적·중복·종료 API·릴리스 조회 |
| 기존 DB 이관 | 1개 통과 | V11에 기존 계정/팀/토큰/Google 연결을 넣고 V16으로 이관 |
| OpenAPI | 17개 작업·37개 예시·거부 입력 12개 통과 | 스키마, 샘플 흐름, 문서 링크 |
| Unity 순수 C# | 57개 통과 | HTTP/Google 모의 응답·실제 loopback, 세션, 4슬롯, 재시도, 계정 전환 |
| 로컬 실제 HTTP | 통과 | 가입→로그인→콘텐츠→업적→해금→로그아웃, 추적 상태는 모의 값 |
| Unity 스크립트 | 컴파일 통과 | 설치된 6000.6.5f1의 별도 프로젝트에서 C# 컴파일 |

이관 검사에서는 비밀번호 해시, Access/Refresh 해시, 세션, Google subject, 팀 없는 계정, 기존 맵 버전과 체크포인트 보존을 확인했다. 서버 소스의 기존 경기 테이블 접근 제거와 종료된 API 호출의 DB 변경 없음도 확인했다.

공식 프로젝트 버전인 Unity 6000.6.7f1 전체 에셋/Windows 빌드, 운영 PostgreSQL 18.6, 실제 Google 계정 동의 화면, 4명 카메라 추적과 게임 전체 플레이는 별도 검증 대상이다. 테스트 컨테이너는 작업 후 중지했고 운영 서버나 다른 프로젝트 컨테이너는 변경하지 않았다.

검사 진입점은 [계약 검사](../../scripts/validate-api-contract.py), [백엔드 테스트](../../backend/src/test/java/com/noddsay/backend/Local4MigrationIntegrationIT.java), [Unity 테스트 프로젝트](../../unity/tests/UnityApi/UnityApi.Tests.csproj)다. 통합 검사는 별도 테스트 DB에서 실행하며 이관 검사는 테스트 계정의 CREATEDB 권한이 필요하다.

## 담당 모듈 연결 지점

API 통신은 Unity에서 HTTP/운영 HTTPS로 수행한다. 카메라 프레임이나 매 프레임 모션을 메인 서버에 보낼 통신은 추가하지 않았다. 별도 AI 프로세스와 Unity 사이의 UDP/WebSocket 등 구체적인 전송 방식도 이번 API 작업에서 확정하거나 구현하지 않았다.

게임/AI 모듈은 Unity 메인 스레드에서 `LocalGameApiBridge`를 호출한다.

| 메서드 | 호출 조건 |
| --- | --- |
| `SetTrackingStatus(connected, assignedPlayers)` | 카메라 연결과 안정된 1P~4P 배정 상태를 지속 보고 |
| `ItemUsed(itemId)` | 실제 아이템 효과 적용 성공 시 1회 |
| `ItemCountered(itemId)` | 실제 방해 파훼 성공 시 1회 |
| `CapturePhoto(pngBytes)` | 플레이 중 실제 촬영 PNG 한 장 전달 |
| `FinishAsync(completed, winnerLabel)` | 실제 완주/종료 판정과 결과 문구 전달 |

호출 예시와 상태 순서는 [Unity 로컬 4인 API 연결](unity-local4-api.md)에 있다. 주요 코드는 [AppSession](../../unity/Assets/_Project/Scripts/Core/AppSession.cs), [LocalGameClient](../../unity/Assets/_Project/Scripts/Networking/LocalGameClient.cs), [LocalGameApiBridge](../../unity/Assets/_Project/Scripts/UI/LocalGameApiBridge.cs), [CharacterSelectView](../../unity/Assets/_Project/Scripts/UI/Character/CharacterSelectView.cs)다.

## 남은 작업과 권장 진행 순서

아래 담당 분야는 연결 대상을 나타내며 새 담당자를 임의로 배정한 것은 아니다.

| 순서 | 남은 작업 | 연결 대상 | 완료 판단 |
| --- | --- | --- | --- |
| 1 | 실제 맵·체크포인트·빌드 등록 | BE·Unity·배포, [Story 125](https://ssafy.atlassian.net/browse/S15P31A206-125) | 활성 맵의 sceneKey와 실제 씬/경로가 일치하고 설치 파일 조회 가능 |
| 2 | 아이템·모션·업적·보상 캐릭터 데이터 확정 | 기획·AI·Unity·BE | ID/코드·목표값·효과·해금 조건을 공통으로 사용 |
| 3 | 한 카메라 4인 추적 및 모션 전달 | AI·Unity | 슬롯 유지·가림·이탈·재인식, 브리지의 연결 상태 갱신 확인 |
| 4 | 게임 이동·아이템·승패·사진 연결 | Unity | 실제 플레이 이벤트가 브리지에 정확히 한 번 반영 |
| 5 | 실제 계정과 목표 환경 통합 검사 | BE·Unity·배포 | Google 설정, 갱신/로그아웃, 해금, 저장 실패, 재시작·사진 저장 전체 확인 |
| 6 | 정식 빌드와 버전 태그 배포 | 배포·팀 리뷰 | 운영 DB 버전에서 이관 검증 후 서버와 새 앱을 함께 배포 |

저장소 초기 데이터의 맵 `aegean-delivery`는 비활성 상태로 유지했으며 실제 아이템·모션·업적 정의를 임의로 채우지 않았다. 따라서 새 API가 구현되어 있어도 실제 콘텐츠 등록 전에는 맵 선택이나 추가 업적 달성을 할 수 없다. 운영 DB의 현재 등록 현황은 이 문서 작성에서 조회하지 않았다. 관리자용 콘텐츠 등록 API도 이번 범위에 추가하지 않았다.

영구 오프라인 업적 동기화, 카카오 로그인, 경기 랭킹, 사진 재조회/클라우드 보관, 콘텐츠 원격 에셋 다운로드는 구현 범위에 포함되지 않는다. 이전 온라인 앱은 종료 API로 게임을 진행할 수 없으므로 새 서버와 새 Unity 계약을 함께 배포한다.

## 관련 문서

- [현재 API 계약](../api/local4-api-contract.md)과 [OpenAPI](../api/openapi.yaml): 요청·응답·권한·오류·제한값.
- [Unity 연결 안내](unity-local4-api.md): 세션·콘텐츠·업적·사진과 담당 모듈 호출.
- [전환 착수 계획과 구현 인계 이력](local4-api-migration-plan.md): 최초 범위·선후 관계·당시 상태.
- [Google 설정 안내](google-login-guide.md): Cloud 클라이언트와 환경변수 설정.
- [백엔드 실행 안내](backend-guide.md)와 [운영 서버 안내](server-guide.md): 실행·배포 환경.

기존 온라인 API/Unity 안내에는 이전 문서 표시를 붙였다. 최신 로컬 4인 흐름과 충돌하면 현재 API 계약과 이 총정리를 먼저 적용한다.
