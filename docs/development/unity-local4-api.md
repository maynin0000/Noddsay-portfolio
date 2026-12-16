# Unity 로컬 4인 API 연결

## 계정과 로그인 (Story132)

- `AppSession`이 ApiClient/AuthSessionManager/GoogleLoginClient를 하나씩 소유한다. 이전 `NoddsayClientSession`은 이 상태를 참조하는 호환 컴포넌트다.
- 자체 가입은 displayName(정규화 후 2~40자)을 보내며 로그인 후 계정 홈으로 이동한다. 기존 TeamNameView/필드 이름은 씬 직렬화 연결 보존을 위해 유지하지만 화면은 계정 홈이다.
- 새 로그인 화면의 Google 버튼은 기존 loopback/PKCE 클라이언트에 연결했다. 첫 Google 인증이면 가입 화면에서 이름과 동의를 받고 비밀번호 없이 가입한다.
- 동일 이메일 계정이 있으면 이메일 로그인 화면에서 로그인한 후 비밀번호를 다시 입력하고 **Google 계정 연결**을 눌러 명시적으로 연결한다. 이메일만 같다는 이유로 자동 연결하지 않는다.
- 카카오/싸피 버튼은 숨긴다. 실제 Google Client ID/Secret은 기존 서버 환경변수 설정을 따른다. Unity에는 비밀키를 넣지 않는다.
- 로그인 유지는 사용자 설정만 PlayerPrefs에 저장한다. Refresh token은 켜졌을 때 Windows DPAPI, 꺼졌을 때 메모리만 사용한다. 토큰 저장 콜백은 작업 스레드에서도 동작하며 Unity PlayerPrefs API를 호출하지 않는다.
- 이전 패널의 별도 `.session` 파일은 자동으로 복구하지 않는다. 해당 경로를 사용하던 설치는 새 공통 세션으로 한 번 다시 로그인한다.
- 토큰 자동 갱신/로그아웃/계정 전환 시 기존 AuthSessionManager의 세션 경계 보호를 유지한다.

## 검증

`dotnet run --project unity/tests/UnityApi/UnityApi.Tests.csproj`로 HTTP 모의 응답·실제 loopback 콜백·PKCE·취소·토큰 저장/회전 등을 검사한다.
실제 Google Cloud 동의 화면/운영 계정은 별도 수동 확인 대상이다. 순수 C# 테스트 통과는 전체 Unity 게임 빌드·카메라 검증을 의미하지 않는다.


## 로컬 4인 흐름 (Story133)

`LocalGameClient`는 서버 콘텐츠와 한 판당 업적 요약만 관리한다. 한 계정이 네 슬롯을 공유하며 현재 선택창 정책을 이어서 서로 다른 해금 캐릭터 4종을 선택한다. 카메라·모션·승패·사진은 서버로 전송하지 않는다.

1. `AppSession.LocalGame.LoadAsync()`로 맵/캐릭터/아이템/모션/업적 목록을 불러온다.
2. CharacterSelectView가 기존 2개 자리 씬을 런타임에 4개로 확장한다. 새로 생성하는 씬 빌더도 4자리를 만든다. 미해금·비활성·로컬 assetKey 미매칭 캐릭터는 고를 수 없다.
3. 네 캐릭터를 고른 뒤 `LocalGameApiBridge`의 맵 선택 패널을 연다. 없는 03_MapSelect 씬을 필수로 요구하지 않는다.
4. 활성 맵 선택 → 카메라/모션 확인 → 게임 시작. sceneKey가 실제 Build Settings에 있어야 씬을 로드한다. 서버에 활성 맵이 없으면 선택 불가 안내를 표시한다.
5. 결과에서 업적을 저장한다. 다시하기는 선택을 유지하고 카메라 확인으로, 돌아가기는 캐릭터 선택으로 간다.

### 게임/AI 모듈 연결 지점 (Unity 메인 스레드)

```csharp
var bridge = Noddsay.UI.LocalGameApiBridge.GetOrCreate();
// 연결 확인 중 지속적으로 보고한다. 마지막 보고가 2초보다 오래되면 시작할 수 없다.
bridge.SetTrackingStatus(cameraConnected, assignedPlayerCount); // 정확히 4개의 안정된 슬롯
bridge.ItemUsed(itemId);         // 실제 아이템 효과를 적용한 경우 한 번
bridge.ItemCountered(itemId);    // 실제 방해 파훼에 성공한 경우 한 번
bridge.CapturePhoto(pngBytes);   // 플레이 중 최초 PNG 1장, 최대 10 MiB, 메모리만
await bridge.FinishAsync(completed: true, winnerLabel: "1팀 승리"); // 실제 게임 판정 결과
```

카메라 연결/4인 추적 알고리즘, 실제 모션의 게임 물리 적용, 아이템 효과·우승팀 판정은 담당 모듈이 위 메서드를 호출해야 한다. API 브리지가 이를 임의로 성공 처리하지 않는다. 기존 키보드 프로토타입을 4인 AI 게임으로 바꾸는 작업은 이 Story의 범위가 아니다.

### 저장 실패와 개인 데이터

- 플레이 시작마다 eventId를 한 번 생성한다. 실패한 업적 저장은 같은 ID와 고정된 본문으로 재시도한다. 다시하기는 새 ID를 만든다.
- 미전송 요약은 메모리에 최대 20판까지 보관한다. 이전 판의 저장 실패가 새 판의 요약을 덮어쓰지 않는다. 20판이면 저장 후 다음 판을 시작한다.
- 앱 종료/로그아웃/계정 변경 시 미저장 요약을 삭제한다. 화면에서 저장 대기와 다시 저장 버튼을 제공한다. 영구 오프라인 업적 동기화 기능은 아니다.
- 사진은 결과 화면의 사진 저장 버튼을 눌렀을 때만 Windows 사진 폴더의 Noddsay 하위에 PNG로 기록한다. 다시하기/돌아가기/결과 씬 이탈/계정 변경 시 임시 바이트와 미리보기 텍스처를 해제한다. 사용자가 직접 저장한 파일은 유지한다.
- 업적 저장 응답의 해금 캐릭터를 계정 캐시에 반영한다. 다른 계정의 늦은 응답으로 캐시가 덮이지 않도록 인증 세션 경계를 확인한다.

### 실제 API 검증용 테스트

일반 `dotnet run`은 모의 HTTP로 4슬롯·잠금·카메라 게이트·요약·응답 유실·재시도·계정 전환을 검사한다.
`NODDSAY_LOCAL4_TEST_API_URL`이 있으면 별도 로컬 테스트 서버에서 회원가입부터 콘텐츠 조회·업적·해금·로그아웃까지 검사한다.
테스트 전용 DB에 `local4-api-test` 맵, `LOCAL4_TEST_ITEM` 아이템, `LOCAL4_TEST_CLEAR` 업적과 `local4-test-unlock` 해금 캐릭터가 필요하다. 운영 DB에는 테스트 자료를 넣지 않는다.
실제 카메라 4명 인식이나 실제 게임 플레이를 검증한 것으로 간주하지 않는다.
