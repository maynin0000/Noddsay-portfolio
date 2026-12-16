# 사막 양탄자 샌드박스

Unity 메뉴 `noddsay > Sandbox > Open Desert Carpet` 또는 `Assets/_Project/Scenes/Sandbox/DesertCarpetSandbox.unity`를 연 뒤 Play를 누른다.

- A / D: 왼쪽 / 오른쪽 젓기. 동시에 저으면 직진하고 한쪽만 저으면 회전한다.
- Z / C: 왼쪽 / 오른쪽 뒤로 젓기.
- R: 출발 지점으로 다시 시작.
- 약260m의 사구 길 끝 신전 문에 도착하면 기록이 표시된다.

DesertCourse는 굽은 중심선과 지면 높이를 제공한다. DesertCarpetController는 양탄자를 지면 위0.8m에 유지하며 젓기 입력·속도·회전·경계·전방 장애물·결승을 처리한다. DesertCarpetRider는 기존 Sitting 자세와 RowerPaddleGrip을 사용해 캐릭터를 앉히고 손을 노에 맞춘다. 뒤쪽 모래 입자는 속도에 따라 생긴다.

미술과 생성 도구는 DesertCarpetSandboxBuilder에 있다. 씬과 양탄자 프리팹·재질·메시는 사막 전용 경로에 저장된다. 생성 도구는 기존 사막 씬이 있으면 덮어쓰지 않는다. 기존 열대 테마 생성 도구와 물리 코드는 변경하지 않았다.

참고 이미지의 구도와 색을 바탕으로 한 단순화된 3D 버전이다. 피라미드·사구·스핑크스·양탄자 장식은 자체 메시/기본 도형으로 구성한다. 선인장53개와 장식 바위70개는 GameReady3D의 Stylized Rocks & Cactus 프리팹으로 교체했다. 선인장2종과 바위5종을 사용하며 사막 폴더의 URP 재질 사본을 적용한다. 원본 패키지 재질은 변경하지 않는다. 전체 모델 경계는 주행로에서 최소1.5m 떨어뜨린다. 게임의 맵 선택 화면·실제 레이스 흐름·카메라 모션 인식 연동은 포함하지 않는다.

검증 기록과 실제 화면은 `output/desert/`에 저장한다. 출발/결승 및 각 조작·충돌 검증은 smoke-verification.txt, 전체 주행은 full-course-verification.txt, 기존 테마 보존 기준은 preservation-before.json을 참고한다.

실제 검증 결과: 조작/충돌/복구10개 통과, 손과 노 오차 약0.0000025m. 전체 코스 자동 젓기 주행26.4초 완주, 경계/장애물 충돌0회. 기존 열대 씬·공유 재질 등246개 파일의 해시 변경0개.

추가 미술: PolyRonin/Desert Village의 주택12채·폐가1채·항아리12개·야자수6개를 길 양옆에 배치했다. 원본 atlas를 참조하는 URP 재질 사본을 사용한다. 건물 간 및 피라미드·스핑크스 겹침0, 주행로 여유 최소3m를 확인했다. 초기 상자형 장애물2개는 제거했다.

모래는 1024픽셀 색상/노멀맵으로 미세 입자와 불규칙한 잔물결을 표현하고 Smoothness를0.08로 낮췄다. 가까운 화면과 주행 화면을 모두 확인했다. 표면 재질 개선이며 지형/물리는 변경하지 않는다. 새 마을이 있는 상태에서도 전체 코스26.5초 완주, 경계·장애물 충돌0회였다. 기록은 village-verification.txt, village-overlaps.txt, village-drive.txt와 sand-detail.png다.

식생 보완: DesertSceneryDressing으로 기존 선인장·야자수를 키우고 길 양옆에 큰 식물/작은 군집/낮은 관목/바위를 여러 겹 배치했다. 최종 선인장191개(약3~10.5m), 야자수27개(약11~14m), 관목138개, 바위162개다. Synty 야자수·하층 식생은 원본을 수정하지 않고 재사용한다. 모델 경계는 주행로에서1.5m 이상 떨어뜨리고 새 군집과 기존 건물·주요 유적의 겹침을 피한다. density-verification.txt와 density-drive.txt에 검증 결과를 기록한다.

밀도·코스 후속 조정: 선인장191개 중70개만 활성화하고 나머지는 되돌릴 수 있게 비활성화했다. DesertCourse의 중심선을 큰 S커브로 바꾸고 사막 지형 메시와 주변 배치를 함께 맞췄다. DesertMiniMap은 같은 코스 함수로 그린 실제 경로와 현재 양탄자의 위치·방향을 표시한다. 초록은 출발, 빨강은 결승, 청록 화살표는 현재 위치다. 전체 지도는 output/desert/desert-course-map.png에 있으며, 새 곡선의 도로 여유 검사와 완주 기록은 curve-verification.txt/curve-drive.txt에 있다.

## 도로 경계 보완 (2026-11-03)
- DesertTrackDressing.Apply: 사막 씬에 폭18m의 연속 모래길, 260개 사암 경계석 Collider, 12개 진행방향 표시를 생성한다. 중복 실행은 방지한다.
- 기존 CenterX/Height와 실제 양탄자 이동 경계를 공유한다. 지형·유적·원본 테마를 변경하지 않는다.
- 백업: output/desert/backup/DesertBeforeVisibleTrack.unity. 미리보기: visible-track-game.png / visible-track-overview.png.
- 실제 Play: 29.18초 완주, BoundaryHits/ObstacleHits 0, 경계 밖 이동 제한 및 재시작 통과. 원본 246파일 해시 동일, Unity 오류/예외 0건.

## 스핑크스 퀴즈 위치 (2026-11-03)
- Sphinx | quiz encounter: 기존 FBX 스핑크스 1개를 코스 중간 z130 안쪽에 이동. 도로 z114/122에 청금석 구간 표시, 단상과 장식 포함.
- 사용자 선택: 위치와 구간만. 문제 UI/정답 판정/강제 정지 없음. 주변 부지와 시야에 필요한 장식만 이동하며 수량 유지.
- 백업 DesertBeforeSphinxStation.unity, 접근 화면 output/desert/sphinx-quiz-approach.png. 씬 전체 복원 대신 이번에 이동한 장식만 개별 Transform으로 복원해 불필요한 배치 변경을 제거했다.
- 최종 검증: 스핑크스1·피라미드4, 스핑크스 도로 여유6.02m, 받침과 주변 장식 겹침0, 바닥 표시 Collider0, Unity 오류0. 기존246파일 해시동일(저장으로 바뀐4재질 줄바꿈만 원본과 동일하게 정규화).

- 배치 정정: 스핑크스를 z130 실제 도로 정중앙으로 옮겼다. 단상높이0.7m/스핑크스8m, 얼굴은접근방향. 기존 길옆배치를 대체한다. 단상 Collider로 중앙은 막히며 퀴즈 해제동작은 아직 없다. 최종이미지 output/desert/sphinx-on-road.png.

## 2026-11-04 입체 8자 순환 코스
- 기존 사막 씬을 671.835m 폐곡선으로 변경. 중앙은 y=1m 하부와 y=17m 상부를 분리하며 최대 경사5.226도다.
- DesertLoopCourse: arc-length LUT720, 지역 경로 투영, 입체 분리 및 지형 lower-envelope. 광장은 반폭18m로 넓혀 중앙 스핑크스를 양옆으로 통과한다.
- DesertCarpetController.figureEight: A/D/Z/C/R 유지, 경사·복귀 처리, 누적거리 기반 한 바퀴 완료/역주행 방지. 기존 S코스 처리는 false 모드로 남겼다.
- DesertMiniMap: 8자, 상부 다리, 출발/결승과 스핑크스 위치를 표시한다.
- DesertEightBuilder: 새 도로·경계·지형 메시를 별도 Eight 폴더에 생성하고 기존 모델 배치만 옮긴다. 기존 S도로/결승은 비활성화하여 복구할 수 있게 보존한다.
- 백업: output/desert/backup/DesertBeforeEight-20261104.unity. 기존 열대 씬 및 공유 원본246개 해시 일치.
- 실제 Play: 69.02초 완주, 장애물0, 경계보정1. 하부/상부통과·스핑크스우회·재시작·경계반응·역주행조기완주방지 통과. 근거 output/desert/eight-drive.txt.
- Geometry: loop closure0, 도로층raycast1.045/17.045m, 샘플중앙/광장우회 충돌0. 누락스크립트0, Unity오류0.
- 공유: Downloads/DesertEightCourse_TeamShare.unitypackage (254266920bytes, 203assets), 동명 .readme.txt/.assets.txt. 실제 gzip/tar 목록·완결성·203개 meta GUID/manifest일치 검사 통과. 같은프로젝트용이며 별도 새프로젝트 임포트는 수행하지 않았다.
- 환경 프리팹: Assets/_Project/Prefabs/Environment/DesertCarpet/DesertEightEnvironment.prefab. 실행은 기존 DesertCarpetSandbox 씬을 연다.
- 재내보내기 메뉴: noddsay/Sandbox/Export Desert Eight Package. UnityPackageManager 의존성/ProjectSettings는 포함하지 않으므로 같은프로젝트에서 사용한다.

## 2026-11-04 궁전 보물방·밝은 오아시스·제공 양탄자
- 구간 순서: 사막 출발 → 궁전 보물방(82~129m) → 사막/스핑크스 → 밝은 오아시스(380~435m) → 사막 결승. 기존8자671.835m와16m입체분리는 유지한다.
- CGM_EgyptPack 궁전의 원본 프리팹/FBX/재질을 보존하고 PalacePassage.asset을 별도 생성했다. UV보간 polygon clipping으로 출입구/문턱을 열고 현재 커브에 맞춰 변형했다.
- 보물방: 상자14, 동전더미42, 보석42, 화로4 및 따뜻한 조명. 중앙주행로를 비웠다. 전용URP재질을 사용하며 보물 수집기능은 없다.
- DesertAdventureZones는 카메라의 경로 위치로 실내 조명을 부드럽게 낮추고 야외/재시작/비활성화 시 원래 조명으로 돌린다. HUD에현재구간을 표시한다.
- 오아시스: 평평한 연못2개, 물가 지형, 야자수20개와 전용 잔물결 셰이더. 주행로는 건조하게 유지한다.
- 제공 flying carpet FBX를 ImportedCarpet에 복사해4.6m폭으로배치했다. 중앙표면높이 약0.409m에맞춰 두 캐릭터와 노를 약0.35m 올렸다. 기존48장식은비활성으로보존한다.
- 별도 플레이어프리팹: Assets/_Project/Prefabs/Environment/DesertCarpet/DesertAdventureCarpet.prefab.
- 실제 Stroke 검증: 67.99998초완주, 장애물0/경계0, 요청5구간순서일치, maxPalaceBlend1, 야외조명복구/재시작복구 true, 손잡이 최대오차0.0000339m. 근거 output/desert/adventure-drive.txt 및 adventure-palace-play.png/adventure-oasis-play.png.
- 편집기 Unity AI 연결프로세스종료 오류가1건있었으나 맵실행/셰이더오류는없고 완주검증은정상완료했다. 해당패키지는이번범위에서변경하지않았다.
- 원본보존: 기존공유/열대맵 및 CGM궁전·다운로드양탄자 포함373파일 해시 동일. 백업 output/desert/backup/DesertBeforeAdventure-20261104.unity.
- 최신공유본: Downloads/DesertAdventure_TeamShare.unitypackage 및 동명 readme/assets 목록. 이전 DesertEightCourse_TeamShare 파일은 이전 버전으로 남아 있다.
- 최종 공유 검증: DesertAdventure_TeamShare.unitypackage 303585398bytes/247assets, gzip/tar완결·manifest·meta GUID전부일치. SHA256 70a508737d848f6e2c482f1511a309702640c4d73a6d02d6a3ed386e63492d4c. 같은프로젝트용이며새프로젝트임포트검증은하지않았다. 최종씬saved/PlayFalse,새양탄자1/기존활성0,누락스크립트0,물셰이더메시지0,태양1.55,원본373파일동일.

## 벽 · 장애물 튕기기 (2026-11-09, S15P31A206-255)

- 길 가장자리(차선 경계)와 상자 · 바위 같은 장애물에 부딪히면 강 뗏목처럼 반대쪽으로 튕겨 나온다. 예전에는 가장자리에서 장면마다 속도를
  0.65배로 줄여 벽에 붙었고, 장애물에서는 속도 0 + 0.35초 노 막힘 + 기절 별이었다(11-09 오후 운영 기록에서 2팀이 가장자리에 40번 넘게 부딪힘).
- `DesertCarpetController.BounceOff`: 벽으로 들어가던 속도의 0.55배(최소 3m/s, 들어온 속도보다 빠르지 않게)를 벽 반대쪽 넉백(`knock`)으로
  돌려주고, 벽을 따라가던 속도는 절반 남긴다. 넉백은 초당 1.5로 줄어 3m/s면 약 2m 밀린다. 0.5m/s보다 느리게 닿으면 튕기지 않고 벽을 따라 미끄러진다.
- 코는 벽을 따라 달리는 방향까지(벽으로 들어간 각도 + 10도, 최대 60도) 돌아가서, 계속 저어도 다시 벽에 박히지 않는다. 가장자리 모래 벽과 선체가
  겹쳐 회전이 막힌 장면에서도 도는 힘을 지우지 않아, 넉백으로 떨어지면 마저 돈다.
- 기절 · 노 막힘이 없어 부딪힌 직후에도 바로 저을 수 있다. 연못으로 이어지는 모래 둔덕에서는 예전처럼 가장자리가 길만 잡아 준다(튕기지 않음).
- 확인: `DesertRacePlaytest`(Stage02_Desert Play 뒤 실행) 상자 충돌 뒤 0.7m 앞에서 -0.05m로 밀려남 · 기절 없음 · 바로 저음,
  가장자리로 50도 저어 들어가면 7.95 → 7.80m로 밀리고 코가 50도 돌아 길을 따라 2.4m 더 감. 장면을 따로 띄울 때 나는 화면 분할 검사 2개만 실패(develop과 같음).
