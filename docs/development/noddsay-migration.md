# noddsay 명칭·DB 전환 안내

2026-10-26 사용자 전달로 확정한 영문 이름은 **noddsay**다. 114번 인증 구현의 수정 사항으로 실행 설정·소스·문서를 통일한다.

## 현재 이름

| 대상 | 적용값 |
| --- | --- |
| 제품명·Unity 메뉴 | `noddsay` |
| Windows 실행 파일 | `Builds/Windows/noddsay.exe`, 데이터 폴더 `noddsay_Data` |
| Windows Application Identifier | `com.a206.noddsay` |
| C# namespace | `Noddsay.Core`, `Noddsay.Motion`, `Noddsay.Editor` |
| Java package / Maven groupId | `com.noddsay.backend` / `com.noddsay` |
| Spring Boot 시작 클래스 | `NoddsayBackendApplication` |
| Spring application / Compose project | `noddsay-backend` |
| PostgreSQL 기본 DB / 로그인 계정 / 앱 스키마 | `noddsay` / `noddsay` / `noddsay` |
| 신규 Compose 볼륨 | `noddsay-postgres-data` (`DB_VOLUME_NAME`으로 지정 가능) |
| Docker 컨테이너 내부 실행 사용자 | `noddsay` |

API 8080, PostgreSQL 5432, 운영 HTTPS 443은 그대로다. 회사 식별자 `A206`, 저장소·Jira 키 `S15P31A206`, Unity script GUID는 프로젝트 이름과 별개이므로 유지한다. Redis는 추가하지 않는다.

## 새 환경

[백엔드 안내](backend-guide.md)에 따라 `.env.example`을 복사하고 DB 비밀번호를 설정한다. DB 이름·계정은 `noddsay`, 볼륨은 `noddsay-postgres-data`가 기본값이다.

신규 DB도 V1 → V2 → V3를 실행한다. 최종 인증 테이블은 `noddsay.accounts`, `noddsay.teams`, `noddsay.auth_sessions`, `noddsay.access_tokens`, `noddsay.refresh_tokens`다. Flyway 이력은 `public.flyway_schema_history`에 남긴다.

`spring.flyway.default-schema=public`을 명시한다. DB 계정과 앱 스키마 이름이 같으면 PostgreSQL 기본 search_path의 `$user` 때문에 재시작 시 기본 스키마가 `noddsay`가 된다. Flyway 이력 위치를 고정하지 않으면 기존 이력을 찾지 못해 시작에 실패한다. 기존 이력을 삭제하거나 baseline으로 우회하지 않는다.

## 이미 데이터가 있는 환경

**`.env`의 DB_NAME/DB_USERNAME 변경은 기존 DB·계정의 이름을 바꾸지 않는다. Compose project 이름만 변경하면 기존 볼륨 대신 빈 볼륨을 사용하게 될 수도 있다.** 기존 데이터를 보존하려면 아래 항목을 함께 전환한다.

1. 기존 DB에서 백업을 확보하고 백업 파일을 Git/Docker 이미지에 포함하지 않는다.
2. 기존 API·DB 컨테이너를 기존 Compose project 이름으로 정지한다. 데이터 볼륨은 삭제하지 않는다. 원래 기본 project는 `nodyssey-backend`, 기본 볼륨은 `nodyssey-backend_postgres-data`였지만 실제 `docker volume ls`와 컨테이너 mount를 확인한다.
3. 기존 볼륨을 그대로 재사용할 때는 `.env`의 `DB_VOLUME_NAME`을 **확인한 기존 볼륨 이름**으로 지정한다. 이 값은 물리 저장소 참조이며 과거 이름을 유지해도 새 앱 스키마 이름에는 영향이 없다. 두 PostgreSQL 컨테이너가 같은 볼륨을 동시에 사용하면 안 된다.
4. DB·로그인 계정 이름까지 바꾸려면 API 연결을 종료하고, 대상 계정과 다른 관리자 계정으로 **다른 DB (`postgres` 등)**에 접속해 아래 DDL을 실행한다. 실제 기존 이름이 다르면 그 이름을 사용한다. 대상 이름이 이미 있으면 합치거나 덮어쓰지 않는다.

```sql
-- 관리자 연결: 현재 DB는 postgres, 현재 로그인 계정은 변경 대상과 달라야 한다.
-- API 등 기존 DB의 접속을 정상 종료한 후 실행한다.
ALTER DATABASE nodyssey RENAME TO noddsay;
ALTER ROLE nodyssey RENAME TO noddsay;
```

5. DB 이름·계정의 변경 후 `.env`를 `DB_NAME=noddsay`, `DB_USERNAME=noddsay`와 실제 비밀번호로 맞춘다. `DB_URL`을 직접 쓰는 환경은 DB 경로도 함께 바꾼다. MD5 방식으로 저장된 DB 계정 비밀번호는 role rename 때 무효화되므로 관리자의 `psql`에서 `\password noddsay`로 다시 설정한다. 새 환경은 SCRAM을 사용한다. 실제 비밀번호를 SQL 파일·터미널 기록·Git에 넣지 않는다.
6. 새 백엔드를 시작하면 V3가 `ALTER SCHEMA nodyssey RENAME TO noddsay`를 실행한다. 기존 테이블·외래키·회원·비밀번호 해시·세션·토큰 해시는 그대로 유지된다. V3에 DB 이름·로그인 계정 rename은 포함되지 않는다.
7. V3 성공 이력, `GET /actuator/health/readiness`, 기존 계정 로그인 및 기존 Access/Refresh를 검증한다. 스키마 전환 후에는 예전 앱 바이너리를 그대로 다시 실행하지 않는다.

기존 DB/계정 이름을 당장 바꾸기 어려운 환경은 해당 실제 값을 DB_NAME/DB_USERNAME/DB_URL에 유지하고 스키마 V3만 먼저 적용할 수 있다. DB 이름·계정은 환경변수이고, 앱 SQL이 참조하는 스키마는 `noddsay`다.

물리 볼륨 이름까지 `noddsay-postgres-data`로 바꾸려면 기존 볼륨의 PostgreSQL 백업을 새 볼륨의 빈 DB에 복원하여 전환한다. Docker 볼륨 이름 변경을 파일 삭제·`down -v`로 대신하지 않는다. 이 저장소 변경만으로 팀 공용/운영 DB나 기존 Docker 볼륨이 변경되었다고 간주하지 않는다.

## 과거 이름이 남는 위치

- `V1__initialize_application_schema.sql`, `V2__create_auth_tables.sql`: 이미 실행된 이력이므로 원본 바이트와 체크섬을 유지한다.
- `V3__rename_application_schema_to_noddsay.sql`: 이름 변경 대상인 기존 스키마 식별자.
- 이 전환 문서: 기존 DB·계정·볼륨을 식별하는 설명.

활성 Java/C# 패키지, SQL 쿼리, 기본 설정, Unity 에셋의 클래스 식별자와 일반 문서에는 이전 영문 이름을 사용하지 않는다. Unity `.meta` GUID를 유지하고 GameRules 에셋의 클래스 식별자를 새 namespace로 맞췄다.

## 검증 범위

기존 이름으로 실행한 서버에서 계정·팀·로그인 세션을 만든 뒤 테스트 DB를 전환했다. V3 전후 인증 테이블 5개의 전체 행·해시와 V1/V2 체크섬이 같았고, 기존 Access·Refresh 및 비밀번호로 조회·갱신·로그인에 성공했다. 팀 공용/운영 DB는 변경하지 않았다.

별도로 만든 `noddsay` DB에서 V1~V3 최초 적용을 확인했다. Flyway 이력 위치 수정 후 `noddsay` 계정으로 단위 4개·실제 PostgreSQL HTTP 통합 16개, 총 20개 테스트를 통과했다. 여러 애플리케이션 컨텍스트가 같은 DB에 순서대로 연결해도 이력 테이블은 `public` 한 곳에 유지된다. OpenAPI 계약 검사와 Compose 설정 검사도 통과했다.

현재 설치된 Unity Editor는 6000.6.5f1, 프로젝트 지정 버전은 6000.6.7f1이다. 설치된 Unity 참조 DLL로 C# 컴파일을 통과했고 GUID·에셋 참조를 확인했다. 지정 버전 Editor에서의 전체 Windows 빌드와 사용자 데이터 경로 이동은 별도 검증 대상이다. 제품명 변경으로 Unity의 기본 저장 경로가 바뀔 수 있으므로 이전 실행 파일의 로컬 저장 데이터를 사용 중인 팀원은 경로를 확인한다.

근거: [PostgreSQL ALTER SCHEMA](https://www.postgresql.org/docs/18/sql-alterschema.html), [ALTER ROLE](https://www.postgresql.org/docs/18/sql-alterrole.html), [Flyway Validate](https://documentation.red-gate.com/flyway/reference/commands/validate).
