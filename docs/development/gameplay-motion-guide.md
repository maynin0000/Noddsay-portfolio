# 경기 중 팀별 모션 가이드

공통 Frontend의 경기 페이지에 `RaceMotionGuideOverlay`가 하나 있으며, 각 팀 화면 중앙에
반투명 동작 그림과 안내를 표시한다. 맵 씬에 별도 HUD를 추가하지 않는다.

## 표시와 입력의 관계

- 장애물·이벤트가 기존 `VisionInputRouter.Request(MotionRequest)`로 동작을 요청한다.
- 가이드는 `RequestsChanged` 알림과 `CopyPendingRequestsTo` 읽기 전용 스냅샷을 이용한다.
  UI에서 인식 요청을 중복 생성하거나 성공 판정을 하지 않는다.
- 개인 슬롯은 1P·2P = 1팀, 3P·4P = 2팀이다. `playerSlot = 0`은 `team`의 두 사람을 대상으로 한다.
- 해당 팀의 요청만 표시한다. 여러 동작이 겹치면 카탈로그의 우선순위, 같은 우선순위면 오래된 요청이 먼저다.
- 한 명이 개인 요청을 완료하면 초록색 `동작 완료`로 바뀌고, 다른 사람의 안내는 유지된다.
  팀 단위 요청의 성공은 기존 입력 소스의 두 사람 합산 판정을 따른다.
- 완료·취소·만료 시 사라진다. 라운드 종료·입력 소스 변경·페이지 전환에서도 이전 요청이 남지 않는다.
- 안내 그림은 카메라 카드 밖에 있다. 실제 미리보기 텍스처로 전환해도 가이드는 유지되며,
  모든 가이드 Graphic/CanvasGroup은 클릭을 가로채지 않는다.

## 동작 목록

`Settings/UI/MotionGuideCatalog.asset`에서 제목·설명·협동 여부·우선순위를 조정한다.

| MotionCode | 표시 |
| --- | --- |
| EscapeX | 탈출 X |
| CrocClap | 악어 박수 — 벌리기/모으기 반복 |
| DodgeLeft / DodgeRight | 왼쪽/오른쪽으로 피하기 |
| Bow | 숙이기 — 정면/측면 시범을 순서대로 반복 |
| CircleO | O 만들기 |
| Eagle | 독수리 |
| Peek | 눈 가리기 |
| Hula | 울라울라 — 두 사람 |
| Surprise | 상상도 못한 정체 — 두 사람 |
| Patmat | 패트와 매트 — 두 사람 |
| Fusion | 퓨전 — 두 사람 |
| Tada | 짜란 — 두 사람 |

현재 실제 맵에는 낮은 통나무(Bow), 악어(CrocClap) 요청이 있다. 탈출 X(EscapeX)는 요청 없이 언제든 받으므로 가이드 그림이 뜨지 않고,
배가 걸리면 "둘이 함께 X" 안내 문구만 나온다(S15P31A206-220).
나머지도 가이드는 준비되어 있으나, 어떤 장애물·이벤트에서 요청할지는 해당 게임 로직에서 연결해야 한다.
협동 동작은 팀 요청을 권장한다. 개인 요청으로 사용하면 비대상 파트너는 인식 대기 대신 `짝 동작`으로 표시한다.
첨부 모션 시트의 악어 열기/닫기와 숙이기 정면/측면은 각각 하나의 입력 동작이다.
입력 코드는 13종이고 시범 애니메이션은 15개다.

## 흰색·회색 풍선 애니메이션

승인된 둥근 풍선 캐릭터의 투명 프레임을 공통 가이드에 사용한다. 패트와 매트는 두 사람 모두
팔을 펴서 주먹을 맞대며, 퓨전은 위아래 손이 모두 맞닿는 수정본이다.

- `Settings/UI/MotionGuideAnimations/`: 15개 `MotionGuideAnimationClip`과 원본 매핑 `manifest.json`.
- `Art/UI/Nodleihi/MotionGuides/Loops/`: 투명 아틀라스 75장. 각 시범은 72프레임, 12fps, 6초 반복이다.
- 카탈로그의 `animations` 배열이 입력 코드와 시범을 연결한다. 악어 박수와 숙이기는 각각 두 시범을 이어 재생한다.
- 악어 박수의 기존 두 클립(`02-croc-open`, `03-croc-close`)은 팔꿈치를 편 측면 동작으로 교체했다.
  각각 6초 동안 세 번 박수 치는 동일한 반복이며, 기존 GUID와 15개 시범 연결을 유지한다.
  튜토리얼은 첫 클립 하나를 원래 속도로 재생한다. 원본과 재생성 스크립트는 `SourceArt/CrocodileMotion/`에 있다.
- `MotionGuideSpritePlayer`는 `RawImage` UV를 바꿔 재생한다. 매 프레임 텍스처를 생성하거나 영상을 디코딩하지 않는다.
  아틀라스는 CPU 읽기 복사·밉맵 없이 압축 임포트하며, 그림 비율을 유지한다.
- 시범 자세부터 시작하고 준비·동작을 반복한다. 동일 요청의 상태 갱신은 재생 시계를 초기화하지 않는다.
  취소 후 같은 동작의 새 요청은 다시 시작한다. 완료·페이지 전환 시 재생 참조를 정리한다.
- 독수리(`09-eagle`)는 차렷부터 시작(`startFrame: 0`)해 팔을 들고, 손목을 바깥으로 꺾은 자세를 유지한 뒤
  팔을 내리는 6초 동작을 반복한다. 팔꿈치뿐 아니라 손목 각도가 보이도록 승인된 프레임으로 교체했다.
- `MotionGuide.asset`의 `spriteOpacity`와 기존 전체 `opacity`로 투명도를 조절한다.
- 공통 `MotionGuideOpacity` 재질은 원본 색을 유지하며 이미지에 들어 있는 알파를 1.1배 보정한다(몸통 약 86% → 94%).
  전체 `opacity`는 1, 벡터 대체 그림의 `figureOpacity`는 0.8이다. 짝 동작의 전용 재질은 그대로 사용한다.
  애니메이션 참조가 없는 항목은 기존 벡터 시범으로 표시한다.
- `noddsay > UI > Apply Animated Motion Guides`는 해당 아틀라스 설정·클립·공통 위젯만 갱신한다.
  전체 `SandboxBuilder`를 실행할 필요가 없다.

## 스타일과 프리팹

- `Settings/UI/MotionGuide.asset`: 투명도, 색상, 등장/퇴장 시간, 안내 문구, 배치 기준.
- `Prefabs/UI/Nodleihi/Widgets/RaceMotionGuide.prefab`: 재사용 위젯.
- `Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab`: 제품 공통 HUD의 실제 인스턴스.
- `noddsay > UI > Apply Team Motion Guides`: 기존 화면을 재생성하지 않고 이 위젯만 설치/갱신한다.

## 카메라 없이 확인하기

전체 흐름은 Bootstrap에서, 맵/HUD는 등록된 맵 씬에서 Play한다.
통나무·악어·탈출 안내가 나온 뒤 **H/J/K/L**은 현재 요청된 동작을 각각 1P/2P/3P/4P가 성공한 것으로
가짜 입력 소스에 전달한다. 키의 원본은 `Settings/MotionKeyboardBindings.asset`이다.

`noddsay > Product > Review Team Motion Guides`는 등록된 맵과 공통 HUD를 실행해
13종 요청 주입, 팀 분리, 부분 완료, 취소/만료, 입력 소스 교체, 공유 미리보기,
실제 장애물 요청을 점검한다. 결과와 화면 캡처는 `Artifacts/MotionGuideReview/`에 저장한다.
`MotionRequestLifecycleReview.Run()`은 입력 요청 수명과 재진입 회귀 검사를 수행한다.

이 검사는 화면·요청 연결을 검증한다. 실제 AI 카메라의 자세 인식 정확도와 지연은 AI 모듈 통합 후 별도 확인한다.

`noddsay > Product > Review Animated Motion Guides`는 애니메이션의 팀 분리·부분 완료·
재생 유지·새 요청 재시작과 추가 시범을 검사한다. 결과는 `Artifacts/MotionGuideAnimationReview/`에 저장한다.
모의 요청 검사이므로 실제 네 명의 카메라 인식이나 Windows 빌드 검증과 구분한다.
