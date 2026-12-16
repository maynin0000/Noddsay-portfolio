# Android 폰 앱 이식 (폰 카메라 인식 + TV 미러링)

날짜: 2026-11-12
근거: 사용자 요청 — 폰에 앱을 깔고 TV로 미러링해서 플레이, 폰 카메라로 모션 인식. 결정: **Android만**, **PC판과 같은 4명**, **전체 이식 설계부터**.

## 목표
- 같은 Unity 프로젝트(6000.6.7f1)에서 Windows `.exe`와 함께 Android `.apk`를 빌드한다. 별도 프로젝트·브랜치 분기 없음.
- 폰 1대가 게임 실행 + 전면 카메라로 4인(1P~4P) 인식을 모두 맡는다. 화면은 TV로 미러링한다.
- 게임 코드(보트·HUD·판정)는 바꾸지 않는다. `IMotionSource` 경계 아래(카메라 열기)와 Windows 전용 기능만 플랫폼별로 나눈다.

## 사용 구도
```
 [TV] ◀── 미러링 (유선 HDMI 또는 무선) ── [폰: TV 아래 거치, 가로, 전면 카메라가 플레이어 쪽]
                                              │
                    2.5~3 m                    ▼
               1P   2P   3P   4P  (서서 한 줄, PC판과 같은 구도)
```
- 메뉴(로그인·캐릭터·맵 선택)는 폰 화면 터치로 조작한다. 경기는 모션으로만 한다.
- 전면 카메라를 쓰므로 폰 화면이 플레이어 쪽을 본다(플레이어는 TV를 본다).

## 현재 코드 기준 이식 판정
이미 Android 대응되는 것:

| 항목 | 상태 |
| --- | --- |
| 인식 엔진 | Unity Inference Engine 2.6.1 + BlazePose ONNX + `WebCamTexture` — 모두 Unity 내장이라 Android에서 그대로 돈다(외부 프로세스·Python 없음). |
| 빌드 모듈 | 로컬 Unity 6000.6.7f1에 `AndroidPlayer` 설치됨. Android 설정 IL2CPP · ARM64 · minSdk 26 이미 지정. |
| 웹 실행 게이트 | `WebLaunchGate.Required`가 `WindowsPlayer`에서만 참 → Android는 바로 실행. 수정 불필요. |
| 하이라이트 MP4 | `HighlightSaver`가 Windows 외에서는 `done(null)` → 크래시는 없음(저장만 안 됨). |

막히는 것(수정 필요):

| # | 위치 | 문제 | 대응 |
| --- | --- | --- | --- |
| B1 | `Core/AppSession.cs:33` | `WindowsRefreshTokenStore`를 무조건 생성 → 생성자가 `PlatformNotSupportedException`. **앱 시작 즉시 실패.** | Android에서는 디스크 저장 없는 메모리 저장소 사용(로그인 유지 꺼짐). 보안 저장(Android Keystore)은 후속. |
| B2 | `Motion/CameraDevicePreference.cs:16` `Resolve` | 대체값 `devices[0]`은 보통 **후면** 카메라. `VisionCameraFeed`·설정 화면도 이 값을 쓰고, `UI/.../WebcamView.cs:65`는 `devices[0]`을 직접 씀. 카메라 권한 요청 없음. | Android: `Resolve`에서 `isFrontFacing` 우선(한 곳에서 해결), `WebcamView`도 `Resolve` 사용. `CameraMotionSource`는 `OnEnable` 한 번만 초기화하고 장치 0개면 예외(`:318`)라, **권한이 허용된 뒤에 초기화**(허용 콜백에서 다시 초기화). 거부 시 "설정에서 카메라 허용" 안내. |
| B3 | 카메라 회전 | `videoVerticallyMirrored`는 이미 처리됨(`CameraMotionSource.cs:374,380,385`). 하지만 `videoRotationAngle` 처리는 0건 — `PoseTracker4.Process(..., flipY)`에 회전 인자가 없음. | 화면을 **한쪽 가로로 고정**(B7)해 회전각을 한 값으로 만든 뒤, 회전을 `PoseTracker4`·`SmileScorer`·`HighlightRecorder.cs:166` 입력과 미리보기 UV(`NodleihiFlow.CameraPresentation.cs:187`, `VisionRaceInput.cs:131`, `PlayerPhotoCapture.cs:20`)에 반영. 미리보기들은 상하반전도 아직 안 씀(`ToUv(crop, IsMirrored)`만) — 같이 맞춘다. |
| B4 | `GoogleLoginClient` + `GoogleLoopbackReceiver` | 루프백 OAuth는 데스크톱 전용. | **수정 불필요(1단계에서 확인).** 제품 흐름(`NodleihiFlow`)은 계정 없이 시작하고 로그인 페이지를 끄며(`DisableLegacyAccountPage`), 로그인은 Windows 웹 실행(`WebLaunchGate`)으로만 들어온다. Android는 계정 없는 플레이. Android 계정 연결은 후속. |
| B5 | 저장·열기 경로 | 현행 Nodleihi 결과 화면은 이미 `persistentDataPath`(`ResultTeamMediaView.cs:94`). 하이라이트 저장 버튼은 Android에서 항상 오류(`:109`). `MyPictures` 사용처(`ResultScreen.cs:116`, `LocalGameApiBridge.cs:94`)와 `file:///` OpenURL(`ResultScreen.cs:122`)은 구 Flow·OnGUI 디버그 경로. | Android에서 하이라이트 저장 버튼 숨김. 구 경로는 실제 빌드 흐름에서 쓰이는지 먼저 확인하고, 쓰일 때만 `persistentDataPath`로. 갤러리 노출은 후속. |
| B6 | `PoseTracker4`, `SmileScorer` | `BackendType.GPUCompute` 고정 — 컴퓨트 셰이더 필수. Android Graphics API가 `m_Automatic: 1`(Vulkan+GLES3). | Automatic을 끄고 **Vulkan → GLES3(3.1 필요)** 순서로 명시, `openGLRequireES31` 켬. GLES3.1도 컴퓨트를 지원하므로 Vulkan 전용으로 제한하지 않음. |
| B7 | `ProjectSettings.asset:11` `defaultScreenOrientation: 4` | 자동 회전. 가로 왼쪽↔오른쪽이 바뀌면 카메라 회전이 0°↔180°로 뒤집혀 **1P~4P 좌석 순서가 바뀜**. | **가로 한쪽(Landscape Left)으로 고정**. |
| B8 | `ProjectSettings.asset:192` `ForceInternetPermission: 0` | API가 `UnityWebRequest`가 아닌 `HttpClient`(`ApiClient.cs:46`)라 INTERNET 권한 자동 감지가 안 될 수 있음 → 로그인·API 전부 실패. | `ForceInternetPermission: 1`. |
| B9 | `Keyboard.current` 13개 파일(Sandbox 포함) | 확인한 곳은 null 체크 있음(`NodleihiFlow.cs:443`, `CharacterSelectView.cs:70`, `LoginScreen.cs:46`). 실제 위험은 **키보드로만 되는 동작**. | 4단계에서 터치만으로 전체 메뉴 흐름 완주로 검증. |

## 기술 선택
| 결정 | 대안 | 선택과 이유 |
| --- | --- | --- |
| 플랫폼 분기 | 별도 프로젝트 / `#if UNITY_ANDROID` 산발 / 작은 플랫폼 진입점 | **진입점 몇 곳에서만 분기**(`AppSession` 저장소 선택, `CameraDevicePreference.Resolve`·카메라 권한, 하이라이트 녹화·저장 버튼, Google 버튼 노출). 판정·게임 코드는 공유. |
| TV 연결 | 무선 미러링(Smart View/Miracast) / Chromecast / **유선 USB-C→HDMI** | **유선 권장**, 무선 허용. 무선은 지연 100~300 ms가 더해져 젓기 반응이 늦게 느껴짐. 유선은 폰이 DisplayPort Alt Mode를 지원해야 함(갤럭시 S/노트 계열 등). 앱은 둘 다 그냥 미러링이라 코드 차이 없음. |
| 화면 | 폰 비율 / 16:9 고정 | **가로 고정, 16:9 기준 레이아웃**(TV에 맞춤). 폰에서는 좌우 여백 허용. 화면 꺼짐 방지(`Screen.sleepTimeout = NeverSleep`). |
| 인식 모델 | full 유지 / lite 교체 / 추론 주기 낮추기 | **full 유지로 시작**하고 2단계 측정 결과로 결정. lite 교체나 프레임 건너뛰기는 실험실에서 녹화 채점을 다시 해야 하므로(판정 규칙이 full 기준으로 맞춰짐) 측정에서 미달일 때만. |
| 토큰 저장 | Keystore 플러그인 / PlayerPrefs / 메모리 | **메모리**(앱 끄면 다시 로그인). PlayerPrefs 평문 저장은 하지 않는다. |
| 기존 `PhoneController`(폰=컨트롤러 웹페이지) | 합치기 / 그대로 | **그대로 둠.** 이번 작업은 "폰=호스트+카메라"라 별개 경로. |

## 가장 큰 위험: 폰 성능·발열
- PC(RTX 4070 노트북)에서 4인 인식이 장면당 약 19 ms. 폰 GPU는 수 배 느릴 수 있고, URP 렌더링 + 무선 미러링 인코딩 + 카메라가 같은 칩에서 돈다.
- 발열로 10분쯤 뒤 클럭이 떨어지는 것(스로틀링)이 흔하다.
- 그래서 **2단계를 통과 기준이 있는 관문**으로 둔다. 미달이면 3단계 이후로 가지 않고 대응안(아래)을 고른다.
- `HighlightRecorder`가 Android에서도 매 장면 GPU 읽기 + JPG 압축을 한다(`CameraMotionSource.cs:300`, `HighlightRecorder.cs:157-168`). 저장은 안 되므로 **1단계에서 Android는 녹화를 끈다**(측정을 오염시키지 않게).
  - 대응안 순서: 지속 성능 모드 켜기(`AndroidEnableSustainedPerformanceMode`, 최고 클럭 대신 안정 클럭) → 카메라 해상도 낮추기(이미 있는 640×360 단계) → 결과 비동기 수신(문서의 "다음 작업") → URP 품질 낮추기 → 인식 15 fps 상한 → lite 모델(녹화 재채점 필요).
- 전면 카메라 화각이 PC 웹캠(약 70°)과 다르다. `SeatGate`의 거리 문턱(0.15)은 70° 기준이라 기기 화각에 따라 조정이 필요할 수 있다.

## 단계와 검증 (각 단계 끝에 평가: 위험 / 보통 / 통과, 통과일 때만 다음)
0. **진입 조건**: 팀 기준 테스트 폰 기종 1대 확정(성능 관문 재현용).
1. **빌드·실행**: B1·B2·B3·B5·B6·B7·B8 수정, Android에서 하이라이트 녹화 끔, `noddsay > Build Android` 메뉴 추가(패키지 ID `com.a206.noddsay`).
   - 검증: Windows 빌드·에디터 Play가 이전과 같음(회귀 없음). APK 매니페스트에 `INTERNET`·`CAMERA` 있음. 첫 설치 직후(권한 받기 전)에도 허용하면 카메라가 뜸. 오프라인 연습 → 카메라 확인 화면에서 **전면 카메라 영상이 바로 선 방향**이고, 화면 왼쪽부터 1P~4P 순서가 PC판과 같음. 폰을 뒤집어도 화면이 회전하지 않음.
2. **성능 관문**: 기준 기종에서 **실제 4명이 서서** 경기를 10분 연속 진행하며 `Status`(처리 장면 수·인식 ms)와 게임 fps를 기록(무선 미러링 켠 상태 — 가장 무거운 조건).
   - 통과 기준(초안): 인식 ≥ 15 장면/초, 게임 ≥ 30 fps, 10분 뒤에도 유지, 앱이 열로 강제 종료되지 않음.
3. **TV 연결**: 유선 HDMI와 무선 미러링 각각에서 젓기 → 화면 반응 지연을 슬로모션 촬영으로 측정. 권장 방식을 문서화.
4. **기능 정리**: 카메라 오류(권한 거부·카메라 없음)를 카메라 확인 화면에 표시 — 지금은 `CameraMotionSource.Error`를 읽는 UI가 PC판에도 없음. B9 터치만으로 전체 메뉴 흐름 완주(타이틀 → 결과 → 다시하기).
5. **실제 4인 플레이테스트**: PC판 [임시 인계 체크리스트](../development/TEMP-vision-integration-checklist.md) 항목을 폰으로 다시 확인. 인식률이 PC판보다 크게 낮으면 원인(화각·조명·해상도)별로 기록.

## 제외 (후속)
- iOS, Play 스토어 배포·서명 키 관리.
- Android Google 로그인, 로그인 유지(Keystore), 하이라이트 MP4 저장(MediaCodec), 사진 갤러리 저장.
- 폰 화면과 TV 화면을 다르게 그리기(외부 디스플레이 별도 출력). 지금은 단순 미러링.

## 열린 질문
- 테스트할 폰 기종(0단계 진입 조건). 성능 관문 결과가 기종 GPU에 크게 좌우된다.
- TV 연결은 유선 HDMI가 가능한 폰인지.

## 추가: 폴더블(갤럭시 Z 폴드) 카메라 자동 선택 (2026-11-13)
- 측정(폴드8 SM-F971N): 앱이 쓸 수 있는 전면 카메라가 2개다(1번 10MP = 커버 화면, 3번 5.8MP = 안쪽 화면으로 추정). 안쪽 화면 2448×1848(가로 1.32:1), 커버 화면 1248×1972(가로 1.58:1).
- 문제: `CameraDevicePreference`가 "첫 전면 카메라"를 고른다. 이게 커버 카메라라 펼쳤을 때 뒤쪽을 찍는다(사용자 확인).
- 규칙(A안, 사용자 선택): Android에서 전면 카메라가 2개 이상이면 폴더블로 본다.
  - 화면 긴 변/짧은 변 < 1.45 → 펼침 → 전면 카메라 중 **마지막**.
  - 그 외(텐트·접힘) → 전면 카메라 중 **첫 번째**(지금과 같음).
  - 전면이 1개인 일반 폰은 지금과 같다.
- 설정 화면에서 직접 고른 카메라는 **상태(펼침/접힘)별로 따로** 기억한다. 전에 저장된 값(상태 구분 없음)은 폴더블에서는 쓰지 않는다. 테스트 중 저장된 값이 자동 선택을 막지 않게 하려는 것이다.
- 게임 중 접거나 펴서 상태가 바뀌면 `CameraMotionSource`가 카메라를 닫고 새 상태의 카메라로 다시 연다(사람 찾기는 처음부터).
- 접을 때 앱이 재시작되거나 호환 모드로 뜨지 않게 `resizeableActivity`를 켠다.
- 검증(폴드8): 펼침 → 앞사람이 보임, 텐트 → 앞사람이 보임, 게임 중 전환 시 카메라가 바뀌고 인식이 이어짐, 텐트에서 화면 방향과 1P~4P 순서. 일반 폰(S10/S26) 동작 변화 없음.
- 범위 밖: `WebcamView`의 공유 미리보기 텍스처는 상태가 바뀌어도 다시 열지 않는다(인식에 쓰는 `CameraMotionSource`만 다룬다). 텐트에서 화면이 뒤집히면 방향 고정 정책은 측정 후 따로 결정한다.

## 병합 메모 (2026-11-13, S15P31A206-240)
- develop의 자리 주인 추적(S15P31A206-268/281)이 `PoseTracker4`를 크게 바꿔, 폰 속도 개선(칸별 실행기 일괄 실행 · 한 장면 늦게 받기)과 구조가 부딪혔다.
  주인 추적은 칸마다 결과를 바로 보고 같은 장면에서 다시 찾기 · 가림 재확인을 조건부로 더 돌린다.
- 결정(사용자): **develop `PoseTracker4`를 그대로 쓴다.** 이 MR에는 속도 개선이 없다 → 폰 4인 인식이 다시 느려질 수 있다(예전 측정: 같은 장면 안에서 받기 5~6 fps).
- 후속: 주인 추적 위에 일괄 실행을 다시 설계한다(조건부 2차 실행은 묶음 뒤 한 번 더 묶기 등). PC · 폰 녹화 재생 검증 필요.
- `MotionBackend`(GPUCompute/GPUPixel/CPU 고르기)는 지금 웃음 점수에만 쓰인다(develop `PoseTracker4`는 GPUCompute 고정).
