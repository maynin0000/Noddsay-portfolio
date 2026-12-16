# 웹 로그인 → Windows Unity 앱 인증 인계

Story S15P31A206-201. 선행 웹 인증은 [126번 안내](web-auth-guide.md), HTTP 스키마는 [OpenAPI](../api/openapi.yaml)를 따른다. 서버 API를 제공하며 실제 웹 버튼·확인 화면·Windows 프로토콜 등록·Unity 수신은 클라이언트 담당자가 연결한다.

## 사용자 흐름

웹 로그인 유지 → 게임 시작 → 설치된 Unity 앱 실행 → **웹과 앱의 확인 코드를 비교하고 웹에서 승인** → 같은 계정으로 게임 접속.

로그인된 브라우저의 쿠키를 Windows 앱이 읽을 수는 없다. `noddsay://launch?requestId=UUID`에는 실행 요청 ID만 담는다. 이를 받았다는 이유로 로그인시키지 않고 앱의 PKCE 요청 증명과 원래 브라우저의 승인을 모두 확인한다. Google 재동의·웹 계정 재로그인은 유효한 웹 세션이 있으면 필요 없다. 확인 코드 승인을 생략해 자동 승인하면 이 설계의 보호가 사라지므로 클라이언트에서 자동 호출하지 않는다.

## 요청 순서

| 순서 | 담당 | 요청 및 동작 |
| --- | --- | --- |
| 1 | 웹 | session에서 현재 csrfToken을 얻고 `POST /web/game-launches`를 호출한다. 응답의 launchUri로 앱을 실행한다. |
| 2 | Unity | requestId만 읽는다. 암호학적 난수 32바이트를 base64url(no padding)로 인코딩해 codeVerifier를 메모리에 생성한다. 외부 URL에서 verifier/challenge를 받아 쓰지 않는다. |
| 3 | Unity | ASCII verifier의 SHA-256을 base64url로 인코딩해 codeChallenge를 만든다. `POST /auth/desktop/launches/{id}/bind`에 보낸다. 응답 confirmationCode를 앱에 표시한다. |
| 4 | 웹 | `GET /web/game-launches/{id}`에서 AWAITING_APPROVAL과 confirmationCode를 확인한다. 앱의 코드와 일치하는지 사용자가 확인하도록 표시한다. |
| 5 | 웹 | 사용자가 승인하면 `POST /web/game-launches/{id}/approve`에 confirmationCode를 보낸다. 웹 POST는 Cookie·Origin·X-CSRF-Token이 모두 필요하다. |
| 6 | Unity | `POST /auth/desktop/launches/{id}/exchange`에 codeVerifier를 보낸다. 승인 전에는 409 LAUNCH_APPROVAL_REQUIRED, 승인 후에는 기존 형식의 AuthSession을 한 번 받는다. |
| 7 | Unity | 응답의 사용자와 Access/Refresh 토큰을 기존 인증 관리자에 적용하고 `/users/me`를 확인한 뒤 캐릭터·맵 선택으로 진입한다. |

공통 기본 경로는 `/api/v1`. 웹과 API는 같은 공개 origin이어야 한다. Unity API 주소는 빌드 설정의 신뢰하는 HTTPS 주소만 사용하며 실행 URL에서 API 주소를 전달받지 않는다.

```json
{"codeChallenge":"앱이_생성한_43자_S256_challenge"}
```

```json
{"confirmationCode":"AB12-CD34-EF56"}
```

```json
{"codeVerifier":"앱이_메모리에_보관한_43~128자_verifier"}
```

위는 필드 설명용이며 재사용할 인증값이 아니다. 실행 URL·브라우저·로그·분석 도구에 verifier나 토큰을 넣지 않는다. 앱의 확인 코드는 `SHA256(ASCII(codeChallenge))`의 앞 12자리 대문자 16진수를 4자리씩 하이픈으로 구분한 값이다. 앱도 이를 계산해 서버 응답과 비교할 수 있다.

## 상태와 실패 처리

- 최대 180초이며 원래 웹 세션 만료를 넘지 않는다. `AWAITING_APP → AWAITING_APPROVAL → APPROVED → CONSUMED`, 만료/실패 한도 초과는 EXPIRED다.
- 브라우저당 최신 요청 한 건만 유효하다. 게임 시작을 다시 누르면 이전 요청을 취소한다. 탭별 독립 실행이 아니다.
- 같은 challenge의 bind는 응답 유실 시 재시도 가능하다. 다른 challenge로 바꾸려 하면 409 LAUNCH_ALREADY_BOUND다. 앱은 다른 요청으로 연결하지 말고 웹에서 재시작하도록 안내한다.
- 확인 코드 불일치는 409 LAUNCH_CONFIRMATION_MISMATCH. 잘못된 PKCE는 401 LAUNCH_PROOF_INVALID이며 5회면 요청이 종료된다. 원문 verifier는 DB에 저장하지 않는다.
- 교환 전 웹 로그아웃·웹 세션 만료·계정 비활성·계정 전환·취소를 반영한다. `POST /web/game-launches/{id}/cancel`은 자기 브라우저의 요청만 취소하며 반복 호출도 204다.
- 교환은 원자적 일회 사용이다. 동시 요청 중 하나만 성공한다. 성공 응답을 잃어버린 경우 토큰을 다시 내려주지 않으므로 웹에서 새 요청을 시작한다.
- 발급된 앱 세션은 웹 세션과 독립적이다. 웹 로그아웃 후 이미 발급된 앱 로그인을 유지한다. 앱 로그아웃은 기존 `/auth/logout`; 계정 전체 세션 폐기는 탈퇴/비밀번호 재설정 정책을 따른다.
- 웹 상태 조회와 앱 교환 재시도는 각각 **3초 이상 간격**, 만료 시 중단한다. 같은 노트북 IP의 인증 요청 제한을 함께 사용한다. 429면 Retry-After만큼 기다린다. 교환에서 200을 받은 후 폴링하지 않는다.
- 미설치/프로토콜 미등록이면 웹에서 다운로드 안내를 제공한다. 다운로드 정보는 기존 client-releases/latest API를 사용한다. 서버는 Windows 설치 여부를 직접 감지하지 않는다.

## 담당 경계와 인계

- BE: V18 desktop_launches, 실행 생성/조회/승인/취소/앱 바인딩/교환 API 6개, 권한·만료·재사용·경쟁 검증.
- 웹 담당: 게임 시작 버튼, 같은 origin 요청, 앱 설치 안내, 두 화면 코드 비교·승인·취소 UI. 토큰·verifier를 웹으로 전달받지 않는다.
- Unity/설치 담당: Windows `noddsay` URL protocol 등록, 단일 앱 인스턴스와 실행 인자 검증, PKCE 메모리 수명, 코드 표시, 토큰 교환·기존 인증 관리자 반영. 웹 쿠키 복사는 사용하지 않는다.
- Infra: 웹/앱의 HTTPS 접근과 로그 비식별화, V17 이후 V18 적용. 만료 행 정리는 S15P31A206-200에 인계한다.
- MR 병합 순서: 웹 인증 MR !67 → 이 Story의 MR. 이 브랜치에는 선행 126번 커밋이 들어 있어 !67 병합 전에는 그 변경도 diff에 포함된다. 자동 병합하지 않는다.

실제 웹과 설치된 Unity의 연동 검증은 담당 클라이언트 구현 후 진행한다. 자동 테스트의 모의 앱 HTTP 교환을 실제 Windows 프로토콜 실행 완료로 표시하지 않는다.

## Unity 구현 — S15P31A206-218

배포 Windows 빌드는 웹 **게임 시작**으로만 게임에 들어간다(팀 결정 2026-11-06). 앱 안 로그인은 없다. 에디터와 개발 빌드(Development Build)는 이 과정을 건너뛰고 지금처럼 바로 실행한다.

- `AppBootstrap`이 Frontend를 불러오기 전에 `WebLaunchGate`를 실행한다.
- 시작할 때마다 현재 Windows 사용자에 `noddsay://`를 등록한다: `HKCU\Software\Classes\noddsay\shell\open\command` = `"<exe 경로>" "%1"`. 관리자 권한이 필요 없고, 폴더를 옮겨도 다음 실행 때 경로가 고쳐진다.
- exe를 직접 실행하면: 등록 → 웹사이트(API 주소의 origin)를 열고 → 종료한다. zip을 처음 풀고 한 번 실행하는 것이 `noddsay://` 등록 단계다.
- `noddsay://launch?requestId=<UUID>`로 실행되면: `DesktopLaunchClient`가 위 요청 순서 2·3·6을 하고, 받은 세션을 `AppSession.Auth`에 넣은 뒤 Frontend를 불러온다(7의 `/users/me` 확인과 캐릭터·맵 서버 연동은 하지 않는다). 교환은 3초 간격으로 재시도한다(429는 Retry-After, 502·503·504와 연결 오류도 재시도). 서버가 만료를 알리거나(401 `LAUNCH_INVALID`) 이 PC 기준 180초가 지나면 멈춘다. PC 시계가 틀려도 되도록 서버의 `expiresAt`은 비교하지 않는다. 다른 인자(추가 파라미터, 다른 host)는 무시한다.
- 실패하면 "웹사이트와 연결하지 못했어요"를 4초 보여 주고 웹사이트를 연 뒤 종료한다. 앱은 확인 코드를 화면에 띄우지 않고, bind 응답의 코드가 자기 challenge로 계산한 값과 같은지만 확인한다. 웹은 위 사용자 흐름의 권고와 달리 코드 비교 없이 자동 승인한다(팀 결정 2026-11-04). 그래서 남이 만든 실행 링크를 열면 그 사람 계정으로 앱이 열릴 수 있다. 지금은 게임 내용이 앱 안 데이터라 영향이 작다.
- Force Single Instance를 켰다(`ProjectSettings`와 `ProjectSetup`의 Windows 설정). 게임 중에 게임 시작을 다시 누르면 새 앱은 뜨지 않고, 새 요청은 웹에서 만료된다. 기존 창이 앞으로 오는지는 빌드에서 확인한다.
- 게임 내용은 지금처럼 앱 안 데이터(오프라인 서비스)를 쓴다. 서버 맵·아이템·업적을 쓰는 계정 모드는 운영 콘텐츠 등록(S15P31A206-139) 뒤 별도 작업이다.

검증(2026-11-06): `unity/tests/UnityApi`의 `DesktopLaunchChecks`(실행 인자, 확인 코드 벡터, 승인 대기·429·502·서버 만료·180초 한도·PC 시계 9시간 차이·거절·코드 불일치). 로컬 백엔드에서 웹 가입 → 게임 시작 → 자동 승인 → 앱 교환 → `/users/me`까지 3.2초, 같은 요청 재사용은 401 `LAUNCH_INVALID`. 실제 Windows 빌드에서 `noddsay://` 등록·브라우저 실행은 빌드 담당이 확인한다.

## 검증 기록 — 2026-11-02

- Java 21.0.13 / Spring Boot 4.1.2 / 별도 로컬 PostgreSQL 16.14에서 단위 13개, HTTP·DB 통합 51개 전체 통과. H2 대체나 통합 테스트 건너뛰기 없음.
- 앱 인계 통합 7개: 동일 계정 세션 발급, 승인 전 거부, 다른 브라우저·PKCE·확인 코드 거부, 실패 5회 한도, 만료·로그아웃·취소·새 요청, 계정 비활성, 동시 교환 1회 성공, CSRF/소유자 위조 검사.
- V1~V18 및 기존 V11 데이터의 V18 업그레이드 검사 통과. OpenAPI 31개 작업·84개 예제·14개 잘못된 입력·51개 링크 검사 통과.
- 실제 Google Web 계정·운영 HTTPS, PostgreSQL 18.6/Docker 통합 기동, 실제 웹 화면과 설치된 Windows Unity의 URL protocol 수신은 미검증이다.
