# 공통 설정 화면

- `FrontendSettingsView`는 소리와 장치명을 PlayerPrefs에 보관한다. `CameraDevicePreference`를 캡처 소유자인 `CameraMotionSource`와 개발용 `VisionCameraFeed`가 읽는다. 연결된 장치 이름을 그대로 표시하며, 이전 장치가 없으면 첫 장치를 사용한다. 장치가 없거나 하나뿐이면 선택 화살표를 비활성화한다. 종료는 Editor에서 Play를 멈추고 플레이어 빌드에서 앱을 종료한다.
- 소리 크기(S15P31A206-292): ON/OFF 아래 "소리 크기" 슬라이더(0~100%)가 전체 크기(`AudioListener.volume`)를 정한다. 값은 `Noddsay.SoundVolume`(0~1)에 저장하고, ON이면 그 크기 · OFF면 0으로 적용한다. OFF로 해도 크기는 남는다. 슬라이더를 0보다 크게 움직이면 소리가 켜지고, 크기 0에서 ON을 누르면 100%로 돌아간다. 드래그 중에는 저장하지 않고 설정창을 닫을 때(그리고 종료할 때 Unity가) 저장한다. 배경음악 · 효과음을 따로 나누지 않는다.
- 공통 설정 버튼은 글자 없는 원형 UI다. 영상에 구워진 옛 아이콘 영역만 `TitleCornerPatch`의 가장자리를 부드럽게 처리한 정적 배경으로 가린다. 나머지 영상과 메뉴 동작은 유지한다. 정적 패치는 현재 타이틀 영상 전용이며 영상을 교체하면 함께 확인한다.
- 시작·캐릭터 선택·맵 선택·카메라 확인·경기 화면에서 같은 위치의 버튼과 설정창을 사용한다. 튜토리얼·결과에서는 숨긴다. 경기의 오른쪽 순위 표시는 버튼 왼쪽에 여백을 두어 배치한다. 설정을 열어도 경기 시간과 물리 진행은 유지된다. 설정창은 카메라 영상을 추가로 캡처하지 않는다.
- 공통 톱니 버튼의 앵커·피벗은 Canvas 오른쪽 위다. Canvas 기준 오른쪽 18, 위쪽 20의 여백을 유지하며 경기 순위는 버튼 왼쪽으로 배치한다. 검증 도구는 실제 경기에서 버튼 경계와 순위의 겹침 여부까지 확인한다.

- 적용: `noddsay > UI > Apply Frontend Settings`.
- 검증: `noddsay > Product > Review Frontend Settings`. 결과: `Artifacts/FrontendSettings/review.txt`.
