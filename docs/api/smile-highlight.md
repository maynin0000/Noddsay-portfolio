# 웃음 하이라이트 — 카메라 API와 결과 화면 연결 (v1)

Story S15P31A206-214. 경기 중 플레이어들이 **웃은 순간**을 카메라 모듈이 저절로 골라, 경기가 끝나면 **팀마다 최대 10초 하이라이트 영상**을 만들어 둔다. 결과 화면은 이 영상을 **보여 주고**, 저장 버튼을 누르면 **MP4로 저장**만 부르면 된다.

## 1. 카메라 쪽에서 이미 해 둔 것

| 하는 일 | 어디서 | 결과 화면이 신경 쓸 것 |
|---|---|---|
| 웃음 점수: 플레이어 얼굴의 웃음 정도(0~1)를 초당 약 5번 | `SmileScorer` (FER+ 표정 모델, ONNX Model Zoo, MIT) | 없음 |
| 경기 동안 웹캠 장면을 메모리에 담고 웃음 순간을 후보로 | `HighlightRecorder` | 없음 |
| 경기 출발 · 끝 · 그만둠을 카메라에 알림 | `RaceSession`의 `Begin` · `End` · `Abort`에 한 줄씩 **추가해 둠** | 없음 |
| 경기 끝에 팀마다 10초 고르기 | `HighlightRecorder` | 없음 |
| 재생(텍스처 하나에 반복 재생) | `HighlightPlayer` | `Texture`를 `RawImage`에 넣기 |
| MP4 저장(다운로드 폴더) | `HighlightSaver` | 저장 버튼에서 부르기 |

**고르는 규칙**(팀마다 따로): 그 팀 두 사람 웃음 합이 가장 컸던 순간들 중 6초 이상 떨어진 **4개** → 시간 순서로 **2초 · 3초 · 2초 · 3초**(가장 크게 웃은 때 앞 60% · 뒤 40%). 둘이 같이 웃은 순간을 먼저 고른다. 웃은 순간이 적으면 있는 만큼만(한 번도 안 웃었으면 그 팀 하이라이트는 빈 것).

**화면**: 그 팀 쪽 절반(게임 화면처럼 거울 — 1팀 왼쪽 절반, 2팀 오른쪽 절반), 400×448, 초당 30장. 클립 사이는 바로 넘어감.

## 2. 결과 화면에서 할 것 (이것만 하면 됨)

모두 `Stage.CameraSource`(`CameraMotionSource`)의 함수다. **카메라 입력이 아니었으면(키보드) 하이라이트가 없다** — 그때는 지금처럼 사진만 보여 주면 된다.

```csharp
// ① 결과 화면을 열 때: 팀 하이라이트를 틀어 사진 칸(RawImage)에 넣는다. 없으면 null → 사진을 보여 주면 됨.
var cam = Stage.CameraSource;
var player = cam ? cam.PlayHighlight(team) : null;   // team: 0 = 1팀, 1 = 2팀
if (player != null) picture.texture = player.Texture;  // 크기는 FitResultPhoto(picture, player.Texture)처럼 맞추면 됨

// ② 다운로드(저장) 버튼: MP4로 저장(1~2초, 게임이 멈추지 않게 나눠서 함). 끝나면 경로, 못 하면 null.
cam.SaveHighlight(team, path => Notify(path != null ? "영상을 저장했어요: " + path : "영상을 저장하지 못했어요."));

// ③ 결과 화면을 떠날 때: 재생을 멈춘다(ClearPhotos 옆에 한 줄).
if (cam) cam.StopHighlights();
```

지금 결과 화면(`NodleihiFlow` 사진 칸 · `PhotoPrev` · `PhotoNext` · `Download`)에 붙이는 예시 — 사진 목록 앞에 **1팀 영상 · 2팀 영상**을 끼워 넣는 방식이다. 보여 주는 방식(탭으로 나누기, 우승 팀 영상만 등)은 자유롭게 바꿔도 된다.

```csharp
// ShowPhoto(page): page 0 · 1이 영상(있을 때), 그다음이 사진
int videos = HighlightCount();                         // 0~2
if (page < videos)
{
    var player = Stage.CameraSource.PlayHighlight(VideoTeam(page));
    image.texture = player.Texture; FitResultPhoto(image, player.Texture);
    Set(NodleihiPage.Result, "Photo/Caption", (VideoTeam(page) + 1) + "팀 웃음 하이라이트");
}
// SavePhoto(): 영상 쪽이면 PNG 대신
Stage.CameraSource.SaveHighlight(VideoTeam(photoIndex), path => Notify(...));

int HighlightCount() { int n = 0; for (int t = 0; t < 2; t++) if (HasVideo(t)) n++; return n; }
bool HasVideo(int t) { var h = Stage.CameraSource ? Stage.CameraSource.TeamHighlight(t) : null; return h != null && h.Clips.Count > 0; }
int VideoTeam(int page) => HasVideo(0) ? page : 1;    // 1팀 영상이 없으면 첫 칸이 2팀
```

## 3. 함수 · 값 한눈에

| 이름 | 설명 |
|---|---|
| `PlayHighlight(int team, bool loop = true)` → `HighlightPlayer` | 그 팀 하이라이트 재생 시작. `.Texture`(RenderTexture)를 화면에. 없으면 `null` |
| `SaveHighlight(int team, Action<string> done)` | MP4 저장. `done(경로)` / `done(null)`(까닭 `HighlightSaver.LastError`), 메인 스레드에서 한 번 |
| `StopHighlights()` | 재생을 멈추고 재생 화면을 놓음 |
| `TeamHighlight(int team)` → `Highlight` | 팀 하이라이트 자료(`Clips`, `Seconds`). 경기 전 · 키보드 입력이면 `null` |
| `LastHighlights` → `Highlight[2]` | 두 팀 다 |
| `event HighlightReady(Highlight[])` | 경기가 끝나 하이라이트를 다 골랐을 때 |
| `HighlightSaver.FolderPath` | 저장 폴더(사용자 다운로드 폴더, 파일 이름 `noddsay-날짜-시각-N팀.mp4`) — '폴더 열기' 버튼에 쓸 수 있음 |

`Highlight.Clips[i]`: `Seconds`(길이), `Team`, `Smilers`(웃은 자리 비트, 1P = 1 · 2P = 2 · 3P = 4 · 4P = 8), `Peak`(웃음 점수) — 화면에 "1P · 2P 빵 터짐!" 같은 문구를 붙일 때 쓸 수 있다.

## 4. 알아 둘 것

- **개인정보**: 영상은 메모리에만 있고 **저장 버튼을 눌렀을 때만** 그 PC의 다운로드 폴더에 파일로 남는다(2026-11-06 내 동영상\noddsay에서 바꿈, S15P31A206-223). 서버로 보내지 않는다. 다음 경기가 시작되면 메모리에서 지운다. 경기 전 안내 문구("웃는 순간을 하이라이트로 만들어요")는 기획과 정할 것.
- **메모리**: 경기 중 최근 8초 + 팀마다 후보 6개, 약 60MB 이하.
- **부담**: 웃음 점수 한 번 약 2ms(장면마다 한 명씩 돌아가며), 장면 담기는 GPU 비동기 읽기 + 별도 스레드 JPG 압축.
- **Windows 전용 저장**: MP4 저장은 Windows 내장 Media Foundation을 쓴다(이 게임은 Windows PC용). 다른 OS에서는 `done(null)`.
- `RaceSession`은 카메라 쪽에서 한 줄씩 더했다(출발 → `BeginRace`, 끝 → `EndRace`, 그만둠 → `AbortRace` — 하이라이트와 카메라 진단 요약을 같이 처리). 라운드 신호(`SetRound`)는 준비 중에도 `Start`라 경기 구간을 따로 알린다.

## 5. 확인한 것 · 남은 것

- 웃음 점수: 녹화(1팀 두 사람)를 다시 돌려 파이썬(MediaPipe 얼굴 + FER+)과 같은 사람끼리 비교 — 활짝 웃음 94% 맞힘, 무표정 오판 2.7%.
- 녹화 6분 반을 한 경기로 흘려 넣어 고르기 · 재생 · 저장까지: 1팀 4장면 10초(2.4MB), 2팀 3장면 7초(1.7MB), 놓친 장면 0, 방향 · 거울 · 팀 절반 정상.
- 남은 것: 실제 4인 경기 한 판으로 처음부터 끝까지, 2팀 자리 웃음 감지.

## 6. 현재 결과 화면 연결

`ResultTeamMediaView`가 1팀·2팀 폴라로이드를 각각 관리한다. 위의 단일 사진 칸 예시 대신, 두 팀 영상을 동시에 반복 재생한다.

- 결과 화면 진입: `NodleihiFlow.ShowTeamMemories()`에서 각 앨범에 `Stage.CameraSource`와 팀별 사진을 전달한다. 해당 팀 하이라이트가 있으면 첫 항목으로, 체크포인트 사진은 그 뒤에 표시한다. 영상이 없으면 그 팀 사진을 표시하고, 둘 다 없으면 저장 버튼을 비활성화한다.
- 이전·다음: 해당 팀 앨범만 전환한다. 사진으로 이동할 때 그 팀 `HighlightPlayer`만 중지하고, 다른 팀 재생은 유지한다.
- 저장: 영상은 `SaveHighlight(team, ...)`를 호출해 **다운로드 폴더에 MP4**(`noddsay-날짜-시각-N팀.mp4`)로, 사진은 기존 `Application.persistentDataPath/NodleihiMemories`에 PNG로 저장한다. 저장 중 해당 팀 저장 버튼만 비활성화한다.
- 결과 화면 종료·재시작·Stage 해제: `ClearTeamMemories()`에서 화면 텍스처 참조를 해제하고 `StopHighlights()`를 호출한다. 이미 시작한 저장은 완료되지만, 떠난 화면에는 알림을 띄우지 않는다.
- 기존 `SmileShutterRecorder`는 이전 프리팹 직렬화 호환용으로만 남아 있다. 새 경기에서 별도 녹화를 시작하지 않으며 `RaceSession`과 공통 카메라 모듈이 녹화를 담당한다.

Editor의 `noddsay/Product/Review Result and Smile Shutter`로 합성 프레임 기반 통합 검증을 실행할 수 있다. 팀 절반·거울 화면, 독립 반복 재생·사진 전환, 사진 대체 표시, PNG/MP4 파일 저장, 결과 종료 시 텍스처 해제를 확인한다. 이 검증은 실제 플레이어의 웃음 감지 정확도를 확인하는 테스트는 아니다.
