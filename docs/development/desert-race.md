# 사막 실제 경기 화면

## 실행
- Unity에서 `Assets/_Project/Scenes/Stage02_Desert.unity`를 열고 Play.
- 기존 강과 동일하게 Bootstrap/Frontend의 준비 과정을 거쳐 공통 경기 HUD로 진입한다.
- 명시 실행 메뉴: `noddsay > Playtest > Play Current Stage + HUD (Keyboard)`.
- 맵 선택의 사막 목적지에 Stage02_Desert를 연결했다. 서버 sceneKey는 임의 생성하지 않았으므로 서버 모드의 콘텐츠 등록은 별도다.

## 연결한 기능
- 1팀(1P·2P), 2팀(3P·4P)의 독립 양탄자와 좌우 카메라.
- 기존 공통 설정(소리/카메라 선택/종료), SOS 버튼과 쿨다운, 충돌 감속·스턴·카메라 반응.
- 공통 경기 시간, 실제 코스 진행도/순위/위치 표시, 콤보 및 결승/결과 흐름.
- 공통 입력 라우터와 카메라 패널. 실제 영상은 기존 인식 모듈이 제공하는 텍스처를 공유한다. 키보드 테스트 모드에서는 영상이 없으면 기존 안내 그림을 표시한다.
- 선택 캐릭터 4명과 기존 Synty 노. O/X 퀴즈는 각 팀 입력 요청/진행 상태를 분리하고 퀴즈 중 SOS를 막는다.
- 기존 DesertCarpetSandbox와 강 씬은 그대로 두고, 공통 보트 API의 선택적 코스 모터에 사막 이동을 연결했다.

## 키보드 테스트
공통 강 키 설정과 동일하다. 1/2/3/4 전진, Q/W/E/R 후진. A/S/D/F 유지 입력, Z/X/C/V 추적 상태, H/J/K/L 요청된 모션 테스트. 실제 카메라 인식을 검증한 결과로 간주하지 않는다.

## 검증 기록
- Unity 컴파일 및 git diff --check 수행.
- 저장한 씬 IsComplete=true, 외부 씬 참조/누락 스크립트 0.
- output/desert/race/checks.txt: 26항목 중 25 통과, 독립성 검사 1건 실패 원문 보존.
- 실패 원인: 기존 양탄자 부유의 수직 변화까지 전체 이동으로 측정. independent-diagnostic.txt에서 상대 팀 스트로크0/수평이동0/수직부유0.031477m 확인. 입력 간섭은 없음.
- 설정 열기/닫기, 양팀 SOS/쿨다운/복구 위치, 실제 장애물 충돌 스턴, 콤보, 손-노 오차, 양팀 퀴즈/다른 답 재요청/오답5초/재시작, 실제 결승선 통과 시 공통 종료를 확인.
- river-regression.txt: 강 모터 미사용, 기존 이동/SOS 및 두 카메라 통과.
- settings.png, quiz.png, initial.png: 실제 실행 캡처. 실제 기기의 사람 모션 인식은 미검증.
- 설정 창은 기존 강과 동일하게 일시정지 기능을 제공하지 않는다.

- 최종 Game 원본: output/desert/race/final-race.png. 최종 콘솔 Error/Exception 0. 평가 에이전트 최종 통과(실제 웹캠 인식 제외).
