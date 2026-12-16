> **이전 온라인 MVP 문서**: 2026-10-30 로컬 4인 전환에서 변경된 인증·방·경기·랭킹 내용은 [현재 API 계약](../api/local4-api-contract.md)이 우선한다. 이 문서는 이전 구현/이관 참조용이다.

# Unity API 호출 계층

Google 로그인과 시작 화면 계정 메뉴는 [Google 로그인 안내](google-login-guide.md)를 따른다. `GoogleLoginClient`는 기본 브라우저와 loopback 콜백을 사용하고 `AuthSessionManager`에 동일한 noddsay 세션을 저장한다. 시작 화면에서 만든 `NoddsayClientSession.Instance.Auth`를 후속 게임 씬에서도 사용한다.

Story [117](https://ssafy.atlassian.net/browse/S15P31A206-117)부터 [123](https://ssafy.atlassian.net/browse/S15P31A206-123)까지의 호출 계층이다. [기능별 Jira·브랜치](api-integration-handoff.md)를 참고한다. 화면에서 직접 HTTP 요청을 만들지 않고 `Noddsay.Networking`의 공통 클라이언트와 서비스 클래스를 사용한다. 운영 인프라·씬·카메라·물리 구현은 포함하지 않는다. 아래 운영 URL은 해당 브랜치가 배포된 뒤 사용하며 로컬 검증은 loopback API를 지정한다.

```csharp
var api = new ApiClient("https://k15a206.p.ssafy.io/api/v1");
var auth = new AuthApi(api);
var tokens = new WindowsRefreshTokenStore(
    System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "refresh.dpapi"));
var session = new AuthSessionManager(api, tokens);
await auth.RegisterAsync(new RegisterRequest { email = email, password = password, teamName = teamName }, ct);
var user = await session.LoginAsync(new LoginRequest { email = email, password = password }, ct);
var me = await session.GetMeAsync(ct);
await session.LogoutAsync(ct);
```

사용 namespace: `Noddsay.Networking`, `.Dtos`, `.Services`. 앱 수명 동안 `ApiClient`·`AuthSessionManager` 인스턴스 하나를 공유하고 종료 때 `api.Dispose()`한다. Unity 메인 스레드에서 서비스 Task를 await한 다음 UI를 갱신한다. 호출 계층은 Unity 객체를 직접 접근하지 않는다. 화면 종료 시 CancellationToken을 취소한다.

- 시작 시 `RestoreAsync`를 호출하면 Windows 사용자별 DPAPI로 보호한 Refresh를 한 번 갱신한다. 로그인 유지가 필요 없으면 기본 메모리 저장소를 사용한다. 다른 OS에서는 해당 플랫폼의 보안 저장소 구현을 주입한다.
- 보호 요청의 `ACCESS_TOKEN_EXPIRED`만 한 번 갱신하고 재전송한다. 동시에 만료된 요청들은 하나의 갱신을 공유한다. Refresh 응답이 유실되면 저장된 토큰을 지워 재로그인을 요구한다.
- `ApiException.Error.code`, `details`, `context`, `requestId`, `RetryAfter`로 화면의 안내를 결정한다. 토큰·비밀번호·전체 요청/응답 본문을 로그로 출력하지 않는다.
- `HttpRequestException`은 네트워크 실패, `OperationCanceledException`은 취소/시간 초과로 처리한다. SDK는 임의 POST 자동 재시도를 하지 않는다.
- Newtonsoft JSON 3.2.2 UPM 패키지를 사용한다. nullable 수치·중첩 배열·다형성 로그 계약을 유지한다.
- `dotnet run --project unity/tests/UnityApi`는 HTTP 대역과 Windows DPAPI를 검증한다. Unity Editor/실제 서버 연동 검증과 구분한다.

## 방 연동

`new RoomApi(session)`의 `CreateAsync(Guid key)`, `CurrentAsync()`, `GetAsync(Guid roomId)`, `CloseAsync(Guid roomId)`를 사용한다. 생성 키는 버튼 클릭 때 한 번 만들고 응답 유실 시 같은 키로 재시도한다. 중복 클릭마다 새 키를 만들지 않는다. 현재 방이 없으면 `CurrentRoom.room`은 null이다. 방 ID와 계정은 서버가 결정하고 1P/2P 카메라 배정은 로컬에서 처리한다. 종료·로그아웃 시 해당 세션이 만든 방은 CLOSED가 된다.

## 맵 연동

`MapApi.ListAsync()`는 활성 맵만, `GetAsync(mapId, mapVersion)`은 과거·비활성 버전도 조회한다. 화면은 빈 목록을 처리해야 한다. V5의 `aegean-delivery`는 **비활성 참고 데이터**다. `AegeanDelivery` 씬 제작·빌드 등록 후 팀이 검증한 체크포인트/규칙으로 새 버전을 등록하고 활성화해야 한다. 발행한 버전의 정의는 수정하지 않고 새 버전을 추가한다. 서버는 판 생성 시 정의 전체를 복사해 이후 카탈로그 변경의 영향을 차단한다.

## 판 생성·시작

`RaceApi.CreateAsync(roomId, request, createKey)` 응답의 `submissionToken`은 메모리에만 보관한다. 씬/카메라 준비를 마친 뒤 `StartAsync(raceId, startKey)`를 호출하고 성공 응답 직후 로컬 단조 증가 타이머를 시작한다. READY는 5분, 기본 플레이는 300초, 제출 유예는 30초다. 생성 키와 시작 키는 각각 별도로 고정한다. `GetAsync` 응답에는 제출 토큰이 없다. 앱을 재시작해 타이머/로그를 잃었다면 `AbortAsync(raceId, "CLIENT_RESTART")` 후 새 판을 만든다.

판 생성에는 서버 환경변수 `GAME_RESPONSE_KEY`가 필요하다. 암호학적 난수 32바이트를 Base64로 인코딩한 값이며 저장소·로그에 넣지 않는다. 동일한 DB를 쓰는 서버가 같은 키를 유지해야 응답 유실 후 제출 토큰을 복원할 수 있다. 키가 없으면 판 생성만 `503 GAME_KEY_NOT_CONFIGURED`로 중단된다. DB에는 제출 토큰 SHA-256 및 AES-256-GCM으로 암호화한 생성 응답만 보관한다. 테스트 코드의 고정 키는 테스트 전용이다.

## 로그 수집·업로드

시작 성공 직후 `RaceLogBuffer` 하나를 만들어 두 플레이어가 공유한다. 게임의 확정 이벤트에서 `Stroke`, `Tracking`, `Checkpoint`, `Reset`을 호출한다. 카메라 프레임마다 stroke를 만들지 않는다. 카메라 LOST→RESTORED 전환 시에만 Tracking을 기록한다. 타이머는 Stopwatch이며 판 전체 sequence는 0부터 배정된다. 로컬 `StrokeEvent`는 신규 1차 계약의 playerSlot/intensity01/confidence01/capturedAtMs를 사용한다.

`ReadyBatches()`의 완성 배치를 플레이 중 전송할 수 있다. 도착 시 `Finish()`로 시간을 고정하고 마지막 배치를 확정한다. `LogApi.UploadAsync`는 같은 index/body를 최대 3회 시도하며 취소를 지원한다. 실패한 배치는 보관하고 제출 유예 안에 재호출한다. `ListAsync` 영수증으로 서버 수신 상태를 확인한다. 한 배치는 500개·256KiB 이하, 판당 최대 64배치/32,000이벤트다. 버퍼 한도 초과 시 판을 중단한다. 결과 제출 이후 새 배치를 추가하면 안 된다.

## 결과·검증

모든 배치를 수신한 뒤 `ResultApi.SubmitAsync(raceId, token, new SubmitResultRequest { durationMs = buffer.DurationMs, logBatchCount = batches.Count }, resultKey)`를 호출한다. 202는 접수 완료다. `WaitAsync(raceId, ct)`는 2초마다 PENDING을 조회하며 화면 종료/시간 제한에 맞춘 취소 토큰을 반드시 전달한다. 제출 응답이 유실되면 토큰·본문·키를 유지해 재호출한다. 검증 완료 후에도 최초 202 영수증을 반환하므로 최종 상태는 GET으로 읽는다.

PostgreSQL의 PENDING 결과가 작업 큐다. 서버 재시작 후에도 처리하며 행 잠금 `SKIP LOCKED`로 중복 작업을 방지한다. 검증 내부 오류는 PENDING을 보존하고 30초 후 재시도한다. Redis는 필요 없다. 검증은 sequence/시간/체크포인트/리셋/추적 전환의 일관성과 제출 제한 시간을 확인한다. 잘못된 로그는 REJECTED, 품질 의심은 HELD이며 랭킹에서는 제외한다.

품질 기준은 **개발 기본값**이다: 평균 confidence < 0.5, 플레이어별 1초 구간 stroke > 8, 두 플레이어 중 stroke 없음, 추적 LOST 중 stroke, 보고 시간 > 서버 경과시간+2초를 HELD로 둔다. 앞의 두 값은 `GAME_MIN_CONFIDENCE`, `GAME_MAX_STROKES_PER_SECOND`로 조정한다. 동기화율은 같은 방향·250ms 이내 1:1 짝의 `2×짝 수/전체 stroke`이며 판 규칙의 syncWindowMs를 사용한다. 물리·영상의 진위를 증명하는 부정행위 방지 장치는 아니므로 실제 게임 샘플로 임계값을 조정해야 한다.

## 랭킹

`new LeaderboardApi(api, session).GetAsync(mapId, mapVersion, rulesVersion, "DAILY")`로 Top 3·내 순위·주변 ±2팀을 받는다. 세션 없이 생성하면 익명 Top 조회다. `WEEKLY`는 한국 시각 월요일 0시 기준, `ALL_TIME`은 date를 보내지 않는다. 순위는 검증 통과한 결과 중 팀 최고 하나를 시간 오름차순→싱크율 내림차순→제출 시각→resultId 순으로 정렬한다. 내 기록이 없으면 myEntry는 null이다. PENDING 결과가 ACCEPTED로 바뀐 뒤 랭킹을 다시 조회한다.

## 앱 다운로드 정보

`ReleaseApi.LatestAsync("WINDOWS", "X64")`는 실제 등록·활성화·게시된 빌드만 반환한다. 비로그인 호출이며 404 RELEASE_NOT_FOUND는 아직 게시 빌드가 없다는 뜻이다. 버전은 세 숫자를 수치 비교한다(1.10.0 > 1.2.0). 다운로드 UI/호스팅/설치·자동 업데이트는 별도다. 내려받은 파일은 작업 스레드에서 `ReleaseApi.VerifyFile(path, release)`로 길이와 SHA-256을 확인한 뒤 사용한다. 메타데이터는 `noddsay.client_releases`에 실제 파일의 HTTPS URL·해시·바이트 크기·게시 시각으로 등록한다. 운영 설치 파일은 이 변경에서 생성하거나 게시하지 않는다.

## 전체 게임 호출 흐름

로그인마다 `GameSessionClient`를 새로 만든다. 이전 로그인에 속한 인스턴스로 요청하면 차단된다. 클래스는 생성/시작/제출 키와 고정된 제출 본문을 유지하므로 네트워크 오류 후 **같은 인스턴스의 같은 메서드**를 재호출한다.

```csharp
var game = new GameSessionClient(session);
await game.PrepareAsync(selectedMap, UnityEngine.Application.version, "WINDOWS", ct);
// 씬 로드·카메라 준비 완료 후 시작 버튼에서:
await game.StartAsync(ct);

// 아래 호출은 실제 게임 콜백에 연결한다. 카메라 프레임 루프에서 호출하지 않는다.
game.Logs.Stroke(1, "FORWARD", intensity01, confidence01);
game.Logs.Tracking(2, "LOST");
game.Logs.Tracking(2, "RESTORED");
game.Logs.Checkpoint(checkpointId);
game.Logs.Reset("OUT_OF_BOUNDS", lastCheckpointId);

// 마지막 FINISH 체크포인트를 기록한 뒤 도착 콜백에서:
var receipt = await game.CompleteAsync(ct); // 마지막 배치 포함 업로드 → 202 제출
var result = await game.WaitForResultAsync(ct); // 화면 종료·조회 제한에 맞춰 ct 취소
var ranking = await new LeaderboardApi(api, session).GetAsync(
    result.mapId, result.mapVersion, result.rulesVersion, "DAILY", ct: ct);
await game.CloseAsync(ct);
await session.LogoutAsync(ct);
```

예시는 호출 위치 설명이며 UI·체크포인트 충돌 판정 코드는 포함하지 않는다. 다음 판은 결과 접수 후 `PrepareAsync`를 다시 호출한다. 진행 중 나가기에는 `AbortAsync("USER_EXIT")`, 앱 재실행 후 남은 판 정리에는 `RecoverAfterRestartAsync`를 호출한다. 앱 재실행 시 이전 타이머/로그를 복원해 이어서 제출하지 않는다. 인증 만료를 제외한 4xx는 자동 반복하지 말고 오류 code에 맞게 화면에서 처리한다. `link.xml`은 관리 코드 스트리핑 시 JSON DTO 필드를 보존한다.

독립 SDK 검사: `dotnet run --project unity/tests/UnityApi`. 실제 HTTP 흐름 검사는 **활성 테스트 맵이 있는 별도 DB**로 백엔드를 실행한 후 `NODDSAY_TEST_API_URL=http://127.0.0.1:18080/api/v1`을 지정해 같은 명령을 실행한다. loopback만 허용하며 합성 계정을 생성한다. `GameIntegrationIT`는 실제 DB에서 자신이 만든 계정/방/판/결과를 정리하고 맵 활성 상태를 복원한다.
