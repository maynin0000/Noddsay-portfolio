사막 모험 8자 코스 — 같은 게임 프로젝트용

구간 순서
사막 출발 → 어두운 궁전 보물방 → 사막/스핑크스 광장 → 밝은 오아시스 → 사막 결승
8자 중앙은 16m 높이차로 다리와 아래 통로가 분리되어 있습니다.

가져오기
1. Unity 6000.6.7f1 / URP 17.6 / Input System 1.20을 사용하는 현재 게임 프로젝트에서 작업을 저장합니다.
2. Assets > Import Package > Custom Package로 DesertAdventure_TeamShare.unitypackage를 가져옵니다.
3. Assets/_Project/Scenes/Sandbox/DesertCarpetSandbox.unity를 열고 Play합니다.
4. A/D 좌우 젓기, Z/C 뒤로 젓기, R 재시작. 초록 출발점에서 한 바퀴 돌면 완료됩니다.
5. 궁전의 큰 문 가운데로 들어가 반대편 출구로 나옵니다. 보물은 장식이고 주행 중앙은 비어 있습니다.
6. 스핑크스는 길 중앙에 있습니다. 퀴즈 기능은 없으며 넓은 광장 양옆으로 통과합니다.
7. 오아시스에서는 두 연못 사이의 건조한 모래길을 지나갑니다.

제공 양탄자
사용자 제공 flying carpet FBX로 교체하고 두 캐릭터/노 높이를 맞췄습니다.
Assets/_Project/Prefabs/Environment/DesertCarpet/DesertAdventureCarpet.prefab
원래 양탄자의 장식 오브젝트는 비활성 상태로 보존했습니다.

환경만 다른 씬에서 사용할 때
Assets/_Project/Prefabs/Environment/DesertCarpet/DesertEightEnvironment.prefab을 드래그합니다.
지형·도로·궁전·보물·오아시스·유적·식생이 포함됩니다. 플레이어/카메라/태양 조명은 실행용 씬에 별도로 있습니다.
DesertSky.mat를 Lighting의 Skybox Material로 설정하면 같은 하늘을 사용할 수 있습니다.
구간별 어두워짐은 플레이어의 DesertAdventureZones와 태양 조명 참조로 동작하며 종료/재시작 시 복구됩니다.

패키지에는 필요한 씬/프리팹/모델/텍스처/재질/셰이더/런타임 스크립트를 포함합니다.
Unity Package Manager 의존성과 ProjectSettings는 포함하지 않습니다. 같은 게임 프로젝트용입니다.
같은 경로/GUID의 파일이 있는 팀원은 임포트 목록을 확인해 기존 작업과 병합하세요.
원본 CGM 궁전과 원본 제공 FBX는 보존했으며 통과용 궁전 메시/URP 재질은 별도 사본입니다.
