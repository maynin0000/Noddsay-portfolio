> 로컬 4인 전환 이후 최초 가입은 `displayName`을 전송하고 팀을 만들지 않는다. [현재 계약](../api/local4-api-contract.md)이 이전 팀명 설명보다 우선한다. Google Cloud 설정·PKCE·연결 정책은 유지한다.

# Google 로그인 · Windows Unity (과도기 Desktop 방식)

> 2026-11-02 확정한 **웹 로그인 → 설치된 Unity 앱 실행** 구조는 [웹 인증 안내](web-auth-guide.md)를 따른다. 이 문서의 Desktop Client ID·loopback은 기존 앱 호환용이다. 새 웹에는 별도 Web OAuth 클라이언트를 사용한다.

- Story: [S15P31A206-126](https://ssafy.atlassian.net/browse/S15P31A206-126)
- 기반: 최신 `develop` `a3aba99`에서 생성한 `feature/S15P31A206-126-be-google-login`
- 계약: [OpenAPI](../api/openapi.yaml), [이메일 인증](auth-guide.md)

기존 이메일 가입·로그인과 noddsay Access/Refresh 세션을 유지하면서 Google 로그인을 추가한다. Google Cloud 클라이언트가 아직 없으므로 기본값은 비활성이다. `GOOGLE_CLIENT_ID`가 없으면 Google 시작 요청만 503이며 이메일 인증과 게임 API는 계속 실행된다. Google 계정 인증은 비밀번호 재설정 기능이나 게임 화면 연결 완료를 뜻하지 않는다.

## 사용자 흐름

시작 화면 우측 상단 `로그인 / 내 계정`에서 이메일 또는 Google을 선택한다.

1. Google 버튼은 Windows 기본 브라우저를 연다. 앱 내부 웹뷰는 사용하지 않는다.
2. Google 동의 후 브라우저에는 앱으로 돌아오라는 안내만 표시한다. 코드·토큰·이메일은 표시하지 않는다.
3. 처음 이용하는 Google 계정이면 Unity에서 팀명을 입력하고 `Google 첫 가입 · 팀 등록`을 선택한다. 팀명은 기존과 동일하게 2~10자다.
4. 이미 연결된 Google 계정이면 팀 입력 없이 로그인한다.
5. 같은 이메일의 기존 계정이 있으면 가입을 거부한다. 창을 닫지 않고 해당 이메일 계정에 로그인한 뒤 비밀번호를 다시 입력하고 `로그인한 계정에 Google 연결`을 누른다. 기존 팀·기록이 유지된다.
6. 취소/닫기를 누르거나 Google 동의를 취소하면 로그인을 끝낸다. 브라우저 창은 사용자가 닫는다. 로그인 대기는 최대 5분이다.

기존 계정 연결은 명시적인 버튼 조작, 기존 Bearer 인증, 기존 비밀번호 재확인, Google 인증을 모두 요구한다. 이메일만 같다는 이유로 자동 연결하지 않는다. 계정당 Google 연결은 하나다. 이미 다른 계정에 연결된 Google ID의 이전·연결 해제와 Google 전용 계정에 비밀번호 추가는 이번 범위에 없다.

Google 사용자는 제공자 `GOOGLE`과 변경되지 않는 `sub`로 찾는다. 저장된 이메일이 나중에 Google에서 바뀌어도 같은 계정으로 로그인하고, 내부 이메일을 자동 덮어쓰지 않는다. 신규 가입에는 검증된 이메일이 필요하다. 별도 2P 계정은 만들지 않는다.

## Google Cloud 설정

1. 팀 소유 Google Cloud 프로젝트에서 [Google Auth Platform](https://console.cloud.google.com/auth/overview)을 연다. 앱 이름 `noddsay`, 지원 이메일, 개발자 연락처와 필요한 브랜딩 정보를 설정한다.
2. 사용자 대상은 팀 외부 Google 계정도 이용할 수 있도록 `External`로 설정한다. 테스트 단계에서는 테스트 사용자와 동의 화면 설정을 확인하고 팀 계정으로 먼저 검증한다. 공개 전에 실제 서비스 정보와 게시 상태를 확인한다.
3. Clients에서 OAuth 클라이언트를 만들고 **애플리케이션 유형은 Desktop app(데스크톱 앱)**으로 선택한다. Windows Unity용임을 이름에 적는다. Web application이나 Android 클라이언트를 대신 쓰지 않는다.
4. Client ID(`...apps.googleusercontent.com`)를 서버 `GOOGLE_CLIENT_ID`에 설정한다. 클라이언트에 발급된 Client Secret을 토큰 교환에서 요구하는 경우 `GOOGLE_CLIENT_SECRET`도 서버에만 설정한다. Unity 리소스·소스·Git·채팅에 Secret을 넣지 않는다.
5. 요청 범위는 `openid email`이다. Drive·Calendar 등 추가 권한이나 Google API Refresh 토큰을 요청하지 않는다.
6. Desktop 흐름의 콜백은 Unity가 바인딩한 `http://127.0.0.1:<임시 포트>/oauth2/callback/`다. 서버 HTTPS 도메인의 콜백이나 고정 8080 콜백을 등록하는 Web 앱 방식과 혼용하지 않는다.

공식 근거: [Google Desktop OAuth·PKCE](https://developers.google.com/identity/protocols/oauth2/native-app), [OIDC 서명·대상·nonce·sub](https://developers.google.com/identity/openid-connect/openid-connect).

로그인 버튼은 [Google 브랜드 가이드](https://developers.google.com/identity/branding-guidelines)의 [공식 PNG 묶음](https://developers.google.com/static/identity/images/signin-assets.zip) 중 `Android + Web / PNG @3x / Light / Show text=Yes, Shape=Square`를 그대로 사용한다. 원본 파일은 `Assets/_Project/Resources/google-sign-in.png`이며 비율·색상·로고를 변경하지 않는다. Google 상표는 Google의 자산이다.

## 서버와 Unity 설정

서버 `infra/.env` 또는 로컬 `backend/.env`에 다음 값을 넣는다. Spring을 직접 실행하면 같은 이름의 프로세스 환경변수를 설정한다. Spring은 `.env`를 직접 읽지 않으며 Compose가 전달한다.

```dotenv
GOOGLE_CLIENT_ID=발급받은-클라이언트-ID.apps.googleusercontent.com
GOOGLE_CLIENT_SECRET=
```

`backend/compose.yaml`과 `infra/compose.yaml`이 변수를 API로 전달한다. 실제 값은 커밋하지 않는다. 변경된 서버 버전을 배포·재시작해야 적용된다. Google 코드 교환과 공개키 조회를 위해 서버에서 `oauth2.googleapis.com:443`, `www.googleapis.com:443`에 접속할 수 있어야 한다. 브라우저에서는 Google 로그인 페이지 접근이 필요하다.

Unity API URL은 `Assets/_Project/Resources/noddsay-api.json`이다. 기본값은 기존 운영 API `https://k15a206.p.ssafy.io/api/v1`; 로컬 검증 시 `http://127.0.0.1:8080/api/v1`로 변경한다. 실행 파일 빌드 전에 올바른 주소를 확인한다. Google Client ID·Secret은 이 파일에 넣지 않는다.

`NoddsayClientSession`이 씬 전환 후에도 API·인증 상태를 유지한다. 게임 연결은 `new GameSessionClient(NoddsayClientSession.Instance.Auth)`로 같은 상태를 사용한다. Refresh는 Windows 사용자 DPAPI로 암호화해 API 호스트·포트별 파일에 저장하고 Access는 메모리에 둔다. Google 인가 코드·provider 토큰·PKCE verifier·최초 가입 티켓은 파일에 보관하지 않는다.

## API와 저장

| 경로 (`/api/v1` 기준) | 입력 | 결과 |
| --- | --- | --- |
| `POST /auth/google/start` | redirectUri, codeChallenge | attemptToken, authorizationUrl, state, expiresAt |
| `POST /auth/google/exchange` | attemptToken, state, code, codeVerifier | AUTHENTICATED + session 또는 REGISTRATION_REQUIRED + registrationToken/email/expiresAt |
| `POST /auth/google/register` | registrationToken, teamName | 201, 기존 AuthSession |
| `POST /auth/google/link` | Bearer, registrationToken, password | 200, 기존 User |

- 시작 시도는 5분, 가입 티켓은 10분이며 모두 일회용이다. DB에는 토큰 SHA-256 해시만 저장한다. 만료 자료는 다음 Google 시작 요청에서 정리한다. Redis는 사용하지 않는다.
- 인가 코드 교환 전에 시도를 소비한다. 교환 실패·응답 유실은 새 Google 로그인부터 시작한다. 가입·연결 응답 유실도 새 Google 로그인으로 최종 상태를 확인한다. 이미 생성·연결됐다면 기존 사용자로 로그인된다.
- 팀명 검증·중복 오류에서는 가입 티켓을 유지해 수정할 수 있다. 기존 이메일 충돌에서도 티켓을 유지해 명시적 연결을 제공한다. 만료·성공 후에는 재사용할 수 없다.
- Google ID 토큰의 RS256 서명, 고정 Google 공개키, 발급자, 단일 audience, azp(있을 때), 만료, 발급 시각, nonce, sub, 확인된 이메일을 검증한다. 제공자 인증을 그대로 게임 API의 Bearer로 사용하지 않는다.
- `V11__google_login.sql`은 기존 비밀번호 해시를 유지하고 Google 전용 계정의 NULL만 허용한다. 기존 계정·팀·세션·랭킹을 삭제하거나 재생성하지 않는다. `external_identities`의 고유 제약과 PostgreSQL 잠금으로 동시 가입·연결을 직렬화한다.
- 새 인증 요청도 기존 IP당 분당 60회·본문 16 KiB 제한을 적용한다. 계정 연결 비밀번호 오류는 `403 PASSWORD_CONFIRMATION_FAILED`이고 재입력할 수 있다.

## 검증과 출시 확인

자동 검증은 실제 PostgreSQL·HTTP와 서명된 테스트 ID 토큰, 모의 Google 코드 교환을 사용한다. Google Cloud 계정 인증 및 실제 제공자 정책 검증과 구분한다.

2026-10-28 검증 결과:

- Java 21 / PostgreSQL 18.6: 단위 테스트 12개, 실제 DB·HTTP 통합 테스트 35개 통과. V1~V11 마이그레이션 적용 성공.
- Unity C# API 검사 40개 통과. 실제 Windows loopback 수신, PKCE/state, 취소, 재시도, 계정 전환 중 늦은 콜백을 검사한다.
- OpenAPI 25개 작업·68개 예제·잘못된 입력 9개·문서 링크 검사 통과.
- 설치된 Unity 6000.6.5f1로 인증 UI와 SDK만 포함한 별도 Windows 검증 빌드를 생성·실행했다. 패널 열기, 입력 3개·버튼 8개, 비밀번호 마스킹, 오류 로그 0개를 확인했다. 저장소 지정 버전 6000.6.7f1의 전체 게임 빌드 검증은 별도로 필요하다.

![별도 Windows 검증 빌드의 로그인 패널](images/google-login-panel.png)

위 캡처는 인증 UI 검증용 배경이며 실제 게임 배경·카메라·로비 연결 검증은 포함하지 않는다.

```powershell
# DB_URL / DB_USERNAME / DB_PASSWORD와 Java 21을 먼저 설정
cd backend
.\mvnw.cmd -B -Pintegration "-DargLine=-Djava.net.preferIPv4Stack=true" clean verify
```

```text
dotnet run --project unity/tests/UnityApi/UnityApi.Tests.csproj
python scripts/validate-api-contract.py
```

Google Cloud 설정 후에는 다음을 실제 계정과 배포 대상 Windows 빌드에서 확인한다.

1. 새 Google 계정 → 팀 등록 → 로그아웃 → 같은 Google 계정 재로그인 → 같은 userId/teamId.
2. 이메일 계정과 같은 주소 → 자동 병합 거부 → 이메일 로그인·비밀번호 재확인·연결 → Google 로그인 후 기존 팀·기록 유지.
3. Google 동의 취소, 앱 취소/닫기, 5분 초과, 서버·Google 연결 실패 후 재시작.
4. 이메일 가입·로그인·토큰 갱신·로그아웃, Google 설정을 비운 서버에서 이메일 로그인.
5. 배포 로그와 Unity 로그에 코드·토큰·비밀번호·Secret이 남지 않는지 확인.

Google Cloud Client ID가 아직 없어 실제 Google 계정 로그인은 미검증이다. 이 상태에서 Google 로그인 사용 가능으로 배포 공지하지 않는다. 구현·로컬 검증 기록과 MR 병합 후 실제 제공자 검증을 구분한다.
