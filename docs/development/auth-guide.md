> **이전 온라인 MVP 문서**: 2026-10-30 로컬 4인 전환에서 변경된 인증·방·경기·랭킹 내용은 [현재 API 계약](../api/local4-api-contract.md)이 우선한다. 이 문서는 이전 구현/이관 참조용이다.

# 회원가입·로그인 API 연동 안내

Google 로그인 추가 및 기존 이메일 계정 연결은 [Google 로그인 안내](google-login-guide.md)를 참고한다. 기존 이메일 인증 API와 세션 수명은 유지한다. Google 전용 계정은 비밀번호가 없고 이메일/비밀번호 로그인은 거부된다.

동시 이메일 로그인은 DB 연결을 반환한 뒤 비밀번호를 검사하고 짧은 트랜잭션에서 계정 상태를 다시 확인해 세션을 발급한다. 웹·네이티브 공통 처리와 경합 검증은 [로그인 트랜잭션](login-transactions.md)을 참고한다.

- Story: [S15P31A206-114](https://ssafy.atlassian.net/browse/S15P31A206-114)
- 계약: [API 설명](../api/mvp-api-contract.md), [OpenAPI](../api/openapi.yaml)
- 실행: [백엔드 안내](backend-guide.md). 기본 주소 `http://localhost:8080/api/v1`.
- PostgreSQL에 인증 데이터를 저장하며 Redis를 사용하지 않는다. 이 문서는 서버 구현 범위이며 Unity UI 연동 완료를 뜻하지 않는다.

## 구현 API

| 메서드·경로 | 요청 | 정상 응답 |
| --- | --- | --- |
| `POST /auth/register` | email, password, displayName(또는 teamName), signupToken | 201 User. 자동 로그인하지 않음 |
| `POST /auth/login` | email, password | 200 AuthSession |
| `POST /auth/refresh` | refreshToken | 200 새 AuthSession |
| `POST /auth/logout` | refreshToken | 204, 본문 없음 |
| `GET /users/me` | Authorization: Bearer accessToken | 200 User |

인증 POST 4개는 Authorization 헤더가 필요 없고, 만료된 Access 헤더가 함께 있어도 본문의 자격증명을 처리한다. 나머지 보호 요청은 Bearer 검증을 거친다. 방·게임 API는 아직 열지 않았다.

## 개발 기본값과 저장

94번의 v0 제안으로 구현했으며 팀의 운영 정책 승인과 구분한다.

- 계정 1개 : 팀 1개. 가입 시 한 트랜잭션으로 생성한다. 2P는 별도 회원이 아닌 로컬 플레이 슬롯이다.
- 이메일은 `strip`·소문자 변환 후 최대 254자·이메일 형식을 검사하고 고유 비교한다.
- 팀명은 NFC 정규화·`strip` 후 한글 완성형·영문·숫자·밑줄 2~10 code point. 소문자 고유 키를 별도로 저장해 대소문자 변형과 동시 중복 가입도 차단한다.
- 비밀번호는 12~128 code point. trim·정규화·잘라내기를 하지 않는다. Spring Security PBKDF2-HMAC-SHA256 600,000회·16바이트 임의 salt로 해시하며 해시 형식에 알고리즘 식별자를 포함한다.
- Access/Refresh는 각각 CSPRNG로 만든 256비트 불투명 토큰이다. 클라이언트는 내용이나 접두사를 해석하지 않는다. 서버는 SHA-256 해시만 저장하며 토큰은 최초 발급 응답에서만 전달한다.
- Access 기본 15분, 로그인 세션·Refresh는 **로그인 시점부터 절대 7일**. 갱신으로 7일을 연장하지 않는다. Access 만료도 세션 만료를 넘지 않는다. 클라이언트는 응답의 두 `expiresAt` 필드를 사용한다.
- `AUTH_ACCESS_TTL=PT15M`, `AUTH_REFRESH_TTL=P7D`로 설정한다. `0 < Access <= Refresh`가 아니면 서버 시작에 실패한다.
- 세션별 `FOR UPDATE`로 갱신·로그아웃을 직렬화한다. 사용한 Refresh 해시는 재사용 탐지를 위해 보존한다. 재사용이면 해당 로그인 세션을 폐기하고 **폐기를 커밋한 다음** 401을 반환한다.
- 갱신 직후 이전 Access는 자신의 만료 전까지 유효하지만, 로그아웃·재사용 탐지는 해당 세션의 모든 Access/Refresh를 즉시 차단한다. 다른 기기·다른 로그인 세션은 유지한다.
- 만료된 세션·토큰의 정리 스케줄과 운영 보관 기간은 아직 적용하지 않았다. 사용한 Refresh 해시를 활성 세션 만료 전에 삭제하면 재사용 탐지가 깨지므로 삭제하면 안 된다.

## Unity에서 호출하는 순서

1. [회원가입 이메일 인증 절차](signup-email-verification.md)로 signupToken을 받은 뒤 가입하고 로그인한다. 카메라 확인은 클라이언트에서 별도로 진행한다.
2. Access는 가능하면 메모리에, Refresh는 OS 보안 저장소에 저장한다. PlayerPrefs·로그에 토큰을 기록하지 않는다.
3. 보호된 요청에 `Authorization: Bearer <accessToken>`을 넣는다.
4. `ACCESS_TOKEN_EXPIRED`이면 갱신을 한 번만 수행한다. 여러 요청이 401을 받아도 갱신 요청은 하나로 합친다.
5. 갱신 성공 시 새 Refresh로 교체한다. 갱신 응답을 잃었거나 `REFRESH_TOKEN_INVALID`이면 재로그인한다. 이전 Refresh를 재시도하면 세션 전체가 폐기된다.
6. 로그아웃은 Refresh로 호출한 후 로컬 토큰을 지운다. 알 수 없는 토큰이나 이미 폐기한 토큰도 형식이 유효하면 204다.

개발용 수동 확인 예시 — PowerShell:

```powershell
$api = 'http://localhost:8080/api/v1'
# 아래 계정 정보는 로컬 확인용 예시다. 실제 비밀번호를 스크립트/Git에 저장하지 않는다.
$registration = @{ email = 'local-rower@example.com'; password = 'Local_demo_password_123!'; teamName = '로컬노젓기'; signupToken = (Read-Host '이 이메일을 확인하여 발급받은 signupToken') }
Invoke-RestMethod -Method Post -Uri "$api/auth/register" -ContentType 'application/json; charset=utf-8' -Body ($registration | ConvertTo-Json)
$credentials = @{ email = $registration.email; password = $registration.password }
$session = Invoke-RestMethod -Method Post -Uri "$api/auth/login" -ContentType 'application/json; charset=utf-8' -Body ($credentials | ConvertTo-Json)
Invoke-RestMethod -Uri "$api/users/me" -Headers @{ Authorization = "Bearer $($session.accessToken)" }
$session = Invoke-RestMethod -Method Post -Uri "$api/auth/refresh" -ContentType 'application/json; charset=utf-8' -Body (@{ refreshToken = $session.refreshToken } | ConvertTo-Json)
Invoke-RestMethod -Method Post -Uri "$api/auth/logout" -ContentType 'application/json; charset=utf-8' -Body (@{ refreshToken = $session.refreshToken } | ConvertTo-Json)
```

## 오류·요청 제한

- 잘못된 JSON·미등록 필드·숫자/불리언을 문자열로 전송·중복 JSON 키·여러 JSON 본문은 400 `MALFORMED_REQUEST`.
- 지원하지 않는 Content-Type은 415 `UNSUPPORTED_MEDIA_TYPE`. 요청은 `application/json`을 사용한다.
- 필수값·길이·형식 위반은 422 `VALIDATION_FAILED`, 오류 필드만 `details`에 넣는다. 입력 원문은 돌려주지 않는다.
- 중복 가입은 409 `EMAIL_ALREADY_EXISTS` / `TEAM_NAME_ALREADY_EXISTS`. 두 오류 모두 계정·팀 일부만 저장하지 않는다.
- 이메일/비밀번호 불일치는 동일한 401 `INVALID_CREDENTIALS`. 없는 이메일도 비밀번호 해시 검사를 수행한다.
- 위조/누락/폐기 토큰 401, 만료 Access 401 `ACCESS_TOKEN_EXPIRED`, 비활성 계정 403 `ACCOUNT_DISABLED`.
- DB 연결 실패는 503 `SERVICE_UNAVAILABLE`. SQL·토큰·비밀번호를 오류 본문에 포함하지 않는다.
- 인증 POST 본문은 UTF-8 기준 16 KiB, 초과 시 413. Content-Length가 없어도 제한한다.
- 인증 POST·Google 콜백은 IP당 600회/분(`AUTH_REQUESTS_PER_MINUTE`), 웹 POST·콜백은 검증된 계정/익명 세션당 60회/분을 추가 적용한다. 일반 웹 GET은 별도 개인 120회·IP 3,000회/분이며 인증 한도를 소모하지 않는다. 유효한 세션 없는 GET은 IP당 120회/분, 이메일 로그인 실패는 대상 이메일당 10회/분이다. 비밀번호 재설정의 404·409·403도 인증 한도를 소모한다. 429와 `Retry-After`, 단일 프로세스 고정 분 구간·재시작 초기화를 유지한다. 환경변수와 처리 순서는 [공유 IP 요청 제한](request-limits.md)을 따른다.
- IP는 `getRemoteAddr()`로 확인한다. 현재 native Tomcat은 신뢰 프록시의 전달 헤더로 접속 IP를 복원하고, Nginx는 외부 `X-Forwarded-For`를 접속 주소로 덮어쓴다. API 포트를 외부에 공개하지 않으며 운영 적용·검증은 [서버 가이드](server-guide.md#인증-요청-제한-접속자-ip별)를 따른다.
- Spring Security의 기본 `Cache-Control: no-store`를 유지하며 HTTP 세션 쿠키를 발급하지 않는다.

## 후속 연결

- 방 Story 96에서 `authSessionId`와 동기 `AuthSessionRevoked` 처리로 **같은 트랜잭션에서** 해당 세션 OPEN 방을 종료한다. 판이 생긴 뒤에는 미접수 판도 중단한다. 다른 로그인 세션의 방은 유지한다.
- [회원가입 이메일 인증](signup-email-verification.md)과 [비밀번호 재설정](password-reset.md)은 후속 Story에서 구현했다. 팀명 변경, 탈퇴, 운영 금칙어 목록은 포함하지 않는다.
- [Unity 호출 계층](unity-api-guide.md)의 Windows DPAPI 로그인 유지와 실제 API HTTP 연동을 검증했다. 프록시 HTTPS·Unity Editor 빌드·게임 UI 연동은 별도 검증 대상이다.

## 검증

`backend`에서 테스트 DB 환경변수를 지정한 후 `./mvnw -B -Pintegration clean verify` (Windows: `mvnw.cmd`)로 실행한다. 실 PostgreSQL을 사용하며 H2나 모의 DB로 대체하지 않는다. 테스트는 자신이 생성한 계정만 정리한다.

Windows에서 임시 포트 시작 시 `Bad address: listen`이 발생하면 테스트 JVM에 IPv4 옵션을 적용한다. 이번 환경의 전체 검증 명령은 `mvnw.cmd -B -Pintegration "-DargLine=-Djava.net.preferIPv4Stack=true" clean verify`였다.

검증 대상: 정규화·긴 Unicode 비밀번호, 잘못된 입력·중복, 동시 가입, 토큰 해시 저장, 사용자별 내 정보, 만료·비활성 계정, Refresh 회전·재사용·동시 요청, 로그아웃·갱신 경합, 다른 로그인 유지, 요청 크기·횟수 제한, 기존 서버 상태 확인.

2026-10-26 결과: Java 21.0.12.1 / Spring Boot 4.1.2 / PostgreSQL 18.6에서 단위 4개·실DB HTTP 통합 16개, 총 20개 통과(실패·건너뜀 0). 별도 jar 실행으로 가입·로그인 실제 응답의 OpenAPI 스키마 일치, API 재시작 후 세션 유지, DB 중단 시 로그인·내 정보의 503 및 liveness 200, DB 복구 후 조회·갱신·로그아웃을 확인했다. 서버 로그에 테스트 비밀번호·토큰 원문이 없음을 검사했고 검증용 API는 종료했다. OpenAPI 21개 operation·63개 예시·거부 입력 9개·문서 링크 32개, Compose 설정 검증도 통과했다. Docker 컨테이너 실행·운영 HTTPS·Unity 연동은 이번 검증에 포함하지 않았다.

구현 근거: [Spring Security 비밀번호 저장](https://docs.spring.io/spring-security/reference/features/authentication/password-storage.html), [OWASP 비밀번호 해시](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html), [OWASP 세션 식별자](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html).
