# Unity 비전 입력 수신 기반 (S15P31A206-102)

[모션 규격 v0.1](../api/motion-signal-contract.md)에 맞춘 게임 쪽 수신 기반이다. 실제 CameraMotionSource와 모델은 비전 담당자가 제공한다. 가짜 입력 검증은 실제 카메라·인식 품질·통합 데모 검증과 구분한다.

## 비전 담당자 연결 방법

1. `Noddsay.Motion.IMotionSource`를 구현한 MonoBehaviour를 만든다. 공통 DTO·열거형은 `Assets/_Project/Scripts/Motion/`의 정의를 사용하고 중복 선언하지 않는다.
2. 씬의 `VisionInputRouter`에서 **Motion Source** 참조를 FakeMotionSource에서 CameraMotionSource 컴포넌트로 바꾼다. 가짜 컴포넌트는 끄거나 제거한다. 보트 쪽 코드는 바꿀 필요 없다.
3. 이벤트는 Unity 메인 스레드에서 전달한다. playerSlot은 1~4, 1·2번은 A팀, 3·4번은 B팀이다. capturedAtMs는 판정의 근거가 된 카메라 장면의 `Time.realtimeSinceStartupAsDouble * 1000` 시각을 유지한다.
4. TrackingChanged는 상태 변경 때만 보내도 된다. **GetTracking(slot)은 항상 현재 상태를 반환**해야 한다. 장치 오류·인식 소실 때 Lost/OutOfArea로 갱신한다. 이벤트가 잠잠하다는 이유로 입력을 만료시키지 않는다.
5. 컴포넌트 비활성화·소스 교체·판 종료 시 구독·유지 입력·적용 표시·요청을 해제한다. 인식 복구만으로 과거 유지 입력을 재개하지 않는다.

WebSocket·JSON·포트·재접속 프로그램은 사용하지 않는다. sequence는 로그용이다.

## 스마일 셔터 연결

웃음 판정은 AI 모듈이 제공한다. 기존 몸 동작용 `IMotionSource` 계약은 바꾸지 않는다.
같은 소스 컴포넌트가 선택 확장인 `Noddsay.Motion.ISmileSource`를 구현하고,
Unity 메인 스레드에서 `SmileDetected(new SmileEvent(playerSlot, confidence))` 이벤트를 전달하면 된다.
`playerSlot`은 기존과 같은 1~4, `confidence`는 0~1이다.
별도 어댑터를 쓰면 공통 UI 루트의 `SmileShutterRecorder.ReportSmile(playerSlot, confidence)`을 호출할 수도 있다.
현재 `CameraMotionSource`에는 웃음 판정이 없으며, 이 확장은 AI팀의 감지 신호 연결을 위한 수신부다.

녹화기는 `VisionCameraFeed`의 기존 공유 영상을 이용하며 웹캠을 추가로 열지 않는다.
기본값은 8fps, 최대 480px, 감지 전 1초 + 후 1.5초, 촬영 간격 8초, 경기당 최대 4개다.
`Assets/_Project/Settings/UI/SmileShutter.asset`에서 조절한다.
웃음 신호·영상이 없으면 영상을 만들어내지 않고 결과 화면에 빈 상태를 표시한다.
결과 화면에서는 움짤을 반복 재생하고 GIF로 저장한다. 기존 체크포인트 사진도 함께 넘겨볼 수 있다.
저장 위치는 `Application.persistentDataPath/NodleihiMemories`이며, 내보내지 않은 데이터는
메모리에만 유지하고 결과 화면을 나갈 때 해제한다. 자동 업로드는 하지 않는다.

Editor 메뉴 `noddsay > Product > Review Result and Smile Shutter`는 합성 미리보기와 웃음 이벤트로
녹화·재생·GIF 내보내기·해제를 검사한다. 실제 4인 웹캠의 웃음 감지 정확도 검증과 구분한다.

## 게임에서 사용하는 함수

```csharp
router.SetRound(RoundState.Start);
router.Request(new MotionRequest {
    requestId = 7, playerSlot = 2,
    motionCodes = new[] { MotionCode.DodgeLeft }, windowMs = 3000
});
router.GestureReceived += result => { /* 요청 성공 */ };
router.RequestExpired += id => { /* 시간 초과 */ };
router.Cancel(7);
router.SetRound(RoundState.End);
```

시간 초과·취소·다른 대상·허용하지 않은 모션·중복 감지는 게임에서 걸러낸다. 요청 중에는 대상의 젓기를 해제한다. 카메라의 감지 여유 0.5초와 관계없이 게임의 windowMs가 성공/실패 기준이다.

## 비전 없이 실행

Unity 메뉴 **noddsay → Motion → Create Receiver Test Scene (102)**를 누르면 `Assets/_Project/Scenes/Sandbox/MotionReceiver102.unity`에 화이트박스 코스·보트·추적 카메라·입력 표시를 만든다. 인식 모델과 외부 장식 에셋이 필요 없다.

Play 후 Game 창에 포커스를 둔다. 1·2는 좌·우 노 전진, Q·W는 후진, A·S는 유지 전진 토글, Z·X는 인식/소실 토글이다. H/J/K/L은 각각 1~4P의 모션을 보낸다. FakeMotionSource의 Simulated Gesture(기본 Bow)로 보낼 동작을 고른다. 요청된 동작만 감지되며 숙이기는 1팀 H·J, 2팀 K·L로 각각 테스트한다. **FAKE keyboard input**은 실제 인식이 아니라는 표시다.

FakeMotionSource는 3·4번도 지원한다(3·4, E·R, D·F, C·V). 단일 보트 씬에서는 1·2번만 연결된다.

## 검증

- 순수 C# 회귀: `dotnet run --project unity/tests/MotionSignal/MotionSignal.Tests.csproj -c Release`
- Unity 배치: `-batchmode -nographics -projectPath <프로젝트> -executeMethod Noddsay.Editor.MotionReceiverSetup.Verify -logFile <로그>` (검사 메서드가 종료하므로 -quit은 붙이지 않는다.)
- 확인 범위: C# 이벤트 수신·자리·전진/후진·유지 입력 해제·소스 교체·변경 이벤트 없는 상태 유지·요청과 시간 판정. 배치 검사는 실제 KeyboardRowingBoat와 Rigidbody 이동도 확인한다.
- **남은 실제 통합:** CameraMotionSource 연결, 내장 웹캠 4인 인식과 노젓기, 장치 오류·자리 유지·지연·통합 데모. 비전 코드가 아직 없어 완료 처리하지 않는다.

2026-11-03 검증: 순수 C# 44개 통과. Unity 6000.6.7f1 참조 어셈블리로 전체 런타임·에디터 스크립트 컴파일 통과. 별도 최소 Unity 프로젝트에서 실제 Rigidbody 이동·유지 입력·소실 해제를 검사해 MOTION102_PLAY_PASS 및 종료 코드 0을 확인했다. 이 최소 프로젝트의 UnityEditor.Search 시작 색인에서는 별도 ArgumentOutOfRangeException이 기록됐으며 게임 입력 코드의 예외와 구분한다. 화면 렌더링·실제 웹캠·인식 모델은 이 배치 검사 범위가 아니다.

## 팀 카메라 영상 (179번)

v0.1의 IMotionSource에는 영상 API가 없다. 팀 카메라 UI를 사용하려면 선택적으로 IMotionPreviewSource를 구현한다. 인식에 쓰는 같은 Texture를 PreviewTexture로 공유하고 PreviewMirrored와 자리 영역을 제공한다. 별도 캡처·인코딩은 필요 없다. 이 선택 확장을 구현하지 않아도 보트 입력은 동작한다.
