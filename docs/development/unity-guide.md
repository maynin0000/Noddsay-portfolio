# noddsay Unity 개발 안내

이 문서에서는 Unity 프로젝트를 열고 맵을 편집한 뒤 Windows용 게임을 빌드하는 방법을 다룬다. 서버와 주고받는 데이터는 [Unity API 연동 안내](unity-api-guide.md)에서 확인할 수 있다.

## 개발 환경

- Unity Editor: **6000.6.7f1**. 팀원 모두 패치 버전까지 동일하게 사용한다.
- 렌더링: **URP / Universal 3D**.
- 게임 실행 플랫폼: **Windows 64비트 Standalone (`.exe`)**.
- 1차 입력: **카메라 한 대로 네 명의 동작을 인식**해 두 팀의 뗏목을 조작한다.
- 빌드 지원: **Windows Build Support (Mono)**. Windows용 Editor의 설치 모듈과 `WindowsStandaloneSupport` 지원 여부를 확인한다. 현재 초기 빌드는 Mono를 사용한다.
- Unity 프로젝트 루트는 저장소의 `unity/` 폴더다. 이 문서의 `Assets/`, `Packages/`, `ProjectSettings/`, `Builds/`는 모두 이 폴더 기준이다.
- 기획·구현 범위: [게임 설계 v1](../planning/game-design-v1.md), [클라이언트 구현 범위](../planning/client-scope.md)
- 초기화 작업: **S15P31A206-113**, `feature/S15P31A206-113-unity-init`.
- Windows 전환 작업: **S15P31A206-59**, `feature/S15P31A206-59-windows-build`.

## 프로젝트 열기

1. 저장소를 내려받고 `unity/ProjectSettings/ProjectVersion.txt`에서 Editor 버전을 확인한다. [브랜치 다운로드와 빠른 시작](../../README.md)
2. Unity Hub에서 `Add project from disk`로 **저장소 안의 `unity/` 폴더**를 선택한다. `Assets` 폴더를 선택하지 않는다.
3. **6000.6.7f1**로 연다. 첫 실행에는 패키지 설치와 에셋 임포트 시간이 필요하다.
4. `Assets/_Project/Scenes/Bootstrap.unity`를 열고 Play를 누른다.

`Bootstrap`이 공통 서비스를 준비하면 `Frontend`가 타이틀과 캐릭터·맵 선택 화면을 표시한다. 경기 준비 단계에서 선택한 맵 씬을 추가로 불러온다. 빌드에 등록된 맵은 `Stage01_River`, `Stage02_Desert`, `Stage03_Christmas`다. 새 맵의 서버 키와 표시 순서는 `Assets/_Project/Settings/Stages/`의 설정에서 관리한다. [화면 흐름](../../unity/Assets/_Project/Scripts/UI/Nodleihi/README.md) · [새 맵 등록 절차](unity-scene-workflow.md)

## 폴더별 책임

전체 흐름은 `Bootstrap`에서 Play한다. UI만 편집할 때는 `Frontend`를 연다.
등록된 맵 씬에서 기본 ▶ Play를 누르면 Editor가 공통 HUD와 오프라인 키보드 경기를
자동 준비한다. 이 빠른 진입은 제품의 인증·튜토리얼·인식 확인 흐름 검증을 대신하지 않는다. 자동 통합 검사는
`noddsay > Product > Run Frontend Flow Smoke (Bootstrap)`을 사용한다.
서버 없이 맵을 확인할 때는 등록된 맵 씬에서 Play를 눌러 키보드로 조작한다.
키 배치는 `Assets/_Project/Settings/MotionKeyboardBindings.asset`을 따른다.
예전 `StartScreen_River`·`02_Character`는 `Scenes/Sandbox/`로 이동했으며 제품 빌드에서 제외한다.

맵 실행·씬 이름과 저장 위치·Sandbox 정리·새 맵 등록의 팀 공통 기준은
[Unity 씬 구성·팀 개발 실행 규칙](unity-scene-workflow.md)에 정리한다.
수동 Playtest 메뉴도 유지하며 기본 Play와 같은 맵 진입점을 사용한다.

| 경로 | 저장할 내용 |
| --- | --- |
| `Assets/_Project/Scenes` | Bootstrap·Frontend·최종 Stage 씬. 개발·참조 씬은 하위 Sandbox에 보관 |
| `Assets/_Project/Scripts/Core` | 앱 시작, 화면 진행 단계, 공통 게임 규칙 |
| `Assets/_Project/Scripts/Gameplay` | 배 이동, 레이스, 체크포인트, 싱크 판정, 긴급 탈출 |
| `Assets/_Project/Scripts/Motion` | 같은 노트북의 카메라 인식 결과와 스트로크·제스처 데이터의 게임 입력 변환 |
| `Assets/_Project/Scripts/Networking` | 기록·로그·랭킹 API 연동. 방·입력 중계·기기 간 시각 동기화는 후속 범위 |
| `Assets/_Project/Scripts/UI` | 타이틀·방·대기실·준비·HUD·결과·랭킹 화면 |
| `Assets/_Project/Scripts/Characters` | 캐릭터 파츠·색상 조합과 노젓기 애니메이션 연결 |
| `Assets/_Project/Prefabs` | 여러 씬에서 재사용할 배·캐릭터·UI 오브젝트 묶음 |
| `Assets/_Project/Settings` | 게임 규칙 등 ScriptableObject 설정 데이터 |
| `Assets/_Project/Art` | 모델, 머티리얼, 텍스처, 애니메이션, VFX |
| `Assets/_Project/Audio` | 배경 음악과 효과음 |
| `Assets/_Project/Editor` | Unity Editor에서만 쓰는 초기화·빌드 도구 |
| `Assets/Settings` 등 템플릿 에셋 | URP가 생성한 렌더링 설정과 기본 입력 에셋 |
| `Packages` | 팀이 공유할 패키지 의존성과 잠금 파일 |
| `ProjectSettings` | Editor 버전, 렌더링·입력·빌드 등 프로젝트 공통 설정 |
| `../docs` | 기존 기획·협업 문서와 이 안내 |

C# 파일은 `Scripts`의 담당 영역에, 이미지·모델·음원은 각각 `Art`와 `Audio`에 둔다. 외부 에셋 패키지는 자체 폴더를 유지해 업데이트 시 프로젝트 코드와 섞이지 않게 한다.

## 핵심 파일 사용법

게임 규칙·화면 순서·1차/2차 범위는 [게임 설계 v1](../planning/game-design-v1.md)에서 관리한다. 구현할 항목은 [클라이언트 구현 범위](../planning/client-scope.md)를 따른다.

아래 경로는 `Assets/_Project/` 기준이다.

| 파일 | 역할과 사용 방법 |
| --- | --- |
| `Scenes/Bootstrap.unity` | Build Settings의 첫 씬. `GameSystems`의 `AppBootstrap`이 API 주소(`Resources/noddsay-api.json`)로 `AppSession`을 설정하고 `Frontend`를 추가 로드한다. 카메라·EventSystem은 Frontend가 소유한다. |
| `Scenes/Frontend.unity`, `Scenes/Stage01_River.unity` | 제품 화면 씬과 강 경기 씬. 경기 씬은 `Race | stage root`(`RaceStageRoot`·`RaceSession`)로 뗏목·카메라·입력 rig를 명시적으로 노출하고 `RiverStage`가 그 루트에만 연결한다. |
| `Settings/Stages/` | `StageDefinition`(씬 이름·서버 sceneKey·표시 이름)과 `StageCatalog`(맵 선택 순서). 새 맵은 여기에 데이터로 추가한다. |
| `Scripts/Core/GamePhase.cs` | 타이틀부터 랭킹까지 단계 이름을 정의한다. 게임 진행 컨트롤러를 구현할 때 참조하는 enum이며, 실제 전환 조건은 후속 구현에서 연결한다. 기존 `CreateRoom`·`Lobby`는 후속 연결안을 위한 값으로 남아 있으며 1차에서 실행할 방·대기실 기능이 구현된 것은 아니다. 팀명 입력 단계 등 실제 1차 흐름에 맞게 구현 시 조정한다. |
| `Scripts/Core/GameRules.cs` | 인원과 준비·보정·튜토리얼·긴급 탈출 시간의 데이터 구조와 기본값을 정의한다. 설정 항목을 추가할 때 수정한다. |
| `Settings/GameRules.asset` | Inspector에서 규칙 값을 조정하는 설정 데이터다. 팀과 공유할 값 변경은 `.asset` 파일을 함께 커밋한다. |
| `Scripts/Motion/StrokeEvent.cs` | 1차 로컬 입력 DTO. playerSlot·direction·intensity01·confidence01·capturedAtMs·sequence를 제공한다. 카메라 인식·슬롯 배정과 게임 적용 콜백은 별도 구현한다. |
| `Scripts/Motion/VisionInputRouter.cs` 등 | Unity 내부 IMotionSource C# 이벤트 수신·가짜 입력·1P~4P 배정과 팀 보트 연결(`Gameplay/VisionTeamBoatDriver.cs`), 팀 카메라 HUD(`UI/VisionInputHud.cs`). 사용법은 [비전 입력 기반 보트 조작 연동](vision-boat-control.md). |
| `Scripts/Networking/` | HTTP·인증 세션·기능별 API 및 GameSessionClient. [연동 안내](unity-api-guide.md)에 호출 순서와 로그 수집 예시가 있다. |
| `Editor/ProjectSetup.cs` | `noddsay` 메뉴로 초기 폴더·설정·시작 씬 구성과 Windows 64비트 빌드를 실행하는 Editor 전용 도구다. |

현재 기본값은 2인 1팀이다. 팀 수를 바꾸는 것만으로 대전 기능이 완성되지는 않으며 매칭·동기화·승패 판정 등의 구현이 필요하다. 긴급 탈출 쿨타임 15초는 초기 설정용 임시 값이므로 최종 값은 기획에서 정하고 함께 반영한다.

## 1차 노트북·서버·Unity 경계

- 카메라·인식 모듈: 노트북 카메라 접근·미리보기, 2인 포즈 추정·자리 배정, 인식 점검·체격 보정, 스트로크·제스처 추출.
- Unity Windows Player: 같은 노트북에서 생성한 이벤트를 배 이동·화면·HUD·애니메이션에 반영한다. 실시간 모션 입력의 서버 중계는 1차 필수가 아니다.
- 서버: 게임 로그 수집, 기록 검증·등록, 랭킹. 로컬 게임의 모든 상태를 매 프레임 서버와 동기화하는 구조를 전제하지 않는다.
- **모션 영상은 노트북 밖으로 전송하지 않는다.** 기록 검증에 필요한 이벤트·통계의 전송 범위는 API에서 정한다. 셀카 기반 캐릭터는 별도 기능으로 동의·전송 범위를 설계한다.
- 후속 휴대폰 확장: QR·코드 접속, 1인 1폰 인식, 서버 입력 중계와 기기 간 시각 동기화를 별도로 구현한다.

### 인식 연동에서 먼저 검증할 내용

카메라·2인 포즈 추정은 아직 구현되지 않았다. Windows Player에서 사용할 수 있는 Unity용 인식 라이브러리 또는 같은 노트북의 로컬 인식 프로세스 연동을 기술 검증 후 선택한다. 라이브러리의 Unity 6.6·Windows x64 호환성, 모델·네이티브 의존성과 배포 조건을 확인한다. 기존 Web용 MediaPipe JavaScript와 브라우저–Unity 브리지는 현재 실행 파일의 확정 연동 방식으로 사용하지 않는다.

- 같은 카메라의 두 사람을 1P/2P에 배정하고 가림·인식 복구 시 자리가 바뀌지 않는지 확인한다. 화면 미러링과 실제 좌우 노 배정을 구분한다.
- 박자는 같은 프레임·공통 단조 증가 시각 기준으로 계산한다. 로컬 프로세스를 나누면 `capturedAtMs`의 공통 시각 기준을 합의한다. 게임에 적용한 이벤트를 `RaceLogBuffer`에 기록하며 서버에는 판별 elapsedMs와 합쳐진 sequence를 보낸다. 기존 serverTimeMs·팀/휴대폰 필드는 제거했다.
- 지원 노트북에서 2인 추정과 Unity 렌더링을 함께 실행해 프레임과 입력 지연을 측정한다.
- Windows 카메라 접근 설정·장치 사용 불가·인식 복구를 확인한다. Editor Play에 이어 실제 Windows 빌드에서도 인식과 성능을 검증한다.
- 별도 인식 실행 파일·모델·DLL이 필요하면 게임과 함께 제공하는 방법을 정한다. 개발 PC에만 설치된 도구에 의존하지 않도록 배포 대상 PC에서 확인한다.

## 실행과 Windows 빌드

게임 로직의 일상 개발은 Unity의 Play로 확인한다. 1차 배포는 Windows 64비트 실행 파일이며, 빌드 결과 생성과 다운로드용 패키지 배포는 별도 단계다.

| Unity 메뉴 | 사용 시점 |
| --- | --- |
| `noddsay > Initialize Project` | 누락된 초기 폴더·규칙 에셋·시작 씬을 생성하고 Windows용 공통 Player 설정을 적용한다. 기존 씬 내용과 규칙 에셋 값은 유지한다. |
| `noddsay > Switch To Windows` | 현재 Editor의 빌드 대상을 Windows 64비트로 전환하고 공통 Player 설정을 적용한다. |
| `noddsay > Build Windows` | `Builds/Windows/noddsay.exe`와 필요한 데이터·런타임 파일을 생성한다. 결과물은 Git에서 제외한다. |

빌드는 `Switch To Windows`로 대상을 맞춘 뒤 `Build Windows`로 실행한다. 메뉴에서 플랫폼을 전환하면 임포트·컴파일이 끝난 뒤 빌드한다. Unity 기본 창에서는 `File > Build Profiles`에서 `Windows`, 아키텍처 `Intel 64-bit / x86_64`를 선택한다. 표시 문구는 Editor UI에 따라 다를 수 있다.

공통 Player 설정은 **1280×720, 크기 조절 가능한 창 모드, Standalone Mono**다. `Initialize Project`·`Switch To Windows`·`Build Windows`에서 이 값을 적용한다. 현재 Windows용 Mono 빌드는 IL2CPP용 Visual Studio C++ 도구를 요구하지 않는다. IL2CPP로 변경할 때는 별도 이슈에서 모듈·도구 체인과 플러그인 호환성을 검증한다.

### 팀원이 pull한 뒤 적용되는 범위

- 공유되는 항목: Windows용 Player 설정, 빌드 스크립트, 시작 씬, 패키지와 Editor 자동 전환 코드다. MR 병합 후 `develop`을 pull하고 Unity를 열면 임포트·컴파일 완료 뒤 Windows 64비트를 자동 선택한다. 이미 열려 있던 Editor도 변경된 스크립트가 로드되면 적용한다.
- 활성 플랫폼은 원래 PC별 `Library/EditorUserBuildSettings.asset`에 저장된다. 이 파일이나 `UserSettings`를 Git에 추가하지 않고, 공유 Editor 코드가 각 PC에서 기본 타깃을 적용한다. 일반 Editor에서만 자동 전환하며 배치 빌드는 `-buildTarget Win64`를 명시한다.
- Hub의 플랫폼 드롭다운도 해당 PC의 로컬 상태다. **Git pull만으로 닫혀 있는 프로젝트의 Hub 표시까지 즉시 바뀌지는 않는다.** 프로젝트를 한 번 열어 자동 전환이 끝난 뒤 Hub 목록을 새로고침하거나 Hub를 다시 열어 표시를 확인한다. 처음 열 때부터 Windows로 시작하려면 Hub 드롭다운에서 `Windows 64-bit`를 선택한다.
- Windows 빌드 지원이 없거나 전환이 실패하면 Console에 안내하고 같은 Editor 세션에서 자동 재시도를 반복하지 않는다. 필요한 지원을 설치한 뒤 `noddsay > Switch To Windows`를 실행한다.
- Unity가 직렬화한 `ProjectSettings`에 다른 플랫폼 항목이 남아 있어도 해당 플랫폼으로 배포한다는 뜻은 아니다.

명령줄에서는 프로젝트를 연 Editor를 닫고 해당 버전의 Unity.exe에 다음 인자를 사용한다.

```text
-batchmode -quit -projectPath "<저장소 절대 경로>/unity" -buildTarget Win64 -executeMethod Noddsay.Editor.ProjectSetup.BuildWindows -logFile <로그 절대 경로>
```

### 실행과 배포

1. 빌드 후 `Builds/Windows/noddsay.exe`를 실행한다. Bootstrap → Frontend → Stage01_River 순서로 이어지며, 릴리스 빌드는 카메라 입력(`CameraMotionSource`)만 사용하고 키보드 FakeMotionSource는 에디터·개발 빌드에서만 켤 수 있다.
2. 배포할 때는 `.exe` 하나만 전달하지 않고 `noddsay_Data`, `UnityPlayer.dll`, `MonoBleedingEdge` 등 생성된 필수 파일을 포함한 **Windows 빌드 폴더**를 ZIP 등으로 묶는다. 이름에 `BackUpThisFolder_ButDontShipItWithYourGame`이 붙은 디버그 백업 폴더는 배포에서 제외한다.
3. 다른 Windows 64비트 PC에서 압축을 풀고 실행을 확인한다. 실제 게임에는 기록·랭킹 API 주소와 필요한 인식 모델·라이브러리 배포도 포함한다.
4. 기존 로컬 `Builds/Web` 결과물은 현재 배포 대상이 아니다. 빌드 결과와 캐시는 Git에 추가하지 않는다.

Windows 전환 작업에서 기존 WebGL Editor의 자동 Windows 전환, Hub의 `Windows 64-bit` 표시, x64 실행 파일 생성과 초기 씬 실행을 확인했다. 실제 2인 카메라 인식·게임 기능과 다른 팀원 PC에서의 실행은 후속 검증 대상이다.

기술 참고: [Editor 로컬 빌드 설정과 버전 관리](https://docs.unity3d.com/6000.6/Documentation/ScriptReference/EditorUserBuildSettings.html), [Windows 빌드 설정 및 결과 파일](https://docs.unity3d.com/6000.6/Documentation/Manual/WindowsStandaloneBinaries.html), [Windows 64비트 빌드 대상](https://docs.unity3d.com/6000.6/Documentation/ScriptReference/BuildTarget.StandaloneWindows64.html).

## Git 협업

브랜치·커밋·MR 규칙은 [Git 협업 컨벤션](../convention/git-convention.md), 이슈 운영은 [Jira 협업 컨벤션](../convention/jira-convention.md)을 따른다.

- 최신 `develop`에서 Jira Story 번호가 포함된 `feature/*` 브랜치를 만든다.
- `Assets`와 **모든 `.meta` 파일**, `Packages`, `ProjectSettings`를 함께 공유한다.
- `Library`, `Temp`, `Logs`, `UserSettings`, 빌드 결과는 공유하지 않는다.
- 에셋 이동·이름 변경은 Unity의 Project 창에서 한다. 파일 탐색기로 이동하면 해당 `.meta`도 함께 이동해야 한다.
- 같은 씬·프리팹을 동시에 편집하면 충돌하기 쉬우므로 담당 범위를 정하고 UI는 프리팹으로 나눠 작업한다.
- 커밋·푸시 후 `develop` 대상으로 MR을 만들고 팀원 리뷰 후 병합한다.
- 팀원은 초기화 MR이 합쳐진 뒤 `develop`을 받고 같은 Editor로 연다. 각자 새 Unity 프로젝트를 만들지 않는다.

빈 에셋 폴더도 Unity가 만든 폴더 `.meta`를 공유한다. Unity가 clone 후 폴더를 복원할 수 있다.
