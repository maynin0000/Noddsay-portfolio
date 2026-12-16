# Unity 씬 구성과 팀 개발 실행 규칙

공유 기준: 2026-11-04, S15P31A206-195 통합 작업.

로그인 제거 반영: 제품은 계정 없이 시작하며 타이틀의 게임 시작을 누르면 캐릭터 선택으로 바로 이동한다.
인증·회원가입·로그아웃 UI는 제품 흐름에서 사용하지 않는다. 입력 모드와 씬 관리 규칙은 그대로 유지한다.
팀원은 맵·HUD·입력·화면 흐름을 수정하기 전에 이 문서의 실행 구분과 씬 저장 규칙을 확인한다.
설치와 빌드는 [Unity 개발 안내](unity-guide.md), 상세 화면 구현은
[Frontend 안내](../../unity/Assets/_Project/Scripts/UI/Nodleihi/README.md)를 참고한다.

## 무엇을 확인할 때 어디서 실행하나

| 목적 | 열 씬 / 실행 방법 | 동작 |
| --- | --- | --- |
| 맵과 공통 HUD를 직접 플레이 | 등록된 맵 씬을 열고 기본 ▶ Play | Editor에서 공통 서비스·Frontend·해당 맵을 준비하고 오프라인 키보드 경기로 바로 진입 |
| 전체 사용자 흐름 | `Scenes/Bootstrap.unity`에서 기본 ▶ Play | 타이틀 → 캐릭터·맵 선택 (로그인 없음) → 튜토리얼·인식 확인 → 경기 → 결과 |
| UI 페이지 편집·확인 | `Scenes/Frontend.unity`에서 Play | 기존 UI 흐름을 실행. 특정 맵으로 자동 직행하지 않음 |
| 특정 기능의 독립 검사 | 카탈로그에 등록되지 않은 `Scenes/Sandbox/`의 해당 씬에서 Play | 해당 씬의 기존 검사 방식으로 실행 |
| 최종 맵의 HUD 없는 단독 검사 | `noddsay > Playtest > Play Current Scene Standalone` | 현재 씬 그대로 실행. 기존 물리·동굴·부스터 검사 메뉴도 이 단독 실행 경로를 사용 |
| 자동 통합 회귀 검사 | `noddsay > Product > Run Frontend Flow Smoke (Bootstrap)` | 키보드 가짜 입력으로 3회 경기·재시작·결과·자원 정리 등을 검사 |

표의 `Scenes`는 `Assets/_Project/Scenes` 기준이다.
자동 회귀 검사와 사람이 직접 플레이하는 개발 실행은 목적이 다르다.
실제 카메라 인식이나 Windows 플레이어를 검증한 것으로 가짜 입력 검사 결과를 사용하지 않는다.

새 Editor 검사 도구가 등록된 맵을 **단독으로** Play해야 한다면
`Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode()`를 사용한다.
이 호출은 다음 Play 한 번만 자동 HUD 진입을 건너뛴다. 검사 종료 후 사용자의 다음 기본 Play에는
다시 공통 HUD가 적용된다. Bootstrap 전체 흐름을 검사하는 도구는 일반 Play를 사용한다.

## 맵을 작업하면서 기본 Play 사용하기

1. 예를 들어 `Assets/_Project/Scenes/Stage01_River.unity`를 열고 수정 내용을 저장한다.
2. 여러 씬을 함께 열었다면 테스트할 맵을 **활성 씬**으로 지정한다. Hierarchy에서 활성 씬은 굵게 표시된다.
3. Unity의 기본 ▶ Play를 누른다. 별도의 테스트 메뉴를 먼저 누를 필요가 없다.
4. 맵 로딩이 끝나면 두 팀 경기 화면과 Frontend의 공통 HUD가 표시된다. Game 창을 클릭하고 조작한다.
5. Play를 종료하면 편집하던 씬 구성과 이전 Play 시작 씬 설정으로 복귀한다.

이 실행은 캐릭터 정의에서 탑승 가능한 네 캐릭터를 선택하고, 기존 경기 준비·시작 함수를 사용한다.
보트 물리·장애물·아이템 획득·수면 부스터·타이머·결과는 실제 게임 모듈이며 HUD도 그 상태를 읽는다.
튜토리얼·실카메라 준비 과정을 생략하고 `FakeMotionSource`로 입력한다. 업적은 전송하지 않는다.
수동 메뉴 `noddsay > Playtest > Play Current Stage + HUD (Keyboard)`도 같은 진입점을 사용한다.

자동 진입의 적용 범위:

- Editor 코드만 기본 Play 전환을 감지한다. Windows 플레이어에는 이 진입점이 포함되지 않는다.
- 활성 씬 경로와 `StageCatalog`에 등록된 `StageDefinition.scenePath`를 대조한다.
  `Stage01` 같은 이름, 번호, 첫 번째 맵, 개인 PC 경로로 분기하지 않는다.
- 임시 Play 시작 씬은 Build Settings의 첫 활성 씬에서 읽는다. 첫 활성 씬은 항상 `Bootstrap`으로 유지한다.
- `Bootstrap`에서 시작할 때는 자동 경기 진입을 적용하지 않는다.
- 카탈로그에 등록되지 않은 UI·Sandbox 씬은 기존 단독 Play 동작을 유지한다.
- 같은 씬을 가리키는 서로 다른 맵 정의가 중복 등록되면 임의로 하나를 고르지 않고 오류를 알린다.
- 테스트를 위해 씬·UI 프리팹의 인증 설정이나 입력 기본값을 저장해서 변경하지 않는다.

임시 진입 씬 설정에는 Unity의
[EditorSceneManager.playModeStartScene](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/SceneManagement.EditorSceneManager-playModeStartScene.html)을 사용한다.
Play 종료 시 원래 설정을 복구한다.

### 개발용 키보드 입력

실제 키 설정의 원본은 `Assets/_Project/Settings/MotionKeyboardBindings.asset`이다.
키를 바꾸면 이 에셋을 수정하고 입력 안내도 함께 확인한다. 코드에 별도 키 배열을 복제하지 않는다.

| 자리 | 팀 / 노 | 전진 | 후진 | 유지 전진 토글 | 인식 소실/복구 토글 | 요청 동작 |
| --- | --- | --- | --- | --- | --- | --- |
| 1P | 1팀 / 왼쪽 | 1 | Q | A | Z | H |
| 2P | 1팀 / 오른쪽 | 2 | W | S | X | J |
| 3P | 2팀 / 왼쪽 | 3 | E | D | C | K |
| 4P | 2팀 / 오른쪽 | 4 | R | F | V | L |

유지 전진은 한 번 눌러 켜고 다시 눌러 끈다. H/J/K/L은 게임이 요청한 동작에만 응답한다.
예를 들어 통나무 구간에서는 같은 팀 두 사람이 각각 숙이기 요청에 응답해야 한다.
인식 소실을 복구한 뒤에는 이전 유지 입력이 자동 재개되지 않으므로 새 입력을 넣는다.

## 최종 씬의 책임

| 씬 | 책임 | 넣지 않을 내용 |
| --- | --- | --- |
| `Bootstrap` | 최초 진입, 공통 콘텐츠·경기 세션 설정, Frontend 로딩 | 맵 지형, 팀별 보트, 중복 메뉴 Canvas |
| `Frontend` | 타이틀·선택·튜토리얼·인식 확인·공통 경기 HUD·결과·설정 | 별도 보트 물리, UI 자체의 임시 아이템 효과·승패 판정 |
| `StageNN_Name` | 해당 맵의 지형·조명·장애물·보트·경기 카메라·입력 rig·경기 상태 | 맵별로 복사한 공통 HUD, 중복 EventSystem·계정 세션 |

경기 씬은 `RaceStageRoot`를 루트 오브젝트에 두고 `RaceSession`, 두 팀 보트·추적 카메라,
입력 라우터·드라이버 등을 명시적으로 참조한다. `RiverStage` 로더가 이 context에 연결한다.
보트·카메라를 이름이나 검색 순서로 찾거나, 실행할 때 기존 두 팀 구성 위에 다시 복제하지 않는다.
전체 실행에서 활성 AudioListener는 하나, EventSystem은 하나다. 경기 카메라는 두 팀으로 나뉜다.
캐릭터 미리보기·우승 연출의 RenderTexture 카메라는 해당 컴포넌트가 따로 관리한다.

입력 경로는 `IMotionSource → VisionInputRouter → VisionTeamBoatDriver → KeyboardRowingBoat`를 공유한다.
실카메라 모드에서는 `CameraMotionSource` 하나가 웹캠을 소유하고 UI는 같은 미리보기 텍스처를 사용한다.
HUD를 위해 별도 웹캠을 열거나 두 번째 입력 처리 경로를 만들지 않는다.

경기 시작 직후 순위와 아이템 슬롯은 기본적으로 숨긴다. 어느 팀이든 첫 스트로크가 보트에
실제로 적용되면 양쪽 HUD를 함께 표시하며, 다시하기에서 초기화한다. 이 표시 정책은
`NodleihiUIRoot.prefab`의 `NodleihiFlow > Reveal Hud After First Stroke`로 조절한다.
순위 글꼴·2위 숫자 비율·반짝임은 `Settings/UI/RaceRank.asset`, 외곽선·입체감은 전용
`Art/UI/Nodleihi/Fonts/RaceRank.mat`를 편집한다. 맵별 HUD를 만들지 않는다.

## Scene 폴더 저장·이름 규격

```text
Assets/_Project/Scenes/
  Bootstrap.unity
  Frontend.unity
  Stage01_River.unity
  Sandbox/
    Sandbox_UIFlow.unity
    MotionReceiver102.unity
    CharacterPairRowingTest.unity
    ItemAssetShowcase.unity
    StartScreen_River.unity
    02_Character.unity
```

- `Scenes/` 바로 아래에는 제품 진입·공통 화면·최종 맵 씬만 저장한다.
- 최종 맵 이름은 `Stage{두 자리 번호}_{영문 맵 이름}`으로 통일한다.
  다음 맵의 예시는 `Stage02_Desert`이며 실제 제작 시 추가한다. 지금 빈 씬을 미리 만들지 않는다.
- 번호는 파일 정렬용이다. 번호를 파싱해 다음 맵·해금·선택 순서를 결정하지 않는다.
- 새 실험 씬은 `Scenes/Sandbox/Sandbox_<Feature>_<Purpose>.unity` 형식을 권장한다.
  기존 테스트 씬은 아래 표의 이름을 유지한다. 단순 이름 통일을 위한 대량 재생성은 하지 않는다.
- `Final2`, `New`, `Temp`, `Backup` 등으로 제품 씬 복사본을 만들지 않는다.
  공통 내용은 프리팹·설정 에셋을 재사용하고 이전 버전은 Git 이력으로 확인한다.
- 씬 이동·이름 변경은 Unity Project 창/AssetDatabase를 사용하고 `.meta` GUID를 유지한다.
  `.unity`와 `.meta`를 함께 Git에 반영한다. 씬 이름·경로를 쓰는 로더·Editor 도구·테스트·문서도 확인한다.
- 외부 에셋의 Demo/Overview 씬은 원본 패키지 폴더에 보존하고 제품 빌드에서 제외한다.

## Sandbox 씬은 어떻게 정리했나

| 현재 위치 (`Scenes/` 기준) | 용도 / 처리 |
| --- | --- |
| `Frontend.unity` | 이전 `Sandbox/Sandbox_Nodleihi.unity`를 GUID 유지 후 최종 UI 씬으로 승격 |
| `Stage01_River.unity` | 이전 `Sandbox/TropicalRiverSandbox.unity`를 GUID 유지 후 최종 강 경기 씬으로 승격 |
| `Sandbox/StartScreen_River.unity` | 루트에 있던 이전 3D 타이틀·인증 화면을 이동. 참조용으로 보존 |
| `Sandbox/02_Character.unity` | 루트에 있던 이전 캐릭터 선택 화면을 이동. 참조용으로 보존 |
| `Sandbox/Sandbox_UIFlow.unity` | 기존 UI/API 회귀 검사. 실제 제품 Frontend와 구분 |
| `Sandbox/MotionReceiver102.unity` | 입력 수신·보트 연결 화이트박스 검사 |
| `Sandbox/CharacterPairRowingTest.unity` | 좌석·캐릭터·노 그립 검사 |
| `Sandbox/ItemAssetShowcase.unity` | 아이템 모델·재질·외형 확인 |

Sandbox 씬은 제품 빌드에서 제외한다. 파일 삭제와 빌드 제외는 다르다.
`Scripts/Environment/Sandbox` 등의 기존 코드 중에는 최종 경기에서 사용하는 코드가 있으므로
폴더·namespace 이름만 보고 삭제하거나 옮기지 않는다. 직렬화 참조와 Editor 검사 도구까지 확인한다.

## 새 맵을 추가할 때

1. 규격에 맞는 최종 맵 씬을 만들고 맵 고유 코스·물리·장애물 연결을 구현한다.
2. `RaceStageRoot`와 `RaceSession` 및 보트·카메라·입력 참조를 연결한다.
3. `Assets/_Project/Settings/Stages/`에 `StageDefinition`을 만든다.
   `displayName`, `sceneName`, `scenePath`를 실제 씬에 맞춘다.
4. Frontend가 사용하는 `StageCatalog`에 정의를 추가한다. 맵 선택 순서는 카탈로그 데이터로 관리한다.
5. 제품에서 로드할 맵은 Build Settings에 추가한다. 첫 활성 씬은 계속 `Bootstrap`이다.
6. 새 맵을 활성화하고 기본 Play로 공통 HUD·키보드 입력·재진입을 확인한다.
7. 실제 사용자 선택을 제공할 때 맵 선택 UI와 서버 콘텐츠 매핑도 연결한다.

카탈로그 등록만으로 새 맵의 코스 물리나 선택 카드가 자동 구현되지는 않는다.
현재 맵 선택 UI의 사막 카드는 미구현 안내다. 기본 Play의 맵 판별과 사용자 맵 선택 UI를 구분한다.
서버 `mapId`/`sceneKey`, 캐릭터 `characterId`/`assetKey`는 로컬 씬 이름·배열 순서로 추측하지 않는다.
미등록 콘텐츠를 가짜 ID로 대체하거나 운영 DB를 테스트 용도로 수정하지 않는다.

## 작업 전후 필수 확인

공통 설정은 `NodleihiUIRoot`의 `FrontendSettingsView` 하나를 사용한다. 시작부터 맵 선택까지와
경기 화면에 원형 톱니 버튼을 표시하고, 제품 설정 항목은 소리·실제 카메라 장치·게임 종료다.
개발용 키보드 테스트는 맵의 기본 Play로 진입한다. 설정 창에 테스트 입력을 추가하지 않는다.
카메라 선택은 `CameraDevicePreference`를 통해 기존 캡처 소유자에 전달하며 HUD에서 웹캠을 새로 열지 않는다.
설정의 적용·검증은 [공통 설정 안내](unity-frontend-settings.md)를 따른다. 시작 영상 교체 시 `TitleCornerPatch`도 확인한다.

씬별 담당 작업을 기준으로 나누고, 공통 `Frontend`·HUD 프리팹·입력 계약 변경은 관련 담당자와
변경 범위를 먼저 맞춘다. 맵마다 UI를 복사해 수정하거나 다른 팀원의 미커밋 변경을 초기화하지 않는다.
씬 경로·참조·설정 데이터가 바뀌면 코드만 제출하지 말고 `.meta`, 카탈로그, 빌드 목록,
관련 검사와 문서를 같은 변경 묶음에 포함한다. 씬 파일의 대량 변경·충돌을 해소한 뒤에는
Unity에서 다시 열어 직렬화 참조를 확인한다.

- 전체 흐름 변경은 Bootstrap에서, 맵·HUD 변경은 해당 맵의 기본 Play에서도 확인한다.
- 입력·카메라·HUD가 두 팀에 올바르게 연결되는지 확인한다.
- 결과 → 다시하기에서 선택은 유지하고 인벤토리·획득 상자·입력 요청·경기 상태는 초기화한다.
- 추가 로딩·뒤로가기·인식 소실·Play 종료에서 이벤트와 Texture/RenderTexture를 정리한다.
- 맵 조명은 해당 맵이 활성화된 후 기준값을 읽는다. 이전 메뉴 조명을 저장하거나
  동굴 카메라 연출을 다른 팀·메뉴의 전역 조명에 남기지 않는다.
- 수작업 씬·프리팹에 Builder/Installer를 무작정 실행하지 않는다. 재생성 범위를 먼저 확인한다.
- Git diff에 동적 폰트 캐시·검토용 캡처·빌드 결과 등 자동 생성물이 섞이지 않았는지 확인한다.
  검사 결과는 기존 `Artifacts/`, `Builds/` 등 ignored 출력 경로에 둔다.

현재 남은 연결은 서버 맵·캐릭터 콘텐츠 매핑과 아이템 효과다.
실카메라 4인 플레이와 배포 Windows 빌드의 검증은 별도로 수행한다.
악어 장애물은 `Stage01_River`에 배치된 `Prefabs/Obstacles/CrocodileObstacle` 인스턴스와
`Race | stage root`의 `crocodile` 참조로 연결되어 있다. 위치는 씬에 저장된 값이 기준이며
`place-crocodile <코스 m>` 자동화 명령(또는 `StagePromotion.PlaceCrocodile`)이 강 중앙 수면에 놓고
`promote-scenes`가 참조를 다시 맺는다. `hazard-report`는 통나무·아이템·체크포인트·부스터·악어의
코스 거리를 나열하므로 다른 요소와 겹치지 않게 둔다. 현재 배치는 코스 100 m(통나무 1 43 m와
통나무 2 116.3 m 사이, 등장 거리 18 m·포획 4 m가 모두 그 사이에 든다. S15P31A206-277에서 악어 직전 80.6 m 통나무와 동굴 출구 직후 440 m 통나무를 뺐다)다. 패키지가 권장한 180 m는
부스트 패드 172 m·194.7 m 사이라 쓰지 않았다. 책임 구조와 요청 규칙은 Nodleihi README에 있다.
146 악어 `.unitypackage`(`Art/Characters/CrocodileObstacle`)에는 이전 공통 보트 코드가 들어 있으므로
전체 Import로 최신 코드를 덮어쓰지 않는다. 필요한 에셋은 이미 `Art/Obstacles/Crocodile`에 있다.

## 자동 Play 진입 변경의 검증 범위

2026-11-04, Unity 6000.6.7f1 Editor에서 다음을 확인했다.

- 맵의 기본 Play로 공통 HUD·오프라인 키보드 경기 진입 및 재실행.
- 양 팀 스트로크 적용·실제 보트 이동·경기 타이머와 HUD 값 일치.
- 종료 후 맵 편집 씬과 이전 Play 시작 씬 설정 복원.
- Bootstrap의 기본 Play는 맵 없이 원래 타이틀에서 시작.
- 미등록 `MotionReceiver102`의 기본 Play는 단독 씬 실행 유지.
- 기존 `VisionRaceReview` 단독 검사 68개 통과 후, 다음 맵 기본 Play는 다시 HUD 자동 진입.
- 순위·아이템 슬롯은 첫 스트로크 전 숨김, 적용 후 동시 표시, 다시하기에서 다시 숨김.
- 순위 HUD 후속을 포함한 Bootstrap → 결과 → 다시하기 3회 검사 247개와 MotionSignal 78개 통과.

이 결과는 가짜 입력 기반의 Editor 검사다. 실제 웹캠과 Windows 플레이어 실행 결과로 간주하지 않는다.

## 악어 장애물 통합의 검증 범위

2026-11-04, Unity 6000.6.7f1 Editor에서 다음을 확인했다(203).

- `hazard-report` → `place-crocodile 100`으로 `Stage01_River`에 프리팹 인스턴스를 두고 스테이지 루트
  `crocodile` 참조를 맺었다. 씬 diff는 프리팹 인스턴스·참조·씬 루트 항목뿐이다.
- Bootstrap → 결과 → 다시하기 3회 스모크 276개 통과. 악어 항목: 두 팀 각각 잡힘·탈출(6/6),
  좌석별 `CrocClap` 요청 응답 18회, 잡힌 동안 가짜 스트로크를 받아도 이동 0.00 m, 한 팀의 탈출이
  다른 팀의 잡힘을 풀지 않음, 보트 잡힘 상태와 챌린지 상태 일치, 공통 HUD 잡힘 알림 유지,
  공유 악어 모델 하나, 경기 종료 후 잡힌 보트 없음, 다시하기 후 숨김·Idle.
- 기존 항목(통나무 숙이기 요청, 아이템 상자, 순위·아이템 슬롯 표시 정책, 리스너·카메라·EventSystem 수,
  조명 복구, 선택으로 복귀)은 그대로 통과했다.
- 맵 기본 Play(`stage-playtest`) 검증 통과: 공통 HUD, 오프라인 키보드 입력, 두 보트 이동, 리스너 하나.
- MotionSignal 102개 통과(`CrocodileChallenge` 상태·요청·박수 합산과 개발 제스처 키의 요청 코드 응답 포함).
- Editor 로그에 컴파일 오류·예외 없음(Unity AI Assistant 모델 조회 실패 로그는 프로젝트 코드와 무관).

리뷰 후속으로 실제 카메라 판정의 박수 회차를 요청 시작 시점과 비교해 같은 동작의 중복 집계를 막았다.
MotionSignal 112개에는 한 번의 박수·반복 요청·네 좌석·인식 복구를 합성 관절 데이터로 검증하는 항목이 포함된다.
동일 씬의 보트 재시작은 `Restarted` 이벤트로 해당 팀의 악어 상태·요청·통과 충돌을 초기화한다.
등장 곡선과 물결 연출은 CrocodilePresenter의 Inspector에서, 물보라는 프리팹의 ParticleSystem에서 조절한다.
물결·물보라의 `CrocodileSplash` 재질은 프리팹이 직접 참조하며 런타임 셰이더 검색을 사용하지 않는다.
일시 알림 시간은 CrocodileEncounter의 `noticeSeconds`로 조절한다. 잡힘 안내는 탈출할 때까지 유지된다.

최신 develop `dad7148` 병합 후, 로그인 없는 시작·공통 설정·콤보 MAX·SOS·카메라 구분선을 유지한
Bootstrap → 결과 → 다시하기 3회 검사 278개, 공통 설정 검사 8개, 콤보 HUD 검사 50개가 통과했다.
HUD 프리팹·디자인 설정과 계정 없는 시작 코드는 develop 원본을 유지한다.
추가 집중 검사에서 네 좌석의 요청 응답·잡힘 중 수면/콤보 부스터와 SOS 차단·취소 요청 재발행을 확인했다.
탈출 후 또는 잡힘 중 보트 재시작은 해당 팀만 초기화한다. Editor 스크립트 재로딩에서도 이 연결이 유지되도록
재시작·리스폰 콜백을 OnEnable에서 준비하고 동일 대상에서 구독을 해제한다.

추가 develop `05b07ab`의 카메라 인트로 병합 후에는 준비·출발 집중 검사 148개가 통과했다.
`noddsay > Product > Run Frontend Preparation Smoke (Bootstrap)` 또는 파일 명령 `flow-preparation`은
기존 전체 스모크의 계정 없는 시작·튜토리얼·인식 소실 복귀·자동 출발·첫 입력과 HUD 표시를 검사한다.
결과는 `Artifacts/Frontend195/preparation-smoke.txt`이며 전체 3회 경기 보고서와 분리한다.
Editor의 누락 CanvasGroup 참조는 TryGetComponent로 보완했고 UI 프리팹·디자인 설정은 그대로 유지했다.
같은 병합본에서 등록된 맵의 직접 Play도 검사해 공통 HUD·두 팀 이동·단일 입력/리스너/EventSystem을 확인했다.
Windows 추가 빌드는 셰이더 컴파일 장기 소요로 중단했으며 성공 결과로 간주하지 않는다.

실행하지 못한 것: 실제 웹캠 4인 `CrocClap` 인식, Windows 플레이어 빌드·실행.

## 콤보 HUD 후속 작업

콤보 판정은 `RaceSession`과 `KeyboardRowingBoat`, 수치는 `GameRules.asset`, 디자인은 `Settings/UI/RaceActions.asset`에서 관리한다.
새 맵도 공통 HUD를 재사용한다. [콤보 HUD 안내](unity-combo-hud.md)의 집중 검사와 등록된 맵의 직접 Play를 확인한다.

## 시작 인사와 자동 복귀

카메라 인식이 끝나면 1팀 클로즈업·두 캐릭터의 손 인사 → 2팀으로 이동·손 인사 → 두 팀 전체 샷으로
뒤로 이동 → 기존 카메라 회전·분할 → 신호등 3·2·1 → START 순서다. 팀 위치와 얼굴 위치는 실제
`RaceStageRoot`의 두 보트와 `RaftCrew` 좌석에서 읽는다. 인사 중에는 확인용 웹캠 UI를 가린다.
도중 인식 소실이나 화면 이동은 인사·카메라 소유권·카운트다운을 취소한다.
연출 시간·거리·FOV는 `Settings/UI/RaceIntro.asset`에서 조절한다.
등록된 맵의 직접 Play도 같은 신호등 카운트다운을 거친다.

같은 코스 구간에 10초 머물면 강 중앙으로 옮기던 자동 복귀는 2026-11-06 팀 회의로 뺐다.
탈출 X는 언제든 쓸 수 있다(2026-11-06, S15P31A206-220): 같은 팀 두 사람이 4초(2026-11-09, S15P31A206-254) 안에 각자 X를 하면 SOS 버튼과 같이
강 중앙으로 돌아가 3초 멈추고, 20초 쿨타임이 돈다. 악어에 잡혔을 때 · 스핑크스 퀴즈로 붙잡혔을 때는 탈출하지 않는다.
노를 젓는데 2.5초 동안 거의 안 움직이면 "배가 걸렸어요 · 둘이 함께 X!" 안내만 띄운다(요청이 아니라 노 젓기는 막지 않음).

확인 메뉴: `noddsay > Product > Review Race Start Signal`, `Review Responsive Race HUD`.
실제 카메라 인식과 배포 Windows 플레이어 검증은 별도다.
