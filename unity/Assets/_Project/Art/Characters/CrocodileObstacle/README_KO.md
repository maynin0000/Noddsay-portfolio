# 악어 에셋 공유 — 같은 게임 프로젝트용

> **통합 상태 (2026-11-04, S15P31A206-203)**: 이 패키지의 모델·텍스처·재질·애니메이션 컨트롤러·프리팹은
> GUID를 유지한 채 `Assets/_Project/Art/Obstacles/Crocodile`과 `Assets/_Project/Prefabs/Obstacles`에 들어가 있다.
> 패키지의 `CrocFloat`·`CrocodileEmergenceFx`·`CrocodileEncounter`(단일 보트, Space 입력)는 제품용
> `Scripts/Gameplay/CrocodilePresenter`·`CrocodileEncounter`·`CrocodileChallenge`(두 팀 독립, `VisionInputRouter`의
> `CrocClap` 요청)로 대체됐고 프리팹의 컴포넌트도 그쪽을 가리킨다. `KeyboardRowingBoat`에는 잡힘/해제 블록만
> 선별 병합했으며 `RowingPrototypeHud`·`OarObstacleContact`는 가져오지 않았다.
> 따라서 아래 "가져오기" 절차를 다시 실행하지 않는다. 전체 Import는 최신 보트·HUD 코드를 덮어쓴다.
> 배치는 `Stage01_River`에 저장되어 있고 자동화 `place-crocodile <m>`로 옮긴다(`docs/development/unity-scene-workflow.md`).

Unity 6000.6.7f1 / 기존 noddsay 프로젝트의 URP·Input System 환경에서 사용하는 패키지입니다. 새 빈 프로젝트용 독립 패키지는 아닙니다.

## 포함된 기능
- 악어 모델·텍스처·재질, 입 여닫기 반복 애니메이션과 프리팹.
- 물속 대기 → 18m 접근 시 물결/물보라와 함께 등장 → 배 붙잡기.
- Space 누름/뗌 3쌍으로 탈출 → 잠수. R로 다시 시작.
- 몸통 들기 회전 없이 부유와 소폭 수직 상승. 현재 크기 및 등장 연출 포함.

## 가져오기
1. 팀원의 작업을 먼저 저장합니다. 아래 기존 스크립트에 팀원 수정이 있으면 패키지의 버전과 비교·병합합니다.
2. Unity에서 Assets → Import Package → Custom Package로 `CrocodileObstacle_SameProject.unitypackage`를 선택합니다.
3. 가져오기가 끝나고 컴파일 오류가 없는지 확인합니다.
4. `Assets/_Project/Prefabs/Obstacles/CrocodileObstacle.prefab`을 원하는 씬에 드래그합니다. 프리팹에 저장된 예전 좌표 대신 사용할 구간에 직접 배치합니다.
5. Croc Float의 Water Level을 해당 수면 Y에 맞춥니다. 현재 강의 평지 수면은 0.03입니다.
6. Crocodile Encounter의 Boat에 씬의 KeyboardRowingBoat를 연결합니다. 배가 하나면 실행 시 자동 검색하지만 명시적으로 연결하는 편이 확실합니다.

## 같은 샌드박스에서의 권장 배치
- 코스 거리 180m 부근: 월드 위치 약 (24.43, 0.03, 159.10). 얼굴은 배가 오는 방향으로 돌립니다.
- 악어 전체 모델과 물결 반경 4.3m, 물보라 범위를 아이템·통나무·다른 장애물과 분리합니다.
- 현재 배치의 모델 간 간격은 아이템 최소 약22.65m, 통나무 최소 약41.91m입니다.
- 강 씬 자체와 기존 아이템·통나무·환경 모델은 패키지에 포함하지 않았습니다.

## 노 관통 방지 연결
씬의 배에 이미 노 충돌 설정이 있다면 유지합니다. 없다면 양쪽 노에 각각 적용합니다.
1. 노 메시 오브젝트에 BoxCollider를 추가하고 메시 크기에 맞춥니다. Is Trigger는 끕니다.
2. 해당 노의 회전 피벗(Left oar / Right oar)에 OarObstacleContact를 추가합니다.
3. Paddle 필드에 방금 만든 BoxCollider를 연결합니다. 노는 기존 배 Rigidbody의 자식으로 둡니다.

## 기존 파일 갱신 주의
아래 파일은 기존 프로젝트 파일을 갱신할 수 있습니다. GUID가 같으므로 Import하면 같은 경로의 파일이 교체될 수 있습니다.
- Assets/_Project/Scripts/Gameplay/KeyboardRowingBoat.cs
- Assets/_Project/Scripts/Gameplay/OarObstacleContact.cs
- Assets/_Project/Scripts/UI/RowingPrototypeHud.cs
- 기존에 악어를 가져온 경우 악어 전용 프리팹·스크립트·모델·애니메이션도 갱신됩니다.

KeyboardRowingBoat의 잡힘/해제 및 Restarted 이벤트가 필요하므로, 이 파일을 제외하면 연동 코드가 없는 팀원 프로젝트에서는 컴파일되지 않을 수 있습니다. 기존 프로젝트의 TropicalRiverCourse, LowLogObstacle 등 공통 코드와 URP/Input System 패키지는 이 공유본에 포함하지 않습니다.

## 확인
Play → 접근 시 등장 → 붙잡힘 안내 → Space 눌렀다 떼기 3회 → 잠수 후 통과 → R 재시작을 확인합니다. 카메라 모션 인식은 아직 연결하지 않았습니다.

ASSET_MANIFEST.txt는 패키지에 들어 있는 14개 실제 에셋 목록입니다. 이 폴더 또는 ZIP 전체를 팀원에게 전달하면 됩니다.
