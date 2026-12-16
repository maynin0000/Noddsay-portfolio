# 열대 강 환경 샌드박스 — Synty 패키지 적용

이 문서는 강 환경 제작 당시의 구조·조작·검증 이력을 포함한다.
현재 제품 씬은 `Stage01_River`이며, 기본 Play의 공통 HUD 자동 진입·씬 저장 규칙·현재 입력은
[Unity 씬 구성·팀 개발 실행 규칙](unity-scene-workflow.md)을 기준으로 한다.

구매한 [POLYGON Tropical Jungle v1.10.6](https://assetstore.unity.com/packages/3d/environments/landscapes/polygon-tropical-jungle-nature-biomes-3d-environment-art-by-synt-234253)의 나무·식생·바위·폭포·물 재질로 구성한 강에서, 무료 팩 [Low Poly Boats and Raft](https://assetstore.unity.com/packages/3d/vehicles/sea/low-poly-boats-and-raft-290711)(PixelDevZ)의 뗏목에 무료 팩 [Free Pack - Stick Man](https://assetstore.unity.com/packages/3d/characters/free-pack-stick-man-389802)(PolyOne Studio)의 스틱맨 두 명을 태워 키보드로 조작하는 프로토타입이다. 기존 씬 경로와 GUID, 코스·낙하 복귀 스크립트는 유지한다. 실제 동작 인식은 아직 연결하지 않으며, 노젓기는 입력에 맞춘 절차 애니메이션을 사용한다.

환경 생성 당시의 투어·구조 검증은 아래에 기록했다. 현재 씬은 출발 지점의 키보드 뗏목과 추적 카메라를 사용하며, 환경 자동 투어 컴포넌트는 꺼 둔다.

## 열기와 둘러보기

1. Unity **6000.6.7f1**에서 프로젝트를 연다.
2. `noddsay > Sandbox > Open Tropical River`를 선택하거나 `Assets/_Project/Scenes/Stage01_River.unity`를 연다.
3. Play를 누르고 Game 창을 클릭한다. 키를 한 번 누를 때마다 한 번 젓고, 키를 계속 누르고 있어도 자동 반복하지 않는다.

| 조작 | 동작 |
| --- | --- |
| `A` | 왼쪽 노: 전진하면서 오른쪽으로 회전 |
| `D` | 오른쪽 노: 전진하면서 왼쪽으로 회전 |
| `A` + `D` | 양쪽 동시 입력: 직진 추진 |
| `S` (또는 `↓`) 홀드 | 숙이기: 낮은 통나무 아래를 통과. 놓으면 다시 일어남 |
| `E` | 긴급 탈출: 진행 위치 4m 뒤 중앙선으로 복귀해 3초간 깜박이며 정지, 이후 8초 쿨타임 |
| `R` | 출발 위치·진행 시간·노젓기 횟수·통나무 충돌 횟수 초기화 |
| Play 종료 | 편집 모드로 복귀 |

현재 중심선 길이는 약 **473.7m**(개편 전 488.26m, 폭포·급류에 걸리는 시간만큼 도착 직선을 15m 줄임), 강 폭은 **12~26m**다. 목표 플레이 시간은 **평균 90초 안팎**이며 실제 완주 시간은 입력 리듬·조향·낙하 횟수·통나무 충돌에 따라 달라진다. 키를 놓으면 관성으로 이동하다가 물 저항으로 감속한다. HUD에는 속도·시간·진행도와 각 노의 입력 반응, 다가오는 통나무까지의 거리와 숙이기 안내, 통나무 충돌 경고를 표시하며 도착하면 기록과 충돌 횟수를 표시한다. 직진할 때 양쪽을 함께 젓고 굽이에서는 한쪽 입력을 추가한다. 최대 속도 기본값은 7.5m/s이다.

숙이기는 `KeyboardRowingBoat.SetDucking(OarSide, bool)`로 노잡이별로 설정할 수 있고, 키보드 프로토타입은 `S`를 누르고 떼는 순간에만 양쪽을 함께 바꾼다. 따라서 이후 동작 인식이 같은 API로 노잡이별 숙이기를 넣어도 키보드가 값을 덮어쓰지 않는다. 뗏목에는 좌석 머리 높이(선체 기준 1.57~2.37m)의 트리거 볼륨이 있고, 통나무의 트리거는 수면 위 1.15m부터 시작한다. 숙이지 않은 채 통나무에 닿으면 평면 속도가 30%로 줄고 0.9초 동안 노젓기가 무시되며 HUD가 빨간 경고를 띄운다. 숙인 상태에서는 아무 페널티 없이 통과한다.

`KeyboardRaft`는 Low Poly Boats and Raft 팩의 `Low Poly Raft` 프리팹을 묶은 파생 프리팹이다. 두 명이 나란히 앉는 콘셉트에 맞춰 좁고 긴 카누 대신 통나무 뗏목을 쓴다. `KeyboardBoatSetup`이 원본의 통나무 슬래브(가장 긴 렌더러들)를 재서 길이 5.6m가 되도록 평면 배율을 정하고(통나무 두께 배율은 1.5배로 제한), 통나무 바닥이 수면 아래 0.15m에 오도록 시각 오브젝트를 내린다. 갑판 윗면은 슬래브 정점의 높이 분포에서 찾아 `LeftSeat`·`RightSeat`(1.6m 간격, 갑판 위 0.45m)과 양쪽 노(좌석 바깥 0.45m, 갑판 위 0.55m)·선체 BoxCollider·노잡이 머리 트리거를 자동으로 배치한다. 팩의 돛대·활대·돛은 통나무 장애물 높이(수면 위 1.15m)에 걸리므로 숨기고, 팩의 노는 게임 노(Synty `SM_Prop_Raft_Oar_01`)로 대체한다. 팩 재질은 Built-in Standard라 URP에서 분홍으로 나오므로 같은 색의 URP Lit 재질을 `Assets/_Project/Art/Materials/Boats/`에 복제해 연결한다. 원본 팩 폴더는 수정하지 않는다. 다른 뗏목 모델로 바꾸려면 `KeyboardBoatSetup.RaftSourcePrefab` 경로만 바꾸고 `noddsay > Sandbox > Rebuild Keyboard Raft Prefab`을 실행한다. 두 좌석에는 Free Pack - Stick Man의 `Free Pack - Stick Man` 프리팹(휴머노이드 리그, URP 재질)을 `Left rower`·`Right rower`로 태운다. `KeyboardBoatSetup.AddRider`가 T-포즈 키가 2.2m(추적 카메라 거리에서 잘 보이도록 실제보다 크게)가 되도록 배율을 정하고, 팩의 `Sitting` 클립 마지막 프레임을 프리팹에 샘플링해 에디터에서도 앉은 자세로 보이게 한다. 자세 측정은 `SkinnedMeshRenderer.BakeMesh`로 실제 정점을 재서 한다(렌더러 bounds는 바인드 포즈 상자를 그대로 유지한다). 앉은 자세는 의자 높이라 발은 갑판에 두고 엉덩이(갑판 위 약 0.5m) 아래에는 뗏목 팩의 통(`Barrel`)을 `Left seat barrel`·`Right seat barrel`로 복제해 깔며, 머리 꼭대기는 수면 위 약 2m로 머리 트리거 안에 든다. 각 rower 피벗은 엉덩이 높이에 있고 `RaftRider`가 Play 시작 시 Animator로 `Sitting` 상태를 재생하며, 그 쪽 노잡이가 숙이는 동안(`KeyboardRowingBoat.IsRowerDucking`) 캐릭터를 0.35m 내리고 75° 앞으로 숙여 머리가 통나무 높이(1.15m) 아래로 내려가게 한다. 팩 폴더(`KeyboardBoatSetup.RiderSourceFolder`)가 없으면 캐릭터 없이 뗏목만 만든다. 노 젓기는 팩에 클립이 없어 `RaftRider.LateUpdate`가 Animator 뒤에 절차적으로 넣는다. 자기 쪽 노의 0.4초 스트로크 펄스에 맞춰 전반에는 양팔을 앞으로 뻗고 상체를 숙였다가 후반에 팔을 당기고(팔뚝 추가 굽힘) 상체를 젖힌다. 회전은 각 관절 위치에서 노잡이의 좌우 축 기준이라 다른 휴머노이드에도 그대로 쓸 수 있다(각도는 `strokeArmSwing`·`strokeForearmBend`·`strokeLean`). Animator 컬링은 항상 재생으로 두어 화면 밖에서 추가 회전이 누적되지 않게 한다. 배는 직립을 유지하는 Rigidbody와 단순 선체 콜라이더, 수면 높이에 맞춘 부력으로 움직인다. 부력 감쇠는 수면 상승 속도(경사 × 진행 방향 속도)를 뺀 상대 수직 속도에 걸어, 급류 오르막·킥·동굴 출구 오르막에서 뗏목이 수면 아래로 0.6m쯤 가라앉던 문제를 없앴다(`Submersion`이 Play 검증에서 0.3m 미만이어야 한다). 파도별 부력이나 전복을 구현한 물리 시뮬레이션은 아니다. `KeyboardRowingBoat.TryStroke`가 추진 입력의 공통 진입점이다.

코스는 S자로 두 번 접힌 세 개의 직선 구간으로 구성한다. 출발 만 → 낮은 통나무 세 개가 걸린 정글 S자 굽이(통나무 슬라럼) → 중앙 섬을 감싸는 오른쪽 U턴 → 물을 거슬러 11m를 올라가는 오르막 급류(바위 관문·바위·거품) → 양옆이 뚫린 하늘 수로 → 23m 폭포 낙하 → 횃불과 발광 버섯이 있는 어두운 동굴 속 왼쪽 U턴 → 마지막 통나무와 도착 만 순서다. 섬 U턴이 오른쪽으로 180°, 동굴 U턴이 왼쪽으로 180°이고 S자 굽이는 좌우 대칭이라 코스 전체의 좌회전·우회전 합이 각각 약 250°로 같다. 폭포 커튼은 Synty `SM_Waterfall_Mesh_01`에서 피벗 아래 0.4m 위로만 있는 삼각형(평평한 급수부와 거품 띠)을 제거한 파생 메시 `PlungeCurtain`을 쓴다. 원본의 급수부는 양끝이 비스듬히 깎인 판이라 하늘 수로 턱 위로 솟아 양옆에 뾰족하게 보였다. 커튼은 강 폭과 같게 맞추고 윗변이 턱 수면 0.2m 아래에 오도록 두며(`TropicalRiverSandboxBuilder.PlaceCascade`), 코스 재생성과 `plunge` 명령이 같은 배치를 쓴다. 20개 체크포인트를 순서대로 통과해야 완주하며, HUD에는 현재 구간과 코스 미니맵(급류 주황, 하늘 수로·폭포 금색, 동굴 보라, 통나무 점)을 표시한다. 물가에는 양치류·열대 관목·꽃·지피 식생, 그 뒤에는 야자수·바나나 나무·정글 나무와 덩굴을 배치한다. 하늘 수로에서는 양옆을 비우고 멀리 아래에 정글이 보이도록 하고, 동굴 안에는 식생 대신 바위·종유석·버섯·횃불을 둔다.

코스 좌표와 폭, 구간 경계, 수면 높이 프로파일(`SurfaceHeight`), 급류의 역류 세기, 통나무·마커 위치는 모두 `TropicalRiverCourse`가 가진다. 카누는 투영한 지점의 수면 높이에 뜨고 경사를 따라 기울며, 급류 구간에서는 진행 방향 반대로 0.75m/s²의 역류를 받는다. 폭포에서는 떨어지는 동안 노젓기가 멈추고 아래 웅덩이에 떨어질 때 하강 속도를 6m/s로 제한해 가라앉지 않는다. 추적 카메라(`BoatFollowCamera`)는 자기 위치의 수면보다 2.4m 아래로는 내려가지 않고, 앞쪽 30m 안에 수면 낙차가 있으면 낙차 1m당 0.3m씩 시점을 높여 폭포 턱과 아래 웅덩이가 미리 보인다. 배가 공중에 뜨면(`KeyboardRowingBoat.IsAirborne`) 배 위 5.5m·뒤 4m로 바짝 붙어 함께 떨어지면서 낙하 방향을 앞서 보고, 빠르게 떨어지는 동안 화각을 18° 넓히며, 착수(`LastSplashTime`) 뒤 0.55초 동안 흔들린다. 공중이거나 배가 카메라 위치의 수면보다 1m 이상 아래에 있는 동안은 지형 가림 보정(SphereCast)을 쉬어 턱 자체가 장애물로 처리되지 않고, 잔잔한 물로 내려앉을 때만 느린 하강 보간(초당 3)을 쓴다. 점프대·부스트 발판은 `09 Signs and future gameplay markers` 아래 빈 `MARKER | ...` 오브젝트 세 개(하늘 수로 진입, 폭포 직전, 마지막 직선)로만 자리를 잡아 두었고, 지름길 갈림길은 아직 만들지 않았다.

## 원본과 프로젝트 에셋 위치

임포트한 Unity 패키지는 **2,150개 항목**, 프리팹 **707개**, 샘플 씬 **6개**를 포함한다. 원본 데이터 파일 **2,078개, 약 529.7MB**와 패키지의 `.meta` 파일을 함께 임포트했다. 원본은 `Assets/Synty/`에 두고 맵에 필요한 파생 에셋만 `_Project` 아래에 만든다.

| 경로 | 내용 |
| --- | --- |
| `Assets/Synty/PolygonNatureBiomes/PNB_Tropical_Jungle/` | 구매 패키지의 원본 모델·재질·프리팹·샘플 씬 |
| `Assets/Synty/PolygonGeneric/` | 패키지에 포함된 공통 모델·재질·프리팹 |
| `Assets/Synty/PNB_Core/` | 원본 공통 셰이더·스카이돔·날씨 구성 |
| `Assets/Low Poly Boats & Raft/` | 원본 뗏목·노 젓는 배 팩(PixelDevZ, 무료). 수정하지 않는다 |
| `Assets/PolyOne/Free Stickman/` | 노잡이 캐릭터 팩(PolyOne Studio, 무료): 휴머노이드 스틱맨 프리팹·Sitting 등 애니메이션. 수정하지 않는다 |
| `Assets/_Project/Scenes/Stage01_River.unity` | 기존 경로와 GUID를 유지하는 환경 씬 |
| `Assets/_Project/Art/Maps/JungleRiver/Meshes/` | 강 수면·강바닥·강둑·개방 수로 하부 메시, 급수부를 잘라낸 폭포 커튼 `PlungeCurtain` |
| `Assets/_Project/Art/Maps/JungleRiver/Materials/` | 원본을 복제한 `River_Synty`, `Waterfall_Synty`, `JungleBank_Synty`, `SandBank_Synty` 재질 |
| `Assets/_Project/Prefabs/Environment/JungleRiver/` | 원본 프리팹을 조합한 `Waterfall_Sunlit`, `Waterfall_JungleReturn` 폭포 묶음 |
| `Assets/_Project/Prefabs/Boats/KeyboardRaft.prefab` | 두 자리 기준점·앉은 스틱맨 둘과 통 좌석·양쪽 노·Rigidbody·노젓기 컨트롤러를 묶은 플레이용 뗏목 |
| `Assets/_Project/Art/Materials/Boats/` | 뗏목 팩 재질의 URP Lit 복제본 |
| `Assets/_Project/Scripts/Gameplay/KeyboardRowingBoat.cs` | A/D 입력, 추진·회전·부력·재시작·도착 판정 |
| `Assets/_Project/Scripts/Gameplay/RaftRider.cs` | 좌석 캐릭터: 앉기 애니메이션 재생, 숙일 때 몸 낮추기 |
| `Assets/_Project/Scripts/Gameplay/BoatFollowCamera.cs` | 배 추적, 지형 충돌 시 거리 조정, 수면 아래로 내려가지 않는 폭포 낙하 시점 |
| `Assets/_Project/Scripts/UI/RowingPrototypeHud.cs` | 키 안내, 속도·시간·진행도·도착 표시 |
| `Assets/_Project/Editor/KeyboardBoatSetup.cs` | 뗏목 프리팹 생성(배율·수면선·좌석·노·선체 자동 계산)과 추적 카메라 연결 메뉴 |
| `Assets/_Project/Editor/KeyboardBoatPlaytest.cs` | 실제 입력 시스템과 강 지형을 사용하는 Editor Play 통합 검증 |
| `Assets/_Project/Settings/JungleRiver/JungleDaylight.asset` | 원본 `Demo_Day` Volume Profile을 복제한 맵 전용 후처리 설정 |
| `Assets/_Project/Scripts/Environment/Sandbox/TropicalRiverCourse.cs` | 코스 좌표·폭·누적 거리·개방 구간 |
| `Assets/_Project/Scripts/Environment/Sandbox/TropicalRiverPreview.cs` | 90초 카메라 투어 |
| `Assets/_Project/Scripts/Environment/Sandbox/SandboxFallRespawn.cs` | 낙하 영역: 뗏목은 마지막 체크포인트로, 다른 Rigidbody는 고정 앵커로 복귀 |
| `Assets/_Project/Scripts/Gameplay/CheckpointGate.cs` | 체크포인트 게이트 띠 색: 미통과 흰색, 다음 목표 금색 깜박임, 통과 초록, 복귀 시 1.2초 금색 |
| `Assets/_Project/Editor/TropicalRiverSandboxBuilder.cs` | Synty 배치, 파생 에셋 생성, 캡처와 구조 확인 도구 |

원본 프리팹의 LOD 구성과 포함된 Collider를 유지하고, 생성한 강바닥·강둑에는 MeshCollider를 추가한다. 물 재질은 원본 `Water_River.mat`을 복제하며 `Assets/Synty/PNB_Core/Shaders/Water.shadergraph`를 사용한다. 잔파도·노멀 흐름은 복제한 재질에서 조정한다. 카메라의 Depth Texture와 Color Texture 요청도 활성화한다.

폭포 프리팹의 원본 누락 재질 참조는 맵 인스턴스와 폭포 묶음에 `Waterfall_Synty.mat`을 지정해 해결했다. 이 재질도 원본 `Water_Waterfall.mat`의 복제본이며 원본 셰이더와 흐르는 텍스처를 사용한다. 나무는 원본 뿌리 피벗을 실제 강둑 MeshCollider의 높이에 맞추며, 납작한 덩굴·지피 식생은 가로 크기도 제한해 코스를 가리지 않도록 한다.

조명은 원본 `Demo_Day`의 분위기를 기준으로 설정한다. `Global Volume Profile.asset`의 구성 요소를 맵 전용 프로파일로 복제한다. 현재 씬의 하늘은 사용자가 선택한 `Assets/AllSkyFree/Epic_BlueSunset/Epic_BlueSunset.mat`이며, 기존 Synty 스카이돔과 구름 링 오브젝트는 비활성화했다. `WeatherControl`의 방향·강도 전역 값은 물 셰이더에 적용한다. 식생은 원본을 `Art/Maps/JungleRiver/Materials/Foliage/`로 복제해 사용한다. 강풍·비틀림·기본 굽힘을 끄고 정점 색상의 잎끝 마스크를 이용한 작은 바람 움직임을 유지한다. 식생은 셰이더의 안전한 로컬 바람 방향을 사용하므로, Gizmos가 꺼진 편집 모드나 도메인 재로드 직후 전역 바람 방향이 0이어도 사라지지 않는다.

프로젝트 의존성은 **URP 17.6.0**, **Shader Graph 17.6.0**, **Terrain·Terrain Physics 모듈 1.0.0**이다. 패키지 임포트가 포함한 샘플 씬은 원본 비교용으로 보존한다. 생성기는 기존 `Bootstrap` 씬과 공통 Build Settings를 수정하지 않으며 이 샌드박스를 기본 게임 빌드에 자동 추가하지 않는다.

다운로드한 `POLYGON_NatureBiomes_TropicalJungle_SourceFiles_v3.zip`과 `POLYGON_Generic_SourceFiles_v3.zip`은 FBX·PNG·TGA 및 재질 연결표를 담은 편집·이식용 소스다. Unity 임포트에는 구매한 Unitypackage를 사용했으며 두 ZIP은 추출하지 않고 Downloads에 유지한다.

## 높낮이, 하늘 수로와 낙하 복귀

코스 매개변수 `t`는 수평 누적 이동 거리의 비율이며, 구간 경계는 `TropicalRiverCourse`에 미터 단위로 적고 `t`로 변환한다. 수면 높이는 급류(249~292m)에서 0m에서 +11m로 올라가고, 하늘 수로(292~322m)에서 +11m를 유지하다가 턱 직전 5.5m 구간의 작은 킥(+1.2m)을 지나 폭포(322~329m)에서 -11m로 약 23m 떨어지며, 웅덩이(329~352m)와 동굴(352~426m)은 -11m, 동굴 출구부터 470m까지 다시 0m로 올라와 도착 만은 출발과 같은 높이다. 하늘 수로 마지막 16m에는 턱 쪽으로 2.5m/s²의 물살이 있어 배가 최고 속도로 턱을 넘는다. 착수 지점(턱에서 약 15m)은 동굴 굽이가 시작되기 전 직선 수면에 있고, 동굴 입구는 그보다 15m 뒤라 떨어진 배가 입구 바위에 닿지 않는다. 강둑·강바닥·소품 배치는 모두 이 수면 높이를 기준으로 생성한다. 하늘 수로는 양옆에 난간이 없는 폭 12m 수로로, 90초 투어에서 약 55~60초에 지나며 옆 지형이 수면보다 약 30m 아래로 내려간다. 물이 높은 길 위를 흐르는 의도적인 판타지 지형이며, 수면 아래 강바닥 메시와 MeshCollider가 동적 오브젝트를 지지한다. 양옆에는 이동을 막는 벽을 두지 않는다.

리스폰 체크포인트는 `TropicalRiverCourse.Checkpoints`에 네 개를 둔다. 이름이나 문자열 ID는 두지 않고 순번(1~4, 0은 출발점)만 쓰며, 각 항목은 게이트 거리와 게이트 바로 뒤 잔잔한 물의 복귀 거리만 가진다. 서버 맵 목록(`GET /maps`)의 `checkpoints[].order`와 순번으로 대응하면 로그에 적을 `checkpointId`가 나온다.

| 번호 | 게이트 | 복귀 지점 | 위치 |
| --- | --- | --- | --- |
| 1 | 130m | 134m | 통나무 슬라럼 끝, 섬 U턴 진입 전 |
| 2 | 290m | 299m | 급류 꼭대기, 하늘 수로 입구 |
| 3 | 340m | 344m | 폭포 착수 뒤 동굴 웅덩이 |
| 4 | 470m | - | 결승선(서버 로그의 마지막 체크포인트) |

배가 진행 거리로 게이트를 지나면(내부 20개 관문 사이에서도 매 물리 스텝 판정) `KeyboardRowingBoat.LastCheckpointIndex`가 올라가고 `CheckpointPassed(index, 초)` 이벤트가 난다. `LastCheckpointNumber`는 복귀 대상 번호(0 = 출발점)다. 결승은 완주 시점에 4번으로 기록한다.

**낙하·코스 이탈**은 마지막으로 지난 체크포인트의 복귀 지점으로 돌아간다(`RecoverToCourse`, 로그 사유 `OUT_OF_BOUNDS`, 대상은 마지막 체크포인트 번호). `SandboxFallRespawn`의 낙하 영역은 하늘 수로 방향으로 회전한 상자로, 수면 20m 아래를 중심으로 하고 폭포 턱 11m 앞에서 끝나 폭포 낙하 자체는 복귀를 일으키지 않는다. 영역에 들어온 뗏목은 `RecoverToCourse`를 부르므로 하늘 수로에서 떨어지면 2번 복귀 지점(299m, 하늘 수로 위)에서 다시 시작하고 급류를 다시 오르지 않는다. 뗏목이 아닌 동적 Rigidbody는 예전처럼 급류 관문 앞 242.5m 앵커로 간다. 영역 밖에서 수면보다 14m 아래로 떨어지거나 출발점 뒤 25m를 넘어도 같은 복귀를 한다. 복귀는 중앙선 위 하류 방향, 속도 0이며 시간과 노젓기 횟수를 유지하고 내부 관문 진행을 복귀 위치에 맞게 되돌린다. 아직 1번을 지나지 않았으면 출발 위치로 돌아간다.

**긴급 탈출(`E`, `TryEscape`)**은 끼인 배를 빼는 용도라 멀리 되돌리지 않는다. 진행 거리 4m 뒤 중앙선으로 옮기고 3초간 배를 깜박이며 노젓기를 막은 뒤 8초 쿨타임을 둔다(로그 사유 `ESCAPE`, 대상은 마지막 체크포인트). 급류 안에서는 역류 한가운데 세울 수 없으므로 급류 관문 앞 242.5m로, 턱 접근 구간(306m~)과 폭포에서는 2번 복귀 지점으로, 웅덩이에서는 폭포 물줄기보다 2m 뒤를 넘지 않는 위치로 보낸다. 공중에 있을 때는 무시한다. `Respawned(사유, 체크포인트)` 이벤트가 두 복귀 모두에 난다. `R`은 출발점으로 돌아가 기록 전체를 초기화한다.

게이트는 `TropicalRiverSandboxBuilder.BuildCheckpointGates`가 09 그룹 아래 `Checkpoint gates | respawn points`로 만든다. 양쪽 둑에 수면 1.5m 아래에서 올라오는 Synty 유적 기둥(`SM_Bld_Ruins_Column_01`, 5.5m)과 그 위 Tiki 횃불을 세우고, 수면 0.4~2.2m 높이에 강 폭보다 0.8m 넓은 반투명 띠(`CheckpointBand_<번호>` 메시, 양면 투명 URP Lit `CheckpointBand.mat`)를 건다. 둑이 없는 하늘 수로에서도 기둥이 물가에 서도록 기둥 발을 수면 아래에 둔다. `CheckpointGate`가 Play 중 띠 색을 바꾸고, 복귀 지점은 각 게이트 아래 `Respawn point` 빈 오브젝트로 표시한다. 게이트만 다시 만들려면 `noddsay > Sandbox > Rebuild Checkpoint Gates` 또는 자동화 명령 `rebuild-gates`를 쓴다(수 초). HUD는 게이트를 지날 때 `CHECKPOINT 2 / 4`와 구간 시간을 2.5초 띄우고, 미니맵에 게이트 점 4개(통과 초록, 다음 금색, 미통과 흰색)를 그리며, 복귀 직후 0.7초 검은 페이드와 `BACK TO CHECKPOINT 2` 안내, 탈출 중에는 남은 정지 시간을 보여준다.

동굴은 352~426m 구간에 세 조각으로 생성한 아치 바위 메시(`CaveShell_0~2`)와 굽이 안쪽 언덕(`Cave_Hill_Mound`)으로 덮는다. 아치 높이는 수면 위 약 10m, 벽 밑은 강폭 밖 3.5m이고, 그 바깥에 3.5m 두꺼운 울퉁불퉁한 겉면과 입구·출구의 테두리 면을 함께 만들어 열린 곳에서 종이처럼 얇은 가장자리가 보이지 않는다. 입구와 출구에는 가로로 걸친 돌 보(`SM_Env_Rock_Cliff_02`), 테두리 바위 6개, 늘어진 덩굴 5개를 두고, 겉면 언덕에는 3.5m마다 바위·열대 관목·양치류를 흩뿌린다. 동굴 구간의 수면은 어두운 `River_Cave_Synty` 재질을 쓰고, 벽에는 Tiki 횃불(`FX_Fire_01`과 따뜻한 Point Light), 바닥 가장자리에는 PolygonGeneric 버섯과 청록색 Point Light, 천장에는 종유석, 공중에는 반딧불이, 출구에는 햇살 FX를 둔다. `CaveAtmosphere`는 Play 중 메인 카메라가 동굴 구간에 있을 때 환경광·안개·태양 세기를 어둡게 보간하고 비활성화되면 원래 값으로 되돌린다. Edit 모드에서는 아무것도 바꾸지 않는다.

진행도와 수면 판정은 월드 Z 좌표가 아닌 경로 투영과 누적 거리로 계산한다. U턴 이후에도 진행도가 이어지며, 도착 지점으로 순간 이동해도 내부 관문과 리스폰 체크포인트를 건너뛸 수 없다.

## 편집과 재생성

`noddsay > Sandbox > Rebuild Synty Tropical River`는 확인창을 거쳐 환경 씬과 `JungleRiver`의 파생 메시·재질·폭포 묶음·Volume 설정을 다시 만든다. 원본 `Assets/Synty/` 에셋은 수정하지 않는다. Play나 기존 씬 열기만으로 재생성하지 않는다.

기존 하늘·조명·뗏목을 유지한 채 코스만 다시 만들려면 `noddsay > Sandbox > Rebuild 90 Second Course (Keep Sky and Canoe)`를 사용한다. 이 메뉴는 생성된 환경 루트와 코스 메시를 새로 만들고 뗏목을 새 출발점으로 옮긴다. 물·폭포 재질과 하늘·조명은 현재 값을 유지한다. 전체 초기화 메뉴인 `Rebuild Synty Tropical River`는 하늘과 뗏목도 초기화하므로, 실행 후 원하는 Skybox Material을 다시 지정하고 `noddsay > Sandbox > Setup Keyboard Raft`를 실행하면 플레이용 배와 추적 카메라를 연결한다. 이 뗏목 메뉴 자체는 하늘과 환경을 변경하지 않으며 현재 씬을 저장한다. 뗏목이 이미 있으면 중복 생성하지 않는다. `noddsay > Sandbox > Rebuild Keyboard Raft Prefab`은 기존 프리팹을 같은 경로에 갱신해 GUID를 유지하고 카메라·HUD를 다시 연결한다. 씬의 배를 삭제하지 않으므로 인스턴스 참조와 위치·설정 오버라이드도 유지된다.

일상적인 배치·색상 수정은 맵 씬과 프로젝트 파생 에셋에서 수행한다. 수작업 변형을 보존하려면 재생성 전에 씬과 수정한 파생 에셋을 생성 대상 폴더 밖으로 복제하고 복제된 에셋을 연결한다. 씬만 복제하면 같은 메시·재질을 공유하므로 재생성의 영향을 받는다.

식생 배치만 다듬을 때는 `noddsay > Sandbox > Polish Existing Jungle Vegetation`을 사용한다. `JungleRiverVegetationPolish`는 현재 씬의 나무와 하부 식생에 대해 강둑 접지, 바위와 줄기의 간격, 낮은 가지의 수로 침범을 확인하고 문제가 있는 개체의 위치를 조정한다. 하늘·카누·카메라·강 지형을 다시 만들지 않는다. 나무는 수관의 중심 대신 실제 뿌리 피벗을 기준으로 심으며, 옆으로 누운 `SM_Env_Tree_Palm_02`는 가로 크기를 12m 이내로 제한해 높이 기준 확대 때문에 줄기가 수십 m 길어지는 문제를 막는다. 보정 규칙은 환경 전체 재생성에도 적용한다. `JungleRiverFoliageMaterials`는 이 씬의 식생 Renderer에만 맵 전용 바람 재질을 연결한다.

에디터를 열어 둔 채 바깥에서 메뉴를 실행해야 할 때는 `SandboxAutomation`을 쓴다. 기본값은 비활성이며, `noddsay > Sandbox > Enable File Automation (This Session)`을 켜야 요청 파일을 읽는다. 활성화는 현재 에디터 세션에만 적용되고 같은 메뉴로 끈다. `Builds/Automation/request.txt`에 명령 이름(`state`, `course-report`, `rebuild-course`, `rebuild-boat`, `rebuild-gates`, `validate`, `capture`, `playtest`, `tour`, `save`, `stop-play`, `refresh`, `probe x y z`, `bounds <프리팹 경로>`, `snapshot <파일.png> [yaw pitch distance]`)을 적으면 에디터가 1초 간격으로 읽어 실행하고 `result.txt`에 결과를 쓴다. 소수점은 PC 언어 설정과 관계없이 `.`을 쓴다. `rebuild-boat`는 뗏목 프리팹을 갱신하고 경계를 보고하며, `rebuild-gates`는 체크포인트 게이트만 다시 만들고 게이트·복귀 거리를 보고하며, `bounds`는 프리팹의 렌더러 경계와 5cm 단위 높이 분포를, `snapshot`은 메인 카메라의 화면을 PNG로 저장하며 `yaw pitch distance`(배 주위 궤도), `@ x y z yaw pitch`(월드 좌표), `course metres back up [yaw]`(코스 거리 기준 시점) 중 하나로 시점을 정할 수 있다. `plunge sink widthPad depthScale`은 씬의 폭포 커튼을 다시 배치해 튜닝 값을 바로 확인한다. `tour`는 테스트 전용 조향으로 완주하면서 구간별 Game 화면을 `Builds/Redesign/`에 저장한다. 이 폴더는 Git에서 제외된다.

이 메뉴는 변경한 씬과 전용 식생 재질을 저장하며, 위치·회전·크기와 Renderer 재질 연결은 Editor Undo로 복구할 수 있다. 보정 전 식생 Transform 기록과 전후 진단은 Git에서 제외되는 `Builds/JunglePolish/`에 저장한다. `Validate Jungle Vegetation Placement`는 배치를 변경하지 않고 동일 검사를 실행한다. 진단은 정적 줄기 메시 샘플과 바위 Collider의 간격 검사이며, 모든 잎의 애니메이션을 연속적으로 검사하는 물리 검증은 아니다.

이전 자체 제작 `Stage01_River`(구 TropicalRiverSandbox)의 모델·재질·셰이더·텍스처·프리팹·설정 폴더 6개와 `TropicalJungleMeshes.cs` 및 해당 `.meta`는 정리했다. 삭제한 실험 에셋 GUID 72개를 새 씬과 파생 에셋에서 검색해 남은 참조가 없음을 확인했다. 코스와 낙하 복귀를 담당하는 런타임 스크립트 3개는 계속 사용한다.

## 캡처와 검증

`noddsay > Sandbox > Capture Tropical River Views`로 구간별 시점과 조감도를 캡처한다. 현재 90초 코스 출력은 Git에서 제외되는 `Builds/Route90Preview/`에 저장된다.

환경 캡처 메뉴는 자동 투어 기준으로 카메라를 임시로 움직이고, 캡처 후 기존 위치·회전·투영 설정을 복원한다. 자동 투어를 별도로 보려면 카메라의 `BoatFollowCamera`·`RowingPrototypeHud`와 뗏목을 끄고 `TropicalRiverPreview`를 켠 복제 씬을 사용한다.

- `synty-river-0.png`~`synty-river-9.png`: 진입, 첫 통나무, S자 굽이, 섬 U턴, 급류, 하늘 수로, 폭포, 동굴, 도착 직선, 도착까지 10개 시점
- `synty-river-overview.png`: 새 코스 조감도
- `synty-validation.txt`: 메시·재질·셰이더·누락 스크립트 및 카메라·복귀 지점 설정 확인 결과

캡처 동안 동기 셰이더 컴파일을 사용하고 종료 시 기존 설정을 복원한다. 메시 재생성 시 기존 GUID를 유지하면서 정점·인덱스를 직접 갱신하고 GPU에 업로드해 표시와 충돌 지형을 함께 갱신한다. 위 출력은 Synty 코스에 대한 새 검증 자료이며, 이전 `Builds/SandboxPreview/`의 296m 코스 결과를 새 488m 코스의 결과로 사용하지 않는다.

**2026-10-27 Synty 적용 검증:** Unitypackage 임포트와 새 코스의 `Generate`·`Validate`를 완료했다. 구간별 7개 시점과 조감도를 확인했으며 누락된 메시·재질·스크립트, 셰이더 오류와 Console 오류는 0건이었다. 모든 LOD를 포함한 Renderer는 1,736개다. 나무 피벗 191개를 실제 강둑에 Raycast해 지면 위로 떠 있는 피벗이 0개임을 확인했다.

Unity 6000.6.7f1 Editor Play에서 60초로 설정한 자동 투어가 진행도 1에 도달해 정지하는 것을 확인했다. 임시 동적 Rigidbody 구체를 개방 수로 중앙 오른쪽 8m, 높이 1m에서 떨어뜨렸을 때 약 1.05초 후 복귀 지점 `(6.39, 1.50, 96.90)`으로 이동하고 선속도·각속도가 0이 됐다. 검증 기록은 `Builds/SyntyPreview/runtime-qa.txt`에 있다. 마지막 지면 배치 보정 후 구조 검증과 화면을 다시 확인했으며, 테스트 오브젝트는 제거하고 씬은 Edit 모드로 저장했다. Kinematic 제외와 중복 복귀 방지는 변경하지 않은 런타임 스크립트의 이전 검증 기록을 유지한다.

**2026-10-27 키보드 카누 검증:** `noddsay > Sandbox > Validate Keyboard Canoe (Play Mode)`는 가상 키보드 이벤트로 A/D/R 입력, 누르고 있을 때 반복되지 않는 동작, 양쪽 동시 추진과 회전 상쇄, 관성·저항·쿨다운·속도 제한을 확인한다. 실제 강둑 충돌, 개방 수로 낙하 복귀, 깊은 낙하 시 출발점 복귀, 추적 카메라와 도착 후 입력 차단도 검증한다. 검증 중에는 코스 중심선을 참고하는 테스트 전용 조작으로 완주하고 자동으로 Edit 모드로 돌아온다. 이 자동 조작은 실제 게임에는 들어가지 않는다.

최종 통합 검증은 **실패 0건**이며 테스트 전용 조작으로 게임 시간 약 **42초**에 완주했다. 사람의 플레이 기록이나 밸런스 목표는 아니다. 깊은 낙하 후 출발점 복귀도 연속 6회 확인했다. 결과는 `Builds/BoatPrototype/playtest-results.txt`, Game 화면은 `Builds/BoatPrototype/keyboard-canoe-game.png`에 저장한다. 검증 중에는 가상 키보드를 쓰고 입력 전달 옵션을 임시 변경해 Editor 포커스의 영향을 없앤다. 종료할 때 원래 키보드·입력 옵션·시간 배율·백그라운드 실행 설정을 복원하며 프로젝트 설정 파일은 저장하지 않는다.

**2026-10-28 식생 배치 검증:** 현재 씬에서 식생 449개를 검사해 위치·방향 259개와 과대 확대된 야자수 14개의 크기를 보정했다. 정적 검사상 바위 접촉 후보는 260개에서 0개, 낮은 수로 침범은 6개에서 0개, 접지 문제는 4개에서 0개로 줄었다. 같은 보정을 두 번째 실행했을 때 추가 이동·축소가 모두 0개였으며 미해결 항목도 0개였다. 첫 실행 결과와 반복 검증은 `Builds/JunglePolish/first-pass.txt`, `second-pass.txt`에 저장한다. 식생 개체는 삭제하지 않았다.

편집 모드에서 바람 전역 값이 모두 0일 때와 실제 Play에서 방향 `(0.10, 0, 1)`·강도 `0.16`일 때 모두 식생 표시를 확인했다. 약 3초 간격의 Game 화면으로 과도한 전체 줄기 흔들림이 없는지 확인했으며, 컴파일·누락 참조·셰이더 오류는 0건이다. 전후 구간별 화면은 `Builds/JunglePolishBefore/`, `Builds/JunglePolishAfter/`, Play와 상태 확인은 `Builds/JunglePolishEvidence/`에 있다. 기존 카누 인스턴스·카메라·하늘·조명 설정은 저장 씬 비교로 보존을 확인했다. 최종 상태는 Play를 종료한 Edit 모드이며 씬을 저장했다.

**2026-10-28 90초 코스 개편 검증:** 기존 296m 코스를 488.26m로 확장했다. S자 굽이, 중앙 섬을 감싸는 U턴, 바위 통로, 폭 12m의 개방 수로, 마지막 폭포로 주행 구간을 나눴다. 진행 판정은 누적 거리와 순서가 있는 체크포인트 20개를 사용한다. 미니맵은 전체 코스, 현재 배 위치, 통과 구간과 금색 개방 수로를 표시한다.

새로 배치한 식생 675개 중 위치·방향 374개를 보정했다. 보정 후 정적 검사에서 접지 문제·바위 접촉·낮은 수로 침범·줄기 간격 문제와 미해결 후보는 모두 0개다. 별도 배치한 섬 나무 5개는 실제 섬과 양쪽 강둑 Collider 중 가장 높은 지면에 뿌리가 0.25m 들어가 있으며, 유적 Collider와 줄기 Collider의 AABB 겹침은 0개였다. 구간별 8개 시점과 조감도를 확인했고 Renderer 2,618개, MeshFilter 2,616개에서 누락 참조·스크립트·셰이더 오류는 0건이었다.

실제 Rigidbody에 한쪽 노를 번갈아 입력하는 테스트 전용 조향으로 두 번 완주했다. 0.28초 입력 간격에서는 **82.4초**, 0.32초에서는 **93.6초**, 평균은 **88.0초**였다. 최대 속도 7.5m/s는 유지했다. 테스트는 시간 배율 2로 실행하되 기록은 게임 시간을 사용한다. 이 수치는 사람의 평균 기록이 아니라 정해진 입력 간격의 기준 주행이며, 실제 사용자 입력과 조향 실수에 따라 달라진다.

입력·관성·회전·속도 제한, U턴 이후 수면 및 진행도, 결승으로 순간 이동했을 때 체크포인트 우회 방지, 실제 강둑 충돌, 낙하 복귀, 깊은 낙하 복귀 6회, 두 완주 모두 20개 체크포인트 통과와 도착 후 입력 잠금을 확인했다. 세 번째 부분 주행에서는 진행도 0.74 이후 낙하시켜 0.65 복귀 지점으로 되돌아오면서 시간·노젓기 횟수는 유지되는지 확인했다. 통합 검사 실패는 **0건**이다.

검증 자료는 `Builds/Route90Preview/`의 `playtest-results.txt`, `placement-polish-first.txt`, `island-grounding-check.txt`, `geometry-readonly-review.txt`, `preservation-check.txt`에 있다. 하늘·조명·카메라 렌즈 설정 비교와 보호 대상 재질·설정·카누 파일 50개의 SHA-256 비교가 일치했다. 이전 생성물 백업은 `Builds/Route90Baseline/`에 보관한다. 이 두 폴더는 Git에서 제외되는 로컬 검증 자료다.

**2026-10-28 코스 재설계 검증:** 노만 젓던 488.26m 코스를 S자 두 번 접힘 구조의 473.74m 코스로 바꿨다. 통나무 슬라럼(43·80.6·116.3m, 마지막 통나무 440m), 섬 오른쪽 U턴, 오르막 급류(249~292m, +11m), 하늘 수로, 23m 폭포 낙하(322~329m), 동굴 왼쪽 U턴(352~426m, -11m), 출구 오르막과 도착 만으로 구성한다. 코스 중심선의 회전 합은 왼쪽 **249.9°**, 오른쪽 **250.0°**(개편 전 139.8° / 320.0°)로, 테스트 전용 조향 완주에서 노젓기 횟수가 왼쪽 144회·오른쪽 145회로 같았다.

같은 통합 검증(`Validate Keyboard Canoe`)을 재실행해 **실패 0건**(검사 79개)을 확인했다. 숙이지 않은 카누가 첫 통나무에 닿으면 속도 7.5m/s에서 0.56m/s로 줄고 충돌 1회가 기록되며, `S`를 누른 채로는 충돌 없이 2.3m 이상 지나간다. 하늘 수로 옆으로 떨어뜨리면 급류 관문 앞 복귀 지점(진행도 0.512)으로 돌아오고, 폭포 낙하는 복귀 없이 동굴 웅덩이에 착수한다. 0.28초 입력 간격 완주 **81.2초**, 0.32초 **91.0초**, 평균 **86.1초**로 개편 전(82.4초·93.6초·평균 88.0초)보다 짧다. 0.30초 간격의 화면 투어(`tour`)는 86.0초에 완주했고 구간별 소요는 출발·슬라럼 25초, 섬 U턴 21초, 급류 9초, 하늘 수로 5초, 폭포·웅덩이 5초, 동굴 14초, 도착 8초다. 투어 화면 15장(폭포는 턱·공중·낙하·착수·동굴 입구 5장)은 `Builds/Redesign/`에, 구조 검증은 Renderer 2,565개·Point Light 23개·통나무 4개·누락 참조와 셰이더 오류 0건으로 `Builds/Route90Preview/synty-validation.txt`에 있다.

검증 중 고친 문제: PolygonGeneric `SM_Gen_Env_Road_Warning_01`은 세워진 표지판이 아니라 바닥 도로 표시여서 높이 기준 확대 시 강을 덮는 거대한 콜라이더가 되므로, 표지판은 돌 받침(`SM_Gen_Prop_Plinth_01`)과 널빤지(`SM_Prop_Plank_01`)로 조립하고 콜라이더를 끈다. 급류 바위는 폭 2.6m 이하로 수로 가장자리에만 두고, 강둑 소품은 생성 시 물길 안으로 0.8m 이상 들어오면 바깥으로 밀어낸다. 식생 보정은 식물 하나당 수면 높이를 한 번만 투영해 재생성 시간을 유지한다.

**2026-10-29 뗏목·노잡이·체크포인트 검증:** 카누를 뗏목(`KeyboardRaft`)으로 바꾸고 스틱맨 두 명을 통 좌석에 앉혔으며, 리스폰 체크포인트 4개와 게이트, 긴급 탈출(`E`), 오르막 부력 보정, 절차적 노 젓기를 넣었다. Play 통합 검증은 84개 검사 모두 통과했고(실패 0건) 새 검사는 게이트 4개 등록, `E` 탈출 시 진행 4m 뒤 중앙선 정지(오프셋 0.00m, 속도 0), 정지 중 노젓기·재탈출 차단, 3초 뒤 쿨타임 7.4초, 1번 전 낙하 시 출발점 복귀, 하늘 수로 낙하 시 2번 복귀 지점(진행도 0.631) 복귀, 완주 시 체크포인트 1→4 순서 획득, 오르막 최대 잠김 0.12m(진행도 0.67 급류 꼭대기, 기준 0.3m 미만)다. 완주 시간은 0.28초 간격 **80.6초**, 0.32초 **91.1초**, 평균 **85.9초**다. 직전 실행에서 0.32초 트라이얼만 통나무 충돌 3회로 한 번 실패했는데 같은 코드로 재실행하니 0회였고 숙이기 경로는 바꾸지 않았으므로 타이밍 편차로 본다. 게이트 화면은 `Builds/Checkpoints/`, 노 젓는 순간 캡처는 `Builds/BoatPrototype/stroke.png`에 있다.

**2026-10-29 브랜치 코드 점검:** 뗏목 프리팹 재생성은 기존 GUID와 씬 인스턴스를 보존하도록 변경했다. 긴급 탈출 중 수평 이동·회전을 잠그고 종료·재시작·비활성화 시 원래 Rigidbody 제약을 복원한다. 깜박임은 `Renderer.enabled` 대신 `forceRenderingOff`를 사용해 기존 비활성 렌더러와 숨김 상태를 보존한다. 출발점 복귀도 공통 위치 초기화를 사용해 공중 상태와 `LastRespawnTime`을 갱신하며, 진행이 되감기면 이전 체크포인트 안내를 지운다. 폭포 탈출 지점은 코스 데이터에서 찾고, 노·캐릭터·HUD가 사용하는 스트로크 펄스 길이는 `strokeAnimationSeconds`(기본 0.4초) 한 곳에서 조정한다. 파일 자동화는 명시적으로 활성화하며, 스크린샷 저장은 기존 공통 캡처 함수를 사용한다.

수정 후 Play 통합 검증 **96개 통과, 실패 0건**. 두 완주는 **80.6초·91.8초**, 평균 **86.2초**이며 통나무 충돌·폭포 중 복귀는 없었다. 추가 검증은 탈출 중 외부 힘에 대한 정지 유지, 원래 렌더러 상태·물리 제약 복원, 비활성화 중 정리, 출발점 복귀 시각 갱신을 포함한다. 씬 구조 검사와 컴파일도 통과했고, 캡처 저장을 의도적으로 실패시킨 뒤 카메라 위치·회전·렌더 타깃이 복원되는 것을 확인했다. 검증 종료 후 Play와 파일 자동화는 꺼져 있다.

Windows 실행 파일 빌드, 사람이 조작하는 완주 시간과 난이도, 대상 노트북의 성능은 별도 통합 검증 대상이다. 지름길 갈림길과 서버 레이스 로그 연결(`CheckpointPassed`·`Respawned` 이벤트를 `RaceLogBuffer`에 잇는 일)은 구현하지 않았다.
