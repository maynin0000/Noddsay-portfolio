# 경기 시작 카메라 연출 (S15P31A206-155)

Bootstrap → 캐릭터·맵 선택 → 튜토리얼 → 카메라 체크의 기존 준비 흐름에 연결한다.
참고: [마리오 카트 8 플레이 영상의 13–21초](https://www.youtube.com/watch?v=d36gUPPMvnU&t=13s).

## 동작

1. 인식 확인 중에는 두 팀 보트의 중심을 바라보는 정면 사선 카메라 하나를 사용한다.
   네 사람의 인식 미리보기는 하나의 프레임 안에 화면 아래쪽에 배치한다.
2. 네 사람의 `CircleO` 확인과 현재 추적 상태가 모두 유효해지면 자동으로 회전한다.
   인식 미리보기도 같은 진행률로 좌하단·우하단에 이동한다.
3. 두 팀 중앙의 후면 구도에 도착한 후 두 카메라로 나눈다. 분할 첫 프레임은
   동일한 중앙 구도의 좌우 절반이며, 각 카메라가 해당 팀의 기존 추적 위치로 이동한다.
4. 분할 이동까지 완료되면 자동으로 3 → 2 → 1 카운트다운을 진행한다. 화면 중앙의
   신호등에 빨간 불이 왼쪽부터 하나씩 누적 점등된다. 별도 시작 버튼은 필요 없다.
5. 기존 `BeginRace`가 두 보트의 물리·입력과 공통 경기 시계를 함께 시작한다.
   시작 호출이 실패한 경우에만 기존 시작 버튼으로 재시도할 수 있다.
6. 경기 시작이 성공하면 신호등이 위로 사라지고 `START!`가 잠깐 나타난 뒤 사라진다.
   START 연출 중에도 이미 시작된 경기 시계와 입력은 정상 동작한다.

회전·분할·카운트다운 중 인식이 끊기면 카운트다운을 즉시 취소하고 정면 확인 화면으로
돌아간다. 추적이 복구된 자리에는 준비 동작을 다시 요청한다. 뒤로가기·컴포넌트 비활성화·
씬 해제 시 카메라 제어권과 투영 행렬을 복원하고 이전 카운트다운을 중지한다.

## 책임과 설정

- `RaceIntroDirector`: 준비 연출 상태와 카메라 제어권. `RaceStageRoot`가 가진 보트·카메라를
  명시적으로 전달받는다. 맵 이름·월드 좌표·오브젝트 검색 순서에 의존하지 않는다.
- `NodleihiFlow`: 기존 입력 라우터의 준비 결과 전달, 미리보기 UI, 카운트다운과 경기 시작.
- `RaceStartSignalView`/`RaceStartSignalGraphic`: 공통 Canvas의 신호등과 START 연출.
  경기 시작을 결정하거나 자체 카운트다운을 실행하지 않는다. `Navigate(Race)` 완료 후
  START를 표시하므로 Camera 페이지 비활성화로 잘리지 않는다. 입력 레이캐스트는 통과한다.
- `BoatFollowCamera`: 분할 완료 후 기존 경기 추적·낙하·부스터 연출을 다시 담당한다.
- `Settings/UI/RaceIntro.asset`: 회전/분할 시간, 보간 곡선, 앞쪽 각도, 거리, 높이, 시야각,
  두 팀을 담는 여백. 위치는 두 보트의 실제 중심·방향·간격과 화면 비율로 계산한다.
- `Settings/UI/RaceCameraUi.asset`: Canvas 기준 인식 프레임·팀별 미리보기·확인 배지의 시작 및
  도착 위치/크기, 카운트다운 위치·크기·색·외곽선. 3D 카메라 설정과 UI 배치를 분리한다.
  경기 중 구석에 고정되는 팀 카메라 칸은 `dockedBounds`(195×237) 안에서 웹캠 절반 프레임의
  비율을 유지한 크기로 계산한다(`CameraPreviewLayout.Place`). 경기 칸에는 팀 캡션이 없고
  팀 색 테두리로 팀을 구분한다. 값을 바꾼 뒤 `noddsay > UI > Apply Race Camera Layout`으로
  프리팹의 미리보기 배치만 다시 굽는다(아이콘·테두리 등 꾸밈은 그대로). 자동 실행기 명령은
  `race-camera-layout`, `review-hud-play`, `hud-report`다.
- `Settings/GameRules.asset`: 기존 `countdownSeconds`를 사용한다.
- `Settings/UI/RaceStartSignal.asset`: 신호등 위치·크기·색, 진입/퇴장 시간, START 문구·색·크기·
  유지 시간. `Widgets/RaceStartSignal.prefab`으로 재사용할 수 있다. 기존 Countdown TMP는
  진단용 값만 유지하고 렌더러를 끄므로 숫자가 겹치지 않는다.

연출 프로필은 공통 `NodleihiUIRoot.prefab`에 연결되어 있다. 새로 생성하는 UI에도
`NodleihiSandboxBuilder`가 같은 프로필을 연결한다. 맵별 UI나 카메라 복제본은 만들지 않는다.
기존 맵 직접 Play는 개발 진입점 정책에 따라 준비 완료 후 경기로 바로 진입할 수 있다.

신호등만 갱신할 때는 `noddsay/UI/Apply Race Start Signal`을 사용한다. 기존 화면 전체를
재생성하지 않고 공통 루트의 위젯과 참조만 갱신한다. 신호등 검증은
`noddsay/Product/Review Race Start Signal`에서 Bootstrap 흐름으로 실행하며,
`Artifacts/RaceStartSignal/review.txt`와 3/1/START 캡처를 남긴다. 준비 중 물리·입력·시계 고정,
추적 소실과 뒤로가기·재진입 취소, 점등 순서, 실제 경기 시작 이후 START 표시와 자동 종료를
검증한다. 입력은 FakeMotionSource를 사용하므로 실제 웹캠 인식 정확도 검증은 포함하지 않는다.

2026-11-04 신호등 검증: Unity Editor에서 위 흐름 91개 검사를 통과했다.
3/1 점등 및 START 실제 Game 뷰 캡처를 확인했으며 Console Error는 없었다.

## 검증 및 영상 재생성

`RaceIntroReviewBuild.Build`를 Unity `-batchmode -quit -executeMethod`로 실행하면
`Builds/Camera155Review/NoddsayIntro.exe`를 만든다. 이 빌드에만 `RACE_INTRO_REVIEW`를
정의하므로 일반 제품 빌드에는 자동 입력·녹화 코드가 포함되지 않는다.

프로젝트 폴더에서 해당 실행 파일을 다음 인자로 실행한다. 플레이어 창이 실제로 렌더링되어야
녹화가 가능하므로 숨김/최소화 상태로 실행하지 않는다. 네이티브 앱 실행 도구를 사용할 때는
실행 파일 옆에 `run-intro-review.flag` 파일을 두면 같은 검증이 시작된다.

```text
--race-intro-review -screen-width 1280 -screen-height 720 -screen-fullscreen 0
```

`Artifacts/Camera155/review.txt`에 실행 검증 결과, `frames/`에 실제 렌더링된 프레임,
`frames.tsv`에 프레임 시각을 남긴다. 이 검사는 실제 Bootstrap·Frontend·강 맵과 보트·
경기 상태를 사용하고 동작 신호만 기존 `FakeMotionSource`를 통해 입력한다.
실제 웹캠 인식 정확도나 서버 인증을 검증한 결과로 사용하지 않는다.

검증 항목: 초기 단일 화면, 회전·분할·카운트다운 각각의 인식 소실, 뒤로가기 후 재진입,
분할 완료 전 카운트다운 차단, 3·2·1 순서, 준비 중 물리·시계 고정, 자동 경기 시작,
두 팀 이동, 카메라 제어권 반환, 씬 해제. 기존 `FrontendFlowSmoke`도 자동 출발 조건에
맞추어 연결되어 있다.

2026-11-04 검증: Unity 6000.6.7f1 Windows Development Player에서 위 흐름 45개 검사 통과,
기존 MotionSignal 78개 검사 통과. 이동·회전한 보트에 대한 구도 불변성과 최초 분할 프레임의
연속 투영도 확인했다. 최종 실제 실행 영상은 `Artifacts/Camera155/race-camera-intro.mp4`
(1280×720, 약 14초), 결과는 `Artifacts/Camera155/review.txt`에 있다.

같은 날 `origin/develop`의 `dad7148`을 병합한 뒤 Windows 빌드와 실행 검증 49개,
MotionSignal 78개를 다시 통과했다. 계정 없는 타이틀 시작을 검증 진입점으로 사용하며,
공통 설정 버튼의 준비 단계 표시 정책, 인식 창의 플레이어 구분선, 양 팀 콤보 HUD가
카메라 연출과 함께 유지되는지 추가로 확인한다. 실제 웹캠 인식·서버 인증·전체 코스
3회 회귀 검사는 이번 병합 검증에 포함하지 않았다.
