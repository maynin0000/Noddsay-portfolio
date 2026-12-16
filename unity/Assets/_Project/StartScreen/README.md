# NOddSAY 3D 시작 화면

이 문서는 `Scenes/Sandbox/StartScreen_River.unity`에 보관된 이전 타이틀을 설명한다.
최종 제품은 `Scenes/Bootstrap.unity`에서 실행한다. 이 씬은 제품 빌드에 포함하지 않는다.

Unity **6000.6.7f1 / URP 17.6.0**용 시작 화면입니다.

## 열기

1. `Assets/_Project/Scenes/Sandbox/StartScreen_River.unity`를 엽니다. 메뉴 `noddsay > Start Screen > Open River Scene`에서도 열 수 있습니다.
2. Game 뷰를 16:9로 설정하고 Play를 누릅니다.
3. `모험 시작`을 누르면 배를 따라 강을 둘러보는 미리보기로 전환됩니다. `시작 화면으로` 버튼 또는 ESC로 돌아옵니다.

현재 Build Settings의 첫 진입 씬은 `Bootstrap`이다.

## 편집 위치

- `00 · Camera and light`: 타이틀 카메라, 태양광, 색 보정 Volume.
- `01 · River world`: 메시로 만든 강, 양쪽 절벽, 폭포, 야자수와 식물, 배와 두 캐릭터. 각각 Hierarchy에서 선택해 편집할 수 있습니다.
- `StartScreen UI`: 로고와 TextMeshPro 한글 메뉴. Canvas 기준 해상도는 1920×1080입니다.
- `03 · Title ambience and river preview`: 배의 흔들림, 노 움직임, 카메라 이동. `Runtime/StartScreenMotion.cs`가 제어합니다.
- `Generated`: 씬에서 참조하는 저장된 메시, 재질, VolumeProfile. `Shaders`에는 강·폭포·하늘 셰이더가 있습니다.

배경은 실제 3D 오브젝트이며 배경 일러스트를 펼쳐 놓은 구성이 아닙니다. `Create River Scene`은 이미 같은 씬이 있으면 덮어쓰지 않습니다. 기존 씬 수정은 Hierarchy/Inspector에서 진행합니다.

## 현재 동작 범위

Story 126에서 우측 상단 `로그인 / 내 계정` 메뉴를 추가했다. 이메일 가입·로그인·로그아웃, Google 브라우저 로그인, 최초 팀 등록 및 기존 이메일 계정 연결을 제공한다. Google Cloud 설정과 테스트 범위는 [Google 로그인 안내](../../../../docs/development/google-login-guide.md)를 따른다. 계정 메뉴는 런타임 생성되므로 씬 재생성이 필요 없다. API 주소는 `Assets/_Project/Resources/noddsay-api.json`에서 설정한다.

`플레이 방법`, 랭킹 빈 화면, 설정 창, 음량·음소거, 전체 화면 전환 버튼을 구현했습니다. **모험 시작은 현재 강 미리보기이며 실제 게임·로비 연결은 아직 없습니다.** 랭킹도 서버나 저장된 경기 기록과 연결되지 않았습니다. 음량은 `AudioListener.volume`을 조절하며 이 씬에 배경음 파일은 포함하지 않았습니다.

오른쪽 상단 설정·오디오 버튼은 `UI/Art/Icons`의 Kenney 흰색 아이콘을 사용합니다. 표시 크기는 48×48, 클릭 영역은 72×72이며 기존 설정/음소거 동작을 유지합니다. 음소거 상태에 따라 `audioOn`/`audioOff`가 전환됩니다. 원본 아이콘 팩의 CC0 라이선스는 같은 폴더의 `Kenney-license.txt`에 포함했습니다. 메뉴 `noddsay > Start Screen > Apply Utility Icons`로 저장된 씬에 아이콘 배치를 다시 적용할 수 있습니다.

## 이미지와 글꼴

현재 로고는 `UI/Art/Logo-Final-Korean.png`입니다. 사용자가 제공한 최종 한글 표기 포함 PNG(1774×887, RGBA)를 그대로 복사해 Sprite로 임포트하며, 비율 유지·무압축·투명 배경 설정을 사용합니다. 이전 로고는 `UI/Art/Logo.png`에 남아 있습니다. 로고 Sprite를 교체하면 같은 UI 배치를 사용할 수 있습니다.

슬로건과 버튼·제목은 사용자가 제공한 **잘난체2(Jalnan 2 TTF)**를 사용합니다. 다운로드 폴더의 `Jalnan2TTF.ttf`를 `UI/Fonts`에 복사하고 `Jalnan2TTF SDF.asset`으로 변환해 연결합니다. 2048×2048 동적 SDF atlas와 재질을 폰트 에셋 내부에 저장합니다.

앞서 추가한 주아체도 `UI/Fonts/Jua-Regular SDF.asset`에 남아 있어 선택해서 사용할 수 있습니다. 주아체 원본의 출처는 Google Fonts 공식 저장소이며 `Jua-OFL.txt` 라이선스를 함께 보관합니다: https://github.com/google/fonts/tree/main/ofl/jua

긴 설명과 표시용 글꼴에 없는 일부 기호는 `UI/Fonts/MalgunGothic SDF.asset`을 사용합니다. TMP 셰이더와 보조 파일도 `UI` 아래에 저장되어 있습니다.

글씨체를 직접 바꾸려면 Hierarchy에서 해당 문구/버튼의 `Label`을 선택하고 Inspector의 `TextMeshPro - Text (UI) > Font Asset`에 원하는 SDF 에셋을 지정합니다. `.ttf` 파일은 TMP용 폰트 에셋으로 변환해야 하며, 한글을 포함한 글꼴과 필요한 한글 글리프가 준비되어 있어야 합니다. 현재 폰트는 동적 한글 atlas와 기호용 fallback을 사용합니다. 제목의 크기·자간·외곽선도 같은 컴포넌트에서 조절할 수 있습니다.

생성 코드는 `Editor/StartScreenUIBuilder.cs`의 `DisplayFontName`, `PrepareFonts`, `StyleDisplayLabel`에 있습니다. `noddsay > Start Screen > Apply Rounded Typography`를 누르면 저장된 시작 씬의 제목과 버튼에 현재 서체 설정을 다시 적용합니다.

## 확인 결과

### 리뷰 확인 순서

1. 시작 씬을 열고 Play를 눌러 최종 로고와 잘난체2가 정상 표시되는지 확인합니다.
2. 오른쪽 상단 톱니바퀴를 눌러 설정 창을 열고 닫기/ESC로 복귀합니다.
3. 오디오 아이콘을 눌러 `audioOn`/`audioOff` 전환과 음량 복원을 확인합니다. 설정에서 음량을 0으로 내린 뒤 아이콘으로 다시 켜는 경우도 확인합니다.
4. `항해 시작`을 눌러 강 미리보기로 전환하고 `시작 화면으로`/ESC로 복귀합니다. 실제 로비·레이스 진입 기능은 후속 구현 범위입니다.

[실제 Unity 시작 화면](../../../tests/evidence/start-screen/river-title-preview.png)과 [디자인 목표 시안](../../../SourceArt/imagegen/noddsay-start-reference-background-english-logo.png)을 함께 참고합니다. 현재 3D 배경은 편집 가능한 프로토타입이며, 목표 시안의 식생 밀도·물 표현·캐릭터 품질을 맞추는 아트 작업이 추가로 필요합니다.

현재 씬의 저장된 참조 검사에서 누락 스크립트·메시·재질·폰트 오류가 없고, 씬 내부 EventSystem 1개와 버튼 이벤트 연결을 확인했습니다. Volume 효과 3개와 앞뒤 면 노멀 수정도 저장되어 있습니다.

Play 모드에서는 도움말·랭킹·설정·음량·음소거와 미리보기 메뉴 전환을 확인했습니다. 카메라 이동 후 복귀 완료까지의 연속 실행, 독립 실행 빌드와 기기별 성능 측정은 완료하지 않았습니다.

검사 기록과 1920×1080 카메라 미리보기는 프로젝트 루트의 `unity/tests/evidence/start-screen/`에 있습니다. 미리보기는 메뉴 `noddsay > Start Screen > Capture Camera Preview`로 다시 저장할 수 있습니다.
