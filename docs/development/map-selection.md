# 3D 맵 선택 화면

## 실행과 편집

- 제품 실행은 `Assets/_Project/Scenes/Bootstrap.unity`에서 시작한다. 로그인 없이 타이틀 → 캐릭터 선택 → 맵 선택으로 이동한다.
- 제품 화면을 편집하려면 `noddsay > Map Selection > Open production map selection`을 사용한다. 실제 빌드에 포함된 `Assets/_Project/Scenes/Frontend.unity`가 열리고, Scene 뷰는 배경을 향하며 Game 뷰에는 맵 선택 화면이 표시된다.
- Hierarchy의 `Map Selection Environment`를 펼쳐 지형·모델을 직접 선택하고 배치한다. `MapDioramaRig.overview/closeups`는 전체·강·사막 카메라의 도착 위치와 회전이다. **Frontend 씬을 저장하면 변경된 배치가 실제 게임에도 적용된다.** 프리팹을 따로 열거나 Apply할 필요가 없다.
- `맵 선택 편집` 창의 전체 풍경·강·사막 버튼으로 Play 전에도 실제 카메라와 UI 구도를 확인한다. 미리보기 RT와 임시 선택 상태는 씬 저장·스크립트 리로드·Play 진입 전에 정리된다. Play는 기존처럼 타이틀에서 시작한다.
- 카메라 구도는 미리볼 화면을 고른 뒤 `현재 카메라 기준 선택`을 누르고 Transform의 Position·Rotation으로 조정한다. 기준 오브젝트의 변경과 Undo/Redo가 Game 뷰에 실시간 반영되며, 매번 미리보기 버튼을 다시 누를 필요가 없다. 씬 저장 후에도 보고 있던 전체 풍경·강·사막 미리보기를 유지한다.
- UI는 `Assets/_Project/Prefabs/UI/Nodleihi/Screens/03_Map.prefab`이다. 제품 씬의 `MapSelectionPresentation.sceneWorld`는 씬에 저장된 배경을 직접 참조한다. 배경의 공통 원본은 `Assets/_Project/Prefabs/UI/Nodleihi/MapSelectionWorld.prefab`이며, 씬의 배치 override가 우선한다.
- `Sandbox/Sandbox_MapSelection_Presentation.unity`는 캐릭터 네 명을 자동 준비하는 기존 격리 테스트용 씬이며 빌드에 포함되지 않는다. 제품 편집용으로 사용하지 않는다. `sceneWorld`가 없는 이 테스트 화면에서만 `worldPrefab`을 런타임에 생성한다.
- 맵 제목·설명·컨셉 이미지·경기 정의는 `Assets/_Project/Settings/UI/MapSelection/River.asset`, `Desert.asset`에서 편집한다.

## 화면과 선택 동작

전체 풍경에서 왼쪽 여행지 카드를 누르면 카메라가 곡선을 따라 해당 맵으로 이동하고 제목·설명·출발 버튼을 표시한다. 선택한 카드를 다시 누르거나 전체 풍경 버튼을 누르면 선택을 해제한다. 이동 중 선택을 변경해도 현재 위치에서 이어진다. 이전으로 버튼은 좌하단에 있으며 캐릭터 선택으로 돌아간다. 전체 풍경 하단에는 상시 조작 안내 문구를 표시하지 않는다.

3D 배경의 강·사막 섬을 클릭해도 같은 선택 동작을 실행하며 선택된 섬 재클릭은 선택을 해제한다. 배경을 왼쪽 버튼으로 드래그하면 카메라가 월드의 가로축을 따라 평행 이동한다. 배경을 왼쪽으로 밀면 사막 오른쪽의 다음 지역이 나타난다. 드래그 자체는 카메라 각도·높이·깊이를 바꾸지 않으며 세로 드래그는 무시한다. 휠 위/아래로 가까이·멀리 보는 기존 동작은 유지한다. 드래그는 클릭과 구분하고, UI 카드·스크롤 목록·설정창이 배경보다 입력 우선권을 갖는다. 카메라 전환 및 경기 준비 중에는 배경 입력을 잠근다. 전체 풍경 복귀나 다른 맵 선택 시 수동 조작값을 초기화하며 저장된 카메라 기준은 변경하지 않는다.

UI는 1280×720 기준이다. 설명 패널은 816×170, 제목은 31, 본문은 17 크기를 사용한다. 선택 카메라를 낮추고 가까이 배치해 폭포·뗏목·오아시스·피라미드가 패널 위에 보이도록 구성했다. 전체 풍경 버튼은 (1027,32), 크기는 160×44다. 공통 설정 버튼은 (1203,29)에 배치하며 배경과 클릭 영역을 모두 50×50으로 맞추고, 아이콘 32×32는 중앙에 배치한다. 두 버튼의 시각적 간격과 클릭 영역 간격은 모두 16px, 중심 높이는 y=54로 맞춘다. 설정 버튼 중심은 (1228,54)다. 설정 버튼은 hover 시 위로 1px·1.04배, 눌림 시 아래로 1px·0.96배로 반응한다. 설정 설치 도구를 다시 실행해도 편집한 배경·아이콘 크기를 보존한다.

- `MapSelectionPresentation.travelSeconds/travelArc`: 카메라 전환 시간과 곡률.
- 가로 이동 범위는 `MapDioramaPicking.destinations`의 실제 맵들과 `MapDioramaRig.browseEnd`에서 계산한다. `browseEnd`에는 현재 안개에 가려진 다음 지역을 연결한다. 오른쪽으로 맵을 추가할 때 새 맵을 destinations에 연결하고 안개 지역을 그다음 위치로 옮기면 이동 범위도 확장된다. `browseFocusViewportX` 기본값 0.63은 양 끝 지역이 멈출 화면상의 가로 위치이며, 왼쪽 목록을 피해 지역을 보여준다.
- 전체 풍경에서는 마우스 위치를 따라 수평 ±1.1°·수직 ±0.55° 범위로 카메라가 천천히 움직인다. `overviewMouseMotion`, `overviewYawDegrees`, `overviewPitchDegrees`, `overviewResponseSeconds`로 조정한다. 창 밖이나 포커스 해제 시 중앙으로 복귀하며, 맵 선택 시 표시 중인 위치에서 확대 이동을 시작한다. 선택된 맵에서는 마우스 움직임을 적용하지 않는다.
- `MapBackdropBlur`: 배경에만 적용하는 왼쪽 블러. 기본값은 fullBlurUntil=0.17, blurEndsAt=0.40, strength=0.7, radius=1.05, downsample=2, iterations=2다.
- `MapButtonFeedback`: hover·press·keyboard focus·selected·disabled 상태. 선택 카드는 중앙 pivot을 기준으로 1.04배 확대되고 오른쪽으로 8px 이동하며, hover는 1.025배·오른쪽 3px이다. 수직 이동을 없애고 위아래로 동일하게 확대해 강·사막 중 어느 쪽을 선택하든 두 카드 사이 간격이 같게 유지한다(기본 19px, 한 카드 선택 시 15.28px). 누를 때는 0.985배로 줄고 선택 시 짧은 pop이 있다. 선택은 금색 테두리·밝은 배경·청록색 `#18BDA7` 체크로도 표시한다.
- 여행지 목록은 `Destinations/Content` 아래의 세로 ScrollRect다. 두 맵과 `아직 발견되지 않은 곳` 잠금 카드는 모두 288×186이며, 19px 간격의 VerticalLayoutGroup으로 정렬한다. 1280×720 기준 콘텐츠 높이는 652px, viewport 높이는 536px로 116px를 스크롤할 수 있다. 처음에는 잠금 카드 일부가 아래에 보이고, 휠·드래그로 내리면 잠금 카드 전체와 위쪽으로 가려지는 첫 카드가 보인다. 키보드 포커스는 해당 카드를 화면 안으로 이동시킨다. 헤더와 이전으로 버튼은 스크롤하지 않는다.
- `MapScrollEdgeBlur`는 기본 화면에서도 목록의 위아래 24px에서 썸네일·아이콘에 약한 블러를 적용하고, 카드·텍스트는 RectMask2D로 부드럽게 페이드한다. 별도 렌더 텍스처 없이 기존 TMP SDF 머티리얼을 보존한다. viewport를 늘려 목록이 모두 보이는 경우에는 스크롤과 경계 효과를 끈다.
- 안개 속 세 번째 지역은 개발 예정 표시다. 선택 가능한 맵이나 임의 경기 ID는 추가하지 않는다.

## 배경과 에셋

강에는 기존 Synty 열대 식생·바위·유적·폭포와 게임의 뗏목 모델을 사용한다. 뗏목은 빈 선체와 얹어 둔 노 두 개만 표시하며 게임용 테스트 캐릭터·좌석·중복 노는 제거했다.

사막 에셋은 `feature/S15P31A206-182-theme2-desert`의 `c642937`에서 `Assets/CGM_EgyptPack`, `Assets/GameReady3D` 및 원본 GUID를 가져왔다. 사막 경기 코드와 씬은 포함하지 않았다. 사막은 현재 배경 미리보기만 가능하고 출발은 비활성화된다. 경기 통합 시 `Desert.asset.stage`에 실제 정의를 연결하고 공통 StageCatalog에 등록해야 한다.

208에서는 같은 커밋의 `Assets/_Project/Art/Maps/DesertCarpet/ImportedLandmarks` 원본 FBX·텍스처·URP 머티리얼도 가져왔다(폴더 meta 포함 30개 파일, 약 16.9 MiB). 기존 단순 생성 피라미드를 원본 피라미드 두 개와 스핑크스 한 개로 교체했다. `Desert landmarks · original 182 models` 아래에서 배치를 편집할 수 있다. 원본 모델의 축을 보정하고 받침을 지형에 묻어 배치하며, 메뉴에는 게임용 스크립트·물리 컴포넌트를 포함하지 않는다.

버튼은 Hyper Casual UI Pack 1.0의 `yellow.png` 스프라이트를 사용한다. 이전으로/전체 풍경과 공통 설정 버튼은 `PackButtonCream.mat` 및 `PackButtonPalette.shader`로 원본의 입체적인 테두리와 명암을 크림색(#FFF5DC)으로 바꾸며, 글자·화살표는 네이비(#102C48)다. 출발 버튼은 원래 노란색을 유지한다. 청록색은 선택 체크(#18BDA7)에 유지한다. 공통 설정 버튼은 크림색 배경과 팩의 파란 `Icons/setting.png`를 조합하고, 배경과 같은 50×50 클릭 영역을 사용하며 기존 설정 창 연결을 유지한다. 자물쇠·별도 팩 에셋이다. 맵 카드와 선택 체크는 자체 그래픽이다.

버튼 끝과 테두리는 9-slice로 보존한다. 기본 yellow와 비활성 GREY는 모두 원본 높이 50px이며 border는 (26,24,26,24)다. `MapButtonFeedback`는 상태별로 `pixelsPerUnitMultiplier=원본높이/UI높이`를 적용하고, hover·눌림·키보드 포커스의 색상과 크기를 처리한다. 보조 버튼은 활성 상태에 크림색 머티리얼을 사용하고, 비활성 상태에는 GREY 스프라이트와 기본 UI 머티리얼로 바꾼다. 셰이더는 스프라이트의 명암과 알파를 보존하면서 색만 바꾸므로 버튼 모양과 클릭 영역은 유지된다. foregrounds는 활성/비활성 상태에 맞춰 글자 대비를 유지한다. 컨셉 카드는 별도 생성한 일러스트이며 실제 플레이 화면과 다르다. 생성 도구와 원문 프롬프트는 `Assets/_Project/Art/UI/MapSelection/Concepts/README.md`에 기록했다.

하늘은 AllSkyFree의 `Epic_BlueSunset/Epic_BlueSunset_EquiRect_flat.png` 큐브맵을 사용한다. 전용 `Archipelago daylight sky.mat`에 회전 35°, 노출 1.22, 수평선 보정 0.18을 적용하고 카메라의 Skybox에 지정한다. 바다는 반경 3500의 완만한 구면이며 섬 주변은 기존 물길과 맞도록 평탄하게 연결한다. 바다 셰이더는 주광의 영향을 받지 않으므로 전용 머티리얼의 깊은 물·얕은 물·수평선 색을 밝은 청록 계열로 조정한다. `MapSelectionLighting.Apply`와 해안 재생성 도구는 같은 팔레트를 사용한다.

`MapSelectionLighting.Apply`는 따뜻한 측면 햇빛, 그림자 강도 0.58, Neutral 톤매핑과 약한 Bloom을 적용한다. `World colour.asset`의 노출은 0.22, 채도는 8, 대비는 4이며, `MapSelectionWorldLighting`의 렌더러별 간접광으로 나무와 바위의 그늘을 보완한다. 지형은 기존 URP SSAO를 사용한다. 변경은 맵 선택 전용 하늘·바다 머티리얼, 조명과 볼륨에 한정하며 원본 패키지 머티리얼이나 게임 전체의 RenderSettings·URP 설정은 변경하지 않는다.

주요 여행지 주변에는 작은 야자 사주·바위 해안을 배치했다. `Surrounding archipelago` 아래에서 개별 지형과 소품을 씬에서 수정할 수 있다. 단순한 점토 덩어리처럼 보이던 먼 능선 세 개와 원형 얕은 물 오버레이는 비활성화했다. 맵 진행 방향은 월드의 오른쪽(+X)이다. 미래 지역은 사막 뒤가 아닌 오른쪽에 두며, 기본 위치는 로컬 `(62, OceanHeight(62,19)+0.22, 19)`다. 지역 전체를 부드러운 안개로 가려 미개발 구간을 표시하고, 가로 이동의 오른쪽 끝에서 이 영역을 볼 수 있다.

사용자가 조정한 세 카메라의 회전값을 유지하면서 강·사막 중심을 각각 (-14,0,2), (25,0,19)로 벌렸다. 선택 카메라는 섬의 이동량만큼 평행 이동했다. 전체 풍경의 현재 기준은 사용자가 조정한 위치 (-10.25,21.1,-49.5), 회전 (21.4,-5.8,0)이며 씬과 공통 프리팹에 함께 저장했다. Near shore·Palm sandbar·Eastern sandstone shoal·Western headland는 전체 풍경에서 보이는 위치로 옮겼다. 제품 씬과 공통 월드 프리팹의 기본 구도를 동기화했다.

Near shore는 두 맵 뒤쪽의 먼 바다에 배치한다. 전경을 채우는 섬으로 사용하지 않는다. 단순히 섬을 옮긴 뒤 얕은 물 위치만 다시 맞출 때는 `MapSelectionCoastRefinement.RefreshDistances`를 사용하면 지형과 머티리얼을 재생성하지 않고 거리 텍스처만 갱신할 수 있다.

`MapBackdropInteraction`은 RawImage 좌표를 미리보기 카메라 UV로 변환한다. `MapDioramaPicking`은 물리 콜라이더 없이 섬을 판정한다. 읽기 가능한 지형은 삼각형을 검사하고 읽기 불가능한 원본 모델은 로컬 bounds를 사용한다. 따라서 원본 모델 외곽의 작은 빈 공간도 선택 영역에 포함될 수 있다. 앞을 가린 주변 섬은 뒤의 맵 선택을 차단하고 바다·하늘에는 선택 항목을 만들지 않는다.

`MapSelectionCoastRefinement`는 기존 지형 윗부분을 유지하면서 낮은 해변 가장자리를 불규칙하게 다듬는다. 해변의 젖은 모래는 픽셀 단위로 부드럽게 연결한다. 실제 지형에서 생성한 `CoastDistance.png`로 얕은 물과 깊은 바다의 색을 연결하고, 바다는 같은 AllSky 큐브맵의 약한 반사와 불규칙한 잔물결을 사용한다. 해안 지형을 크게 옮기거나 변경한 경우 거리 텍스처를 다시 생성해야 한다.

## 구성과 수명

제품 씬이 월드를 소유하고 페이지는 RenderTexture를 소유한다. 카메라는 레이어 29만 렌더링하며 배경에는 AudioListener와 물리 콜라이더가 없다. 화면을 벗어나면 씬 월드는 비활성화하고 카메라 RT·블러 RT·런타임 머티리얼을 해제한다. 재진입하면 같은 월드를 전체 풍경으로 재사용한다. `MapSelectionSceneWorld`는 타이틀 시작 시에도 배경과 조명이 비활성화되도록 보장한다. 카메라와 버튼 효과는 unscaled 시간을 사용한다.

기존 NodleihiFlow가 캐릭터 선택·경기 준비·튜토리얼·실제 경기 로딩을 담당한다. 맵 선택은 명시적인 StageDefinition을 전달하며, 출발 준비 중 카드·전체 풍경·출발 버튼을 잠근다.

## 생성 도구

- `noddsay > Map Selection > Open production map selection`: 실제 제품 씬에서 배경 편집과 Game 뷰 미리보기.
- `Testing > Open isolated sandbox`: 기존 격리 테스트 씬 열기.
- `Rebuild UI from current assets`: 월드 배치를 보존하고 맵 UI 재생성.
- `Refresh Sky and Sea (preserve islands)`: 섬 배치를 보존하고 하늘·바다·조명·카메라 기본값 갱신.
- `MapSelectionBuilder.Build`: 월드와 UI를 모두 재생성하므로 수작업 배치 후에는 실행하지 않는다.
- `MapSelectionComposition.Apply`: 주변 해안 그룹만 다시 구성하는 명시적 생성 함수. 일상 편집에서는 Hierarchy의 배치를 수정하고 씬을 저장한다.
- `MapSelectionFutureRegion.Apply`: 미개발 지역을 사막 오른쪽의 기본 위치에 배치하고 안개와 `browseEnd`를 연결하는 명시적 도구다. 기존 카메라 기준과 뒤쪽 Near shore 배치는 유지한다. 수작업으로 옮긴 미래 지역의 배치는 기본값으로 돌아가므로 필요할 때만 실행한다.
- `MapSelectionButtonPalette.Install`: 기존 카드·카메라 구도를 유지하면서 보조/출발 버튼을 공통 프런트엔드 색상으로 갱신한다.
- `MapSelectionDesertLandmarks.Apply`: 182 원본 피라미드·스핑크스 그룹을 기본 배치로 다시 구성한다.
- `MapSelectionCoastRefinement.Apply`: 낮은 해안 지형·머티리얼과 해안 거리 텍스처를 생성한다. 수작업 배치를 보존하려면 전체 월드 Build 대신 필요한 생성 함수만 실행한다.
- `MapSelectionLayout.Apply`: 현재 카메라 각도·FOV를 보존하고 두 섬 간격, 전체 풍경 위치, 주변 섬 배치를 다시 맞추는 명시적 도구다. 수작업 배치를 기본 배치로 돌리므로 자동 실행하지 않는다.

## 검증

Unity 6000.6.7f1에서 다음 검증을 통과했다.

- 배경 밝기 조정 후 전체 풍경·강·사막·오른쪽 미발견 지역을 렌더링하고 셰이더 오류를 검사했다. 세 카메라 기준 Transform, 전역 하늘·환경광·안개 설정 보존과 전용 조명·볼륨의 레이어 29 격리를 확인했다(`Artifacts/MapSelection208/daylight-review.txt`). 이후 팩 버튼 적용 상태에서 아래 195개 기능 검사를 다시 통과했다.
- `MapSelectionReview.RunBootstrap`: 수평 탐색·오른쪽 안개 지역·동일 크기 잠금 카드·공통 버튼 팔레트 반영 후 195개 검사. 로그인 없는 진입, 저장된 씬 월드 재사용, 타이틀·경기 중 비활성화, 같은 프레임의 이탈·재진입, 선택 카드 확대·오른쪽 이동·수직 중심 유지, 강·사막 선택 간 실제 카드 간격 비교, 선택·선택 해제, 곡선 이동, 마우스 움직임과 중립 복귀, AllSky·원본 랜드마크·해안 셰이더 연결, 블러·자원 해제, 강 경기 준비, 셰이더 오류 검사. 스크롤 검증은 기본 viewport의 실제 overflow와 잠금 카드 전체 노출, 짧은 viewport의 휠·드래그 이벤트, 포커스 카드 표시, 경계 블러, TMP 머티리얼 보존을 검사한다. 가로 탐색은 각도·높이 유지, 세로 드래그 무시, 좌우 끝 제한, 미래 지역의 화면 내 구도, 새 지역 위치에 따른 범위 확장을 확인한다. 배경 입력은 실제 포인터 핸들러와 EventSystem 라우팅으로 드래그·휠·두 섬 선택·재클릭 해제·전환/준비 중 차단·카드/설명/체크의 입력 우선권·기준 카메라 보존을 확인한다.
- `FrontendFlowSmoke.RunPreparation`: 이번 미술 수정 전 208의 제품 씬 통합 상태에서 149개 검사. 기존 제품 흐름, 새 경기 인트로·자동 출발, 양 팀 이동, 콤보 HUD 연결.
- `FrontendSettingsReview.Run`: 팩 버튼 적용 후 타이틀·캐릭터·맵·경기의 공통 설정 버튼 유지, 게임 중 설정 열기·닫기, 소리 전환, 경기 시계 지속과 HUD 간격을 확인했다. 이전으로·전체 풍경·설정의 normal/hover/pressed/disabled 렌더링과 상태별 스프라이트 테두리 배율도 확인했다.
- 상단 설정 버튼의 배경·클릭 영역 50×50, 아이콘 32×32, 전체 풍경과의 시각·클릭 영역 간격 16px를 확인했다. 실제 GraphicRaycaster로 중심 클릭 허용·이전 바깥 여백 클릭 차단을 검사하고 normal/hover/pressed 화면을 캡처했다(`Artifacts/MapSelection208/compact-header-review.txt`).
- 강 선택을 에디터에서 미리본 상태로 저장해도 씬 파일이 미리보기 전과 바이트 단위로 동일함을 확인했다. 임시 설명·선택 상태·렌더 텍스처가 저장되지 않는다.
- 스크롤 viewport를 임시로 줄여 경계 블러를 활성화한 뒤 원래 크기로 복구하고 씬을 저장해도 파일이 동일함을 확인했다. 임시 UI 머티리얼·마스크 softness·LayoutGroup의 driven 값이 씬 override로 남지 않는다(`Artifacts/MapSelection208/scroll-save-check.txt`).
- 실시간 카메라 편집 검증 5개: 전체 풍경·강·사막 각각 위치·회전 변경 시 자동 추종, 저장 후 같은 맵 미리보기 복귀, 검증 전 기준 Transform 보존을 확인했다(`Artifacts/MapSelection208/live-camera-review.txt`).
- 편집 미리보기 재진입 후 글자가 1/10 크기로 줄어드는 TMP 좌표 모드 문제를 수정했다. 프리팹의 `m_isOrthographic=false` 복원 이후에는 `Awake`가 다시 호출되지 않으므로, 미리보기에서 UGUI 좌표 모드를 복구하고 필요한 텍스트 메시만 갱신한다. 원래 글자 크기와 폰트 에셋은 유지하며 저장 전에는 임시 값을 복원한다.

검증은 개발용 키보드 입력을 사용하며 실카메라 인식과 사막 경기 실행은 포함하지 않는다. 최초 구현의 [180 검증 자료](reviews/S15P31A206-180/)는 변경 전 기준이다. 최신 로컬 실행 결과는 ignored 경로 `Artifacts/MapSelection208/`, `Artifacts/MapSelection180/`, `Artifacts/Frontend195/`에 저장한다.
