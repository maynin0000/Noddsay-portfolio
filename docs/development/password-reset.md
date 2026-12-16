# 비밀번호 찾기·재설정

Story [S15P31A206-198](https://ssafy.atlassian.net/browse/S15P31A206-198), 응답 정책 후속 [S15P31A206-216](https://ssafy.atlassian.net/browse/S15P31A206-216). 웹 [develop eaf9063](https://github.com/<team>/noddsaywebpage/tree/eaf9063d654d86783e88f2f68ebfa3096bb1e87e)의 `/password-reset` 화면에 맞춘다. 이메일 → 6자리 번호 → 새 비밀번호 순서다. 이메일 링크나 새 웹 라우트는 필요 없다.

## 웹 연동

최초 구현 시점의 웹에는 가짜 응답이 있었다. [웹 연동 패치](../integration/noddsaywebpage-password-reset.patch)는 위 커밋을 위한 참고 자료이며 현재 웹 브랜치에 그대로 재적용하지 않는다. 후속 정책(2026-11-06)은 인증번호 요청 202와 계정별 오류 응답이다. 패치의 API 설명·오류 매핑도 이를 반영했지만 최신 웹 브랜치의 적용·빌드 검증을 대신하지 않는다. 웹 담당자가 준비한 브랜치를 아래 계약에 맞춰 연동한다. 패치는 GitHub 원격에 직접 반영하지 않았다.

```sh
git apply --check /path/to/noddsaywebpage-password-reset.patch
git apply /path/to/noddsaywebpage-password-reset.patch
npm ci
npm run build
npm run lint
```

경로를 실제 패치 파일 경로로 바꾼다. 웹이 이후 바뀌었다면 `--check` 결과와 변경 내용을 먼저 확인한다. 패치는 API 호출, 재설정 증표의 5분 타이머, 만료 시 재인증, CSRF 세션 갱신, 완료 후 로그인 화면 안내를 포함한다. 인증번호·증표는 웹 메모리에서만 사용한다.

## API

기본 경로는 `/api/v1`. 먼저 `GET /web/auth/session`으로 익명 쿠키·`csrfToken`을 얻는다. 모든 POST에 웹과 일치하는 `Origin`, 쿠키, `X-CSRF-Token`, JSON Content-Type을 보낸다.

| 순서 | 요청 | 응답 |
| --- | --- | --- |
| 1 | `POST /web/auth/password-resets` · `{"email":"player@example.com"}` | 202 Accepted, 빈 본문. 활성 비밀번호 계정의 발송 대기열 등록 완료이며 실제 SMTP 발송·수신 성공을 의미하지 않는다. |
| 2 | `POST /web/auth/password-resets/verify` · `{"email":"player@example.com","code":"012345"}` | 200 · `{"verificationToken":"pr_…","expiresAt":"…"}` |
| 3 | `POST /web/auth/password-resets/complete` · `{"verificationToken":"pr_…","newPassword":"…"}` | 204, 빈 본문. 새 비밀번호로 다시 로그인한다. |

- 번호는 **요청 시점부터 5분**, 확인 후 증표는 **발급 시점부터 5분** 유효하고 각각 한 번만 사용한다.
- 재발송은 같은 API로 **60초 뒤**, 이메일당 1시간 창에서 최대 5회. 확인 실패 5회면 새 번호를 받아야 한다.
- 접수된 재발송은 이전 번호와 증표를 무효화한다. 제한으로 거절된 재발송은 기존 번호·증표를 보존한다.
- 이메일은 기존 가입·로그인과 동일하게 앞뒤 공백 제거·소문자 처리한다. 새 비밀번호는 기존과 같은 12~128 Unicode code point이며 trim·정규화하지 않는다.
- 미가입은 404 `PASSWORD_RESET_ACCOUNT_NOT_FOUND`, 비활성은 403 `ACCOUNT_DISABLED`, 활성 Google 전용(`password_hash IS NULL`)은 409 `PASSWORD_RESET_GOOGLE_ONLY`다. 비활성 검사를 먼저 하므로 비활성 Google 계정도 403이다. 오류에서는 요청 행 생성·갱신·정리, 주소별 재발송 횟수, 일일 한도가 모두 변하지 않는다. 기존 비밀번호 계정에 Google이 연결돼 있다면 요청할 수 있고 연결은 유지한다.
- 가입 여부와 계정 상태를 공개하는 정책은 팀 결정(2026-11-06)이다. Origin·익명 쿠키·CSRF 검증과 IP 공통 제한은 유지한다. 성공·오류 모두 다른 인증 요청과 합산하며, IP 전체 600회/분과 검증된 계정·익명 세션별 60회/분을 적용한다. 일반 웹 GET은 별도 한도다. 단일 API 프로세스 메모리의 고정 분 구간이고 매 분 0초 초기화한다. [공유 IP 요청 제한](request-limits.md) 참고.
- 회원가입의 `signupToken`과 재설정의 `verificationToken`은 서로 사용할 수 없다. 변경 성공 시 자동 로그인하지 않는다.

| 오류 | 처리 |
| --- | --- |
| 404 `PASSWORD_RESET_ACCOUNT_NOT_FOUND` | 가입되지 않은 이메일. 이메일 확인 또는 회원가입 안내. |
| 409 `PASSWORD_RESET_GOOGLE_ONLY` | 활성 Google 전용 계정. Google 로그인 안내. |
| 403 `ACCOUNT_DISABLED` | 비활성 계정. 사용할 수 없는 계정임을 안내하며 회원가입을 권하지 않는다. |
| 422 `VALIDATION_FAILED` | 입력 수정. 비밀번호 필드 오류 이름은 기존과 같은 `password`. 증표는 소비하지 않는다. |
| 422 `EMAIL_VERIFICATION_INVALID` | 틀림·만료·사용·5회 오입력을 구분하지 않는다. 새 번호를 받는다. |
| 422 `PASSWORD_RESET_VERIFICATION_REQUIRED` | 증표 만료·사용·다른 목적·계정 상태 변경. 이메일 인증부터 다시 한다. |
| 429 `EMAIL_RESEND_LIMITED` | `Retry-After`초 대기. |
| 429 `EMAIL_DAILY_LIMIT_REACHED` | 한국 시간 다음 자정까지의 `Retry-After`초 대기. 이메일을 바꿔도 같은 한도다. |
| 429 `RATE_LIMITED` | IP 또는 계정·세션 요청 제한. `Retry-After`초 대기. |
| 503 `EMAIL_DELIVERY_UNAVAILABLE` | SMTP host/from 또는 HMAC 키 설정 누락. 운영 설정 확인. |
| 403 `WEB_REQUEST_FORBIDDEN` / 401 `AUTHENTICATION_REQUIRED` | Origin·쿠키·CSRF 확인. 익명 세션을 새로 받아 한 번 재시도. |
| 409 `ALREADY_AUTHENTICATED` | 로그인 상태를 갱신하고 로그아웃 후 요청. |

## 발송·동시성

HTTP 요청에서는 이메일 검증 → SMTP 기본 설정·HMAC 키 확인 → 계정 조회 → 일일 한도 확인 → 큐 정리·주소별 재발송 제한·등록 순서로 처리한다. 미가입·비활성·Google 전용 오류는 한도 소진이나 기존 요청 유무보다 우선하며 어떠한 요청 행도 변경하지 않는다. 메일 설정이 없으면 계정 오류보다 503, 이메일이 잘못됐으면 설정 오류보다 422가 우선한다.

SMTP 발송은 여전히 비동기다. 활성 비밀번호 계정의 요청만 PostgreSQL 큐에 넣고 등록 트랜잭션 성공 후 202를 반환한다. 작업자가 1초 간격으로 최대 10건을 가져오며, 대기 중 계정 상태가 달라질 수 있으므로 발송 직전에도 활성 상태·비밀번호·요청 시점의 계정을 재확인한다. 공통 `EmailDailyQuota`를 예약한 실제 SMTP 시도만 하루 300통에 합산한다. 회원가입 메일과 같은 DB 한도를 사용하며 240통 경고도 공유한다.

요청 전 한도 소진은 발송 가능한 계정에 429로 알린다. 접수 뒤 다른 요청이 남은 한도를 먼저 소진하면 해당 큐 건은 발송하지 못할 수 있다. SMTP 실패나 이 경우에는 이미 보낸 202를 바꾸지 않고 `PASSWORD_RESET_DELIVERY_FAILED code=…` 로그를 남긴다. 프론트는 “인증번호 발송을 요청했어요. 메일함을 확인해 주세요.”로 안내한다. 202를 “인증번호를 보냈어요”라는 발송 완료 보장으로 해석하지 않는다. 메일이 오지 않으면 대기 후 다시 요청한다.

큐는 DB에 남아 프로세스를 다시 실행해도 미처리 요청을 이어 처리한다. 만료된 요청은 발송하지 않는다. 코드 원문은 발송 직전에 메모리에서 생성하고 DB에는 HMAC만 보관한다. 발송 예약 뒤 프로세스 종료·SMTP 결과 불명확 시 자동 재시도하거나 한도를 환불하지 않는다. 사용자 재요청으로 새 번호를 받는다. 24시간 지난 요청은 새 요청 처리 시 소량 정리한다. 큐 처리는 `FOR UPDATE SKIP LOCKED`, 주소별 발송·인증·증표 소비는 DB 행 잠금으로 직렬화한다.

V21에서 계정·로그인 세션에 `credential_version`을 추가한다. 기존 행은 0으로 유지한다. 비밀번호 저장과 증표 소비·계정 버전 증가는 한 트랜잭션이다. 이전 버전의 웹 쿠키·Access/Refresh 토큰은 더 이상 인증되지 않으며, 이미 승인한 앱 실행도 기존 웹 세션을 요구하므로 거부된다. 토큰 행을 전부 삭제하는 방식이 아니므로 동시 Refresh가 발급한 토큰도 이전 버전으로 차단된다. 비밀번호 로그인은 해시 검사 후 잠근 계정의 버전을 다시 확인하며, 앱 인계는 원래 웹 세션 버전을 물려받는다.

## 설정과 Postman

기존 [SMTP·로컬 메일함 설정](signup-email-verification.md)을 그대로 사용한다. `SMTP_HOST/PORT/USERNAME/PASSWORD/FROM`, TLS 옵션을 맞춘다. 인증번호 HMAC 키는 `PASSWORD_RESET_CODE_KEY` 32바이트 이상이며 Compose에서 생략하면 기존 `SIGNUP_CODE_KEY`를 사용한다. 키 원문을 Git·Jira·로그에 남기지 않는다. `EMAIL_DAILY_LIMIT=300`, `EMAIL_QUOTA_TIME_ZONE=Asia/Seoul` 기본값이다. `app.auth.password-reset.worker-enabled=false`는 테스트 전용으로, 운영에서는 기본값 true를 유지한다.

[Postman 컬렉션](../api/postman/password-reset.postman_collection.json)을 Import한다. 테스트 전용 **이메일 가입 계정**을 준비하고 `apiBase`, `webOrigin`, `email`, `oldPassword`, `newPassword`를 로컬에서 채운다. 요청을 하나씩 실행한다. 02번 이후 메일함의 번호를 `code`에 넣고 03~06번을 진행한다. 기존 비밀번호 로그인은 401, 새 비밀번호 로그인은 200이어야 한다. 쿠키 자동 저장을 켠다. 02번은 202와 빈 본문을 검증한다. 선택 오류 폴더는 01번 직후 익명 상태에서 개별 실행한다. 미가입 `missingEmail`, 실제 Google 전용 `googleOnlyEmail`, 실제 비활성 `disabledEmail` 테스트 주소를 준비해야 하며 컬렉션이 계정 상태를 변경하지 않는다. 각 요청은 404·409·403과 오류 코드를 검증한다. 06번으로 로그인한 뒤에는 로그아웃하고 익명 세션을 다시 받아야 한다. Collection Runner를 한 번에 돌리려면 02번과 03번 사이에 메일함 확인 과정이 따로 필요하다.

외부 SMTP 제공업체와 발신 계정은 아직 미정이다. 로컬 SMTP에서 검증한 결과와 실제 외부 수신함 도착 검증을 구분한다. 운영 연결 후 실제 테스트 주소로 같은 절차를 수행한다.

여러 API 인스턴스를 운영한다면 모두 credential version을 확인하는 새 코드로 배포한 후 재설정 화면을 활성화한다. 이전 코드는 버전 증가를 확인하지 않는다.

## 1차 release 반영 순서

1. 백엔드 MR을 `develop`에 통합하고 1차 release에 포함한다. 신규 DB 마이그레이션은 없다. V21의 기존 요청은 그대로 처리하며 작업자의 발송 직전 계정 검증을 유지한다.
2. 백엔드를 먼저 배포한다. 여러 API 인스턴스가 있으면 모두 새 응답 정책으로 교체한 뒤 웹을 배포한다.
3. 웹 담당자가 준비한 브랜치에서 요청 성공 202(빈 본문), 미가입 404, 활성 Google 전용 409, 비활성 403을 로컬 연동한다. HTTP 상태만으로 403·409를 처리하지 말고 오류 코드를 구분한다. `/verify`는 200, `/complete`는 204를 유지한다.
4. 실제 메일함 도착 → 번호 확인 → 비밀번호 변경을 확인한 뒤 웹을 배포한다. 요청 성공을 204에만 한정한 클라이언트는 수정해야 한다. 운영·웹 브라우저 검증 결과는 release에서 기록한다.

## 후속 정책 검증 결과 — 2026-11-06

- Java 21.0.13 / 격리 PostgreSQL 16.14 / 로컬 실제 SMTP 테스트 메일함에서 단위 15개·통합 101개 통과(실패·오류·건너뜀 0). 비밀번호 재설정 20개와 전용 IP 제한 1개를 포함한다.
- 202 빈 접수 응답, 미가입 404·Google 전용 409·비활성 403(비활성 Google 포함), 기존 요청·증표·발송량 불변, 설정/계정/한도 검사 우선순위, 발송 직전 계정 재확인을 검증했다. 계정 오류 60회 후 429, 인증 경로 간 한도 공유, 다른 IP 분리 및 다음 분 초기화를 실제 HTTP로 검증했다.
- Windows의 `Bad address: listen`으로 기본 실행과 IPv4 단독 실행이 일부 실패했다. 최종 전체 실행은 `mvnw.cmd -B -ntp -Pintegration "-DargLine=-Djava.net.preferIPv4Stack=true -Dspring.test.context.cache.maxSize=1" -DreuseForks=false verify`로 JVM·컨텍스트를 분리해 통과했다. 기존 회원가입·재설정 만료 테스트는 DB/JVM 시각 정밀도 차이를 피하도록 만료 시점을 명확한 과거로 설정했다. 운영 설정 변경은 없다.
- OpenAPI 37개 작업·114개 예제·거부 입력 17개·로컬 링크 66개 검증 통과. Postman 9개 요청의 JSON 본문과 17개 스크립트 문법, 202·404·409·403 계약 일치를 확인했다. Postman 앱에서의 수동 실행은 별도다.
- 참고용 웹 패치는 새 `eaf9063` 복사본에 적용 확인 후 TypeScript/Vite 빌드·린트를 통과했다. 최신 웹 담당자 브랜치의 실제 브라우저 연동, 외부 SMTP 수신, 운영 PostgreSQL 18.6 및 EC2 배포는 이번 검증에 포함하지 않았다.

## 최초 구현 검증 결과 — 2026-11-05 (당시 204 정책)

- Java 21.0.13 / PostgreSQL 16.14 / 격리 테스트 DB에서 단위 15개·통합 75개 통과, 실패·오류·건너뜀 0. 신규 통합 8개는 실제 로컬 SMTP, 미가입·Google 전용·비활성 계정, 만료·재발송·오입력·재사용, 동시 요청, SMTP 실패, 공통 한도, 기존 웹·앱·Refresh와 승인된 앱 실행 무효화, 비밀번호 검사 중 재설정 경합을 검증했다.
- 큐 작업자 인스턴스를 새로 만들어 DB의 미처리 요청을 이어 처리하는 검증과 두 작업자의 중복 발송 방지 검증을 포함한다. 운영 프로세스 강제 종료·외부 SMTP 수신 검증과는 구분한다.
- 웹 패치의 TypeScript/Vite 빌드·린트 통과. Chrome에서 패치 적용 화면 → API 접수 → 실제 로컬 SMTP 번호 수신 → 번호 확인 → 5분 타이머와 새 비밀번호 입력 화면 전환을 확인했다. 비밀번호 변경·이전 로그인 차단·새 로그인 완료는 HTTP 통합 테스트로 확인했다.
- OpenAPI 36개 작업·101개 예제·거부 입력 17개·문서 링크 61개 검사 및 로컬 Mailpit/운영 Compose 구성 검사 통과. 검증용 서버·계정은 정리하며 외부 SMTP와 운영 배포는 별도다.

참고: [OWASP 비밀번호 재설정 지침](https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html).
