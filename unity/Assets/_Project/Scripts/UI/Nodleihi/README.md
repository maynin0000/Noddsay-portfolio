# Frontend (제품 화면 흐름)

2026-11-04 정책: 로그인 없이 시작한다. 게임 시작 → 캐릭터 선택으로 바로 이동하며 로컬 캐릭터·맵 카탈로그를 사용한다. 로그인·회원가입·Google 인증·로그아웃은 제품 흐름에서 제거했다. 기존 `Login` 페이지 슬롯은 프리팹 인덱스 호환용으로만 유지하고, 해당 페이지로의 이동도 캐릭터 선택으로 돌린다. 계정 기반 서버 업적 저장은 사용하지 않는다. 실카메라/키보드 입력 선택은 이 정책과 별개다.

`Assets/_Project/Scenes/Bootstrap.unity`를 열고 Play를 누른다. Bootstrap이 `Frontend.unity`를 추가 로드하고, 준비 단계(튜토리얼 진입)에서 `Stage01_River.unity`를 추가 로드한다. Frontend만 열어도 실행되며(에디터 전용: `NodleihiFlow.editorInputMode`가 입력 소스를 정한다) 메뉴 `noddsay > Nodleihi > Open Frontend`로 열 수 있다. 2026-11-03 S15P31A206-195에서 `Sandbox_Nodleihi` → `Frontend`, `TropicalRiverSandbox` → `Stage01_River`로 GUID를 유지한 채 승격했다.

## 씬 구성과 책임

개발 중 맵과 HUD를 바로 확인하려면 카탈로그에 등록된 맵 씬을 활성화하고 **기본 ▶ Play**를 누른다.
수동 메뉴 `noddsay > Playtest > Play Current Stage + HUD (Keyboard)`도 같은 진입점을 사용한다.
맵을 수정 중이라면 먼저 저장한다. 저장되지 않은 씬 변경이 남아 있으면 실행을 중단한다.
현재 씬의 `StageDefinition`을 찾아 Bootstrap·Frontend·해당 맵을 준비하고,
로컬 캐릭터 정의에서 네 명을 선택해 오프라인 키보드 경기로 바로 진입한다.
로그인·튜토리얼·실카메라 없이 실제 경기 HUD와 물리를 직접 조작할 수 있다.
Play를 종료하면 편집하던 맵과 이전 Play Mode 시작 씬 설정으로 돌아온다.
저장된 씬·프리팹의 기본값은 바꾸지 않으며 이 진입점은 Editor에만 포함된다.
Bootstrap에서 Play하면 기존 전체 흐름을 유지하고, UI·등록되지 않은 Sandbox 씬도 기존 실행을 유지한다.
팀 공통 씬 이름·저장·등록 규칙은 [씬 구성·실행 규칙](../../../../../../docs/development/unity-scene-workflow.md)을 따른다.
키보드 전진은 1/2/3/4, 후진 Q/W/E/R, 유지 전진 토글 A/S/D/F,
요청 모션은 H/J/K/L이며 실제 키 설정은 `MotionKeyboardBindings.asset`을 따른다.

| 씬 | 담당 | 핵심 컴포넌트 |
| --- | --- | --- |
| `Bootstrap` | 앱 초기화, 계정·콘텐츠 세션(`AppSession`) 설정, Frontend 추가 로드, 입력 모드 설정 보관 | `GameSystems/AppBootstrap` |
| `Frontend` | 타이틀·캐릭터/맵 선택·튜토리얼·카메라 확인·카운트다운·경기 HUD·결과·설정. 메뉴 카메라·EventSystem·Canvas 소유 | `NodleihiUIRoot` 프리팹: `NodleihiFlow`(+ `.Stage`, `.Layout`, `.CameraPresentation` partial), `RiverStage`(로더) |
| `Stage01_River` | 강·정글·동굴 코스, 물리, 두 팀 뗏목(VisionRaft)과 추적 카메라, 통나무·아이템 상자·수면 부스터, 입력 rig(웹캠 소유자 하나) | `Race \| stage root`: `RaceStageRoot`(명시 참조), `RaceSession`(경기 상태) |

- 앱 흐름: `NodleihiFlow`가 페이지 전환·맵 로드 요청·준비 완료·시작·종료·재시작을 조정한다. 화면은 실제 상태를 표시하고 사용자 의도를 전달할 뿐, 물리·아이템·체크포인트·승패를 판정하지 않는다.
- 경기: `RaceSession`이 공통 시작 시각(`Elapsed`), 보트 hold/release, 완주 시각, 승패(`RaceOutcome`: 먼저 결승선을 통과한 팀 승리), 두 번째 팀 유예, 중단, 걸린 보트의 SOS 요청, "함께 젓기" 비율을 소유한다. 기존 `KeyboardRowingBoat` 물리·`VisionLowLogPassage`·`ItemInventory`·`RiverBoostPad`를 조합하며 복제하지 않는다.
- 세션: `MatchService`(`Scripts/UI/Flow/Core`)가 계정(`IAuthService`: 서버/오프라인 mock), 콘텐츠(`LocalGameClient` 카탈로그·준비·시작·완료·저장·재시도·선택 복귀)와 한 판 상태를 다룬다. 선택과 결과의 원본은 `MatchSession` 하나이고 `NodleihiSession`은 그 위의 편집 상태(차례·미리보기·튜토리얼 단계)다. 기존 UIFlow 샌드박스도 같은 `MatchService`를 사용한다.
- 참조: 씬 안은 Inspector·프리팹 참조로 연결하고, 추가 로드한 경기 씬은 `RaceStageRoot`(루트 오브젝트)를 통해서만 연결한다. 전역 Find·오브젝트 이름·첫 번째 보트에 의존하지 않는다. HUD 텍스트·버튼은 첫 조회 후 캐시한다.
- 맵 데이터: `Settings/Stages/Stage01_River.asset`(`StageDefinition`: 표시 이름·씬 이름·에디터 경로·서버 `sceneKey`)과 `StageCatalog.asset`(선택 순서). 씬 이름의 숫자는 정렬용이며 파싱하지 않는다. 서버 맵은 `sceneKey`가 같은 정의에만 연결되고, 미등록이면 맵 화면에 "서버 맵 미등록"으로 표시하고 시작하지 않는다. 사막 맵은 아직 데이터·씬이 없다.
- 캐릭터 데이터: `Settings/Characters/Nodleihi/Character0X.asset`(`NodleihiCharacter`: 로컬 id `final-0X`, 선택 모델, 탑승 모델 `rowerPrefab`, 서버 `assetKey`). 서버 모드에서는 `assetKey`가 일치하는 활성·해금 캐릭터만 선택할 수 있고(미등록은 "미등록", 잠김은 "잠김"), `characterIds`에는 서버 characterId를 쓴다. 오프라인에서는 로컬 id를 쓴다. 배열 순서·표시 이름으로 대응하지 않는다. 179 `RowerCharacters.asset`(`char-0X`)은 경기 씬 단독 실행의 기본 탑승 목록이며 03~08은 수정 전 모델이다. 제품은 선택 시 `RaftCrew.Select`로 최종 모델을 좌석에 태운다.

## 사용자 흐름

타이틀 → 4인 캐릭터 선택 → 맵 선택(준비 요청) → 튜토리얼 5단계 → 정면 단일 화면에서 카메라 확인(네 명 O 동작) → 후면으로 회전·미리보기 도킹 → 두 팀 화면 분할 → 자동 3·2·1 → 경기 + HUD → 결과·우승 연출·사진 → 다시하기 또는 선택으로.

- 다시하기: 선택을 유지하고 서버 플레이 단계를 CameraCheck로 되돌린 뒤 경기 씬을 다시 로드해 카메라 확인으로 간다. 소비된 상자·팀별 획득 기록·인벤토리·부스터·요청·유지 입력이 다음 판에 남지 않도록 명시적 reset 대신 재로드를 택했다(각 시스템에 reset 경로가 없다).
- 선택으로: 유효한 선택을 유지하며 캐릭터 선택으로 돌아간다. 처음으로는 캐릭터 화면의 "처음으로".
- 뒤로가기: 페이지 전환마다 비동기 작업 토큰 취소, 모션 요청 취소, 카운트다운 취소. 튜토리얼/카메라/경기/결과 외 페이지로 가면 경기 씬을 내린다(로딩 중이면 로드 완료 직후 내린다).
- 설정(Esc): 시작·캐릭터 선택·맵 선택에서 공통 원형 톱니 버튼을 표시한다. 중앙 나무판에서 소리 ON/OFF, 실제 카메라 장치 선택, 게임 종료를 제공한다. 튜토리얼부터는 숨긴다.
- 미연결 기능: 랭킹 버튼은 안내만 하고, 아이템 효과는 "효과 준비 중"으로 표시하며 사용할 수 없다.

## 입력 경로

`IMotionSource(CameraMotionSource | FakeMotionSource) → VisionInputRouter → VisionTeamBoatDriver → KeyboardRowingBoat.TryStroke` 하나뿐이다. 149의 JSON `NodleihiMotionHub/Receiver`는 제거했다. UI는 라우터에 동작을 요청(`Request`)하고 결과·추적·적용 입력을 읽기만 한다.

- 준비 상태: 경기 씬 로드 직후 `RaceSession.Hold()`가 보트를 kinematic으로 세우고 `VisionTeamBoatDriver.StrokesEnabled=false`로 스트로크를 막는다. 라운드는 `Start`로 둬 동작 요청이 동작하게 한다(카메라 모듈은 Start에서만 요청을 판정한다). 카운트다운 "출발!"에서 `Begin()`이 같은 프레임에 두 보트를 풀고 공통 시계를 시작한다.
- 튜토리얼은 입력 없이 다섯 단계를 각각 6초씩 재생한다. 같은 정면 맨손 모션으로 1단계에서 앞으로 3번, 2단계에서 뒤로 3번 젓는다. 3단계는 X 표시, 4단계는 숙이기, 5단계는 맵에 따라 악어 또는 스핑크스 O·X다. 이후 카메라 확인으로 이동한다. 이전·다음·스킵 버튼으로도 이동할 수 있다.
- 카메라 확인: 플레이어별 `CircleO` 요청(15초, 만료·인식 소실 시 재요청). 네 명 확인 + 네 명 인식 + 씬 준비가 되면 두 팀 중심 기준으로 카메라를 회전하면서 인식 창을 도킹한다. 후면 중앙 도착 후 각 팀 추적 시점으로 분할하고, 분할 완료 후 자동으로 3·2·1을 시작한다. 회전·분할·카운트다운 중 인식이 끊기면 정면 확인 단계로 복귀한다. 설정·책임·재현 방법은 [155 카메라 연출 문서](../../../../../../docs/development/race-camera-intro.md)를 참고한다.
- 경기: 상시 ESCAPE_X 요청은 두지 않는다(요청 중에는 그 사람의 노 젓기가 억제되므로). 걸린 보트(노를 젓는데 속도 0.3 m/s 미만, 2.5초)에만 팀 X 요청을 4초 창으로 보내고, 성공하면 `TryEscape`. 숙이기는 기존 `VisionLowLogPassage`가 소유한다. 악어 박수는 경기 씬의 `CrocodileEncounter`가 소유한다: 뗏목이 악어에 잡히면 그 팀 두 좌석에 각각 개인 `CrocClap` 요청(기본 4초 창, 한 요청에 한 동작, 성공·만료·취소·소스 전환 뒤 재요청)을 보내고, 좌석 합산이 기본 3회가 되면 보트의 `SetCrocodileHeld(false)`로 풀어 준다. 요청·좌석·팀·코드가 모두 맞는 결과만 센다. HUD의 SOS 버튼은 즉시 `TryEscape`를 시도하며 악어에 잡힌 동안은 비활성화된다(`TryEscape`도 잡힘 중에는 거부). 인식 소실은 기존 게임 정책대로 그 사람의 입력만 해제하고 경기를 멈추지 않는다.
- 입력 모드: 제품 기본은 카메라(`AppBootstrap.inputMode=Camera`). 맵의 Editor 직접 Play는 키보드 `FakeMotionSource`로 자동 진입한다. 제품 설정 창에는 개발용 입력 전환을 표시하지 않는다. 키보드 모드에서는 튜토리얼의 "따라 하는 중" 버튼, 카메라 확인의 "연습으로 모두 확인" 버튼, H/J/K/L(현재 페이지가 요청한 동작)이 가짜 소스를 통해 동작을 보낸다. 릴리스 빌드에서는 이 버튼·키가 활성화되지 않는다. 키 배치는 `Settings/MotionKeyboardBindings.asset`.
- 영상: UI는 `IMotionPreviewSource`(`VisionCameraFeed.Current`)를 팀·플레이어 영역으로 잘라 보여주며 별도 WebCamTexture를 열지 않는다. 웹캠 소유자는 경기 씬의 `CameraMotionSource` 하나다.

## HUD·결과가 읽는 실제 상태

진행도·순위는 `KeyboardRowingBoat.Progress`/완주 시각, 경기 시간은 `RaceSession.Elapsed`(두 팀 공통), 부스터 칸은 `RaceSession.ComboCount`와 보트의 `IsComboBoostActive`, 아이템 칸은 `ItemInventory`(룰렛 중/보유 아이템: 날개·세이렌·번개 화살, 효과 미구현), 인식·적용 입력은 라우터 값이다. 결과의 "함께 젓기 n%"는 두 사람의 적용 입력이 동시에 있던 시간 비율이다. 사진은 공유 웹캠 미리보기에서 해당 팀의 실제 플레이어를 캡처한다. 계정 관련 정책은 이 문서 상단의 최신 사용자 흐름을 따른다.

상세 구현·조정·검증은 [콤보 HUD 안내](../../../../../../docs/development/unity-combo-hud.md)를 따른다.

경기 카메라와 SOS·콤보 배치는 `RaceTeamHudLayout`이 공유 HUD의 명시 참조로 관리한다.
카메라 외곽 프레임의 실제 크기·배율을 읽어 위쪽에 배치하고, 세로로 긴 카드로 공간이 부족하면
해당 팀 안쪽 옆 공간에 세로로 배치한다. MAX 빛 번짐 공간은 평소에도 확보해 충전 시 위치가 뛰지 않는다.
간격·화면 가장자리 여백·행 최소 배율은 `Settings/UI/RaceHudLayout.asset`에서 조절한다.
카메라 영상·구분선·콤보/SOS 상태는 이 컴포넌트가 변경하지 않는다.
기존 UI를 다시 생성하지 않고 `noddsay > UI > Apply Responsive Race HUD`로 연결만 갱신한다.
`noddsay > Product > Review Responsive Race HUD`는 격리된 프리팹에서 크기·화면 비율별 겹침을 검사하며,
`Review Responsive Race HUD In Play`는 등록된 맵의 공통 HUD에서 실행 중 카드 확대를 확인한다.
실카메라 인식 검증과는 구분한다.

## 리소스 구조

| 폴더 | 내용 |
| --- | --- |
| `Art/UI/Nodleihi` | 배경, 브랜드, 전용 폰트, 승인된 화면 참고 이미지 |
| `Art/Characters/Nodleihi` | 원본 시트, 03~08 FBX·텍스처, 8종 URP 재질과 모델 렌더 초상화 |
| `Settings/Characters/Nodleihi` | 8종 정의(`assetKey` 포함), 선택용·노젓기용 프리팹 연결 |
| `Settings/Stages` | 맵 정의와 카탈로그 |
| `Prefabs/UI/Nodleihi/Screens` | 실제 편집 가능한 uGUI 화면 8종. 두 번째 Login 슬롯은 비활성 호환 슬롯이다. `noddsay > Product > Bake Frontend Controls`는 로그인 화면을 복구하지 않고 계정 없는 설정 배치를 저장한다 |
| `Prefabs/UI/Nodleihi/Tutorial`, `Widgets` | 시범 콘텐츠 5단계, 팀 카메라·부스터 위젯 |
| `Prefabs/Characters/Nodleihi` | 3D 미리보기 슬롯, Models/선택용 8종, Rowers/탑승용 8종 |
| `Prefabs/Boats/Nodleihi/NodleihiRaceRaft` | 좌석 검증 도구용 뗏목. 경기·우승 연출은 `Prefabs/Motion/VisionRaft`를 쓴다 |
| `Editor/Nodleihi`, `Editor/StagePromotion.cs` | 생성·설치 도구, 씬 배선, 흐름 스모크 테스트 |

캐릭터 선택 촬영 공간·우승 연출 RenderTexture 카메라는 각 컴포넌트(`NodleihiCharacterPreview`, `NodleihiVictoryStage`)가 수명을 관리하며 화면 비활성화 시 해제한다. 결과 사진은 메모리 이미지이며 다운로드 버튼을 누를 때만 `Application.persistentDataPath/NodleihiPhotos`에 PNG로 쓴다.

## 캐릭터 선택 UI 에셋

`Screens/02_Character.prefab`은 실제 Bootstrap → Frontend와 UI 작업 씬이 함께 참조하는 최종 캐릭터 선택 화면이다. 제품에서는 맵 선택의 씬 월드를 그대로 배경으로 사용하고, 독립 작업 씬에서는 같은 `MapSelectionWorld` 프리팹을 생성해 블러를 적용한다. `CharacterSelectionWorld`는 페이지가 보일 때만 배경 카메라·RenderTexture를 유지하고, 편집 모드에서는 같은 월드를 촬영한 `CharacterSelection/MapOverviewFallback.png`를 표시한다. 왼쪽 파란 기운·오른쪽 붉은 기운은 중앙으로 갈수록 빠지며 가운데 14%에는 적용하지 않는다. 번개는 수직에 가까운 대각선, 두꺼운 밝은 중심선·금빛 잔광·상하단 꺾임·네 개의 짧은 불꽃으로 표시한다. VS·반복 안내는 표시하지 않는다. 좌상단은 맵 선택과 같은 위치·서체로 작은 `캐릭터 선택`, 큰 `누구와 함께할까요?`를 표시한다. 중앙은 108×108 정사각 썸네일 2열×4행이며 하나의 중립적인 밝은 패널로 묶는다. 양쪽 플레이어와 팀 제목은 중앙 쪽으로 65px씩 모았다. 노란 타원 후광 대신 `CharacterPreview.shader`가 실제 모델 윤곽에 얇은 빛과 뒤 그림자를 합성한다. `CharacterPreviewEffects`는 폭 128px·미리보기 비율에 맞춘 RenderTexture 두 장을 재사용해 그림자를 부드럽게 만들고, 화면을 나갈 때 재질과 함께 해제한다. 모델 발 위치에는 부드러운 타원 그림자를 표시하며 플레이어 자리의 클릭 배경은 모든 상태에서 투명하다. 빈 자리에는 머리·몸통·팔다리를 부드러운 거리장 합집합으로 이어 관절이 자연스러운 2등신 실루엣을 표시한다. 주요 동작은 Hyper Casual UI yellow, 보조 동작은 맵 선택과 같은 `PackButtonCream` 머티리얼, 비활성 버튼은 전용 회색 재질을 사용한다.

`noddsay > UI > Apply Character Hyper Casual UI`는 기존 캐릭터·3D 미리보기·버튼 연결을 유지하며 `CharacterSelectionLayout`의 배치를 적용한다. 수동 배치 후에는 이 메뉴가 위치를 기본값으로 다시 맞추므로 프리팹에서 직접 편집한다. 전체 화면 생성 도구도 같은 설정을 호출한다. 카드·버튼의 hover/press는 `MapButtonFeedback`, 1P~4P 줄무늬 토큰과 0.38초 낙하·착지는 `CharacterPlayerToken`, 세션 상태 연결은 `CharacterSelectionPresentation`이 담당한다. 64×64 토큰은 **썸네일 정중앙에만** 표시하고 입력을 가리지 않는다. 1P~4P 글자는 폰트의 줄 높이가 아닌 실제 글자 메시 경계의 중심으로 정렬한다.

썸네일을 한 번 누르면 현재 빈 자리에 바로 배정하고 다음 플레이어로 넘어간다. 선택된 썸네일을 다시 누르면 해당 자리와 캐릭터 ID를 비우고, 다음 선택은 비워진 자리에 들어간다. 플레이어 자리를 누른 뒤 다른 썸네일을 고르면 즉시 교체한다. 별도의 `선택 완료` 버튼은 표시하지 않으며 중앙 목록 아래에는 `랜덤`만 둔다. 배정된 썸네일의 초상화·그라데이션 배경은 `SelectedThumbnail.mat`으로 흑백 처리하고 토큰은 컬러를 유지한다. 해제·교체한 이전 카드는 즉시 컬러로 복원된다. 네 명 모두 선택해야 우하단 맵 선택하기가 활성화되며, 하나라도 해제하면 다시 잠긴다. 네 자리가 찼을 때는 선택된 썸네일을 해제하거나 플레이어 자리를 먼저 눌러 교체할 수 있다. 랜덤은 서로 다른 네 캐릭터를 한 번에 배정한다. 처음으로는 좌하단에 둔다.

팀 위의 `TEAM 1`, `TEAM 2` 옆에는 게임의 크림색 버튼과 맞춘 둥근 배지·통통한 연필 `CharacterTeamEditIcon`을 표시한다. 배지의 시각적 지름과 세로 중심은 팀명 글자 메시의 실제 높이·중심에 맞추며 클릭 영역은 36px로 유지한다. `CharacterTeamHeader`의 입력창에서 팀명을 바꿀 수 있으며 Enter·포커스 이동으로 반영하고 Escape로 취소한다. 빈 이름은 기본 팀명으로 돌아간다. 최대 12자의 이름은 `MatchSession`이 소유하므로 맵 왕복·재선택·결과 화면에서도 유지된다. 실제 캐릭터 이름은 카탈로그의 아론·오키·폴리·트리티·페피·포돈·피기·헤미를 사용한다.

`noddsay > Character Selection > Open UI workspace`는 빌드에 포함되지 않는 `Scenes/Sandbox/Sandbox_CharacterSelection_UI.unity`를 연다. 같은 `NodleihiUIRoot`와 캐릭터 페이지 프리팹을 참조하는 별도 편집·실행 씬이며, Play하면 캐릭터 선택부터 시작한다. 캐릭터 페이지를 Prefab Mode로 열어 편집하면 제품 Frontend에도 반영된다. 기존 Frontend를 복사하거나 제품 Canvas를 추가하지 않는다.

현재 썸네일은 사용자 제공 일러스트를 바탕으로 built-in imagegen에서 투명 배경을 정리한 `CharacterSelection/ConceptFacesClean.png`를 사용한다. `CharacterSelectionConcepts`가 각 머리의 개별 영역을 Sprite로 나누어 이웃 캐릭터의 귀 등이 섞이지 않게 한다. `CharacterSelectionLayout`은 비율을 유지한 122px 초상화를 마스크 없이 배치해 모자·귀·머리카락이 108px 정사각 카드 밖으로 조금 나오게 한다. `CharacterThumbnailGradient`가 카드별 고유 색을 밝은 상단에서 짙은 하단으로 연결하며 확정 시 그라데이션까지 흑백으로 바뀐다. 원본 참고 화면은 `ConceptRoster.png`, 생성 프롬프트와 방식은 로컬 `Artifacts/Character150/portrait-cleanup-generation.md`에 기록했다. 기존 모델 촬영 메뉴와 `Portraits/Face01~08.png`는 대안 에셋으로 남긴다. 배경 재질은 `CharacterSelection/Backdrop.mat`이며 `CharacterSelectionBackdrop.blurRadius`로 블러, `_SceneBrightness`로 밝기, `_AuraStrength`·`_Blue`·`_Red`로 양끝 기운을 조정한다. 3D 모델·텍스트·썸네일에는 블러가 적용되지 않는다.

3D 미리보기는 240×265 영역에 같은 높이 비율(.88)과 발 기준선(.035)을 사용해 넓은 캐릭터도 작아지거나 떠 보이지 않게 한다. 선택하면 약 .7초 동안 360도 회전한 뒤 원래 방향으로 정착하며 드래그하면 회전을 중단한다. 넓은 미리보기의 입력은 해당 플레이어 자리 안으로 제한한다. 3D 미리보기와 얼굴 촬영은 같은 `CharacterStudio.shader`를 사용한다. 원본 노멀맵(.65 강도)을 유지하고, 보조광과 환경광을 보완해 이전보다 부드러운 명암으로 표면 디테일을 살린다. 맵 조명·환경광·후처리의 영향을 받지 않는다. 선택 화면에서만 복제한 재질을 쓰며 원본 게임 캐릭터 재질은 수정하지 않는다. 화면을 나가면 미리보기 재질과 RenderTexture를 해제한다. 포돈은 팔을 내린 자세에서 UV 경계의 서로 다른 뼈 가중치 때문에 틈이 벌어져, `CharacterSelectionSkinning`이 같은 위치 정점의 가중치를 맞춘 `Char06PreviewSkin.asset`을 선택용 모델에 연결한다. 정점 위치·UV·노멀·삼각형·바인드 포즈와 원본 FBX/경기용 모델은 유지한다. 생성 중 임시로 켠 Read/Write와 Humanoid 임포트 설정은 원본 메타 바이트로 복원한다.

150 작업에서 Frontend Play로 순차 4인 선택, 중복 방지, 재선택, 랜덤 배치, 맵 버튼 활성화, 맵 왕복 시 선택 유지, 타이틀 복귀를 검증했다. 레이아웃 변경 후에는 토큰 소유자·낙하/착지·실제 렌더 메시·중복 제거·복귀 시 애니메이션 재실행 방지, 8개 카드의 GraphicRaycaster 클릭 영역, 초기화 시 토큰 숨김도 확인했다. 실행 화면과 결과는 로컬 `Artifacts/Character150/`에 저장한다.

맵 선택하기는 `NodleihiFlow.CharacterTransition`에서 1.02초 동안 연결한다. 캐릭터 UI는 처음 .30초에 사라지고, .72초 동안 배경 블러·팀 색·번개가 원래 3D 영상으로 풀린다. 마지막 영상은 다운샘플 블러가 아닌 원본 카메라 RenderTexture를 사용한다. `CharacterSelectionWorld.TransferTo`가 같은 월드·카메라·RenderTexture의 소유권을 `MapSelectionPresentation`에 넘겨 중간 검은 화면이나 카메라 리셋을 피한다. 이어 .30초 동안 맵 UI와 기존 좌측 내비게이션 블러가 나타난다. 전환 중에는 선택·배경 조작을 막고 unscaled time을 사용하며, 다른 페이지로 이동하거나 Flow가 비활성화되면 알파·입력 상태를 복원한다. 페이지 전환은 먼저 이전 페이지를 끈 다음 새 페이지를 켜므로 맵에서 캐릭터로 돌아올 때도 같은 씬 월드의 카메라가 정상적으로 유지된다.
## 경기 순위 HUD 편집

`Screens/06_Race.prefab`의 `Rank0`, `Rank1`은 배경 없이 숫자와 작은 영문 접미사만 표시한다.
왼쪽 팀은 왼쪽, 오른쪽 팀은 오른쪽 정렬을 유지한다. 기존 경기 진행도·완주 판정으로
계산한 순위를 `NodleihiFlow`가 직렬화된 `RaceRankView` 참조에 전달하며, 위젯은 판정하지 않는다.
1위만 무지갯빛 금색 그라데이션을 갱신하고 2위는 고정 금색 그라데이션을 사용한다.
2위 숫자는 기본적으로 1위의 90%이며, 영문은 두 순위 모두 같은 절대 크기를 쓴다.
크기가 바뀌어도 글리프 하단과 화면 픽셀 기준 외곽선 두께를 유지한다.
1위 외곽의 작은 반짝임은 같은 HUD의 uGUI 도형으로 표시하며 순위가 바뀌거나 화면이 숨겨지면 꺼진다.

기본 표시 정책은 경기 시작 직후 양쪽 순위·아이템 슬롯 숨김 → 어느 팀이든 첫 스트로크가 실제 보트에
적용되면 양쪽 순위·아이템 슬롯을 함께 표시하는 방식이다. 인식·준비 신호나 수동 입력 요청은 출발로
세지 않는다. `RaceSession.HasAppliedStroke`가 한 경기의 상태를 소유하며 Hold/Begin에서 초기화한다.

- 크기·접미사 비율/간격·색·반짝임 폭/속도: `Assets/_Project/Settings/UI/RaceRank.asset`.
  숫자와 영문 하단은 폰트의 실제 글리프 높이로 맞춘다.
  `Second Place Number Scale`, `Bottom Inset`과
  `First Place Outer Sparkles`의 활성화·개수·크기·강도·주기·노출 비율을 같은 에셋에서 조절한다.
- 출발 전 순위·아이템 슬롯 표시 정책: `NodleihiUIRoot.prefab`의 `NodleihiFlow > Reveal Hud After First Stroke`.
  슬롯과 순위는 직렬화된 참조를 사용하며 같은 경기 상태로 함께 켜고 끈다.
- 외곽선·글자 두께: `Assets/_Project/Art/UI/Nodleihi/Fonts/RaceRank.mat` 전용 TMP 프리셋.
  `Outline Width (screen pixels)`는 숫자·접미사 크기와 관계없이 같은 화면 픽셀 두께다.
  안쪽 Bevel과 Depth Offset으로 얕은 입체감을 조절한다. 공용 폰트 재질을 수정하지 않는다.
- 위치·여백: `06_Race.prefab`의 각 Rank/Value RectTransform. 맵에 HUD를 복사하지 않는다.
- 기존 프리팹의 순위 영역만 다시 구성할 때는 `noddsay > Nodleihi > Update Race Rank Presentation`.
  이 메뉴는 순위 영역의 자식·레이아웃을 초기 구성으로 갱신하므로 수작업 조정 전에 범위를 확인한다.

등록된 맵의 기본 Play로 확인한다. 순위가 바뀌면 해당 팀의 텍스트와 1위 효과가 함께 바뀐다.

## 에디터 도구와 검증

- 빠른 시작 흐름 검사는 `noddsay > Product > Run Frontend Preparation Smoke (Bootstrap)` 또는 파일 명령 `flow-preparation`.
  전체 검사와 같은 준비·자동 출발·첫 입력/HUD 검사를 실행하고 전 코스 주행 전에 끝낸다.
  별도 보고서 `Artifacts/Frontend195/preparation-smoke.txt`를 사용한다. 최신 인트로 `05b07ab` 병합 후 148개가 통과했다.

- `noddsay > Product > Wire Stage Root (open stage scene)`: 저장된 입력 rig·뗏목·카메라로 `RaceStageRoot`/`RaceSession` 참조를 갱신한다(`Setup Vision Race`도 호출). `Bake Frontend Controls`: 계정 없는 시작·설정 컨트롤을 프리팹에 저장. `Set Build Scenes`: Bootstrap·Frontend·Stage01_River와 `StageCatalog`에 등록된 맵(Stage02_Desert 등).
- `noddsay > Product > Run Frontend Flow Smoke (Bootstrap)` (파일 자동화 `flow-smoke`, 결과 `flow-report`): Bootstrap에서 Play를 시작해 계정 없이 시작 → 4인 선택 → 맵 → 튜토리얼 5단계(자동 시범) → 카메라 확인 → 카운트다운 중 인식 소실 취소 → 실제 입력 경로로 전 코스 자동 주행(통나무 숙이기 요청 응답, 걸림 SOS 응답, 악어 잡힘 중 좌석별 `CrocClap` 요청 응답과 노 젓기 억제 확인) → 결과 → 다시하기 ×3 → 선택으로를 검사한다. 악어 검사는 두 팀 각각의 잡힘·탈출, 잡힌 동안의 위치 고정, 한 팀 탈출이 다른 팀 잡힘을 풀지 않음, 공유 악어 한 마리, HUD 잡힘 알림, 다시하기 후 숨김·초기화를 본다. 리스너 하나·경기 카메라 둘·EventSystem 하나·웹캠 소유자 하나·재로드 후 인벤토리/상자 초기화를 확인한다. 보고서는 `Artifacts/Frontend195/flow-smoke.txt`.
- 순수 C#: `dotnet run --project unity/tests/MotionSignal/MotionSignal.Tests.csproj -c Release`(라우터·가짜 소스·`RaceOutcome`·악어 규칙 및 실제 카메라 판정의 합성 관절 회귀 검사).
- 기존 도구: `Review Vision Race`, `Use Camera Module / Use Keyboard Fake`, 수면 부스터·아이템 검사는 `Stage01_River`를 열고 그대로 쓴다. 경기 씬 저장 기본 입력은 키보드이며 제품 로드 시 `AppBootstrap.inputMode`에 따라 소스를 바꾼다.
- 파일 자동화 명령(`Builds/Automation/request.txt`, 메뉴에서 세션별 활성화): `refresh` → `promote-scenes` → `flow-smoke` → `flow-report`. 악어 배치는 `hazard-report`(코스 거리 목록) → `place-crocodile <m>`(강 중앙 수면 배치 + 스테이지 루트 재연결 + 목록).

## 남은 사항

203 리뷰 후속: 카메라의 `CrocSequence`는 실제 팔 벌림→닫힘 회차마다 증가하며, 요청 시작 당시 회차 이후의 박수만
성공한다. 0.5초 유지되는 감지 상태를 새 요청에서 반복 집계하지 않는다. 보트의 `Restarted` 알림은 해당 팀의
악어 상태·박수·요청·충돌 통과를 초기화하며 다른 팀의 진행을 유지한다. 등장 높이는 `riseHeight`, 물결은 곡선·그라데이션,
물보라는 프리팹의 ParticleSystem 설정으로 조절한다. 효과 재질 `CrocodileSplash`는 프리팹에서 직접 참조해 빌드 의존성에 포함된다.
실제 카메라 판정 코드에 합성 관절 데이터를 넣은 회귀 검사까지 MotionSignal 112개가 통과했다. 실제 웹캠 검증과는 구분한다.
최신 develop `dad7148`의 계정 없는 시작·공통 설정·콤보 HUD를 유지해 병합했으며, 이후 전체 3회 경기
278개·공통 설정 8개·콤보 HUD 50개가 통과했다. 일시 악어 알림 시간은 `noticeSeconds`로 조절한다.
Editor 스크립트 재로딩에서도 재시작·리스폰 콜백을 OnEnable에서 준비한다. 집중 검사로 탈출 후·잡힘 중 재시작,
다른 팀 유지, 이전 요청 취소, 잡힘 중 수면/콤보 부스터와 SOS 거부를 확인했다.
추가 카메라 인트로 병합에서는 UI 프리팹을 유지하고 Editor CanvasGroup 누락 참조만 보완했다.
203 병합본의 Windows 추가 빌드는 셰이더 컴파일 장기 소요로 중단했으며 성공으로 기록하지 않는다.

2026-11-04 악어 장애물(203): `Stage01_River` 코스 100 m에 배치했고 Bootstrap → 결과 → 다시하기
3회 검사 276개(악어 잡힘·탈출·좌석별 `CrocClap` 응답·위치 고정·팀 간 독립·HUD 알림·다시하기 초기화 포함),
맵 기본 Play 검증, MotionSignal 102개가 통과했다. 실제 웹캠 `CrocClap` 인식과 Windows 빌드는 미검증이다.

2026-11-04 순위 HUD 후속: 2위 숫자 90%·동일 영문 크기/하단/픽셀 외곽선,
1위 전용 미세 반짝임, 실제 첫 스트로크 후 순위·아이템 슬롯 동시 표시를 적용했다.
Editor 키보드 집중 검사와 Bootstrap → 경기 → 결과 → 다시하기 3회 검사 247개,
MotionSignal 검사 78개가 통과했다. 자동 주행 검사의 경기 제한은 게임 시간으로 계산하며,
실행 중 보고서에 게임/Editor 시간과 주행 진행도를 남긴다.

2026-11-03 통합 리뷰: 로딩 중 튜토리얼 이동 뒤에도 준비 완료 처리를 이어가도록 수정했고,
취소된 콘텐츠 조회의 재시도, 카메라 누락 시 입력 차단, 키보드 경기의 업적 전송 차단과
경기 중 입력 전환 제한을 보완했다. 걸림 SOS는 마지막 스트로크 이후 시간이 아닌
정지 상태의 지속 시간을 검사한다. Bootstrap에서 로딩 중 화면 이동을 포함한 3회 경기
검사 182개, MotionSignal 78개, UnityApi 106개가 통과했다. UnityApi는 설치된 .NET 10에서
DOTNET_ROLL_FORWARD=Major로 실행했으며 실제 웹캠·운영 API·Windows 플레이어 검증과 구분한다.

같은 날 조명 후속 수정: `CaveAtmosphere`는 강 씬이 활성화된 뒤 해당 씬의 환경광·태양광을
기준값으로 저장한다. 추가 로드 중 메뉴 조명을 저장해 그늘·수면이 어두워지는 문제와,
언로드 시 메뉴 조명을 덮어쓰는 문제를 수정했다. 조명 복구 검사까지 포함한 3회 경기
190개가 통과했고, 운동학 Rigidbody에 속도를 쓰는 재시작 경고도 제거했다.
이전 `StartScreen_River`·`02_Character` 씬은 GUID를 유지해 `Scenes/Sandbox/`로 이동했다.

- 실제 웹캠 4인 인식과 서버 계정·콘텐츠 연동은 이 통합에서 실행하지 못했다(카메라 모듈 전환 코드와 서버 모드 분기만 구현). 서버 맵·캐릭터 `sceneKey`/`assetKey` 등록은 운영 데이터 작업이며 미등록 상태는 UI에 그대로 표시한다.
- 악어 장애물은 203에서 제품 연결했다. 146 패키지(`Art/Characters/CrocodileObstacle`)에서 모델·텍스처·재질·애니메이션·프리팹만 GUID를 유지해 `Art/Obstacles/Crocodile`·`Prefabs/Obstacles`로 가져왔고, 패키지의 `KeyboardRowingBoat`·`RowingPrototypeHud`·`OarObstacleContact`는 가져오지 않았다(보트에는 `IsCrocodileHeld`/`SetCrocodileHeld` 블록만 선별 병합). 책임은 `CrocodileChallenge`(팀별 Idle/Held/Escaped·좌석별 요청·박수 합산, 순수 C#) → `CrocodileEncounter`(접근·잡기·요청·해제·통과, 두 팀 독립) → `CrocodilePresenter`(공유 모델 한 마리의 부상·잠수·물결·물보라)이며, 공통 HUD는 `RaceStageRoot.Crocodile`의 `TeamChanged`/`Notice`를 구독해 팀별 콜아웃에 잡힘(고정)·탈출(일시)을 표시한다. 콜아웃 우선순위는 도착 > 악어 잡힘 > 완주 유예 > 일시 알림이다. 튜토리얼 4단계 악어 연습은 그대로다.
- 아이템 효과(날개·세이렌·번개 화살), 랭킹 화면, 사막 맵은 미구현이다.
- Windows 빌드 실행과 실카메라 검증은 별도 확인이 필요하다.
