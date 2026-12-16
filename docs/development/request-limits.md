# 공유 IP 환경의 인증·웹 조회 제한

- Story: [S15P31A206-217](https://ssafy.atlassian.net/browse/S15P31A206-217)
- 같은 교육장 NAT를 쓰는 사용자는 공인 IP가 같아도 계정·브라우저 세션은 다르다. 개인별 제한과 네트워크 전체 상한을 모두 적용한다.
- 후속 EC2 시험에서 발견한 동시 로그인 503과 수정/재검증은 [로그인 트랜잭션 — Story 219](login-transactions.md)에 기록한다. 요청 제한 정책 통과와 실제 서버의 로그인 처리 용량을 구분한다.
- 인증 POST와 Google 콜백 GET은 인증 IP 한도를 사용한다. 나머지 `/api/v1/web/` GET은 별도의 조회 IP 한도를 사용한다. 한도를 소진해도 다른 종류의 카운터에는 영향을 주지 않는다.

## 기본 정책

| 환경변수 | 기본 분당 한도 | 적용 대상 / 키 |
| --- | ---: | --- |
| `AUTH_REQUESTS_PER_MINUTE` | 600 | 기존 인증 POST, `/api/v1/web/` POST 전체, 데스크톱 실행 bind/exchange POST, Google 콜백 GET / 신뢰 프록시에서 복원한 IP |
| `AUTH_SUBJECT_REQUESTS_PER_MINUTE` | 60 | 웹 POST 및 Google 콜백 / 로그인 계정 UUID 또는 검증된 익명 웹 세션 |
| `WEB_READ_REQUESTS_PER_MINUTE` | 120 | Google 콜백을 제외한 웹 GET / 로그인 계정 UUID 또는 검증된 익명 웹 세션 |
| `WEB_READ_IP_REQUESTS_PER_MINUTE` | 3,000 | Google 콜백을 제외한 웹 GET 전체 / IP |
| `WEB_UNVERIFIED_REQUESTS_PER_MINUTE` | 120 | 유효한 웹 세션이 없는 GET / IP. 세션 bootstrap의 DB 생성 전에 적용 |
| `AUTH_LOGIN_FAILURES_PER_MINUTE` | 10 | 이메일 비밀번호 로그인 실패 / 정규화한 대상 이메일의 SHA-256. 웹·네이티브·IP·세션 간 공유 |
| `RANKING_REQUESTS_PER_MINUTE` | 600 | 공개 `GET /api/v1/rankings` / IP. 입력 검증 전에 소모하며 인증·웹 카운터와 별도 (Story 267) |

모든 값은 양수여야 한다. 이메일 발송 일일 한도, 주소별 재발송 제한, 인증번호 시도 제한과 데스크톱 PKCE 실패 제한은 별도로 유지된다. `AUTH_REQUESTS_PER_MINUTE`는 개인 한도가 아니라 IP 전체 상한이다. 교육장 환경에서 이를 60으로 낮추면 다시 여러 사람의 인증 요청이 합산되어 막힌다.

## 식별 및 처리 순서

1. 인증 POST는 IP 한도와 기존 16KiB 본문 제한을 먼저 통과한다. 비밀번호 재설정의 계정 오류, CSRF 오류, 잘못된 입력도 IP 한도를 소모한다.
2. 웹 POST는 기존 Origin·CSRF 검증 후 개인 한도를 적용한다. 쿠키가 가리키는 DB 세션을 확인하고, 로그인 세션이면 계정 활성 상태·만료·폐기·credential version까지 확인한 userId를 키로 쓴다. 같은 계정으로 연 브라우저 여러 개는 한도를 공유한다. 익명 웹 세션은 DB에서 유효성을 검증한 토큰 해시를 쓴다. 계정 로그인이 만료·폐기·비활성화돼도 웹 세션 자체가 유효하면 세션 키로 제한하며, 재발급·로그아웃·401/403은 기존 컨트롤러가 처리한다.
3. 일반 웹 GET은 조회 IP 한도 → Origin 검사 → 세션 검증 → 개인 조회 한도 순서다. 세션이 없거나 만료/위조되었으면 IP별 미검증 요청 한도를 적용한다. 임의 쿠키 문자열, 요청 본문의 userId, 클라이언트 식별 헤더는 새 개인 한도를 만들지 못한다. 익명 세션을 새로 만드는 요청도 무제한 허용하지 않는다.
4. Google 콜백은 기존 state·브라우저 쿠키 검증과 cross-site GET 처리를 유지한다. 인증 IP 한도와 검증 가능한 개인 인증 한도에 포함하며, 제한 초과는 기존처럼 완료 페이지로 `303 ...?error=RATE_LIMITED`를 반환한다.
5. 이메일 로그인은 이메일·비밀번호 형식 검증 뒤 비밀번호 해시 검사 전에 대상 이메일의 슬롯을 예약한다. 진행 중 시도+실패가 10건이면 차단하므로 동시 요청도 우회하지 못한다. `INVALID_CREDENTIALS`만 실패로 남기며 성공·DB 오류는 예약을 반환한다. 성공이 이전 실패를 지우지는 않는다. 미가입·Google 전용 이메일도 같은 실패 집계를 적용한다. 다음 분에는 자동으로 다시 시도할 수 있고 영구 잠금은 없다.

웹 한도 분리는 인증·소유권 검사를 대신하지 않는다. 같은 계정의 다른 브라우저가 다른 브라우저의 게임 실행 요청을 읽을 수 있게 되지 않는다. 웹 이외 인증 엔드포인트의 일반 요청은 IP 상한을 유지하며, 이메일 로그인에는 대상 이메일별 실패 제한이 추가된다.

## 오류 및 운영 특성

- 일반 API: 기존 `429 RATE_LIMITED` + 다음 분까지 남은 초를 담은 `Retry-After`. Google 콜백의 303에도 이 헤더를 유지한다.
- 개별 요청이 막혀도 IP 상한까지 소진하지 않았다면 같은 IP의 다른 계정·세션은 계속 사용할 수 있다. IP 상한 자체가 소진되면 해당 IP의 해당 종류 요청은 함께 제한된다.
- 카운터는 단일 API 프로세스 메모리의 고정 분 구간(매 분 0초 초기화)이다. 카운터별 최대 10,000개 키이며 포화 시 현재 분에 새로운 키를 거절하고 다음 분에 오래된 키를 회수한다. 재시작하면 초기화된다. 여러 API 인스턴스의 합산 제한이나 대규모 DDoS 방어를 보장하지 않는다.
- 로그인 실패 한도에 걸리면 정상 비밀번호도 다음 분까지 기다릴 수 있다. 대상 계정 공격으로 인한 일시적인 서비스 거부와 고정 구간 경계의 순간적인 두 배 요청 가능성은 이 정책의 한계다.
- 브라우저는 정상 조회 때 받은 쿠키를 재사용하고, 게임 실행 상태가 완료·취소·만료되거나 창이 닫히면 폴링을 중단한다. 429에서 세션을 새로 만들거나 즉시 재시도하지 말고 `Retry-After`만큼 기다린다.

## 배포 순서와 기존 설정

1. 변경 코드를 review/merge한 뒤 release 또는 hotfix 절차로 운영에 반영한다. feature MR 병합만으로 운영 배포 완료로 취급하지 않는다.
2. 서버 `.env`의 인증 IP 상한은 `AUTH_REQUESTS_PER_MINUTE=600`을 유지하고 위 표의 개인·조회·로그인 실패 값을 적용한다. 과거 60 설정은 환경변수 우선순위 때문에 코드 기본값을 바꿔도 자동으로 600이 되지 않는다. 600을 유지하는 것은 개인 보호를 풀어 둔 임시 정책과 다르며 새 개인/이메일 한도가 함께 적용되어야 한다.
3. `backend/compose.yaml`과 `infra/compose.yaml` 모두 여섯 값을 API 컨테이너에 전달한다. `.env` 수정 뒤 배포 스크립트의 빌드·DB 백업·컨테이너 재생성·readiness 확인을 수행한다. 단순 `docker restart`는 기존 컨테이너 환경을 갱신하지 않는다.
4. 서버 환경값은 비밀값을 포함한 전체 env 출력 대신 아래 여섯 항목만 확인한다.

```bash
docker exec noddsay-api printenv AUTH_REQUESTS_PER_MINUTE AUTH_SUBJECT_REQUESTS_PER_MINUTE AUTH_LOGIN_FAILURES_PER_MINUTE WEB_READ_REQUESTS_PER_MINUTE WEB_READ_IP_REQUESTS_PER_MINUTE WEB_UNVERIFIED_REQUESTS_PER_MINUTE
```

출력 순서대로 `600`, `60`, `10`, `120`, `3000`, `120`이 기본값이다. 요청량·429·DB 지연을 관찰해 실제 동시 사용 인원에 맞게 조정한다. IP·사용자 정보는 필요 이상으로 로그에 남기지 않는다.

## 검증 범위

- `SharedIpWebRateLimitIntegrationIT`: 실제 내장 Tomcat·PostgreSQL·비밀번호 해시 검사에서 동일 프록시 IP의 독립된 50개 클라이언트를 동시에 실행한다. 50개 계정 로그인, 게임 실행 생성, 20회/인(총 1,000회) 조회, 취소를 검증한다. Clock을 3초씩 진행시켜 모든 요청을 같은 분에 넣으며 실제 60초 sleep을 사용하지 않는다.
- 같은 IP의 100회 GET 후 개인 POST 60회 허용/61번째 429, 개인 조회 120회/121번째 429, 다른 개인과 읽기/쓰기 간 독립성, 분 초기화를 검증한다.
- 같은 계정의 복수 브라우저 한도 공유와 게임 실행 소유권, 새 쿠키로 미검증 조회 제한 우회 불가, 차단 시 익명 DB 행 미생성, IP·웹/네이티브를 바꿔도 대상 이메일 실패 한도를 공유하는지 검증한다.
- `SharedIpCeilingIntegrationIT`: 작은 테스트 전용 IP 상한으로 인증·조회 상한 및 Google 콜백의 독립된 동작을 실제 HTTP에서 검증한다. 기존 프록시 및 비밀번호 재설정 IP 테스트의 명시적인 60 설정도 유지한다.
- `LoginFailureLimiterTest`: 동시 50개 실패에서 정확히 10개만 예약, 성공/오류 시 슬롯 반환, 이전 분의 늦은 완료가 새 분에 영향 없는지 확인한다.

이 검증은 실제 교육장 50대 브라우저·Nginx·운영 EC2의 성능 측정이 아니다. 로컬 HTTP 동시성·정책 검증과 운영 환경의 용량 검증을 구분한다. DB 마이그레이션은 없다.

### 2026-11-06 실행 기록

- Java 21.0.13, 전용 로컬 PostgreSQL 16.14에서 단위 20개와 통합 108개의 최종 클래스별 결과가 모두 통과했다. 50명 시나리오에서 로그인 50회·게임 실행 생성 50회·조회 1,000회·취소 50회에 429가 없었다.
- 전체 실행: `mvnw.cmd -B -ntp -Pintegration "-DargLine=-Djava.net.preferIPv4Stack=true -Dspring.test.context.cache.maxSize=1" -DreuseForks=false clean verify`. 첫 실행은 Windows의 `Bad address: listen`으로 네 테스트 클래스의 서버 시작이 실패했다. 검증문 실패는 없었으며 새 요청 제한 통합 테스트는 이 실행에서 통과했다.
- 코드 변경 없이 `GoogleAuthIntegrationIT,PasswordResetIntegrationIT,WebAuthIntegrationIT,ReleaseIntegrationIT`를 `-Dit.test=...`와 `failsafe:integration-test failsafe:verify`로 재실행했다. 마지막까지 포트 생성에 실패한 `WebAuthIntegrationIT`는 JVM 옵션을 `-Djava.net.preferIPv4Stack=false`로 바꾼 별도 실행에서 12개 모두 통과했다. 전체 명령이 한 번에 성공한 결과로 기록하지 않는다.
- `scripts/validate-api-contract.py`의 API 계약 검사와 여섯 환경변수의 로컬/운영 Compose 전달 검사를 통과했다. 운영 EC2 배포 및 실환경 부하 검증은 수행하지 않았다.
