> **이전 온라인 MVP 문서**: 2026-10-30 로컬 4인 전환에서 변경된 인증·방·경기·랭킹 내용은 [현재 API 계약](../api/local4-api-contract.md)이 우선한다. 이 문서는 이전 구현/이관 참조용이다.

# 1차 MVP API 구현 인계 — 2026-10-27

작업 시작 당시 최신 `origin/develop` `378ad8b`에서 아래 순서로 누적 브랜치를 만들었다. 모든 브랜치를 커밋·푸시하고 9개 MR을 `develop` 대상으로 생성했다. 사용자 리뷰·수동 병합 대기 상태이며 자동 병합·develop 병합·운영 배포는 하지 않았다. Jira에도 각 MR 링크를 연결하고 진행 중으로 유지한다.

## MR 방법과 브랜치

**아래 표 순서대로 !37 → !45를 Merge commit 방식으로 병합한다. 모든 MR의 대상은 `develop`이고 squash는 꺼 두었다.** 선행 MR을 병합하면 후속 MR의 diff에서 이미 반영한 변경이 제외된다. 마지막 브랜치에 모든 구현과 최종 계약 보정이 들어 있으므로 실제 게임 연결은 마지막 누적 상태를 기준으로 한다. 소스 브랜치 자동 삭제도 꺼 두었으며 전체 병합 후 정리할 수 있다.

MR 생성 시점의 최신 `origin/develop`은 `ab28754`다. 새로 반영된 Nginx IP 전달·DB 백업 변경과 9개 브랜치의 Git 병합 충돌이 없음을 `git merge-tree --write-tree`로 확인했다. 이 확인은 새 develop과 합친 상태의 런타임 테스트를 의미하지 않는다. 아래 검증 기록은 각 브랜치 구현 시 수행한 로컬 검증이며 GitLab CI 실행 결과는 아니다.

| 순서 | Jira | MR | 브랜치 | 주요 변경 |
| --- | --- | --- | --- | --- |
| 1 | [117](https://ssafy.atlassian.net/browse/S15P31A206-117) | [!37](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/37) | `feature/S15P31A206-117-unity-api-client` | 공통 HTTP·인증 서비스·동시 갱신·Windows DPAPI |
| 2 | [96](https://ssafy.atlassian.net/browse/S15P31A206-96) | [!38](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/38) | `feature/S15P31A206-96-room-api` | 방 4개 API·세션별 로그아웃 연계·RoomApi |
| 3 | [118](https://ssafy.atlassian.net/browse/S15P31A206-118) | [!39](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/39) | `feature/S15P31A206-118-map-api` | 맵 목록·버전 상세·MapApi |
| 4 | [119](https://ssafy.atlassian.net/browse/S15P31A206-119) | [!40](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/40) | `feature/S15P31A206-119-race-api` | 판 생성·시작·중단·조회·암호화 멱등 응답 |
| 5 | [97](https://ssafy.atlassian.net/browse/S15P31A206-97) | [!41](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/41) | `feature/S15P31A206-97-race-logs` | 로그 수집·불변 배치·PUT 재시도·영수증 |
| 6 | [120](https://ssafy.atlassian.net/browse/S15P31A206-120) | [!42](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/42) | `feature/S15P31A206-120-race-results` | 결과 202 접수·PG 영속 검증 작업·폴링 |
| 7 | [121](https://ssafy.atlassian.net/browse/S15P31A206-121) | [!43](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/43) | `feature/S15P31A206-121-leaderboard-api` | 팀 최고·한국 시각 기간·개인/주변 순위 |
| 8 | [122](https://ssafy.atlassian.net/browse/S15P31A206-122) | [!44](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/44) | `feature/S15P31A206-122-release-api` | 게시 빌드 메타데이터·파일 체크섬 검증 |
| 9 | [123](https://ssafy.atlassian.net/browse/S15P31A206-123) | [!45](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/45) | `feature/S15P31A206-123-api-integration` | GameSessionClient·오류 계약·만료/경합 보정·종단 검증 |

## 구현 범위와 실행 조건

- 기존 인증 5개에 신규 16개를 더해 [OpenAPI](../api/openapi.yaml)의 21개 operation을 구현했다. [Unity 호출 안내](unity-api-guide.md)에 서비스별 메서드와 전체 연결 예시가 있다.
- Java 21 / Spring Boot 4.1.2 / PostgreSQL 18.6을 유지한다. API 기본 8080, DB 기본 5432, 외부 HTTPS 443이다. 이번 격리 검증만 API 18080·DB 55432를 사용했다. 운영 포트는 변경하지 않았다.
- 기존 Flyway V1~V3를 수정하지 않고 V4~V10을 추가했다. 방·멱등 응답·맵·판·로그·결과·릴리스·종료 사유를 저장한다. Redis는 사용하지 않는다.
- `GAME_RESPONSE_KEY`: 난수 32바이트의 Base64 값. 같은 DB를 사용하는 API 프로세스에 동일하게 주입하고 보존해야 한다. 값이 없으면 인증/조회는 가능하지만 판 생성은 503이다. 기존 Compose의 환경변수 전달·운영 비밀 주입은 인프라 담당 연결이 필요하다.
- `aegean-delivery`는 비활성 참고 맵이다. 실제 Unity 씬과 검증한 체크포인트/규칙을 등록해야 목록에 나타난다. 설치 파일 메타데이터도 실제 게시 빌드만 등록한다. 초기 `/maps`는 빈 목록, `/client-releases/latest`는 404일 수 있다.
- 개발 제한값: 방 유휴 30분, READY 5분, 기본 경기 300초·제출 유예 30초, 로그 배치 500개/256KiB·최대 64배치, 랭킹 기본 3팀·최대 100팀. 품질 임계값과 설정은 [결과 검증 안내](unity-api-guide.md#결과검증)를 따른다.
- 판 결과는 PENDING → ACCEPTED/HELD/REJECTED. 제출된 로그의 일관성 검증이며 실제 물리·영상의 진위 보장이 아니다. HELD 운영 검토·보관/탈퇴 정책은 별도다.
- 인증 IP 전달 문제의 Nginx/Tomcat 설정·운영 검증(Jira 64), Docker·서버 배포, UI·카메라·물리·맵 씬은 이번 API 연동 범위에서 변경하지 않았다.

## 검증 기록

| 검사 | 결과 |
| --- | --- |
| Java 단위 테스트 | 6개 통과 |
| 실제 PostgreSQL·HTTP 통합 테스트 | 27개 통과, 실패·건너뜀 0 |
| 독립 C# API 검사 | 24개 통과: 동시 갱신, 204/429, 세션 폐기, DPAPI, 불변 배치, 응답 유실 후 생성·제출 재시도 |
| Unity 참조 .NET Standard 2.1 컴파일 | 통과. Newtonsoft의 netstandard 2.0 참조 호환 경고 1개 |
| C# → 실제 Spring → PostgreSQL | 가입·로그인·내 정보·맵·방·판 시작·로그·202 제출·비동기 ACCEPTED·내 랭킹·방 종료·로그아웃 통과 |
| OpenAPI 계약 | 21개 operation·63개 예시·거부 입력 9개 검증 |

서버 검증은 소유권·동시 생성·세션별 로그아웃·만료·암호화 응답·로그 동결/재전송·누락·결과 멱등성·체크포인트·한국 시각 주간 경계·팀 최고/동점·게시 버전 정렬을 포함한다. 테스트 서버는 loopback에만 실행했으며 운영 데이터를 사용하지 않았다.

Unity 프로젝트가 요구하는 Editor는 6000.6.7f1이고 이 PC에는 6000.6.5f1이 설치되어 있다. 프로젝트 버전을 바꾸지 않았으며 해당 Editor로 게임 플레이어 빌드·카메라·UI를 실행했다고 주장하지 않는다. 실제 게임 빌드에서 씬 이벤트를 `GameSessionClient.Logs`와 연결한 검증이 남아 있다.
