# 개발자 권한 검증 결과 (2026-11-09)

대상: S15P31A206-251 / S15P31A206-252. API 18082, 웹 5180, 로컬 PostgreSQL `noddsay_gameplay_dev`를 사용했다. 운영 서버 배포나 운영 DB 검증 결과가 아니다.

## 자동 검증

- `DeveloperAccessIntegrationIT`: 6개 통과. 관리자/개발자/일반 사용자/미인증, 같은 로그인 세션의 부여·회수, 목록·상세·CSV 차단, 동시 중복 요청, Origin/CSRF, 관리자 보호, 비활성 계정, 정확한 이메일 검색과 페이지 검증.
- `LiveGameplayIntegrationIT`: 6개 통과. 기존 실시간 수집·통계·CSV 동작 회귀 검증.
- 실행: `./mvnw -q -Pintegration -Dit.test=DeveloperAccessIntegrationIT,LiveGameplayIntegrationIT verify`. Windows 로컬에서는 `JAVA_TOOL_OPTIONS=-Djava.net.preferIPv4Stack=true -Djava.net.preferIPv6Addresses=false`를 사용했다.
- OpenAPI 계약 검사: 46개 operation, 119개 example, 잘못된 입력 17개, 로컬 링크 69개 통과.
- 웹 `npm run lint`, `npm run build` 통과.

## 실제 브라우저와 DB

1. 기존 로컬 개발자 계정을 명시적인 최초 관리자 스크립트로 등록했다. 동일 UUID 재실행 시 관리자 최초 등록 이력이 한 건 유지됐다. 다른 계정을 최초 관리자로 추가하려는 요청은 거절됐다.
2. 관리자에게 대시보드와 팀원 권한 관리 메뉴가 표시됐다. 정확한 이메일로 로컬 검증용 일반 계정을 검색해 UI에서 개발자로 등록했다.
3. 검증 계정으로 로그인하면 대시보드 메뉴만 표시되고, 권한 관리 주소 직접 접근은 거절됐다.
4. 대시보드에서 입력 필터를 `모든 입력`으로 바꾸면 기존 로컬 13경기가 조회됐다. CSV 내보내기 버튼으로 ZIP을 다운로드하고 다음 행 수를 확인했다.

| 파일 | 데이터 행 수 |
| --- | ---: |
| games.csv | 13 |
| seats.csv | 20 |
| motion_requests.csv | 54 |
| team_results.csv | 26 |
| item_events.csv | 115 |
| collision_events.csv | 595 |
| game_rules.csv | 182 |

ZIP에는 조회 조건을 담은 `export.json`도 포함됐다. 이 경기들은 기존 로컬 자동 검증 기록이며 팀원이 공용 서버에서 플레이한 경기와 구분한다.

5. 관리자 UI에서 권한을 회수했다. DB에 해당 계정의 부여·회수 이력이 각각 한 건 남았고 개발자 권한 행은 0건이었다. 기존 경기 13건은 보존됐다.
6. 회수된 계정으로 로그인하면 홈 개발자 메뉴가 없고 `/dev-dashboard` 직접 접근도 거절됐다. 기존 세션의 다음 API 요청 및 CSV 거절은 위 HTTP 통합 테스트에서도 확인했다.
7. 좁은 브라우저 화면에서 검색, 확인, 역할 표시와 표의 가로 스크롤을 확인했다. 관리자 계정으로 다시 로그인한 검토 화면을 남겼다.

로컬 증거는 Git 제외 경로 `Artifacts/DeveloperAccess/access-management.png`, `access-revoked.png`에 저장했다. 검증용 팀원 계정의 권한은 최종적으로 회수된 상태다.

## 배포 전 남은 작업

- 선행 API Story 247 및 웹 Story 249를 먼저 리뷰·반영하고 251/252를 반영한다.
- Story 253에서 공용 API·웹 배포, 실제 운영 계정 UUID의 최초 관리자 등록, 팀원 PC Unity 플레이 → 공용 DB → 대시보드·CSV 대조를 수행한다.
- 이 작업에서 운영 데이터·운영 권한·Unity 빌드는 변경하지 않았다.
