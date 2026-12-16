# 스핑크스 O/X 퀴즈 (S15P31A206-112)

## 범위
퀴즈 코드와 고정 79문항, 컴파일 및 이동 연동에 필요한 최소 사막 코드를 포함한다.
**사막 씬, 모델, 재질, 프리팹, StageCatalog·빌드 등록은 포함하지 않는다. 이 브랜치만 받아서는 사막 경기가 자동 실행되지 않는다.**
기존 강 경기는 사막 모터가 없으면 기존 경로를 사용한다.

## 규칙
- 경기마다 팀당 한 문제. 팀원 둘이 모두 O/X를 제출하면 판정한다. 서로 다르면 다시 묻지 않고 오답(땡)으로 처리한다(2026-11-08 변경).
- 정답은 정답판을 1초 표시한 후 이동 해제, 오답은 게임 시간 5초 정지 후 해제한다.
- 상대 팀에 배정된 문제는 통과 여부와 관계없이 제외한다. 동시·순차 도착 모두 서로 다른 문제를 받는다.
- 각 팀의 입력·화면·페널티는 독립적이다. 통과 후 재접근하면 문제 없이 통로 허가를 복구한다.
- 새 경기 시작 시 문제와 답변 상태를 초기화한다.

## 문항
`Assets/_Project/Resources/Desert/SphinxQuizQuestionsDraft.json`은 기존 GUID 유지를 위해 이름을 유지한 확정 데이터다.
`status=USER_APPROVED`, SPH001–SPH080 중 SPH046을 제외한 79개. 사용자 제공 정답을 사용하며 3번은 사용자 승인에 따라 X이다.
로컬 TextAsset으로 빌드에 포함하므로 DB·API가 필요하지 않다. 클라이언트 데이터에는 정답도 포함된다.

## 사막 씬 연결 (별도 작업)
1. 각 팀 양탄자에 Rigidbody, DesertCarpetController, KeyboardRowingBoat, SphinxQuizEncounter를 연결한다.
2. Encounter의 questionBank에 위 JSON을 넣고 플레이어 슬롯을 각각 1/2, 3/4로 지정한다.
3. 각 팀 followCamera를 지정하여 HudRect가 해당 카메라의 분할 viewport를 사용하게 한다.
4. 스핑크스 모델 루트에 SphinxPassageGate를 붙이고 movingRoot·충돌체와 두 Encounter의 passageGate를 연결한다.
5. 공통 경기 입력에서는 SphinxRaceInput.router에 기존 VisionInputRouter를 연결한다. SphinxRaceInput은 SphinxQuizKeyboardInput도 활성화하므로 모션과 키보드 입력을 함께 사용할 수 있다.
6. RaceStageRoot의 팀별 보트·카메라·입력과 StageDefinition/StageCatalog/빌드 씬 등록은 사막 통합 작업에서 수행한다.

## 의존 코드
DesertCarpetController는 이동 정지와 재시작을 제공하며 DesertCourse/DesertLoopCourse/DesertOasisSurface는 위치 계산에 필요하다.
IRowingCourseMotor와 KeyboardRowingBoat 분기는 공통 입력·이동 연결을 제공한다.
RaceSession은 모터 Rigidbody를 키네마틱으로 유지하고, BoatFollowCamera/RaceWrongWayMonitor는 사막 좌표를 사용한다.
RaceMotionGuideOverlay는 O/X 선택 요청에 단일 동작 정답처럼 보이는 가이드를 겹쳐 표시하지 않는다.

## 검증 범위
원본 통합 프로젝트의 실제 플레이에서 동시/순차 출제, 독립 정답·오답, 5초 정지, 재접근 및 새 경기 초기화 등 20항목을 통과했다.
이 분리 브랜치에서는 문항 79개·고유 ID·원본 파일 일치와 전체 런타임 C# 컴파일을 별도로 확인한다.
실제 카메라 모션 인식 및 이 브랜치의 사막 씬 실행 검증은 포함하지 않는다.

## 사용자 제공 패널 디자인
Resources/Desert/QuizUI PNG 원본 3개를 사용한다. 팀별 슬롯은 답변 수신 시 노란색으로 표시하며 정답 결과 1초, 오답 결과 5초 동안 이동을 멈춘다. 두 사람 답이 다르면 오답 결과판에 "두 사람의 답이 달라서 땡!"을 함께 표시한다. 동작 인식 하드웨어가 아닌 입력 수신 이후 상태와 타이머를 검증한다.

후속: 패널840×480, 상단13%배치 최대46%높이. SphinxRaceInput이 키보드 컴포넌트 활성화. 1P Q/E,2P O/P,3P T/Y,4P I/U로 O/X 선택. 제목과 1P~4P는 실제 폰트를 균일 배율로 표시한다.

최신 검증: 원본 통합 프로젝트에서 정답 1초·오답 3초의 팀별 독립 해제와 실제 키보드 입력, 카메라 HUD 비겹침을 확인했다. 이번 커밋은 퀴즈 코드·UI 리소스·문서만 포함하며, 물웅덩이 이동·도로 폭·사막 씬 변경은 제외한다.

2026-11-08: 팀원 답이 다르면 다시 묻지 않고 오답(5초 정지)으로 처리하도록 바꿨다. 위 최신 검증의 "오답 3초"는 당시 기록이며, 현재 코드(`SphinxQuizEncounter.SubmitMotion`)의 오답 정지는 5초다.
