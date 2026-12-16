# 새 UI Flow의 기존 API 연결

- Jira: [S15P31A206-197](https://ssafy.atlassian.net/browse/S15P31A206-197)
- 기준 develop: 최초 `92ec00e`, 리뷰 수정 시 `b2894f2` 병합 (2026-11-03 fetch)
- 브랜치: `feature/S15P31A206-197-fe-uiflow-api`
- 대상: `Sandbox_UIFlow.unity`와 `Scripts/UI/Flow`. 이전 Entry/Character 화면의 Story132·133과 구분한다.

## 연결한 동작

| 화면/동작 | 기존 API | 동작과 실패 처리 |
|---|---|---|
| 자체 회원가입 | `POST /auth/register`, `/auth/login` | 신규 가입은 [이메일 인증](signup-email-verification.md)의 signupToken이 필수. 기존 Unity 가입 폼은 증표를 보내지 않아 422가 되므로 클라이언트 연동 전까지 웹에서 가입한다. 기존 계정 로그인은 유지 |
| 이메일 로그인/자동 복구 | `POST /auth/login`, `/auth/refresh` | 공통 세션. 로그인 유지 시 Windows DPAPI, 해제 시 메모리만 사용 |
| Google | `POST /auth/google/start`, `/exchange`, `/register`, `/link` | loopback/PKCE 재사용. 첫 가입은 표시 이름과 동의만, 기존 계정 연결은 이메일 로그인 후 비밀번호 재확인 |
| 로그아웃 | `POST /auth/logout` | 토큰·선택·해금 캐시·사진·미전송 요약 정리. 서버 실패 시에도 로컬 세션 정리 |
| 캐릭터 선택 | `GET /characters`, `/maps`, `/items`, `/motions`, `/users/me/achievements` | 콘텐츠 함께 조회. 오류 시 재조회. 잠김·비활성·로컬 에셋 없는 캐릭터 선택 불가 |
| 맵 선택/준비 | `GET /maps/{mapId}` | 실제 ID 사용. 준비 직전에 현재 버전/체크포인트 조회. 맵 없음은 시작 불가 |
| 결과/업적 | `PUT /users/me/progress-events/{eventId}` | 실제 경기 요약 저장. 실패는 같은 ID와 본문으로 재시도. 응답의 업적·해금 반영 |
| 카메라/사진/승패/다시하기 | HTTP 없음 | 로컬 동작. 사진은 결과 화면에서 명시적으로 저장할 때만 파일 생성 |

경로는 `/api/v1` 기준이다. 지원하지 않는 카카오·싸피·랭킹·아이디 찾기 버튼은 숨겼다. 비밀번호 초기화/계정 삭제 API는 이 작업에서 추가하지 않는다.

비밀번호는 Unicode 코드 포인트 12~128자이며 문자 조합을 강제하거나 공백을 제거하지 않는다. 표시 이름은 trim/NFC 정규화 후 2~40자, 제어·포맷 문자를 금지한다. 클라이언트 검증은 입력 안내이며 최종 판단은 서버가 한다.

화면 이탈 시 요청을 취소한다. 취소된 로그인/복구 응답이 세션을 뒤늦게 만들지 않도록 인증 계층에서도 확인한다. 가입이 서버에서 이미 처리된 뒤 사용자가 화면을 닫은 경우 계정은 만들어질 수 있으므로 이메일 로그인으로 이어가면 된다.

## 캐릭터와 맵

현재 여섯 그림은 `characterAssetKeys`의 `wing_band`, `ribbon`, `rope_knot`, `shell_band`, `wave_band`, `sun_medallion`으로 서버 정의와 연결한다. API 응답 순서나 표시 이름을 ID로 사용하지 않는다. 로컬 그림이 추가되면 배열과 카드도 함께 추가해야 한다.

한 계정의 해금 캐릭터를 네 플레이어가 공유한다. 네 슬롯은 서로 다른 캐릭터를 고르는 기존 선택창 정책을 유지한다. 맵 카드를 누르면 서버 목록을 순환하며 기존 강 썸네일을 공통으로 사용한다. 맵별 전용 썸네일은 후속 UI 작업이다. 최고 기록과 하드코딩된 사막 선택은 제거했다.

## 게임/AI 연결 계약

다음 호출은 모두 Unity 메인 스레드에서 한다. UI는 물리·모션·아이템 효과나 승패를 대신 판정하지 않는다.

```csharp
// 씬의 UIFlowController 인스턴스. 실제 게임은 simulateGameplay=false.
flow.GameStartRequested += (map, characterIds) => {
    // map.sceneKey/mapVersion/rulesVersion/checkpoints와 4개 characterIds로 게임 준비.
    // flow.Content.Items / Motions에서 서버 정의를 참조할 수 있다.
};
flow.GameStopped += StopGameplay; // 로그아웃·결과·화면 파괴 시 정리

// 확인 중 주기적으로 보고. 마지막 보고가 2초보다 오래되면 준비 실패.
flow.SetTrackingStatus(cameraConnected, assignedPlayers); // 정확히 4명
flow.Get<MotionCheckScreen>().MarkCircleDone(playerIndex); // 슬롯별 준비 동작 성공

// 실제 아이템 적용/파훼 성공 시 한 번씩. 표시용 클릭과 구분한다.
flow.ReportItem(itemId);
flow.ReportItem(itemId, counter: true);
flow.Get<RaceScreen>().SetGameState(team, progress, speed, elapsed, combo, boosting);
flow.ReportPhoto(pngBytes); // 최초 PNG 1장, 10 MiB 이하, 가로/세로 4096 이하
flow.ReportGameFinished(completed, winnerTeam, finishTimes, syncRates);
// winnerTeam: 0/1, 배열: 팀별 2개. 미완주 시간 -1, syncRates: 0~1.
```

API 준비와 카메라 확인 후 `BeginRound()`가 실행된다. 시작 이벤트 구독자가 없거나 추적 상태가 유효하지 않으면 실제 경기를 시작하지 않는다. 시작 처리 예외는 업적 없이 카메라 확인으로 복귀한다.

`simulateGameplay=true`의 키보드/SOS/자동 진행은 UI 검증용이다. `LocalGameClient`에서도 모의 경기의 요약 생성을 차단한다. 기본 씬은 `useServerAuth=false`로 HTTP 없는 모의 인증·모의 경기를 사용한다. 서버 연동 검사 시에만 `useServerAuth=true`와 검증용 API 주소를 명시한다. 기본 주소는 `http://localhost:8080/api/v1`이며 테스트 서버 배포 확인 후 `/dev/api/v1`로 바꿀 수 있다. 운영으로 자동 fallback하지 않는다. 씬 생성기에도 같은 기본값을 적용했다.

실제 게임의 아이템 슬롯 표시와 조작, 3D 씬 로딩/AI 출력 연결은 담당 모듈이 이 계약에 맞춰 이어 붙여야 한다. 이 Story는 해당 모듈을 구현하거나 4인 인식이 완료됐다고 간주하지 않는다.

## 결과 수명과 저장

- 시작 시 eventId를 생성하고 실제 완료 콜백은 Playing 상태에서 한 번만 수락한다.
- 다음 판을 시작해도 이전 미전송 요약이 유지된다. 최대 20판이며 앱 종료/로그아웃 시 삭제된다.
- 결과 상단에 저장 상태와 재시도 버튼을 제공한다. 이번 판 응답만 이번 결과로 표시한다.
- 409 CONTENT_VERSION_MISMATCH/IDEMPOTENCY_CONFLICT, 422 MAP_NOT_AVAILABLE/ITEM_NOT_AVAILABLE/VALIDATION_FAILED는 해당 판을 큐에서 제외하고 뒤 판을 계속 저장한다. 실패 코드가 없는 응답이나 알 수 없는 409/422는 임의로 버리지 않는다.
- 이번 판의 저장 불가 상태는 빈 큐 재시도로 지워지지 않는다. 성공 receipt가 있어야 저장 완료로 표시한다. 네트워크/429/5xx는 동일 ID·본문 재시도, 취소는 보존, 인증 실패는 기존 세션 정책을 따른다.
- 카메라 확인에서 뒤로가면 카운트다운과 추적 상태를 정리하고 LocalGameClient를 Selection으로 되돌린 뒤 맵 선택으로 이동한다. 캐릭터 선택·기존 미저장 큐는 유지한다.
- 다시하기는 맵 버전/캐릭터를 유지한 채 카메라 확인으로 이동하고 다음 시작 때 새 eventId를 만든다.
- 선택으로는 유효한 선택을 유지하면서 콘텐츠를 재조회한다.
- 사진은 서버에 전송하지 않는다. 결과 이탈/재시작/로그아웃/파괴 시 텍스처를 해제한다. 직접 저장한 PNG는 유지한다.

## 검증

2026-11-02, Windows:

- `dotnet run --project unity/tests/UnityApi/UnityApi.Tests.csproj --no-restore`: **70 checks PASS**. 기존 인증/Google/DPAPI 검증 포함. 입력 경계, 늦은 로그인 취소, 최신 맵 스냅샷, 모의 경기 미전송, 실패한 시작 복귀 추가.
- Unity **6000.6.5f1** 격리 프로젝트에서 전체 런타임/UI Flow Editor 스크립트 컴파일 통과. 저장소 요구 버전은 **6000.6.7f1**이며 원본 설정은 바꾸지 않았다.
- `unity/tests/UnityUiFlow/UiFlowSmoke.cs`: 실제 씬/프리팹을 복사하여 Play Mode + 루프백 HTTP fixture로 **24 checks PASS**. 가입→로그인, 콘텐츠 오류 재조회, 잠금, API 순서 독립 매핑, 빈 맵, 최신 상세, 추적 게이트, 아이템/결과, 503 후 동일 본문 재전송, 해금, 사진 해제, 모의 경기 미저장, 선택 유지, 로그아웃, 늦은 응답을 검사한다.
- fixture는 실제 Spring 서버·Google 운영 OAuth·카메라·게임 플레이를 대신 검증하지 않는다. 격리 실행의 Unity Editor 검색 인덱스 내부 `SearchDatabase` 예외는 런타임 검증과 구분한다.

## 남은 통합 작업

> 2026-11-03 (S15P31A206-195): 제품 진입 경로는 `Bootstrap → Frontend → Stage01_River`로 확정했다. 이 문서의 UIFlow 샌드박스는 회귀 검증용으로 보존하며, 계정·콘텐츠·한 판 상태는 `MatchService`로 분리해 Frontend와 공유한다. 세부는 [Frontend 안내](../../unity/Assets/_Project/Scripts/UI/Nodleihi/README.md).

### 2026-11-03 develop 점검 및 리뷰 수정 검증

- 원격 develop `b2894f2`와 이 브랜치의 Backend 차이는 없다. 기존 API 17개를 제공한다. 새 UI의 인증 어댑터 일부는 develop에 있지만 캐릭터/맵/업적 전체 연결과 이번 리뷰 수정은 MR !65 병합 전이다.
- develop 기본 빌드 씬은 StartScreen_River → 02_Character → Bootstrap이며 Sandbox_UIFlow는 빌드 목록에 없다. 새 UI 검사는 Unity Editor에서 Sandbox_UIFlow를 직접 열어 수행한다.
- 웹 프론트 애플리케이션과 웹→Unity 실행 수신 코드는 확인되지 않았다. 웹 세션 MR !67, 인증 전달 MR !68도 이 develop에 포함되지 않았다. 웹사이트 로그인 후 게임 시작의 완성 여부와 Unity의 기존 Bearer API 연동을 구분한다.
- 신규 C# 회귀 검사 포함 **106 checks PASS**: 영구 오류 5종, 후속 판 저장, 20개 큐 해소, 429/5xx/알 수 없는 409·422, 네트워크·취소·계정 변경, 동일 ID·본문 재전송.
- 실제 Spring Boot 4.1.2 + 별도 PostgreSQL 16.14(V1~V16) + C# 클라이언트 HTTP 연동 **PASS**: 가입·로그인·맵/캐릭터/아이템/모션/업적 조회·완주 요약·해금·로그아웃. 테스트 전용 DB/loopback만 사용했으며 운영에 계정을 만들지 않았다.
- Unity 6000.6.5f1 격리 프로젝트에서 프리팹 연결·스크립트 컴파일 및 **오프라인 Play Mode 12 checks PASS**: 오류 문구·실제 뒤로가기 버튼 연결·맵 복귀·카운트다운 취소·API 미초기화. `-nographics -disablePackageManager` 사용. 시각적 배치와 실제 카메라 검증은 별도다.
- 이번 변경의 전체 UI+HTTP fixture 검사는 Unity Mono HttpListener의 SocketException(10014)으로 중단됐다. 추가한 영구 실패 결과 표시 시나리오를 포함해 재실행이 필요하다. 이전 2026-11-02의 24개 통과를 이번 변경의 통과로 승계하지 않는다. 별도 Unity→로컬 백엔드 테스트 실행은 자동 승인 검토가 차단하여 수행하지 않았다.
- 기본 Unity 실행의 BuildReportRestService/Mono 소켓 초기화 충돌과 Editor SearchDatabase 예외도 관찰했다. 후자는 오프라인 Play Mode 통과와 별도로 기록한다. 요구 버전 6000.6.7f1 전체 빌드는 미검증이다.
- 주소 통합 후속 Story: S15P31A206-202. 출시/개발 기본값·-apiUrl 우선순위·환경별 토큰 저장소를 통합한다.

1. 게임/AI 담당자가 실제 4인 추적·물리·아이템·결과 모듈을 연결하고 `simulateGameplay=false`로 통합 실행한다.
2. 운영 맵·아이템·모션·업적 정의 등록(Story139 등), Google 운영 설정/동의 화면 검증(Story126)을 완료한다.
3. **6000.6.7f1** 전체 빌드와 실제 웹캠/TV에서 입력·글자·해상도·4인 플레이를 확인한다. 새 UI Flow를 배포 진입 씬으로 넣는 작업은 빌드 담당자와 통합한다.

## 앱 다운로드 현재 범위

`GET /client-releases/latest`, Unity `ReleaseApi.LatestAsync`와 다운로드된 파일의 SHA256/크기 검증은 기존 코드에 있다. Nginx `/download/` 호스팅 경로도 운영 문서에 있다. **정식 Windows 파일 게시 + 버전 DB 등록 + 사용자 다운로드 진입 화면**이 완성됐다는 뜻은 아니다. Story125에서 실제 빌드 공개/메타데이터/다운로드를 끝까지 확인해야 한다. 이번 작업에는 설치 프로그램이나 자동 업데이트를 추가하지 않았다.

## 화면 자료

격리 HTTP fixture 계정으로 실제 프리팹의 Canvas를 렌더링했다. 실제 카메라 사진은 포함하지 않는다. 공통 IMGUI 계정 바/저장 상태는 이 Canvas 렌더에 포함되지 않는다.

![이메일 회원가입](evidence/uiflow197/signup.png)

![캐릭터 선택과 잠금](evidence/uiflow197/characters.png)

Play Mode 재현 방법은 [검증 가이드](../../unity/tests/UnityUiFlow/README.md)를 따른다.
