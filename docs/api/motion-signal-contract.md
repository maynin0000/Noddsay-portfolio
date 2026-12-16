# 카메라 ↔ 게임 모션 신호 규격 (검토용 제안 v0.1)

Story S15P31A206-191(Epic S15P31A206-169)의 **협의용 초안**이다. Unity 팀 검토 전이며 구현 완료를 의미하지 않는다. 확정되면 v1로 표시하고 `StrokeEvent.cs` 옆에 아래 클래스들을 함께 추가한다.

신호 모양을 먼저 정해 두면 Unity 쪽은 가짜 카메라로, 카메라 쪽은 실제 인식 모듈을 따로 만들며 서로 기다리지 않고 작업할 수 있다.

**v0 → v0.1 바뀐 점**: 카메라 인식을 브라우저 페이지가 아니라 **Unity 게임 안**에서 돌린다. 그래서 WebSocket · JSON · 포트 · 재접속을 모두 뺐고, 같은 내용을 **C# 이벤트와 함수 호출**로 주고받는다. 모션 코드, 요청 → 감지 흐름, 자리 · 팀, 시간 판정은 게임이 한다는 원칙은 그대로다.

## 1. 범위와 전제

- 카메라 모듈은 Unity 게임 안의 C# 모듈(`Noddsay.Motion`)이다. 노트북 웹캠 하나로 4명을 인식하고, 같은 프로세스 안의 게임 코드에 판정 결과만 이벤트로 알린다. 서버로는 보내지 않는다([로컬 4인 API 계약](local4-api-contract.md): 카메라 프레임 · 인식 결과는 로컬).
- 인식 모델: MediaPipe BlazePose(사람 찾기 + 관절 full, Apache-2.0)를 Unity 공식 예제([inference-engine-samples / BlazeDetectionSample / Pose](https://github.com/Unity-Technologies/inference-engine-samples/tree/main/BlazeDetectionSample/Pose))와 같은 ONNX로 **Unity Inference Engine**(`com.unity.ai.inference` 2.6.1, 이 프로젝트 manifest에 이미 있음)의 GPU 백엔드에서 돌린다. 화면을 4자리로 나눠 자리마다 한 명을 찾고, 직전 장면 관절로 사람을 따라간다.
- 게임 코드는 관절 좌표나 카메라 영상을 직접 쓰지 않고 아래 이벤트만 쓴다(인식 방식이 바뀌어도 게임 코드는 그대로 두기 위해서다).
- 명령 모션은 **게임이 요청할 때만** 본다. 평소에는 노 젓기만 판정하고, 게임이 "누구에게 어떤 모션"을 요청하면 그 사람의 해당 모션만 판정한다. 모션끼리 헷갈리는 오인식과 노 젓기 중 모션 오인식을 없애기 위해서다.
- **시간 판정은 게임이 한다.** 카메라는 요청한 모션을 감지한 순간을 알리고, 성공 · 실패는 게임 타이머가 정한다.
- 이전 온라인 계약([mvp-api-contract.md](mvp-api-contract.md))의 `motion.stroke` · `motion.tracking` · `motion.gesture`와 `Assets/_Project/Scripts/Motion/StrokeEvent.cs`의 필드 이름을 이어받는다.

## 2. 주고받는 방식

- **같은 Unity 프로세스 안의 C# 인터페이스** `IMotionSource`로 주고받는다. 카메라 모듈(`CameraMotionSource`)과 가짜 카메라(`FakeMotionSource`, 키보드로 이벤트를 냄)가 같은 인터페이스를 구현해서, 게임 코드는 어느 쪽이 붙어 있는지 몰라도 된다.
- 이벤트는 **Unity 메인 스레드**에서, 카메라 장면을 하나 처리할 때마다(초당 약 30번) 그 장면에서 생긴 것만 한 번에 낸다. 게임 쪽에서 잠금(lock)이나 큐가 필요 없다.
- 게임 → 카메라는 함수 호출이다(요청 · 취소 · 판 상태).

```csharp
namespace Noddsay.Motion
{
    public interface IMotionSource
    {
        // 카메라 → 게임
        event Action<StrokeEvent> StrokeDetected;      // 노 젓기 한 번마다(기존 StrokeEvent.cs 그대로)
        event Action<RowStateEvent> RowStateChanged;   // 노 젓기 상태가 바뀔 때(임시, 6항)
        event Action<GestureEvent> GestureDetected;    // 요청한 모션을 감지했을 때(요청마다 한 번)
        event Action<TrackingEvent> TrackingChanged;   // 자리 상태가 바뀔 때
        TrackingState GetTracking(int playerSlot);     // 지금 자리 상태(필요할 때 물어봄)
        MotionStatus Status { get; }                   // 처리 속도 · 잡힌 사람 수

        // 게임 → 카메라
        void Request(MotionRequest request);
        void Cancel(int requestId);
        void SetRound(RoundState state);
    }
}
```

## 3. 자리 · 팀 · 시각

- `playerSlot`: **1~4**. 화면(거울) 왼쪽부터 1P~4P다([게임 설계 v1](../planning/game-design-v1.md#자리-배정)).
- `team`: `Team.A`(1P · 2P), `Team.B`(3P · 4P).
- 노 젓는 쪽은 자리로 고정이다(1P · 3P 왼쪽 노, 2P · 4P 오른쪽 노). 카메라는 쪽을 보내지 않는다.
- `capturedAtMs`: 그 판정의 근거가 된 카메라 장면을 받은 시각(ms, `Time.realtimeSinceStartupAsDouble × 1000`). 네 명이 같은 장면에서 나오므로 **싱크(같은 팀 당긴 시각 차 0.25초)** 는 `capturedAtMs` 차이로 비교한다. 게임 프레임 시각이나 벽시계가 아니다.
- `sequence`: 카메라가 내는 이벤트마다 1씩 늘린다(로그 · 디버깅용). 같은 프로세스라 순서가 뒤바뀌지 않는다.

## 4. 모션 코드

C#에서는 `MotionCode` 열거형으로 쓰고, 서버 모션 카탈로그(`GET /motions`, `motionId` · `motionCode`)에는 아래 문자열 코드로 등록할 것을 제안한다. 아이템의 `motionRules`(USE · COUNTER)가 이 코드를 가리킨다.

| `MotionCode` | motionCode | motionId | 이름 | 대상 | 기획상 쓰임 |
| --- | --- | --- | --- | --- | --- |
| `EscapeX` | `ESCAPE_X` | `escape-x` | 탈출 X(팔 교차) | 한 사람 | 긴급 탈출(같은 팀 둘이 4초 안에 각자) |
| `CrocClap` | `CROC_CLAP` | `croc-clap` | 악어박수 | 한 사람 | 악어 장애물 |
| `DodgeLeft` | `DODGE_LEFT` | `dodge-left` | 왼쪽 피하기(본인 기준) | 한 사람 | 나무 · 줄기 · 덩굴 |
| `DodgeRight` | `DODGE_RIGHT` | `dodge-right` | 오른쪽 피하기(본인 기준) | 한 사람 | 나무 · 줄기 · 덩굴 |
| `Bow` | `BOW` | `bow` | 숙이기 | 한 사람 | 나무 · 줄기 · 덩굴 |
| `CircleO` | `CIRCLE_O` | `circle-o` | 머리 위 O | 한 사람 | 폭포 O/X 선택(확인 필요) |
| `Eagle` | `EAGLE` | `eagle` | 독수리(두 팔 펼치기) | 한 사람 | 기획 문서에 없음(확인 필요) |
| `Peek` | `PEEK` | `peek` | 눈 가리기 | 한 사람 | 기획 문서에 없음(확인 필요) |
| `Hula` | `HULA` | `hula` | 울라울라(둘이 똑같이) | 팀 | 방어 모션 |
| `Surprise` | `SURPRISE` | `surprise` | 상상도 못한 정체(요청 시간 안에 두 사람이 각자 한 번씩, 같은 때가 아니어도 됨) | 팀 | 방어 모션 |
| `Patmat` | `PATMAT` | `patmat` | 패트와매트(둘이 합쳐서) | 팀 | 방어 모션 |
| `Fusion` | `FUSION` | `fusion` | 손오공 · 베지터 퓨전(둘이 합쳐서) | 팀 | 방어 모션 |
| `Tada` | `TADA` | `tada` | 짜란(둘이 합쳐서) | 팀 | 방어 모션 |

## 5. 카메라 → 게임 (이벤트)

| 이벤트 | 내는 때 | 필드 |
| --- | --- | --- |
| `TrackingChanged(TrackingEvent)` | 자리 상태가 바뀔 때 | `playerSlot`, `state`(`Tracked` · `Lost` · `OutOfArea`), `confidence01`, `capturedAtMs` |
| `StrokeDetected(StrokeEvent)` | 노 젓기 한 번마다 | 기존 `StrokeEvent`: `playerSlot`, `direction`(`Forward` · `Backward`), `intensity01`, `confidence01`, `capturedAtMs`, `sequence` |
| `RowStateChanged(RowStateEvent)` | 노 젓기 상태가 바뀔 때(임시) | `playerSlot`, `state`(`Forward` · `Backward` · `None`), `capturedAtMs`, `sequence` |
| `GestureDetected(GestureEvent)` | 요청한 모션을 감지했을 때(요청마다 한 번) | `requestId`, `motionCode`, `playerSlot`(한 사람) 또는 `team`(팀), `confidence01`, `capturedAtMs`, `sequence` |
| `TeamEscapeDetected(Team)` | 요청 없이, 같은 팀 두 사람이 4초 안에 각자 탈출 X를 했을 때(선택 기능 `ITeamEscapeSource`) | `team` |
| `TeamMotionDetected(Team, MotionCode)` | 요청 없이, 같은 팀 두 사람이 2초 안에 각자 상시 팀 모션을 했을 때(선택 기능 `ITeamMotionSource`, 지금은 `Eagle`만) | `team`, `motionCode` |

- `Status`(`MotionStatus`)는 이벤트가 아니라 언제든 읽는 값이다: `fps`(최근 1초에 처리한 카메라 장면 수), `people`(지금 잡힌 사람 수), `msPerFrame`(장면 하나 인식에 든 시간).
- `StrokeEvent`는 기존 클래스를 그대로 쓴다. 스트로크 한 번마다 일정한 힘이 나가는 기획에 맞춘다. 카메라 쪽 스트로크 검출을 만드는 동안은 `RowStateChanged`(상태)로 대신 개발할 수 있다.
- `intensity01`은 얕은 젓기를 구분하는 보정 값이다. 물리적인 힘이 아니다.
- 미인식(`Lost`) 동안에는 새 `StrokeDetected`를 내지 않는다.
- 탈출 X는 요청 없이 언제든 받는다(2026-11-06 팀 결정, S15P31A206-220). `ITeamEscapeSource`를 구현한 입력(카메라 · 개발용 키보드)은 판이 `Start`일 때 같은 팀 두 사람의 X가 4초(`TeamEscape.WindowMs`, 2026-11-09 S15P31A206-254에 2초에서 늘림) 안에 모이면 `TeamEscapeDetected`를 한 번 낸다. 요청이 아니라서 노 젓기를 막지 않는다. X를 답으로 받는 요청(스핑크스 퀴즈 O/X)이 걸린 사람의 X는 그 요청 답으로만 쓴다. 한 번 낸 뒤에는 X를 풀었다가 다시 해야 다음으로 센다. 탈출할 수 있는지(쿨타임 20초 · 악어에 잡힘 · 퀴즈로 붙잡힘)는 게임(`RaceSession` → 보트)이 정한다.
- 아이템 쓰는 독수리도 요청 없이 언제든 받는다(2026-11-09 결정, S15P31A206-250). 예전에는 아이템을 든 팀이 0.5초 쉬면 3초 동안 `EAGLE` 팀 요청을 냈는데, 요청 동안 그 팀 노 젓기가 막혀 11-09 운영 기록(4인 2판)에서 강 경기 노 젓기 약 82초(네 명 합)가 무시됐다. 이제 `ITeamMotionSource`를 구현한 입력(카메라 · 개발용 키보드)은 판이 `Start`일 때 같은 팀 두 사람의 독수리가 2초(`TeamMotion.WindowMs`) 안에 모이면 `TeamMotionDetected(team, Eagle)`를 한 번 낸다. 노 젓기는 막지 않는다.
  - 한 번 낸 뒤에는 둘 중 한 사람이 0.8초(`TeamMotion.RearmMs`) 넘게 독수리를 풀었다가 다시 해야 다음으로 센다. 계속 들고 있는 자세는 한 번만 센다.
  - 요청(장애물 · 퀴즈 · 번개 방어 등)이 걸린 사람의 독수리는 요청 동안과 끝난 뒤 1초(`TeamMotion.AfterRequestMs`)까지 세지 않는다. 번개 방어 자세(상상도 못한 정체)가 독수리로도 잡히기 때문이다.
  - 아이템을 쓸 수 있는지(가진 아이템 · 룰렛 · 기절 · 번개 맞음 · 다른 동작 중)는 게임(`RaceItemEffects`)이 정한다. 못 쓰면 조용히 무시한다.
  - 같은 규칙을 11-09 운영 기록에 다시 돌려 보니 실제 아이템 사용 10번을 모두 잡았고, 다른 때 잘못 낸 것은 없었다.

```csharp
namespace Noddsay.Motion
{
    public enum Team { A, B }
    public enum TrackingState { Tracked, Lost, OutOfArea }
    public enum RowState { None, Forward, Backward }
    public enum RoundState { Ready, Start, End }

    [Serializable] public sealed class TrackingEvent { public int playerSlot; public TrackingState state; public float confidence01; public long capturedAtMs; }
    [Serializable] public sealed class RowStateEvent { public int playerSlot; public RowState state; public long capturedAtMs; public long sequence; }
    // playerSlot이 0이면 팀 모션(team을 본다)
    [Serializable] public sealed class GestureEvent { public int requestId; public MotionCode motionCode; public int playerSlot; public Team team; public float confidence01; public long capturedAtMs; public long sequence; }
    [Serializable] public sealed class MotionRequest { public int requestId; public MotionCode[] motionCodes; public int playerSlot; public Team team; public int windowMs; }
    public readonly struct MotionStatus { public readonly float fps; public readonly int people; public readonly float msPerFrame; /* 생성자 생략 */ }
}
```

## 6. 게임 → 카메라 (함수 호출)

| 함수 | 부르는 때 | 내용 |
| --- | --- | --- |
| `Request(MotionRequest)` | 모션이 필요한 상황 | `requestId`(게임이 정함), `motionCodes`(허용 모션 목록), `playerSlot`(1~4, 한 사람) 또는 `playerSlot = 0` + `team`(팀), `windowMs`(제한 시간) |
| `Cancel(requestId)` | 요청을 거둘 때 | 그 요청 판정을 멈춘다 |
| `SetRound(RoundState)` | 판이 바뀔 때 | `Ready` 자리 잡기 · `Start` 시작 · `End` 끝 |

- 카메라는 요청을 받으면 `windowMs`에 여유 0.5초를 더한 시간 동안 해당 대상의 `motionCodes`만 판정한다. 감지하면 `GestureDetected`를 한 번 내고 그 요청을 끝낸다.
- 방어 모션처럼 여러 모션 중 하나면 되는 경우 `motionCodes`에 여러 개를 넣는다. 카메라는 실제로 감지한 코드를 돌려준다.
- 한 사람 모션을 팀 두 명 모두에게 시키려면 `playerSlot`별로 요청을 하나씩 보낸다.
- 요청이 걸린 사람의 노 젓기는 요청 동안 판정하지 않는다(`RowState.None`, `StrokeDetected` 없음). 모션을 하는 팔을 젓기로 세지 않기 위해서다.
- 시간 안에 `GestureDetected`가 오지 않으면 게임이 실패로 처리한다.

## 7. 예시

```csharp
// 게임 쪽: 씬의 카메라 모듈(또는 가짜 카메라)을 IMotionSource로 받아 쓴다
motion.StrokeDetected += s => boat.Push(s.playerSlot, s.direction, s.intensity01, s.capturedAtMs);
motion.GestureDetected += g => obstacles.Resolve(g.requestId, g.motionCode);
motion.TrackingChanged += t => hud.ShowSeat(t.playerSlot, t.state);

motion.SetRound(RoundState.Start);
motion.Request(new MotionRequest { requestId = 7, motionCodes = new[] { MotionCode.DodgeLeft }, playerSlot = 2, windowMs = 3000 });
motion.Request(new MotionRequest { requestId = 8, motionCodes = new[] { MotionCode.Hula, MotionCode.Surprise, MotionCode.Patmat, MotionCode.Fusion, MotionCode.Tada }, playerSlot = 0, team = Team.B, windowMs = 5000 });
// → 2P가 피하면 GestureDetected(requestId 7, DodgeLeft, playerSlot 2), B팀이 퓨전을 하면 GestureDetected(requestId 8, Fusion, team B)
```

1P · 2P 스트로크의 `capturedAtMs` 차이가 0.25초 안이면 싱크 성공으로 본다.

## 8. 게임 쪽에서 알아 둘 것

- **속도**(2026-11-03, 별도 시험 프로젝트, Unity 6000.6.5f1 · Inference Engine 2.6.1, RTX 4070 노트북): 4명(4자리)을 장면당 **약 18 ms**(느린 10% 19 ms)에 인식했다. 결과를 기다려 받는 방식이라 가장 느린 경우다. Unity 실행 파일은 설정 없이도 외장 GPU를 쓴다. 게임 화면을 같이 그릴 때와 내장 GPU만 있는 노트북은 아직 재지 않았다.
- **걸리는 시간**(4명 녹화 영상, 안내가 바뀐 때부터 감지까지 중간값, 사람이 안내를 읽고 움직이는 시간 포함): 탈출 X 2.0초 · O 1.8초 · 독수리 1.8초 · 눈 가리기 2.3초 · 피하기 2.2~2.4초 · 숙이기 1.9초 · 악어박수 3.3~4.7초 · 퓨전 2.6초 · 패트와매트 3.9초 · 짜란 4.6초 · 울라울라 4.7초. 이 가운데 카메라가 자세를 알아보는 데 드는 시간은 대부분 약 0.1초, O · 독수리 · 눈 가리기 · 악어박수는 0.4~0.7초이고 나머지는 사람이 반응하고 자세를 만드는 시간이다.
- 그래서 `windowMs`는 처음에 **한 사람 모션 3초, 악어박수 4초, 팀 모션 5초**로 시작해 플레이테스트로 줄이는 것을 권한다.
- 노 젓기 후진은 잘못 뒤로 가는 일을 막으려고 깐깐하게 판정해 전진에서 후진으로 바꾼 뒤 1~2초 늦게 나온다.

## 9. 협의할 항목

1. 카메라 모듈을 씬에 어떻게 두고 게임이 어떻게 찾을지(프리팹 하나 + `IMotionSource` 참조 등), 웹캠 고르기 화면을 어디에 둘지
2. 성능 예산: 인식(약 18 ms)과 게임 그리기를 한 프레임(33 ms) 안에 둘지, 인식을 몇 프레임에 나눠 결과를 기다리지 않게 받을지
3. ~~`ESCAPE_X`(긴급 탈출): 요청 없이 항상 판정할지, 게임이 요청할지~~ → 요청 없이 항상 판정(2026-11-06, 5항 `TeamEscapeDetected`)
4. ~~`EAGLE` · `PEEK`: 기획 문서에 없다. 아이템 사용 모션인지, 제외할지~~ → `EAGLE`은 아이템 사용 모션(2026-11-05), 요청 없이 상시 판정(2026-11-09, 5항 `TeamMotionDetected`). `PEEK`은 아직 미정
5. 폭포 O/X 표지판: 팀이 `CIRCLE_O` · `ESCAPE_X` 자세로 길을 고르는지
6. 방어 모션: 5종 중 아무거나인지, 화면에 지정한 하나인지
7. `RowStateChanged`(상태)가 Unity 개발에 필요한지, `StrokeDetected`만으로 충분한지
8. `intensity01`(젓기 깊이)을 게임에서 쓸지(얕은 젓기 감점 등)
9. `OutOfArea`(자기 영역 이탈) 경고를 어떻게 보여 줄지

## 10. 다음 작업

- **가짜 카메라 `FakeMotionSource`**(Unity 팀용): 키보드로 스트로크 · 상태 · 감지 이벤트를 내는 컴포넌트. 웹캠과 인식 모델 없이 게임 흐름을 개발한다. 카메라 쪽에서 먼저 만들어 준다.
- **카메라 모듈 `CameraMotionSource`**(카메라 쪽): 웹캠(`WebCamTexture`) → 4자리 사람 찾기 · 따라가기 → 떨림 필터 → 모션 규칙 · 노 젓기 판정을 C#으로 옮긴다. 규칙과 판정은 실험실에서 녹화 영상으로 검증한 것을 그대로 옮긴다.
- 협의 결과를 반영해 v1로 확정하고 위 클래스들을 `Assets/_Project/Scripts/Motion/`에 추가한다.
