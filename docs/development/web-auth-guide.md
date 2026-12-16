# 웹 계정 인증 — S15P31A206-126

확정 흐름은 **웹사이트 회원가입/로그인 → 로그인 유지 → 게임 시작 → 설치된 Windows Unity 앱 실행**이다. 게임은 WebGL이 아니다. 웹 화면과 Windows 앱 실행 수신은 클라이언트 담당자가 연결한다. 앱에 인증을 전달하는 후속 API는 S15P31A206-201 범위다.

이메일 로그인은 비밀번호 검사 동안 DB 연결을 점유하지 않는다. 검사 후 원래 웹 세션과 계정의 최신 상태를 잠금 하에 재확인하고 세션을 교체하며, 새 쿠키는 커밋 성공 뒤 발행한다. 요청·응답 형식은 같고 중복 로그인·로그아웃·재설정 경합 처리와 검증은 [로그인 트랜잭션](login-transactions.md)을 따른다.

50명이 동시에 로그인할 때 현재 4 vCPU 서버에서는 15초를 넘길 수 있다. 웹은 로그인 중 버튼의 중복 제출을 막고 진행 상태를 표시한다. 로그인 요청의 클라이언트/프록시 제한은 서버의 최대 계산 대기 30초에 실제 계산·네트워크 시간을 더해 검토한다. Story 219의 부하 발생기는 HTTP 제한 40초를 사용하며, 실제 웹의 제한값은 웹 담당자가 배포 전에 확인해야 한다.

## 배포 설정

웹과 API를 같은 HTTPS origin에서 서비스한다. 예: `https://k15a206.p.ssafy.io`의 웹 화면과 `/api/v1/web/**`. 프런트엔드 개발 서버는 `/api`를 백엔드로 프록시한다. 임의 Origin, wildcard CORS, 프런트엔드 저장소의 Access/Refresh 보관을 허용하지 않는다.

```dotenv
WEB_ORIGIN=https://k15a206.p.ssafy.io
WEB_SECURE_COOKIE=true
GOOGLE_WEB_CLIENT_ID=새-Web-클라이언트-ID.apps.googleusercontent.com
GOOGLE_WEB_CLIENT_SECRET=서버에만-설정
```

Google Cloud → Google Auth Platform → Clients → Create client → **Web application**으로 별도 클라이언트를 생성한다. Authorized redirect URI는 정확히 `https://k15a206.p.ssafy.io/api/v1/web/auth/google/callback`이며 끝에 `/`를 붙이지 않는다. origin 변경 시 등록 URI도 변경한다. 동의 화면·테스트 사용자·공개 범위를 대상 환경에 맞게 설정한다. 요청 scope는 `openid email`이다. 서버 리다이렉트 방식이므로 Google JavaScript SDK나 프런트엔드 Client Secret은 필요 없다.

기존 `GOOGLE_CLIENT_ID`/`GOOGLE_CLIENT_SECRET`은 Unity Desktop 호환용이다. Web Client ID로 덮어쓰지 않는다. Web ID/Secret이 비면 웹 Google 시작만 503이며 이메일 인증은 계속 동작한다. Secret은 Git·Unity·채팅에 넣지 않는다.

로컬 개발만 `WEB_ORIGIN=http://localhost:5173`, `WEB_SECURE_COOKIE=false`를 사용할 수 있다. 프록시 앞 origin과 Google의 개발 callback 등록 주소를 일치시킨다. 서버 8080·DB 5432와 `forward-headers-strategy: native`는 유지한다.

## 프런트엔드 연결

1. `GET /api/v1/web/auth/session`으로 시작한다. 미로그인도 200이며 `status=ANONYMOUS`, CSRF 값과 10분 익명 쿠키를 발급한다.
2. 모든 웹 POST는 같은 origin에서 `X-CSRF-Token`과 쿠키를 보낸다. 브라우저가 Origin을 설정한다. JSON 본문에는 `Content-Type: application/json`을 사용한다.
3. [회원가입 이메일 인증](signup-email-verification.md)에서 받은 `signupToken`을 이메일·비밀번호·표시 이름과 함께 `/web/auth/register`로 보낸다. 웹 가입은 즉시 로그인한다. `/auth/register`도 같은 증표가 필요하며 로그인은 별도다. 기존 계정은 `/web/auth/login`으로 그대로 로그인한다.
4. 성공 응답의 csrfToken으로 메모리 값을 교체한다. 로그인 시 세션 쿠키와 CSRF가 회전한다. 새로고침 후 session을 다시 조회한다. 쿠키를 JS에서 읽지 않는다.
5. Google은 `/web/auth/google/start`에 `{"purpose":"LOGIN"}`을 POST하고 authorizationUrl로 현재 창을 이동한다. 성공 시 고정 경로 `/auth/google/complete`로 303 이동하고 완료 페이지에서 session을 조회한다. 콜백 실패는 `/auth/google/complete?error=서버_오류_코드`로 303 이동하며 페이지는 오류 안내를 우선 표시한다.
6. `REGISTRATION_REQUIRED`이면 registrationEmail을 보여주고 `/web/auth/google/register`에 `{"displayName":"플레이어"}`를 POST한다. Google ID·가입 티켓·Google 토큰을 브라우저가 보관하거나 전달하지 않는다.
7. 같은 이메일은 자동 연결하지 않는다. LOGIN 콜백에서 검증된 Google subject가 미연결이고 같은 이메일 계정이 있으면 가입 대기를 만들지 않고 `?error=GOOGLE_ACCOUNT_LINK_REQUIRED`로 이동한다. 이미 연결된 subject는 이메일 중복 검사보다 먼저 정상 로그인한다. 계정 연결은 이메일 로그인 후 Google start의 purpose=LINK로 다시 인증하고 `/web/auth/google/link`에 기존 계정 비밀번호를 POST한다. 콜백 이후 다른 창에서 이메일 가입이 완료될 수 있으므로 `/web/auth/google/register`의 JSON 409 중복 검사도 유지한다.
8. `/web/auth/logout`은 웹 세션·진행 중인 OAuth를 무효화한다. 이후 session 조회로 익명 컨텍스트를 얻는다. 계정 전환은 먼저 로그아웃한다.

```javascript
let session = await fetch('/api/v1/web/auth/session', { credentials: 'same-origin' }).then(r => r.json());
const response = await fetch('/api/v1/web/auth/login', {
  method: 'POST', credentials: 'same-origin',
  headers: { 'Content-Type': 'application/json', 'X-CSRF-Token': session.csrfToken },
  body: JSON.stringify({ email, password })
});
// fetch로 호출하는 일반 API의 실패 응답은 표준 ApiError로 처리한다.
if (response.ok) session = await response.json();
```

## 공유 IP의 요청 제한 — S15P31A206-217

`/web/auth/session`과 `/web/game-launches/{id}`의 GET은 인증 POST 한도를 소모하지 않는다. 웹 POST·Google 콜백은 검증된 계정/익명 세션별 60회/분, 일반 조회는 120회/분이며 별도 IP 상한(인증 600·조회 3,000)도 적용한다. 같은 계정의 여러 브라우저는 개인 한도를 공유하지만 게임 실행 요청의 브라우저 소유권은 유지된다. 유효한 세션 없는 GET에는 IP당 120회/분을 적용한다.

쿠키를 재사용하고 실행 완료·취소·만료 시 폴링을 멈춘다. 429 `RATE_LIMITED`는 `Retry-After`만큼 대기하며, 새 세션 생성/로그인 재시도로 우회하지 않는다. Google 콜백은 기존 303 오류 안내를 유지한다. 운영 설정·정책·50명 동시 검증은 [공유 IP 요청 제한](request-limits.md)을 따른다.

## Google 콜백 오류 — S15P31A206-204

브라우저가 방문하는 `GET /api/v1/web/auth/google/callback`에만 실패 리다이렉트를 적용한다. Google 시작·가입·연결과 이메일 로그인 등 일반 API는 기존 JSON 상태 코드·ApiError 계약을 유지한다. 시작 단계의 `GOOGLE_WEB_NOT_CONFIGURED`도 JSON 503이다.

| 완료 페이지의 `error` | 처리 |
| --- | --- |
| `GOOGLE_ACCOUNT_LINK_REQUIRED` | 같은 이메일 계정 안내 및 이메일 로그인으로 복귀. 가입 대기 상태 없음 |
| `GOOGLE_LOGIN_CANCELLED` | 인증 취소 안내. 새 Google 로그인을 시작 |
| `GOOGLE_FLOW_EXPIRED` | state 누락·잘못된 값·만료·재사용·다른 브라우저·이전 시도 또는 브라우저 세션 누락·만료. 새로 시작 |
| `GOOGLE_WEB_NOT_CONFIGURED` | 시작 후 콜백 처리 시 웹 Google 설정이 없는 경우 |
| `GOOGLE_AUTH_INVALID`, `GOOGLE_EMAIL_UNAVAILABLE`, `GOOGLE_UNAVAILABLE` | Google 검증/통신 실패. 일반 실패 안내와 재시작 제공 |
| `GOOGLE_IDENTITY_ALREADY_LINKED`, `GOOGLE_ACCOUNT_MISMATCH`, `ACCOUNT_DISABLED`, `ALREADY_AUTHENTICATED`, `WEB_REQUEST_FORBIDDEN` | 서버의 계정·연결·요청 검사 실패. 알 수 없는 코드는 일반 실패 문구로 처리 |
| `RATE_LIMITED`, `SERVICE_UNAVAILABLE` | 요청 제한 또는 DB/트랜잭션 실패. 잠시 후 재시도. 요청 제한은 Retry-After 헤더 유지 |

Location은 설정된 `WEB_ORIGIN`의 완료 경로로 고정한다. 전달받은 return URL이나 Google 오류 원문을 반영하지 않고 서버 오류 코드만 인코딩한다. state/브라우저 검증을 통과한 시도는 Google 교환 전에 소비하며, 실패하더라도 재사용할 수 없다. 잘못된/오래된 콜백으로 새 시도나 이미 생성된 가입 대기를 지우지 않는다.

Postman에서 콜백을 검사할 때 자동 리다이렉트를 끄고 HTTP 303과 Location을 확인한다. `/web/auth/session`으로 중복 계정 거부 후 `ANONYMOUS`와 `registrationEmail=null`도 확인한다. 실제 Google 인증에는 정상 브라우저 쿠키와 state가 필요하며 콜백 URL만 복사해 재사용할 수 없다.

## 세션·보안 계약

- 운영 쿠키는 `__Host-noddsay-web`; Secure, HttpOnly, SameSite=Lax, Path=/, Domain 없음. DB에는 쿠키 해시만 저장한다. synchronizer CSRF 값은 해당 HttpOnly 쿠키와 함께 있어야 유효하다.
- 익명 10분, 로그인은 기존 AUTH_REFRESH_TTL의 절대 만료(기본 7일). 새로고침은 수명을 연장하지 않는다. 웹은 DB 세션을 직접 검증하므로 별도 Access 갱신/Refresh API가 없다.
- 쿠키는 `/web/**`에서만 인증 수단이다. 게임 API는 기존 Bearer 토큰이 필요하다. Authorization 헤더로 웹 인증을 우회할 수 없다.
- Google 시도 5분, 가입/연결 증명은 최대 10분 및 현재 컨텍스트 만료까지다. state·nonce·PKCE·고정 callback을 검증한다. 콜백은 일회용이며 새 시작·로그아웃·로그인 회전 뒤 늦은 응답을 반영하지 않는다.
- purpose=REAUTHENTICATE는 현재 계정에 연결된 Google subject만 허용한다. googleVerifiedAt은 **새 OAuth 교환을 확인한 시각**이다. Google SSO가 유지되면 비밀번호 재입력을 강제하지 않는다. 탈퇴 시 증명의 유효기간·소비 정책은 S15P31A206-199에서 정한다.
- 완료 URL에는 인증 코드·Access/Refresh 토큰이 없다. 콜백에서 처리하는 인증·요청 제한·DB 오류는 303과 오류 코드로 전달하며 재시작이 필요하다. 응답은 no-store, no-referrer다. 프록시·서블릿 컨테이너에서 요청 자체를 거부한 오류는 이 리다이렉트 계약 밖이다.
- POST는 16 KiB 제한 및 기존 IP별 인증 제한을 적용한다. GET session/callback도 동일 제한을 적용한다. session을 매 프레임 조회하지 않는다.

## 운영 인계와 검증 경계

- V17은 web_sessions, web_google_attempts를 추가한다. 기존 마이그레이션을 수정하지 않는다. 만료 데이터 정리는 S15P31A206-200에 인계한다.
- Nginx/외부 프록시의 Google callback query에는 일회용 인가 코드가 있다. 해당 location의 access log를 끄거나 `$request` 대신 `$request_method $uri $server_protocol`을 쓰도록 Infra에서 설정한다. Cookie·Set-Cookie·Authorization·요청 본문도 수집하지 않는다.
- 웹과 API가 같은 공개 origin이라는 계약이다. 다른 도메인으로 분리하려면 쿠키·Origin·프록시 계약을 먼저 변경해야 한다.
- 자동 검증은 모의 Google 응답과 로컬 PostgreSQL/HTTP다. 실제 Web OAuth 설정, 운영 HTTPS/SameSite, 완료 화면 및 Windows 실행 통합은 별도 검증한다. 자동 테스트 통과를 실제 Google 운영 인증 완료로 표시하지 않는다.

근거: [Google Web OAuth](https://developers.google.com/identity/protocols/oauth2/web-server), [RFC 8252](https://www.rfc-editor.org/rfc/rfc8252.html). Web OAuth와 Unity 앱 인증 인계를 분리하는 것은 이 프로젝트의 설계다.

## 검증 기록 — 2026-11-04 (S15P31A206-204)

- Java 21.0.13 / 별도 로컬 PostgreSQL 16.14 테스트 DB에서 `mvnw.cmd -B -o -Pintegration verify`: 단위 15개·HTTP/DB 통합 55개 통과, 실패·건너뜀 없음. 운영 DB는 사용하지 않았다.
- 동일 이메일의 콜백 단계 거부와 가입 대기 없음, 콜백 이후 이메일 가입 충돌, 취소·만료·세션 누락·다른 브라우저·재사용·늦은 응답·Google 오류를 검사했다. 기존 이메일/Google/Unity Bearer 인증·앱 인계 회귀 검사를 포함한다.
- 요청 제한 콜백의 303/Retry-After와 일반 session API의 JSON 429, DB/트랜잭션 오류의 원문 비노출을 단위 검사했다. DB 스키마 변경은 없다.
- OpenAPI 31개 작업·89개 예제·14개 잘못된 입력·59개 로컬 문서 링크 및 `git diff --check` 통과.
- 웹 저장소 develop `d7ab904`의 `GoogleCompletePage`를 Vite/React 서버 렌더링으로 검사했다. 요청된 오류 4종과 알 수 없는 코드의 일반 실패 안내, 로그인 복귀 링크, 가입 폼 비노출을 확인했다. 웹 소스 변경은 없다.
- 실제 Google 계정 OAuth, 운영 HTTPS/SameSite 브라우저 및 PostgreSQL 18.6/Docker 검증은 수행하지 않았다. 서버 렌더링 검사를 실제 브라우저 통합 완료로 간주하지 않는다.

## 검증 기록 — 2026-11-02

- Java 21.0.13 / Spring Boot 4.1.2 / 별도 로컬 PostgreSQL 16.14 DB에서 단위 13개, HTTP·DB 통합 44개 통과. 전체 실행에서 기존 마이그레이션 검사의 고정 기대값 16→17을 수정한 뒤 해당 검사를 재실행하여 통과했다.
- 새 웹 통합 8개는 이메일·Google 가입/로그인, CSRF/Origin, 쿠키 회전, 동일 이메일 연결 거부, 명시적 연결·재인증, 취소·만료·재사용·지연 콜백을 검사했다.
- V1→V17 신규 적용 및 V11 데이터의 V17 업그레이드 보존 검사 통과. 운영 대상 PostgreSQL 18.6 및 Docker 통합 기동은 이번 환경에서 미검증이다.
- OpenAPI 25개 작업·65개 예제·12개 잘못된 입력·50개 문서 링크, Compose 설정 형식과 git diff 검사를 통과했다.
- 실제 Google Web 계정 인증과 운영 HTTPS 브라우저 검증, 웹 화면·Windows 앱 실행 연동은 미검증이다.
