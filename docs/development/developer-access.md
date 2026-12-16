# 개발자 메뉴와 팀원 권한 관리

Story 251(API), 252(웹). 선행 247(API 대시보드), 249(웹 대시보드)를 먼저 반영한다. 공용 배포·11:26 경기 조사는 Story 253에서 추적한다.

- API: [MR !149](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/149), 선행 [MR !147](https://lab.ssafy.com/s15-final/S15P31A206/-/merge_requests/147).
- 웹: [PR #6](https://github.com/<team>/noddsaywebpage/pull/6), 선행 [PR #5](https://github.com/<team>/noddsaywebpage/pull/5). 모두 팀 웹 저장소를 대상으로 한다.
- [로컬 브라우저·API·DB 검증 결과](developer-access-verification.md).
- 운영 담당자 인계: [1.1.0 배포 순서와 주의사항](../releases/1.1.0-handoff.md). 저장소 반영과 EC2 배포를 구분한다.

기존 웹 로그인 계정에 역할을 추가한다. 관리자는 대시보드·CSV와 팀원 권한 관리를 사용하고, 개발자는 대시보드·CSV만 사용한다. 일반 사용자에게는 개발자 메뉴가 보이지 않으며 API에서 매 요청 차단한다. 계정·경기·비밀번호를 새로 만들거나 바꾸지 않는다.

## 사용

1. 웹사이트에 로그인한다. 개발자는 상단의 **개발자 대시보드**, 관리자는 **팀원 권한 관리** 메뉴도 본다.
2. `/developer-access`에서 팀원의 가입 이메일을 정확히 검색한다. 빈 검색은 기존 권한 보유자만 표시한다.
3. 대상 이메일과 변경 내용을 확인하고 **부여 확인** 또는 **회수 확인**을 누른다.
4. 결과와 변경 이력을 확인한다. 회수는 다음 API 요청부터 기존 로그인에도 적용된다. 메뉴 권한은 15초 및 화면 복귀 시 재조회한다.

현재 개발자는 모든 계정의 경기 데이터를 볼 수 있다. 관리 권한은 웹에서 생성·위임·회수할 수 없다. 기존 관리자 자신이나 다른 관리자의 조회 권한도 웹에서 회수할 수 없다. 계정 삭제·게임 데이터 삭제 기능은 포함하지 않는다.

## 최초 관리자 지정

V26 적용 후, 운영자가 대상 DB와 **본인 운영 계정 UUID**를 확인하고 한 번 실행한다. 로컬 `dev@example.test`는 운영 계정이 아니다. 스크립트는 활성 계정만 허용하고, 최초 관리자 외의 추가 등록을 거절한다. 같은 UUID로 재실행해도 중복 등록·이력이 생기지 않는다.

```sh
psql "$DATABASE_URL" -v ON_ERROR_STOP=1 -v manager_user_id='<본인 계정 UUID>' -f backend/scripts/bootstrap-developer-manager.sql
```

DB 접속 자격 증명은 서버의 기존 보관 수단을 사용한다. 웹 번들, Git, 쿼리 문자열에 관리자 키나 DB 비밀번호를 넣지 않는다. 일반 가입이나 이메일 도메인으로 자동 승격하지 않는다.

관리자 계정을 변경해야 하면 서버 운영자가 확인한 새 활성 계정을 트랜잭션 안에서 먼저 등록하고 기존 관리자 행을 회수한다. 마지막 활성 관리자를 먼저 제거하지 않는다. 이 복구 작업은 웹 개발자 권한 관리와 별도 운영 작업이며 담당자·대상·사유를 기록한다. 최초 등록 스크립트를 여러 계정에 반복해서 사용하지 않는다.

## API

모두 `/api/v1/web/developer` 아래 기존 HttpOnly 세션을 사용한다. `GET /access`는 로그인 계정의 `canViewDashboard`, `canManageDevelopers`만 반환한다. 나머지 권한 관리 API는 관리자만 접근한다.

| 요청 | 결과 |
| --- | --- |
| `GET /access` | 현재 계정의 권한 |
| `GET /members?email=...&offset=0&limit=20` | 정확한 이메일 검색 또는 기존 권한 보유자 목록 |
| `POST /members/{userId}` | `{ "developer": true, "expectedDeveloper": false }`로 부여, 반대로 회수 |
| `GET /access-events?offset=0&limit=20` | 변경자·대상·부여/회수·시각, 최신순 |

POST는 Origin 및 X-CSRF-Token을 검사한다. 서버는 세션/관리자 권한과 대상 계정을 트랜잭션에서 확인하고 대상 계정 행을 잠근다. 같은 변경 재시도는 `changed:false`로 반환하며 이력을 추가하지 않는다. 실제 변경만 감사 테이블에 기록한다. 사용 중지 계정은 부여할 수 없지만 기존 개발자 권한은 회수할 수 있다. 페이지 크기는 최대 50이다. 사용자 입력 HTML은 렌더링하지 않는다.

`MANAGER_ACCOUNT_PROTECTED`/`ACCESS_CHANGED`/`ACCOUNT_DISABLED`는 409, 잘못된 대상은 404, 미인증은 401, 관리 권한 부족은 403이다. 모든 응답은 no-store이다. 기존 게임 기록은 변경하지 않으며 `developer_accounts`의 기존 권한은 유지한다.

## 로컬 검증

`scripts/review/start-developer-access-review.ps1`은 기본적으로 로컬 검증 DB와 API 18082, 웹 5180을 사용한다. JAVA_HOME, DB_PASSWORD를 설정하고 실행한다. 기존 18081/5178 대시보드 서버는 그대로 유지한다. `-Restart`는 이 스크립트가 시작한 프로세스만 재시작한다.

```powershell
./scripts/review/start-developer-access-review.ps1
```

검증 API에 V26이 적용된 뒤 로컬 검증 계정을 최초 관리자로 등록한다. 테스트는 `DeveloperAccessIntegrationIT`와 기존 `LiveGameplayIntegrationIT`에서 정상/거절, 동시 재전송, 권한 회수 후 같은 세션의 목록·상세·CSV 거절, 원본 경기 보존을 확인한다.
