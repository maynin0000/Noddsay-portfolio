# noddsay backend

Java 21 / Spring Boot 4.1.2 / PostgreSQL 18.6 기반의 메인 서버 실행 구성이다.

기본 DB·계정·스키마는 `noddsay`, 신규 Docker 볼륨은 `noddsay-postgres-data`다. 기존 데이터를 사용 중이면 [명칭·DB 전환 안내](../docs/development/noddsay-migration.md)를 먼저 따른다.

- 담당 Story: [S15P31A206-95](https://ssafy.atlassian.net/browse/S15P31A206-95)
- [설치·실행·검증 안내](../docs/development/backend-guide.md)
- API 계약 Story: [S15P31A206-94](https://ssafy.atlassian.net/browse/S15P31A206-94)

로컬 4인 흐름에 필요한 활성 API 34개를 제공한다. [현재 API 계약](../docs/api/local4-api-contract.md), [회원가입 이메일 인증과 Postman](../docs/development/signup-email-verification.md), [Unity 연결](../docs/development/unity-local4-api.md), [전환 인계](../docs/development/local4-api-migration-plan.md)를 참고한다. 방·경기·로그·랭킹(`/leaderboards`) API는 410으로 종료되었고 기존 DB 데이터는 보존한다. 맵별 완주 랭킹은 경기 로그를 읽는 공개 `GET /rankings`로 새로 제공한다(Story 267). GAME_RESPONSE_KEY는 새 서버에서 사용하지 않는다.

`.env.example`을 `.env`로 복사하고 로컬 비밀번호를 지정한 뒤 이 폴더에서 `docker compose up --build -d`로 실행한다.

이전 구조를 쓰던 Linux 클론에서는 기존 `Backend/.env`와 로컬 카메라 로그 `Backend/var/`를 새 `backend/`에서 사용하도록 옮긴다. 기존 DB 연결에는 같은 환경값을 사용한다.

## 성능 개선 기록

수치는 측정 환경과 함께 읽는다. 환경이 다른 두 값은 개선 전후로 비교하지 않는다.

- **랭킹 요약 테이블(V32)**: 업로드할 때 계정·팀별 최고 기록만 `ranking_best_records`에 저장한다. 30만 건 `desert-oasis` 랭킹이 Windows PC(Ryzen 5 3500X, PostgreSQL 18.6 Docker)에서 DB 중앙값 1,875 → 0.24 ms, HTTP p95 1,901 → 86 ms, Linux 4 vCPU 컨테이너에서 DB 540.1 → 0.21 ms, HTTP p95 585.0 → 13.9 ms. 같은 환경 안에서만 비교한다. 조회 시간이 기록 수와 관계없어졌고 결과는 기존 쿼리와 같다. 갱신은 운영 기본값 `inline`(업로드 트랜잭션 안), 선택 `kafka`(아웃박스 → Kafka → 소비자, 반영 p95 0.21초, 재시도·DLT·대조 작업, 로컬 실제 브로커로 검증). V33에서 쓰이지 않게 된 V31 인덱스를 지웠다. [설계와 측정](../docs/development/ranking-read-model.md)
- **혼합 부하**: "1,000명"은 동시 접속이 아니라 **25초 동안 나눠 도착한 1,000명, 초당 약 84건**이다. 30만 건 데이터에서 V31은 이 부하를 따라가지 못해(처리율 초당 70건, 로그인 p95 9.0초) V32는 예약된 초당 84건을 처리했다(로그인 p95 0.18초).
- **로그인**: EC2의 p95 16.676초(2026-11-06, HTTPS 프록시 경유, 게임 조회 포함)와 로컬 p95 2.174초(2026-12-08, 루프백)는 조건이 달라 개선율로 쓰지 않는다. 로컬 2.1초는 계산 슬롯 4개가 50건을 13번에 나눠 처리하는 의도된 대기(13 × 약 171 ms)다. 같은 EC2 조건의 재측정 절차는 [동시 로그인 문서](../docs/development/login-transactions.md#ec2-재측정-절차)에 있다.
- `/actuator/prometheus`는 `perf` 프로필의 루프백 관리 포트에서만 응답한다. API 포트에서는 노출되지 않음을 `ActuatorExposureIntegrationIT`가 확인한다.

운영 443 HTTPS는 배포 구성 대상이며 `deploy/nginx.conf.example`은 도메인·인증서를 채워야 하는 템플릿이다.

웹 계정 인증은 [웹 인증 안내](../docs/development/web-auth-guide.md)를 따른다. 기존 Unity Bearer API와 별도로 HttpOnly 쿠키·CSRF 계약을 제공한다.

웹에서 설치된 Unity를 실행하는 인증 인계는 [앱 인계 안내](../docs/development/web-unity-handoff.md)를 따른다. 실제 웹·Unity 실행 UI는 별도 클라이언트 연결이 필요하다.
