# 경기 연출·복귀 통합 검증

관련 통합 작업: S15P31A206-195. Unity 6000.6.7f1 Windows Editor에서 최신 MR의 소스와 에셋을 새로 반영한 뒤 검사했다.

## 최신 Play Mode 결과

- **시작 → 4인 캐릭터 선택 → 맵 → 튜토리얼 → 인식/카운트다운 → 실제 코스 완주 → 결과 → 다시하기를 3판 연속 실행, 312개 검사 통과·실패 0개.** [전체 로그](frontend-flow-smoke.txt).
- 실제 공유 UI, 입력 라우터, 두 팀 보트 물리, 장애물/악어, 아이템 사용·피격·방어, 승패/시간 전달, 다시하기 초기화, 선택 화면 복귀와 씬 해제를 검사했다. 입력은 기존 FakeMotionSource의 모의 입력을 사용했다.
- 오류/예외/Assert가 발생하면 전체 흐름 검사를 실패시키도록 했다. 별도 Unity AI Assistant relay의 `connection.state_change` 연결 오류만 게임 오류와 구분한다.
- 팀별 클로즈업 손 흔들기, 얼굴 프레이밍, 인식 소실/뒤로가기 시 카운트다운 취소, 3·2·1 신호, START에서 입력·카메라·경기 시계 인계: **105개 통과**. [출발 로그](race-start-signal.txt).
- 두 팀 결과, 승리 2명/패배 2명, 팀별 독립 앨범, 클립의 팀 소유권, 영상이 없을 때의 빈 상태·저장 비활성화, 실제 앨범 저장 경로의 GIF 내보내기, 화면 이탈 시 자원 해제: **26개 통과**. [결과 로그](result-smile-shutter.txt).
- 저장한 합성 GIF의 **20프레임 전부 디코딩** 확인. [합성 GIF](smile-shutter-synthetic.gif). 실제 사람의 웹캠 영상이 아니다.

## 실행 중 발견하고 수정한 문제

팀별 앨범 코드와 달리 직렬화된 결과 프리팹에는 이전 단일 미디어 화면이 남아 있었다. scoped `NodleihiResultInstaller.Apply`로 공통 UI와 결과 화면 프리팹을 갱신해 팀별 앨범 2개와 모든 참조를 연결했다. 결과 회귀 검사도 현재 팀별 앨범과 실제 GIF 저장 기능을 검증하도록 수정했다. 수정 후 위 검사를 실행했다.

## 컴파일 및 기존 검사

- Runtime/Editor 컴파일 오류 0개. 외부 에셋과 Unity API 사용 중단 경고는 남아 있다.
- 모션 단위 검사 137개 중 129개 통과, 8개 실패. MR 작성 시 `origin/develop` 원본에서도 동일한 8개 실패를 별도 폴더에서 재현했다. [현재 검사](motion-tests.txt), [develop 비교](develop-motion-tests.txt). 이번 Play Mode 통과가 이 실패의 해결을 의미하지는 않는다.
- 패키지 manifest/lock 직접 의존성, 새 에셋 .meta, UI 프리팹 내부 참조 검사를 통과했다.
- [정체 자동 복귀](automatic-recovery.txt), [코스 표식](course-markers.txt), [HUD](responsive-hud.txt), [SOS](sos-cooldown.txt)는 앞선 작업 중 저장한 기록이다.
- [이전 출발 검사 미완료 기록](start-signal-incomplete.txt)은 위 최신 출발 검사 통과로 대체한다.

## 검증 범위의 한계

실제 4인 웹캠의 동작·웃음 감지 정확도와 Windows Player 빌드는 미검증이다. 웃음 이벤트 수신·클립 저장은 합성 미리보기와 이벤트로 확인했다. 이 한계를 MR에 유지하고, 사용자가 요청한 전체 Editor 실행 검증 통과에 따라 Ready로 전환한다. 자동 병합하지 않는다.

## 화면

![1팀 인사](team1-greeting.png)
![2팀 인사](team2-greeting.png)
![출발](race-start.png)
![1팀 결과](result-team1.png)
![2팀 결과](result-team2.png)

빨간 지붕 집은 `unity/SourceArt/imagegen/red-roof-house/`의 3면 컨셉 이미지와 프롬프트만 포함하며 3D 모델 생성은 보류 상태다.
