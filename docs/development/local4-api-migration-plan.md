# 로컬 4인 API 전환 착수 계획

> **2026-10-30 최종 상태:** Story 127~134의 MR !53~!60이 모두 develop `33d201c`에 반영됐다. 현재 결과와 남은 작업은 [작업 총정리](local4-work-summary.md)를 따른다. 아래 착수 상태와 구현 인계는 각 작성 시점의 이력이다.

기준일: 2026-10-30. 기준 커밋: `origin/develop`의 `c5d68c9`.

이 문서는 [S15P31A206-127](https://ssafy.atlassian.net/browse/S15P31A206-127)의 인증 전환을 시작하며 정리한 구현 범위와 선후 관계다. 현재 구현 계약은 [로컬 4인 API 계약](../api/local4-api-contract.md)과 갱신된 [OpenAPI](../api/openapi.yaml)에서 확인한다.

## 확정된 사용자 흐름

노트북 1대와 TV, 카메라 1대로 로컬 4명이 플레이한다. 로그인 계정 하나의 해금 캐릭터와 업적을 공유한다.

`회원가입/로그인 → 홈 → 게임 시작 → 1P~4P 캐릭터·맵 선택 → 카메라·모션 확인 → 플레이 → 결과`

- 다시하기: 선택한 캐릭터·맵을 유지하고 카메라·모션 확인으로 돌아간다.
- 돌아가기: 캐릭터·맵 선택으로 돌아간다.
- 승패·플레이어 배정·실시간 모션과 사진은 로컬에서 처리한다. 사진은 결과 화면에서 사용자가 로컬 저장하고 결과 화면을 떠나면 임시 메모리를 해제한다.
- 서버에는 계정·인증·콘텐츠 정의·업적 진행도·캐릭터 해금을 저장한다. 새 기능에서는 경기 기록·랭킹·사진을 저장하지 않는다.
- [ERD](https://www.erdcloud.com/d/vDLaaRxkGjnvB2cJN)와 사용자 제공 16개 테이블 정의가 전환의 기준이다. 첨부 정의의 `map_id`는 문자열이다. UUID + `map_code`는 제안 단계이므로 이 착수 작업에서 변경하지 않는다.

기존 Jira Epic 및 [Jira 컨벤션](../convention/jira-convention.md)의 2인·폰·랭킹 설명은 이전 기획이다. 이슈 유형·담당자·SP·완료 기준 등 협업 규칙은 유지하고, 기능 범위는 위 최신 합의로 판단한다.

## Jira와 브랜치

아래 Story는 기존 Epic [S15P31A206-93](https://ssafy.atlassian.net/browse/S15P31A206-93)에 연결한다. 담당자는 차현우이며 SP는 작업 범위 기준 초깃값이다. 팀 추정 시 조정할 수 있다. 최초 착수 시 127만 현재 스프린트에 배정하고 진행 중으로 전환했다. 나머지는 백로그다.

| Story | 작업 | 브랜치 | SP | 주요 선행 |
| --- | --- | --- | ---: | --- |
| [127](https://ssafy.atlassian.net/browse/S15P31A206-127) | 계정 인증 전환 | `feature/S15P31A206-127-be-account-auth` | 8 | 현재 착수 |
| [128](https://ssafy.atlassian.net/browse/S15P31A206-128) | 맵·체크포인트 조회 | `feature/S15P31A206-128-be-map-catalog` | 5 | 확정 맵 자료는 기존 125와 연계 |
| [129](https://ssafy.atlassian.net/browse/S15P31A206-129) | 캐릭터 목록·해금 조회 | `feature/S15P31A206-129-be-character-catalog` | 5 | 127 |
| [130](https://ssafy.atlassian.net/browse/S15P31A206-130) | 아이템·모션 규칙 조회 | `feature/S15P31A206-130-be-item-motion-catalog` | 5 | 실제 콘텐츠 코드 확정 |
| [131](https://ssafy.atlassian.net/browse/S15P31A206-131) | 업적·해금 지급·중복 방지 | `feature/S15P31A206-131-be-achievement-progress` | 8 | 129, 130 |
| [132](https://ssafy.atlassian.net/browse/S15P31A206-132) | Unity 계정·Google 연결 | `feature/S15P31A206-132-fe-account-api` | 5 | 127 |
| [133](https://ssafy.atlassian.net/browse/S15P31A206-133) | Unity 4인 콘텐츠·업적 연동 | `feature/S15P31A206-133-fe-local4-api-flow` | 8 | 128~132 |
| [134](https://ssafy.atlassian.net/browse/S15P31A206-134) | 기존 경기 API 정리 | `feature/S15P31A206-134-be-retire-race-api` | 5 | 133 |

현재 만든 브랜치는 127 하나다. 나머지 이름은 작업 시작 시 사용할 계획이다. 독립 작업은 최신 develop에서 분기할 수 있고, 선행 코드가 필요한 작업은 해당 MR이 develop에 병합된 뒤 분기한다. 이미 개발한 94·114·118·126 등의 이력을 덮어쓰거나 완료 여부를 임의로 변경하지 않는다.

## 127: 첫 구현 범위

현재 인증은 `AuthRepository`에서 `accounts JOIN teams`로 사용자를 찾고, 자체/Google 가입 시 항상 팀을 생성한다. `AuthDtos.User`와 `Principal`, Unity DTO에도 `teamId`·`teamName`이 남아 있다. 팀 행을 바로 제거하면 로그인과 토큰 인증까지 영향을 받으므로 단계적으로 전환한다.

### 새 계정 계약

| 항목 | 목표 |
| --- | --- |
| 자체 가입 요청 | `email`, `password`, `displayName` |
| Google 첫 가입 요청 | `registrationToken`, `displayName` |
| 계정 응답 | `userId`, `email`, `displayName`, `createdAt` |
| 인증 소유권 | `userId`, `sessionId` |
| 인증 수명주기 | 기존 Access/Refresh 발급·회전·폐기 방식 유지 |
| Google 계정 연결 | subject 기반 식별 및 기존 계정의 명시적 연결 유지 |

표시 이름의 저장 길이는 ERD의 40자를 따른다. 입력 정규화·최소 길이·중복 허용은 구현 계약에 명시한다. 로그인 식별자와 이메일 유일성은 표시 이름과 분리한다.

### 호환성과 데이터 이관

1. 기존에 적용된 Flyway V1~V11을 수정하지 않고 새 마이그레이션을 추가한다.
2. `accounts.display_name`을 추가하고 기존 팀 이름을 표시 이름으로 이관한다. 팀이 없는 예외 계정도 보존하며 누락·길이 조건을 검증한다.
3. 계정 조회와 인증은 팀 행 존재를 필수 조건으로 삼지 않는다. 신규 계약의 계정은 팀 없이 인증할 수 있어야 한다.
4. 기존 Unity가 보내는 `teamName`과 사용하는 `teamId`·`teamName`의 임시 호환 범위를 문서화한다. 레거시 처리 경로와 새 `displayName` 처리 경로를 구분하고 두 값을 함께 보내는 경우의 충돌 규칙도 검증한다.
5. 레거시 경로가 필요로 하는 팀 조회·생성은 호환 어댑터로 제한한다. 새 계정의 인증 권한이나 로그인 성공 조건이 되지 않게 한다.
6. 132·133에서 Unity를 새 계약으로 바꾸고, 134에서 레거시 경로와 미사용 경기 기능을 정리한다. 기존 DB의 물리 삭제는 별도 데이터 처리 계획과 적용 검증 후 다룬다.

이번 Story에서 방·경기 데이터나 운영 DB를 삭제하지 않는다. 인증 정상 경로와 기존 사용자의 로그인 유지가 우선이다.

### 검증 범위

- 기존 데이터가 있는 PostgreSQL에 마이그레이션을 적용하여 이름 이관과 계정·인증 정보 보존을 확인한다.
- 팀 없는 새 계정과 기존 계정의 자체/Google 가입·로그인·내 정보·갱신·로그아웃을 확인한다.
- 중복 이메일, 잘못된 입력, 비활성 계정, refresh 재사용·동시 요청, Google 명시적 연결을 회귀 검증한다.
- 과도기 요청·응답과 Unity DTO 호환성을 확인한다.
- OpenAPI와 계약 예시를 구현과 함께 갱신한다. 실제 Google 계정 검증과 모의 제공자 검증을 구분한다.

## 후속 작업의 경계

- 128: 맵 상세에 체크포인트를 묶어 반환한다. 실제 데이터 등록·배포 도구는 [125](https://ssafy.atlassian.net/browse/S15P31A206-125)와 연계한다. 테스트 샘플을 검증 없이 실제 맵으로 활성화하지 않는다.
- 129: 캐릭터 목록에 현재 계정의 해금 상태를 함께 제공한다. 기본 캐릭터는 `is_default`, 추가 해금은 `user_characters`로 구분한다. 해금 조건 표시를 위한 `achievements` 정의도 이 Story에서 마련한다.
- 130: 아이템 응답에 사용/방어 모션 규칙을 포함한다. 프레임별 모션 입력과 실시간 아이템 판정은 로컬 처리다.
- 131: 업적은 플레이 요약을 받아 서버가 판단한다. 진행도와 지급을 원자적으로 갱신하고 재시도를 구분할 처리 영수증을 저장한다. ERD 16개 테이블 외에 기존 `idempotency` 재사용 또는 별도 영수증 구조가 필요하다. 보관·재전송 허용 범위를 명시하며 임의 만료로 재집계를 허용하지 않는다.
- 132: `AppSession`과 기존 `NoddsayClientSession`의 중복 인증 상태를 정리하고 기존 Google 클라이언트를 새 UI에 연결한다.
- 133: 슬롯을 4인으로 확장하고 API 호출·캐시·해금 반영·진행도 전송을 연결한다. 카메라 인식 알고리즘·게임 물리·사진 UI 전체를 새로 만드는 Story가 아니다. 관련 담당 기능과 연결하고 실제/모의 검증을 구분한다.
- 134: 방 4개, 판 4개, 로그 2개, 결과 2개, 랭킹 1개 API와 워커·필터·이벤트 의존성을 정리한다. 대체 흐름의 회귀 검증을 먼저 완료한다.

## Git·MR 운영

[Git 컨벤션](../convention/git-convention.md)에 따라 Story마다 Feature 브랜치와 MR을 하나씩 만든다.

```text
브랜치: feature/S15P31A206-127-be-account-auth
커밋: feat(auth): 계정 표시 이름 기반 인증으로 전환 (S15P31A206-127)
MR: [S15P31A206-127] feat: 로컬 4인 계정 인증 구조 전환
대상: develop
```

- 최신 develop에서 분기하고, 이후 변경은 feature에서 `git merge origin/develop`으로 반영한다.
- 작업 커밋은 기능·문서·테스트별로 나누고 해당 Story 키를 포함한다.
- Merge commit을 사용하고 squash하지 않는다. 최소 한 명의 다른 팀원 리뷰를 받으며 사용자가 직접 병합한다.
- Jira의 실제 현재 워크플로에는 해야 할 일·진행 중·완료만 있다. 별도 In Review가 생기기 전에는 MR 리뷰 대기를 이슈에 기록하고 진행 중으로 유지한다.
- 검증·리뷰·MR 병합·Story 완료 조건을 충족한 후 Done 처리하고 소스 브랜치를 삭제한다.

## 착수 상태

- [x] Git/Jira 컨벤션 및 기존 구현·이슈 확인
- [x] Story 127~134 생성, 담당자·Epic·SP·선후 관계 설정
- [x] 최신 develop에서 127 브랜치 생성
- [x] 인증 계약·호환 전략·검증 범위 초안 작성
- [ ] 인증 코드 및 DB 마이그레이션 구현
- [ ] 회귀 검증 및 OpenAPI 갱신
- [ ] MR 생성·리뷰·사용자 수동 병합

현재 착수 변경은 문서다. API 구현 완료, 운영 배포 또는 실제 카메라·Google 전체 연동 검증을 의미하지 않는다.


## 구현 착수 업데이트 (2026-10-30)

사용자 요청으로 모든 Story를 MR 생성까지 진행하되 병합하지 않는다.
선행 MR 병합을 기다리는 기존 계획 대신, 후속 Feature를 최신 develop에서 생성하고 필요한 선행 Feature 커밋을 로컬에서 반영한다.
MR은 모두 develop 대상으로 생성하며 선행 MR과 사용자 병합 순서를 명시한다. 공유 develop/master는 변경하지 않는다.
127은 V12와 displayName 인증 계약을 구현했다. 위 착수 체크리스트는 최초 문서 작성 시점이며 검증 결과와 MR 링크는 각 Story/MR에서 추적한다.

## 구현 인계 (2026-10-30)

현재 기준은 [로컬 4인 API 계약](../api/local4-api-contract.md)과 [Unity 연결 안내](unity-local4-api.md)다. 기존 온라인 계약 문서에는 이전 문서 표시를 붙였다.

| Story | 브랜치 접미사 (`feature/S15P31A206-` 뒤) | MR | 내용 |
| --- | --- | --- | --- |
| 127 | `127-be-account-auth` | [!53](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/53) | displayName 계정·이관·인증 |
| 128 | `128-be-map-catalog` | [!54](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/54) | 현재 맵·체크포인트 |
| 129 | `129-be-character-catalog` | [!55](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/55) | 캐릭터·내 해금 조회 |
| 130 | `130-be-item-motion-catalog` | [!56](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/56) | 아이템·모션 규칙 |
| 131 | `131-be-achievement-progress` | [!57](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/57) | 업적 집계·해금·재시도 중복 방지 |
| 132 | `132-fe-account-api` | [!58](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/58) | 자체/Google UI·공통 세션 |
| 133 | `133-fe-local4-api-flow` | [!59](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/59) | 4슬롯·콘텐츠·요약·로컬 사진 연결 |
| 134 | `134-be-retire-race-api` | [!60](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/60) | 기존 온라인 API·워커·SDK 정리 |

MR 대상은 모두 develop이며 누적 의존성이 있으므로 127→128→129→130→131→132→133→134 순서로 사용자가 병합한다. 마지막 브랜치 생성 시 최신 develop `35a886b`에서 !53 병합을 확인했으며, 에이전트는 MR 병합이나 자동 병합을 실행하지 않았다. !53 이후 !54부터 순서대로 검토하면 된다. 다른 팀원 최소 1명의 리뷰 후 merge commit을 사용한다.

최종 134 상태 검증:

- Java 21 / Spring Boot 4.1.2: 단위 검사 11개 통과.
- 별도 로컬 PostgreSQL 16.15: 통합 검사 35개 통과, 추가 V11→V16 이관 검사 1개 통과. 기존 팀 계정·팀 없는 Google 계정·비밀번호 해시·Access/Refresh·Google subject·맵 버전 보존 확인.
- OpenAPI: 활성 17개 작업, 예시 37개, 잘못된 입력 12개, 샘플 흐름과 로컬 링크 검사 통과.
- Unity 순수 C# 검사 57개 통과. 종료 기능의 검사 11개를 제거하고 현재 계정·Google·4인 API 검사는 유지했다.
- 실제 로컬 HTTP 가입→로그인→콘텐츠→업적→해금→로그아웃 흐름 통과.
- 설치된 Unity 6000.6.5f1의 별도 프로젝트에서 프로젝트 C# 스크립트 컴파일 통과. 저장소 지정 6000.6.7f1의 전체 에셋/빌드 및 실제 카메라 플레이 검증을 대체하지 않는다.

통합 검사는 운영 DB에서 실행하지 않는다. `DB_URL`, `DB_USERNAME`, `DB_PASSWORD`를 별도 테스트 PostgreSQL로 지정하고 `mvn -Pintegration verify`를 실행한다. 이관 검사는 `local4_migration_<uuid>` 임시 DB 생성/삭제를 위해 테스트 역할의 CREATEDB 권한이 필요하다. 원래 지정 DB를 clean/drop하지 않는다. 운영 구성의 PostgreSQL 18.6에서 별도 배포 검증은 남아 있다.

운영 데이터와 남은 연결:

- 실제 맵 sceneKey·체크포인트, 아이템/모션 코드, 업적 조건 및 설치 파일 등록은 Story 125와 콘텐츠 담당자가 확정해야 한다. 초기 맵을 임의로 활성화하지 않았다.
- AI/게임 담당자는 SetTrackingStatus, ItemUsed/ItemCountered, CapturePhoto, FinishAsync를 연결해야 한다. 4인 추적·게임 물리·우승팀 판정 자체는 이 API 작업에 포함되지 않는다.
- 실제 Google Cloud 인증, 공식 Unity 버전 전체 빌드, 4명 카메라와 결과 사진 UI 실사용은 수동 검증 대상이다.
- 사진/경기 기록 서버 저장 없음. 진행도 영수증만 중복 방지를 위해 유지하며 기존 경기 테이블은 물리 삭제하지 않는다.
