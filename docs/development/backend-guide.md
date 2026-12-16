# 메인 백엔드 실행 안내

- Story: [S15P31A206-95](https://ssafy.atlassian.net/browse/S15P31A206-95)
- 계약: [S15P31A206-94](https://ssafy.atlassian.net/browse/S15P31A206-94)
- 2026-10-26 사용자 승인: Java 21 + Spring Boot(Spring MVC) + PostgreSQL, 단일 서버 내부 기능별 모듈 분리.
- 소스 위치: [Backend](../../backend/README.md). Unity의 Assets 밖에 두어 별도 실행·배포한다.

## 구현 상태

| 구현된 API 계층 | 별도 연결·확정 범위 |
| --- | --- |
| Spring Boot 기동, PostgreSQL 연결, Flyway 이력·앱 스키마 초기화, 이메일 인증·비밀번호 재설정 | 외부 SMTP 운영 연결·탈퇴 |
| 방·맵·판·로그·결과·랭킹·릴리스 API | 실제 맵/빌드 파일 등록·게임 물리 검증 |
| 소유권·멱등 처리·로그 검증·영속 검증 작업 | HELD 검토·이상 탐지 임계값 최종 승인 |
| 회원·팀·인증, Unity HTTP·세션·게임 호출 계층 | 카메라·씬·UI에서 API 서비스 호출 연결 |
| DB readiness·liveness, 요청 ID·공통 JSON 오류 | 운영 키 주입·프록시 IP 전달·배포 검증 |

인증 Story [S15P31A206-114](https://ssafy.atlassian.net/browse/S15P31A206-114)에 게임 API·Unity 호출 계층을 추가했다. [연동 안내](unity-api-guide.md)와 [인계표](api-integration-handoff.md)에 실행 조건과 검증을 정리했다. HTTP 세션 쿠키는 사용하지 않으며 토큰 해시·로그인 상태를 PostgreSQL에서 확인한다. 등록한 API 이외의 경로는 계속 차단한다.

## 구성과 포트

| 항목 | 고정·기본값 | 설명 |
| --- | --- | --- |
| Java | 21 | 컴파일·실행 기준 |
| Spring Boot | 4.1.2 | Maven parent로 고정 |
| 빌드 | Maven Wrapper 3.10.0 | 별도 Maven 설치 없이 JDK로 실행 |
| PostgreSQL | 18.6 | Compose `postgres:18.6-bookworm` |
| 로컬 API | 127.0.0.1:8080 | `SERVER_PORT`로 변경 가능 |
| 로컬 DB | 127.0.0.1:5432 | Compose의 `DB_PORT`로 호스트 포트 변경 가능 |
| 운영 API | 내부 8080 | 외부 직접 공개 없이 HTTPS 진입점에서 전달 |
| 운영 DB | 내부 5432 | 내부망에서 API만 접속 |
| 운영 HTTPS | 외부 443 | 인프라 Story에서 실제 도메인·인증서 적용 |

```text
Unity → HTTPS 443 → Nginx → Spring Boot 8080 → PostgreSQL 5432
```

PostgreSQL JDBC·Flyway·Spring Security 등 의존성 버전은 Spring Boot의 dependency management를 따른다. PostgreSQL 18 이미지의 데이터 볼륨은 `/var/lib/postgresql`에 연결한다. 원본 영상·토큰·비밀번호를 로그로 남기는 기능은 추가하지 않는다.

## Docker로 로컬 실행

Docker Desktop의 Linux 엔진과 Compose가 실행 중이어야 한다. 저장소 루트에서:

```powershell
Set-Location backend
Copy-Item .env.example .env
```

`.env`의 `DB_PASSWORD`를 로컬 개발용 값으로 바꾼 뒤 실행한다. `.env`는 Git과 Docker 빌드 컨텍스트에서 제외된다.

```powershell
docker compose up --build -d
docker compose ps
Invoke-RestMethod http://localhost:8080/actuator/health/readiness
docker compose logs api
```

정상 응답은 `{"status":"UP"}`이다. 로컬 Compose는 호스트의 API·DB 포트를 모두 `127.0.0.1`에만 바인딩한다. 다른 PC·노트북에서 직접 접근하는 배포 설정은 별도로 구성한다.

```powershell
docker compose stop
docker compose start
```

중지·재시작해도 named volume의 DB 데이터는 유지된다. `.env`의 초기 DB 이름·사용자·비밀번호는 새 데이터 볼륨 생성 시에만 적용된다. 기존 DB의 비밀번호 변경은 PostgreSQL에서 별도로 수행하며 설정 변경 문제를 해결하려고 볼륨을 삭제하지 않는다.

## 운영과 같은 버전으로 로컬 실행

[S15P31A206-143](https://ssafy.atlassian.net/browse/S15P31A206-143). 운영 서버는 `master`를 자동 배포한다([운영 문서](server-guide.md#자동-배포-jenkins)). 운영에서 난 문제를 재현하거나 운영과 같은 버전의 API에 클라이언트를 붙여 확인할 때, `master`의 `backend`만 따로 꺼내 로컬에 띄운다. 운영 데이터는 복사하지 않는다. 빈 DB에 Flyway가 구조와 게임 콘텐츠(V14·V23 등)를 만든다.

| 항목 | 값 | 이유 |
| --- | --- | --- |
| 폴더 | 저장소 옆 `noddsay-prod-local`(`backend`만) | Unity 작업 폴더의 브랜치를 바꾸지 않는다 |
| Compose 프로젝트 | `noddsay-prod-local` | 위 기본 로컬 스택(`noddsay-backend`)의 컨테이너를 덮어쓰지 않는다 |
| DB | `127.0.0.1:5433`, 볼륨 `noddsay-prod-local-postgres-data` | 기본 5432·`noddsay-postgres-data`와 나눈다 |
| API | `http://localhost:8081` | 기본 8080과 나눈다 |
| 메일함 | Mailpit `http://localhost:8025` | 가입 인증번호를 받는다. 실제 메일은 나가지 않는다 |

1. 저장소 루트(PowerShell)에서 `master`의 `backend`만 꺼낸다.

```powershell
git fetch origin master
git worktree add --detach --no-checkout ..\noddsay-prod-local origin/master
git -C ..\noddsay-prod-local sparse-checkout set backend
git -C ..\noddsay-prod-local checkout
Set-Location ..\noddsay-prod-local\backend
```

2. `.env`를 만든다. DB 비밀번호와 메일 인증 키는 무작위로 만들고, 포트·볼륨·프로젝트 이름을 위 표대로 바꾼다. `.env`가 이미 있으면 아무것도 바꾸지 않는다. 새로 만들면 DB 비밀번호가 바뀌어 이미 만든 DB 볼륨에 접속하지 못하기 때문이다. `COMPOSE_FILE`이 Mailpit 설정을 함께 읽게 하므로, 이 폴더에서는 `-f` 없이 `docker compose`만 쓴다(구분자 `;`는 Windows 기준).

```powershell
if (Test-Path .env) { Write-Warning '.env가 이미 있어 건너뜁니다.' } else {
  function New-LocalKey { $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b) }
  $envLines = (Get-Content .env.example) `
    -replace '^DB_PASSWORD=.*', "DB_PASSWORD=$(New-LocalKey)" `
    -replace '^DB_PORT=.*', 'DB_PORT=5433' `
    -replace '^API_PORT=.*', 'API_PORT=8081' `
    -replace '^DB_VOLUME_NAME=.*', 'DB_VOLUME_NAME=noddsay-prod-local-postgres-data' `
    -replace '^SIGNUP_CODE_KEY=.*', "SIGNUP_CODE_KEY=$(New-LocalKey)"
  $envLines + @(
    '# Production-version local stack (S15P31A206-143)',
    'COMPOSE_PROJECT_NAME=noddsay-prod-local',
    'COMPOSE_FILE=compose.yaml;compose.mailpit.yaml',
    'CAMERA_LOG_VOLUME_NAME=noddsay-prod-local-camera-log-data'
  ) | Set-Content .env -Encoding ascii
}
```

3. 실행하고 운영과 같은 버전인지 확인한다.

```powershell
docker compose up --build -d
docker compose ps
Invoke-RestMethod http://localhost:8081/actuator/health/readiness
docker compose exec db psql -U noddsay -d noddsay -tAc "select version from flyway_schema_history where success order by installed_rank desc limit 1"
```

readiness는 `UP`이어야 한다. 첫 빌드는 몇 분 걸리고, API가 뜨는 동안에는 readiness가 실패할 수 있으니 잠시 뒤 다시 확인한다. 마지막 숫자는 `src\main\resources\db\migration`의 가장 큰 `V` 번호와 같아야 한다. Jenkins `noddsay-deploy`의 마지막 빌드가 성공이면 운영은 `master`와 같은 커밋이므로 이 숫자가 운영 DB 버전이다(2026-11-10 기준 `26`). 8025를 다른 Mailpit 컨테이너가 쓰고 있으면 `docker ps --filter publish=8025`로 이름을 찾아 `docker stop <이름>`으로 멈춘다. 컨테이너를 멈춘 직후 같은 포트로 다시 띄우면 Docker Desktop이 `ports are not available`을 낼 수 있다. 몇 초 뒤 같은 명령을 다시 실행한다(`stop` 직후 `start`도 같다).

4. 테스트 계정으로 가입한다. [회원가입 이메일 인증](signup-email-verification.md)의 "Postman에서 한 번 가입해 보기" 01~04를 그대로 따르되, 컬렉션 변수 `apiBase`의 로컬 값을 `http://localhost:8081/api/v1`로 바꾸고 끝나면 되돌린다. 인증번호는 [Mailpit](http://localhost:8025)에서 확인한다.

5. 가입한 계정으로 로그인해 콘텐츠를 조회한다. 비밀번호는 입력 창에 넣는다.

```powershell
$api = 'http://localhost:8081/api/v1'
$body = @{ email = 'signup-test@example.test'; password = (Read-Host '비밀번호') } | ConvertTo-Json
$auth = Invoke-RestMethod -Method Post "$api/auth/login" -ContentType 'application/json' -Body $body
$h = @{ Authorization = "Bearer $($auth.accessToken)" }
foreach ($p in 'maps', 'characters', 'items', 'motions') { "$p $(@((Invoke-RestMethod "$api/$p" -Headers $h).$p).Count)" }
```

`email`은 4번에서 가입한 주소로 바꾼다. `master` `789c8a79` 기준으로 `maps 2`, `characters 6`, `items 3`, `motions 6`이 나온다.

운영이 새 버전으로 배포되면 `noddsay-prod-local\backend`에서 아래를 실행한다. Flyway는 새 마이그레이션만 추가한다.

```powershell
git fetch origin master
git checkout --detach origin/master
docker compose up --build -d
```

멈출 때는 `docker compose stop`, 다시 켤 때는 `docker compose start`를 쓴다. 다 쓴 뒤에는 `docker compose down`으로 컨테이너를 지우고, 저장소 루트에서 `git worktree remove ..\noddsay-prod-local`로 폴더를 지운다. 로컬 DB까지 지우려면 `docker volume rm noddsay-prod-local-postgres-data noddsay-prod-local-camera-log-data`를 실행한다. 이름을 지정해서 지우므로 기본 로컬 스택의 볼륨은 남는다.

2026-11-10 확인(`master` `789c8a79`, Windows, Docker Desktop): 위 1~5와 정리 명령을 그대로 실행했다. readiness `UP`, Flyway `26`(운영 DB와 같음), Postman 01~04와 같은 요청으로 가입 `AUTHENTICATED`, 로그인 후 `maps 2`·`characters 6`·`items 3`·`motions 6`.

## JDK로 API 실행

JDK 21과 PostgreSQL 18.6을 준비한다. `JAVA_HOME`은 JDK 21 경로이며 `DB_PASSWORD`는 실행 프로세스 환경변수에 제공한다. DB와 계정은 미리 만들고, 마이그레이션 계정에 해당 DB의 스키마 생성 권한을 부여한다.

```powershell
Set-Location backend
$env:DB_URL = 'jdbc:postgresql://localhost:5432/noddsay'
$env:DB_USERNAME = 'noddsay'
# DB_PASSWORD는 로컬 실행 환경에서 설정한다.
.\mvnw.cmd spring-boot:run
```

Compose의 `.env`는 JVM에 자동으로 로드되지 않는다. 호스트에서 Maven으로 실행할 때는 위 환경변수를 별도로 설정한다. `DB_PASSWORD`를 설정하지 않으면 기동 실패하도록 구성했다. 기본 설정에 비밀번호를 넣지 않는다.

Linux/macOS에서는 같은 환경변수를 설정한 뒤 `./mvnw spring-boot:run`을 사용한다. 실행 jar 생성은 `./mvnw package`, Windows에서는 `.\mvnw.cmd package`다.

## DB 스키마와 상태 확인

- Flyway V1·V2는 최초 스키마와 인증 테이블을 생성한 원본 이력이다. V3가 기존 스키마를 `noddsay`로 이름 변경하며 회원·팀·세션·토큰·외래키를 보존한다. 새 DB도 V1 → V2 → V3 순서로 최종 이름을 적용한다.
- Flyway 이력은 `public.flyway_schema_history`에 기록한다. V1·V2의 과거 이름은 체크섬 보존을 위해 유지한다. 적용된 migration을 수정하지 않고 V4 이후 새 migration으로 추가한다.
- DB 이름·로그인 계정·기존 Docker 볼륨 전환은 [명칭 전환 안내](noddsay-migration.md)를 따른다. `.env` 변경만으로 기존 DB/계정이 바뀌지는 않는다.
- Hibernate 자동 스키마 변경이나 별도의 `schema.sql`을 섞지 않는다. Flyway clean은 비활성화했다.
- Compose의 `POSTGRES_USER`는 로컬 초기화용 계정이다. 운영에서는 migration 계정과 최소 권한 실행 계정을 인프라 구성에서 구분한다.

| 요청 | 정상 | DB 중단 시 |
| --- | --- | --- |
| `GET /actuator/health/liveness` | 200 UP | 서버가 살아 있으면 200 UP |
| `GET /actuator/health/readiness` | 200 UP | 503 DOWN |
| `GET /actuator/health` | 200 UP | 503 DOWN |
| `GET /api/v1/users/me` | 유효한 Bearer이면 200, 없으면 401 | 토큰 DB 조회가 필요한 요청은 503 |

DB 상세·접속 주소·환경변수는 상태 응답에서 숨긴다. `/actuator/env` 등 운영 정보 경로는 열지 않는다. DB가 처음부터 연결되지 않거나 migration에 실패하면 애플리케이션도 기동을 완료하지 않는다.

응답에는 서버가 새로 발급한 `X-Request-Id`를 붙인다. 오류의 JSON `requestId`와 같으며 클라이언트가 보낸 ID를 그대로 신뢰하지 않는다. 미인증 응답은 `AUTHENTICATION_REQUIRED`, 인증된 요청의 접근 거부는 `ACCESS_DENIED`다.

## 테스트

DB 없이 실행하는 단위 테스트:

```powershell
.\mvnw.cmd -B test
```

별도 PostgreSQL 테스트 DB를 준비하고 `DB_URL`, `DB_USERNAME`, `DB_PASSWORD`를 지정한 뒤 통합 테스트:

```powershell
$env:DB_URL = 'jdbc:postgresql://localhost:5432/noddsay_test'
# 테스트 DB의 DB_USERNAME, DB_PASSWORD 설정
.\mvnw.cmd -B -Pintegration clean verify
```

실제 PostgreSQL을 사용하며 H2로 대체하거나 Docker 미실행 때문에 통합 테스트를 자동 건너뛰지 않는다. 통합 테스트는 테스트 DB에 Flyway migration을 실행한다. 운영 DB를 지정하지 않는다. 애플리케이션 포트는 테스트에서 임의의 빈 포트를 사용한다.

Docker 엔진 없이 Compose 설정 형식만 확인할 때:

```powershell
docker compose --env-file .env.example config --quiet
```

## 서버 기반 검증 기록 — S15P31A206-95, 2026-10-26

- Windows, Temurin JDK 21.0.12.1, Spring Boot 4.1.2, 실제 PostgreSQL 18.6에서 검증.
- 요청 ID 단위 테스트 1개, PostgreSQL·HTTP 통합 테스트 3개 통과. 실DB 연결·마이그레이션·트랜잭션 rollback·미인증 오류·상태 정보 비노출 확인.
- 별도 jar를 127.0.0.1:8080에 실행하여 readiness 200, 보호 경로 401을 확인.
- PostgreSQL 중지 시 readiness 503·liveness 200, 재시작 후 readiness 200 복구 확인.
- 같은 DB로 애플리케이션을 다시 시작해 기존 migration 1건을 유지하고 재적용하지 않는지 확인.
- Compose 설정 검증 통과. Docker Desktop은 호스트의 `dockerInference` 소켓 초기화 오류로 기동하지 못하여 Docker 이미지 빌드·컨테이너 통합 실행은 미검증.
- 위 기록은 95번 서버 기반 작업 시점이다. 인증 구현·추가 검증은 [114번 안내](auth-guide.md)를 따른다. 실제 도메인·인증서의 HTTPS 443, Unity·카메라 연결과 게임 API는 후속 범위다.

공식 근거: [Spring Boot 시스템 요구사항](https://docs.spring.io/spring-boot/system-requirements.html), [DB 초기화](https://docs.spring.io/spring-boot/how-to/data-initialization.html), [상태 endpoint](https://docs.spring.io/spring-boot/reference/actuator/endpoints.html), [PostgreSQL 공식 이미지](https://hub.docker.com/_/postgres).
