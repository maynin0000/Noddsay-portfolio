# 비전 입력 기반 보트 조작 연동 (S15P31A206-179)

아래는 179번 입력·보트 모듈의 구현 및 검사 기록이다. 제품 씬의 현재 실행 방법과
기본 Play의 HUD 자동 진입, 단독 검사 도구의 실행 구분은
[씬 구성·팀 개발 실행 규칙](unity-scene-workflow.md)을 먼저 따른다.

[102번 수신 기반과 모듈 인계](motion-input-handoff.md)를 먼저 따른다. 현재 계약은 Unity 안의 `IMotionSource` C# 이벤트다. 실제 인식 모듈은 아직 없으므로 기본 소스는 **FakeMotionSource(키보드)** 다.

## 지금 실행할 씬

`Assets/_Project/Scenes/Stage01_River.unity`를 열고 **Play** 한다. 두 배, 네 캐릭터, 좌우 카메라, 입력 연결은 씬에 저장되어 있다. 실행할 때마다 메뉴를 누를 필요가 없다.

| 자리 | 배 / 노 | 기본 캐릭터 |
| --- | --- | --- |
| 1P | 1팀 / 왼쪽 | Char01 |
| 2P | 1팀 / 오른쪽 | Char02 |
| 3P | 2팀 / 왼쪽 | Char03 |
| 4P | 2팀 / 오른쪽 | Char04 |

유지 전진 토글은 한 번 누르면 반복 젓기를 켜고 다시 누르면 끄는 개발용 입력이다. 실제 키를 계속 누를 필요가 없다.

기본 키 배치는 `Settings/MotionKeyboardBindings.asset`에 저장되며 자리·키 중복을 검증한다. 키를 바꾸려면 이 에셋을 수정한다. HUD도 같은 설정을 읽는다.

Game 창에 포커스를 두고 `1~4` 전진, `Q/W/E/R` 후진, `A/S/D/F` 유지 전진 토글, `Z/X/C/V` 인식/소실 토글을 쓴다. `H/J/K/L`은 각각 1~4P가 수행한 모션을 보낸다. FakeMotionSource Inspector의 **Simulated Gesture**에서 동작 코드를 고르며 기본값은 숙이기(Bow)다. 요청되지 않은 동작은 성공하지 않는다. 숙이기는 1팀 H·J, 2팀 K·L로 한 사람씩 확인한다. 화면의 **가짜 입력 · 카메라 인식 아님** 표시를 확인한다.

## 에셋과 설정

| 에셋 | 역할 |
| --- | --- |
| `Settings/RowerCharacters.asset` | Char01~08의 로컬 ID와 선택 가능한 캐릭터 프리팹 목록 |
| `Settings/VisionRace.asset` | 기본 4명, 배·카메라·입력 프리팹, 시작 거리, 팀 간격, 기본 화면 모드 |
| `Prefabs/Characters/Char01Rower`~`Char08Rower` | Humanoid 아바타, URP 재질, 앉기 컨트롤러, 캐릭터별 자세 보정 |
| `Prefabs/Motion/VisionRaft.prefab` | 89번 CharacterPairRaft를 기반으로 두 좌석을 명시한 재사용 프리팹 |
| `Prefabs/Motion/TeamBoatCamera.prefab` | Camera·추적·URP 설정. 기존 1인용 HUD를 복제하지 않음 |
| `Prefabs/Motion/VisionInputRig.prefab` | 입력 소스·라우터·영상·드라이버·숙이기 구간·검증 HUD |

위 경로는 `Assets/_Project` 아래다. `noddsay → Characters → Prepare Eight Rower Characters`는 모델의 Humanoid 설정과 목록·누락된 프리팹을 준비한다. 이미 존재하는 캐릭터 프리팹의 위치·포즈는 다시 생성하지 않는다. Char01·02는 89번에서 저장한 포즈와 노 높이를 그대로 사용한다. develop에 추가된 두 FBX는 기존 89번 원본과 바이너리가 같다. Char05·06은 텍스처 파일 이름이 서로 바뀌어 있으므로 각 모델 폴더 안의 실제 BaseColor 파일을 사용한다.

설정 에셋의 기본값을 바꿨으면 **noddsay → Sandbox → Setup Vision Race (2 Rafts + Camera Panels)**로 현재 씬에 반영하고 저장한다. 이 메뉴는 캐릭터 4자리와 팀 참조를 연결하는 편집 도구다. 실제 인식이 시작되는 버튼이 아니다. 이미 지정된 실제 입력 소스는 유지한다. 이전 프로토타입 오브젝트는 비활성 그룹에 보관한다.

런타임 캐릭터 변경은 각 배의 `RaftCrew.Select(side, prefab)`를 메인 스레드에서 부른다. `side=0/1`은 왼쪽/오른쪽이다. 로컬 `char-01`~`char-08` ID는 이 프리팹 목록의 키이며 서버 캐릭터 ID와 자동 대응하지 않는다. UI Flow의 기존 2D 선택 화면·서버의 6개 장식 카탈로그를 8종 3D 모델에 연결하는 작업은 별도다.

## 한 화면 / 분할 화면

기본은 `VisionRaceSettings.defaultView = Split`이다. 저장된 `Vision Input` 오브젝트의 **VisionRaceView / View**에서도 Team1·Split·Team2를 고를 수 있다. 게임의 화면 전환 코드에서는 `VisionRaceView.SetView(...)`를 부른다. MainCamera와 2팀 카메라를 각각 명시적으로 참조하며 분할일 때 각 카메라의 Viewport가 화면 절반을 차지한다. 오디오 리스너는 하나다.

기존 RowingPrototypeHud·ItemRouletteHud는 전체 화면에 그리는 1인용 검증 도구여서 이 씬에서는 비활성화했다. 배의 인벤토리는 각 팀에 남아 있다. 코스 재생성·Keyboard Raft 설정·아이템 재배치 도구가 분할 화면에 다시 1인용 HUD를 연결하지 않도록 수정했다. 코스의 공용 체크포인트 강조는 1팀을 명시적으로 참조한다. 팀별 경기 HUD·순위·결과 흐름을 대체하지 않는다.

## 입력과 숙이기 구간

`IMotionSource → VisionInputRouter → VisionTeamBoatDriver → KeyboardRowingBoat.TryStroke` 경로를 사용한다. 전진·후진·한쪽 젓기·양쪽 젓기의 기존 물리 규칙을 공유한다.

- StrokeDetected는 한 번 젓기다. RowStateChanged의 Forward/Backward는 설정 간격(기본 0.8초)으로 반복하고 None에서 해제한다.
- 인식 소실·영역 이탈·소스 교체/비활성화·판 종료·모션 요청 시 유지 입력과 적용 표시를 해제한다. 회복 후에는 새 입력이 필요하다.
- 변화가 있을 때만 오는 TrackingChanged를 지원하며 GetTracking도 읽는다. 하트비트 만료로 인식을 끊지 않는다.
- 보트가 공중·기절·완주·쿨다운 등으로 거부한 입력은 적용됐다고 표시하지 않는다. 실제 소스가 활성화되면 기존 A/D/Z/C 키보드를 억제한다.
- **VisionLowLogPassage**는 전방 통나무에 접근하는 팀의 두 자리 각각에 Bow를 요청한다. 구간 중에는 노 젓기를 적용하지 않고 접근 속도로 배를 이동시키고 두 사람 확인 후 더 빠른 통과 속도로 전환해, 숙이기와 노 젓기를 동시에 인식할 필요가 없다. 각 Bow 성공 후 그 자리의 숙이기 자세를 유지한다. 둘 다 성공해야 충돌을 피한다. 요청은 통나무에 닿기 약 3초 전(`leadSeconds`)에 낸다: 노 젓기 없이 그 시간 동안 미끄러질 거리(`KeyboardRowingBoat.CoastDistance`, 물 저항·정지 감속, 접근 속도 아래로는 안 떨어짐)에 판정 상자·배 앞쪽 여유(`strikeMargin` 2.5m)를 더해 10~30m 안에서 정한다. 최고 속도 8m/s면 약 16.6m, 느린 배는 약 11.5m. 예전 10m 고정은 요청부터 충돌까지 중앙 1.23초뿐이었는데 11-09~13 실제 경기 20판에서 사람이 요청을 보고 숙이기까지 중앙 1.36초(75% 1.84초)가 걸려, 미리 숙이고 있지 않으면 실패했다. 가짜 입력에서는 1팀은 H와 J, 2팀은 K와 L을 각각 누른다. 한 사람만 입력하면 그 사람만 숙이고, 같은 팀 두 사람이 모두 입력해야 충돌을 피한다.
- 실제 충돌 판정과 실패 시 튕김은 유지하고, **통나무 충돌 기절(0.9초)은 없앴다**(S15P31A206-283, 벽·바위는 S15P31A206-255부터 기절 없음). 기절이 숙이기 요청을 끊어서 부딪힌 뒤 바로 숙인 사람까지 버렸기 때문이다(20판: 부딪힌 순간 못 숙인 144명 중 83명이 1.5초 안에 숙였고, 부딪힌 통나무 91개 중 48개는 요청만 이어졌으면 그 자리에서 통과). 이제 부딪혀도 요청이 이어지고(요청 창 6초), 숙이기가 다 잡히기 전에는 `reboundSeconds`(1.5초) 동안 앞으로 밀지 않아 배가 튕겨 나간 뒤 다시 다가간다. 튕겨 나가는 1.5초 동안만 같은 통나무에 다시 안 부딪히고, 그 사이 다시 앞으로 들어오면(노 젓기·물살) 또 튕겨 나온다. 통과·소실·소스 교체·종료·시간 제한에서 요청과 자세를 정리한다. 설정된 역방향 진입 허용치를 넘겨 후진 중인 배는 구간에 끌어들이지 않는다. 부력·물살에 의한 미세한 역방향 표류는 숙이기 요청을 막지 않는다. 정지했거나 통나무에 걸친 배도 구간 안에서 다시 숙이기를 요청할 수 있다. 만료된 요청은 취소하고 재시도 지연 후 새 ID로 갱신한다. 접근·최대 접근 거리·요청 앞당김 시간·충돌 여유·튕김 대기·통과 거리·접근 해제 여유·접근/확인 후 속도·역방향 진입 허용치·응답/구간 제한·재시도 지연은 입력 프리팹 Inspector에서 조절한다.

가짜 모션 키는 동작 코드와 발생 자리만 전달한다. 팀·좌석 배정과 효과 처리는 기존 게임 입력 경로를 그대로 사용한다. 팀 대상 모션 요청은 같은 팀 두 자리에서 같은 코드를 입력해야 성공하며, 소실·취소·종료 시 부분 입력을 정리한다. 이는 실제 두 사람의 동시 자세 인식을 대신 검증하지 않는다. 13종 코드의 신호를 생성할 수 있어도 실제 게임의 요청과 효과가 연결된 동작만 게임에서 동작한다.

## 팀 카메라 영상

두 칸은 선택 인터페이스 `IMotionPreviewSource.PreviewTexture` 하나를 공유하고 팀별 영역만 잘라 표시한다. 영역은 거울 화면·왼쪽 위 원점의 0~1 좌표다. 제공되지 않으면 라우터의 기본 팀 영역을 사용한다. 표시할 영상이 없으면 이유를 표시한다.

이 인터페이스는 v0.1 핵심 계약과 별개다. FakeMotionSource에서만 VisionCameraFeed의 로컬 웹캠 미리보기를 선택할 수 있고 인식 기능은 아니다. 실제 소스가 선택되면 별도 웹캠을 열지 않는다.

## UI Flow와 검증

Sandbox_UIFlow의 **noddsay → UI Flow (3차) → Add Vision Input**은 2D 모의 경기 연결용이다. RaceScreen은 실제 서버 경기에서 Stroke를 처리하지 않는다. 모의 경기에서도 완주 등으로 거부한 입력은 적용 표시를 하지 않는다. 실제 3D 경기의 시작·중지는 최신 `UIFlowController.GameStartRequested / GameStopped`와 연결해야 한다. 실제 추적기가 장치를 소유할 때는 `UIFlow.useWebcam=false`로 설정한다.

검증 명령:

```powershell
dotnet run --project unity/tests/MotionSignal/MotionSignal.Tests.csproj -c Release
```

Unity에서는 Stage01_River를 Edit 모드로 열고 **noddsay → Sandbox → Review Vision Race**를 실행한다. Play 검사 후 자동으로 Edit 모드로 돌아온다. 기존 씬을 테스트 때문에 저장하지 않는다. 보고서는 `Artifacts/Vision179/review.txt`, 기본 화면과 8종 렌더링은 같은 폴더에 저장한다. 가짜 입력을 지정한 씬에서만 실행한다.

2026-11-03 검증: 순수 C# 46개 통과, 실제 씬 Unity Play 61개 통과. 추가 웹캠 소유권 4개는 제품의 VisionRaceInput·WebcamView와 비활성 레이스 픽스처를 사용하는 별도 Unity 프로젝트에서 통과했다(`Artifacts/Vision179/ui-lease.txt`). UI Flow 전체 화면을 실행한 검증과는 구분한다. 통합 Review 메뉴에도 이 4개 회귀 검사를 포함했다. Unity에서 4명 기본 배치, 두 배 실제 이동, 자리·노 배정, 방향/후진, 유지 입력과 소실/종료 해제, 화면 모드, 오디오, UI 모듈 영상/키보드 옵션별 웹캠 소유권 복원, 8종×양쪽 좌석 Humanoid·노 그립, 숙이기 요청·자동 이동·소실 정리를 확인했다. 실제 CameraMotionSource, 내장 카메라의 4명 동시 인식·자리 유지·영상 품질은 모듈 전달 후 검증한다. 입력 기반의 완료와 실제 인식 완료를 구분한다.

추가 키 입력 검증: 개인별 H/J/K/L 및 13종 모션 코드, 다른 자리·다른 코드 무시, 팀 모션의 두 자리 확인, 소실·만료·취소·종료 정리를 포함해 순수 C# 70개 통과. 실제 FakeMotionSource·VisionInputRouter를 사용한 별도 Unity 컴포넌트 검사 6개도 통과했다(`Artifacts/Vision179/player-gesture.txt`). 기존 공통 G 키는 제거했다.

## 팀별 아이템 구간

배 인벤토리의 Team과 카메라의 RaceTeamCamera는 RaceTeamDefinition 에셋 참조로 연결한다. 기본 팀 에셋은 VisionRace 설정의 teams에 지정하고 입력 프리팹에도 저장한다. 팀 이름·오브젝트 이름·레이어 번호로 분기하지 않는다.

- 실제로 먹힌 상자 하나는 양 팀에서 사라지고 재획득할 수 없다.
- 구간의 획득 기록은 팀 에셋별로 관리한다. A가 가운데 상자를 먹으면 A 카메라에는 구간 전체가 숨겨지고, B 카메라에는 양옆 상자가 남는다.
- B가 남은 상자를 먹으면 B 카메라에서도 구간 전체가 숨겨진다. 같은 팀은 다른 인벤토리로도 같은 구간에서 다시 먹을 수 없다.
- 카메라 렌더링 동안만 표시를 바꾸며, 남은 상자의 충돌 영역은 다른 팀이 획득할 수 있도록 유지한다. 인벤토리가 가득 찼거나 룰렛 중이면 구간을 소비하지 않는다.

별도 Unity 배치 회귀 검사는 `Noddsay.Editor.VisionGameplayRegressionCheck.Verify`다. 현재 씬을 교체하므로 별도 테스트 프로젝트의 batchmode에서만 실행한다. 실제 트리거·두 카메라의 렌더러 표시·팀별 획득·숙이기 만료 및 정지 재시도·다음 장애물·소실 후 복귀·종료 정리 24개를 확인했고 보고서는 `Artifacts/Vision179/items-bow-regression.txt`에 저장한다.

## 구현 구조와 책임

- 입력 소스 교체(Strategy/Adapter): FakeMotionSource와 실제 모듈이 IMotionSource를 구현하고 라우터에 명시적으로 연결된다. 팀별 별도 동작 구현을 만들지 않는다.
- 이벤트 구독(Observer): 공통 라우터의 입력·추적·모션 이벤트를 보트 드라이버와 숙이기 처리기가 구독하고 OnDisable에서 해제한다. HUD는 게임 상태를 읽어 표시한다.
- 요청–응답: requestId, 대상, 허용 코드와 시간 제한을 전달하고 같은 요청의 결과를 받는다. 제한 시간·취소·중복 결과 처리는 게임 책임이다.
- 가벼운 상태 관리: 라운드 enum과 팀별 통과 상태를 사용한다. 숙이기 처리기는 개인 확인·재시도·통과·해제를 소유하고, 두 사람이 확인되면 빠른 통과 속도를 쓴다. 별도 State 클래스 체계는 사용하지 않는다.
- 데이터 설정: ScriptableObject의 팀 정체성·캐릭터 목록·키 바인딩과 프리팹 참조·구간 Inspector 수치를 사용한다. 카메라별 아이템 표시는 공유 렌더링 범위 안에서만 바꾸며 충돌/획득 상태와 분리한다.

현재 입력 프리팹의 기본 접근 속도는 3, 숙이기 확인 후 속도는 7이다. 값은 레벨 조건문이 아니라 프리팹 데이터이며 조절 가능하다. 역방향 진입 허용치는 0.25다. A/B 동시 입력·A의 실패 중 B 유지·B의 다음 구간·확인 후 가속을 추가한 Unity 회귀 검사와, 버전 관리되는 키 에셋의 실제 K/L·다른 키로 변경·중복 거부를 가상 키보드로 검사한다. 별도 결과는 `Artifacts/Vision179/b-team-regression.txt`, `keyboard-regression.txt`에 남긴다.

2026-11-03 추가 검증 결과: 순수 C# 70개, A/B 동시·반복 숙이기와 아이템 Unity 회귀 32개, 가상 키보드 설정 검사 8개 통과. 전체 런타임·Editor C# 컴파일 오류 0개.

키 설정 에셋을 추가하기 전에 열어 둔 씬/Play 상태는 새 참조를 자동으로 받지 못할 수 있다. 2026-11-03 실제 Stage01_River의 FakeMotionSource.KeyboardBindings 참조를 연결하고 씬에 명시적으로 저장했다. 설정이 없거나 유효하지 않으면 HUD에 키 설정 오류를 표시하고 Review Vision Race는 실행을 거부한다. 기존 씬을 이관할 때는 Edit 모드에서 에셋 준비와 Setup Vision Race로 설정 참조를 반영하고 저장한다. 런타임의 경로 검색이나 기본 키 하드코딩으로 대체하지 않는다.

현재 열린 씬을 대상으로 `VisionLiveKeyboardCheck`가 임시 가상 키보드 이벤트를 큐에 넣어 FakeMotionSource.Update → 라우터 → 네 노의 입력 횟수 증가를 검사한다. 이 검사는 씬에 키 설정 참조가 없으면 시작하지 않으며, 종료 시 원래 키보드를 복원한다. 실제 검증 결과는 `Artifacts/Vision179/loaded-scene-keyboard.txt`에 남긴다.
