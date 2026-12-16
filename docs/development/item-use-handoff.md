# 아이템 사용 기능 인수인계 — S15P31A206-144

작성일: 2026-11-05 (KST)

이 문서는 다음 담당자가 현재 구현을 받아 검증·보완하기 위한 인수인계다. **아이템 사용 모션과 일부 게임 규칙은 아직 미확정이며, 기능 전체의 최종 완료를 의미하지 않는다.** 구현 상세는 [경기 아이템 문서](race-items.md)를 함께 참고한다.

## 1. 받을 브랜치와 반영 기준

- 원격 브랜치: `origin/feature/S15P31A206-144-item-use`
- 구현 보존 커밋: `b45ded1` — 아이템 사용·효과와 발판 선수 정렬 연결.
- 구현 시작 기준: `989fbb7`.
- 최신 develop 반영 기준: `b33fc81` — S15P31A206-173 경기 HUD 반응형 배치 병합까지 포함.
- develop 병합 커밋: `b9d4956`.
- develop의 모션 가이드 애니메이션(210), 플레이어 웹캠 사진(211), 역주행 안내(212), HUD 배치(173)를 함께 포함한다.
- `FrontendFlowSmoke.cs`, `NodleihiFlow.Stage.cs`, `NodleihiFlow.cs`는 양쪽 변경이 자동 병합됐다. 아이템 요청·기록·HUD와 최신 사진·역주행 흐름을 함께 유지한다.
- 별도 208번 맵 선택 작업의 미커밋 변경은 이 브랜치에 포함하지 않았다.

팀원은 본인 저장소에서 다음과 같이 받는다. 현재 작업 중인 변경이 있으면 먼저 보존하고 실행한다.

```bash
git fetch origin
git switch --track origin/feature/S15P31A206-144-item-use
```

이미 로컬에 같은 브랜치가 있다면 다음을 사용한다.

```bash
git switch feature/S15P31A206-144-item-use
git pull --ff-only origin feature/S15P31A206-144-item-use
```

이후 같은 브랜치에 커밋·푸시하며 이어갈 수 있다. 동시에 여러 명이 작업하면 담당 파일을 먼저 조율하고, push가 거부되면 원격 변경을 확인·통합한다. 공유 브랜치에 강제 push하지 않는다. develop으로 반영할 때는 팀의 MR 절차를 따른다.

## 2. 작업 A: 아이템 기능의 현재 구현

| 기능 | 현재 구현 | 확인할 점 |
| --- | --- | --- |
| 사용·소비 | 팀 2명 EAGLE 상시 모션(요청 없음, 2초 안에 둘 다 · S15P31A206-250) 또는 HUD 슬롯 클릭 → `RaceItemEffects.TryUse(team)` → 효과 적용 성공 후 `ItemInventory.TryTakeOldest` | 어떤 보유 슬롯을 눌러도 가장 오래된 아이템부터 소비하는 FIFO 방식이다. 슬롯 선택 사용은 아니다. |
| 날개 | 보트 모델·탑승자·노를 시각적으로 띄우고 자동 전진. 실제 Rigidbody·충돌체·카메라 타깃은 수면의 기존 보트에 유지 | 실제 비행·장애물 통과·무적은 없다. 조향은 가능하고 노 젓기로 추가 가속하지 않는다. |
| 세이렌 | 상대 팀에 독립된 `StunSource.Siren` 기절을 3초 부여 | 기절 중 노 젓기·추진 제한을 적용한다. 관성·물살까지 완전히 고정하는 정지 시스템은 아니다. |
| 기절 연출 | `StunDazeView`가 각 탑승자 머리 위의 별·새·고리를 표시 | `IsDazed`를 관찰한다. 악어 붙잡힘과 긴급 탈출 홀드는 기절 연출에서 제외한다. |
| 번개 화살 | 상대 팀을 5초 정지시키고 무작위 1종의 팀 방어 모션 요청. 그 동작으로 방어하면 즉시 해제, 못 하면 3초 기절 | 요청 ID·팀·뽑힌 동작·개인/팀 응답·중복을 검사한다. 8절 참고. |
| 사용·방어 기록 | `Used` / `Countered` 이벤트 → `NodleihiFlow` → `MatchService.ReportItem` | 서버 itemId 설정은 비어 있다. 현재 설정으로는 기록을 보내지 않으며 개발용 가짜 입력도 기록하지 않는다. |

효과 적용을 거부하면 아이템을 소비하지 않는다. 사용 입력의 중복은 쿨다운으로 막는다. 날개의 속도 우선순위는 **발판 부스터 > 콤보 부스터 > 날개**다. 아이템 기절은 날개를 종료한다. 벽·바위(S15P31A206-255)와 통나무(S15P31A206-283) 충돌은 기절 없이 튕겨 나오기만 한다.

### 주요 파일과 수정 지점

아래 경로는 저장소 루트 기준이다.

| 경로 | 역할 |
| --- | --- |
| `Assets/_Project/Scripts/Gameplay/Items/RaceItemEffects.cs` | 사용 검증, 효과 적용, 소비, 방어 요청, 사용·피격·방어 이벤트 |
| `Assets/_Project/Scripts/Gameplay/Items/LightningDefense.cs` | Unity에 의존하지 않는 팀별 공격·방어 요청 상태 |
| `Assets/_Project/Scripts/Gameplay/Items/TimedStunSources.cs` | 기절 원인별 만료 시간과 독립 해제 |
| `Assets/_Project/Scripts/Gameplay/Items/WingsLiftView.cs` | 시각 모델 부양, 날개 표시, 원래 위치 복원 |
| `Assets/_Project/Scripts/Gameplay/Items/StunDazeView.cs` | 캐릭터 머리 위 별·새·고리 |
| `Assets/_Project/Scripts/Gameplay/Items/ItemEffectStyle.cs` | 이펙트 조정 데이터 타입 |
| `Assets/_Project/Scripts/Gameplay/KeyboardRowingBoat.cs` | 날개 추진, 기절 API, 발판 정렬의 실제 물리 처리 |
| `Assets/_Project/Scripts/Gameplay/RaceStageRoot.cs` / `RaceSession.cs` | 스테이지의 아이템 컴포넌트와 공통 규칙 연결 |
| `Assets/_Project/Scripts/Gameplay/RaftRider.cs` | 이펙트용 탑승자 머리뼈 참조 |
| `Assets/_Project/Scripts/UI/Nodleihi/NodleihiFlow.Stage.cs` / `NodleihiFlow.cs` | 슬롯 입력, 이벤트 구독·해제, 안내와 기록 |
| `Assets/_Project/Prefabs/Motion/VisionRaft.prefab` | 날개·기절 표시 컴포넌트와 스타일 참조 |
| `Assets/_Project/Scenes/Stage01_River.unity` | 실제 경기의 아이템 컴포넌트 연결 |
| `Assets/_Project/Editor/StagePromotion.cs` | 스테이지 연결을 재생성할 때 아이템 구성 보존 |
| `Assets/_Project/Editor/Items/ItemEffectsPlaytest.cs` | 실제 스테이지에서 아이템·발판 자동 검사 |
| `Assets/_Project/Editor/Nodleihi/FrontendFlowSmoke.cs` | Bootstrap 전체 흐름에서 HUD 사용·방어·종료 정리 검사 |

### 설정 위치와 현재 값

| 설정 | 현재 값 / 위치 |
| --- | --- |
| 공통 아이템 규칙 | `Assets/_Project/Settings/GameRules.asset` (`GameRules.cs`) |
| 사용 쿨다운 | `itemUseCooldownSeconds = 0.4`초 |
| 상자에서 나올 비율 | 날개 2 · 세이렌 2 · 번개 화살 6(20% · 20% · 60%) — `RaceItems.Weights`. 2026-11-06 팀 결정(S15P31A206-224), 그전에는 1/3씩 |
| 날개 | `wingsDurationSeconds = 4`초, `wingsCruiseSpeed = 13`m/s — 현재 조정값이며 확정 기획값은 아님(2026-11-06 노 한 번 힘 2배와 함께 6.5 → 13, S15P31A206-224) |
| 세이렌 | `sirenStunSeconds = 3`초 — 확정 요구사항 |
| 번개 방어 요청 | `lightningDefenseWindowSeconds = 5`초, 재요청 지연 `0.5`초 |
| 번개 방어 실패 | 방어 시간 `lightningDefenseWindowSeconds = 5`초 안에 못 하면 `sirenStunSeconds = 3`초 기절 (2026-11-05 확정). `lightningMaximumHoldSeconds`는 삭제 |
| 허용 방어 동작 | 코드 기본값은 Hula, Surprise, Patmat, Fusion, Tada. 적중마다 이 중 1종을 무작위로 골라 안내·판정 |
| 서버 ID | `wingsItemId`, `sirenItemId`, `lightningArrowItemId` 모두 빈 값 |
| 날개·기절 연출 | `Assets/_Project/Settings/ItemEffects.asset` |
| 부양 | 높이 `0.6`m, 상승 `0.7`초, 하강 `0.6`초, 흔들림 진폭 `0.08`m |
| 기절 표시 | 별 3개·새 2개와 고리. 재질 `Assets/_Project/Art/Materials/Items/StunDaze.mat` |

## 3. 다음 담당자가 먼저 할 일

1. **사용 입력 확정·연결:** 현재는 HUD 클릭만 연결돼 있다. 카메라 기반 USE 모션은 미연결이다. Eagle/Peek 등을 임의로 확정하지 말고 담당자와 규칙을 정한 뒤 기존 입력 경로에서 `TryUse(team)`를 호출한다.
2. **번개 규칙 확정:** 현재는 허용 5종 중 하나면 방어되지만 안내는 그중 하나를 보여 준다. “화면에 지정된 동작만 성공”인지 “여러 동작 중 하나면 성공”인지 정하고 안내·판정을 일치시킨다. 방어 없이 10초 뒤 풀리는 임시 정책도 요구사항과 합의해야 한다.
3. **슬롯 UX 확인:** 클릭한 슬롯의 아이템이 아니라 가장 오래된 아이템이 사용된다. FIFO를 유지할지 선택 사용으로 바꿀지 확인한다.
4. **실카메라 4인 검증:** 팀 구분, 방어 5종, 인식 소실·복구, 요청 만료·재요청, 장애물 요청과의 충돌을 검증한다. 가짜 입력 통과를 실제 자세 인식 완료로 해석하지 않는다.
5. **서버 기록 연결:** 실제 카탈로그의 itemId를 확인해 규칙 에셋에 설정하고, 실제 입력의 성공 사용·방어가 각각 한 번만 기록되는지 확인한다. 임의 ID를 만들지 않는다.
6. **미해결 회귀 확인:** 아래 모션 검사 실패를 AI 담당자와 확인한다. 전체 흐름은 최신 develop의 웹캠 사진 정책을 기준으로 검증한다.

## 4. 작업 B: 별도 수정 — 부스터 발판 선수 정렬

아이템 기능과 구분되는 수정이다. 물리 보트 파일 일부를 공유하므로 병합 시 두 변경을 모두 보존해야 한다.

- `RiverBoostSettings.headingFollowDegreesPerSecond = 120`도/초를 발판이 보트에 전달한다.
- `KeyboardRowingBoat`가 부스터 중 현재 루트 접선에 선수를 부드럽게 맞춘다.
- 자동 회전량 `riverBoostAutoYaw`를 별도 관리해 플레이어 조향과 구분한다. 수면 경사 pitch와 yaw는 한 번의 회전 처리로 적용한다.
- 빨간 역방향 발판에서도 선수는 하류를 바라보고 배가 후진한다. 180도 반전하지 않는다.
- 기존 `TryStartRiverBoost`의 추가 인자는 기본값 `0`이다. 기존 3인자 호출은 선수 자동 정렬을 활성화하지 않는다.
- 지속 시간 `1.5`초는 유지했다. 속도는 S15P31A206-144 후속에서 배율 `2.25` 대신 고정 목표 속도 `12`m/s로 바꿨다(8절). 일반 주행·콤보·날개에는 발판 정렬이 적용되지 않는다.
- 관련 파일: `KeyboardRowingBoat.cs`, `RiverBoostPad.cs`, `RiverBoostSettings.cs`, `Assets/_Project/Settings/RiverBoost.asset`.
- 별도 확인: 비스듬한 진입, 곡선 추종, 좌우 조향, 역방향, 인접 발판 전환, 종료·기절·리스폰 후 일반 조작 복귀.

## 5. 실행과 검증 방법

환경은 `ProjectSettings/ProjectVersion.txt` 기준 **Unity 6000.6.7f1**이다. 순수 C# 검사는 **.NET SDK 10**을 사용한다.

### 사람이 확인하는 기본 흐름

1. Unity Hub에서 이 브랜치를 받은 프로젝트를 연다.
2. `Assets/_Project/Scenes/Stage01_River.unity`를 열고 기본 Play를 누르면 공통 HUD가 붙은 개발용 키보드 경기로 진입한다.
3. 전진 키 `1/2`는 1팀, `3/4`는 2팀이다. 첫 노 젓기 이후 아이템 HUD가 표시된다.
4. 아이템 상자를 획득하고 룰렛 종료 후 보유 슬롯을 클릭한다. 현재 소비는 FIFO다.
5. 번개를 맞은 팀의 요청 동작을 가짜 입력으로 답하려면 1팀은 `H/J`, 2팀은 `K/L`을 각각 사용한다. 두 사람의 응답이 필요하다.
6. 전체 사용자 흐름은 `Assets/_Project/Scenes/Bootstrap.unity`에서 시작한다.

키 설정 원본은 `Assets/_Project/Settings/MotionKeyboardBindings.asset`이다. [씬 실행 규칙](unity-scene-workflow.md)과 [모션 가이드](gameplay-motion-guide.md)를 함께 참고한다.

### 자동 검사

```bash
dotnet run --project unity/tests/MotionSignal/MotionSignal.Tests.csproj
```

- Unity 메뉴 `noddsay > Items > Verify Item Effects in Play Mode`: 아이템·발판 검사. 결과는 `Artifacts/Items144/item-playtest.txt`, 이미지도 같은 폴더에 생성된다.
- Unity 메뉴 `noddsay > Product > Run Frontend Flow Smoke (Bootstrap)`: 전체 흐름 검사. 결과는 `Artifacts/Frontend195/flow-smoke.txt`.
- 실행 전 Play를 종료하고 편집 중인 씬을 저장한다. 자동 검사는 씬을 바꾸고 가짜 입력을 사용한다.
- 최신 develop에서는 경기 사진이 실제 공유 웹캠 미리보기 기반이다. 키보드 검사에서 미리보기가 없으면 사진 0장이 정상이며 씬 카메라로 대체하지 않는다. [사진 기능 안내](gameplay-player-photos.md) 참고.

## 6. 검증 결과와 남은 한계

2026-11-05 인수인계 시 병합 코드에서 직접 다시 실행한 결과와 이전 구현 자료를 구분한다.

| 검사 | 결과 | 근거 / 범위 |
| --- | --- | --- |
| Unity 컴파일 및 아이템·발판 Play 검사 | **91개 검사, 실패 0** | 병합 후 Unity 6000.6.7f1 배치 실행. [재실행 보고서](reviews/S15P31A206-144/handoff-item-playtest.txt) |
| Bootstrap 전체 흐름 | **3회 경기, 297개 통과, 실패 0** | 병합 후 HUD 사용·소비·방어·종료 정리와 최신 사진 정책 확인. [재실행 보고서](reviews/S15P31A206-144/handoff-flow-smoke.txt) |
| 순수 C# 모션 검사 | **137개 중 129개 통과, 8개 실패** | 병합 후 직접 실행. 신규 기절·번개 방어 25개는 모두 통과. [재실행 보고서](reviews/S15P31A206-144/handoff-motion-test.txt) |
| 기존 발판 회귀 자료 | 통과 기록 있음, 이번에는 별도 재실행하지 않음 | [기존 보고서](reviews/S15P31A206-144/boost-regression.txt). 3인자 API는 회전율 0을 사용하므로 “회전하지 않음” 검사는 새 선수 정렬의 실패를 뜻하지 않는다. 새 정렬은 위 91개 검사에 포함된다. |
| 실제 웹캠 4인 / Windows Player | **미검증** | 이번 확인은 Editor의 가짜 입력과 순수 C# 검사다. 인식 정확도·게임 체감·플레이어 빌드는 후속 확인 필요 |

모션 검사에서 실패한 8개는 `CameraCrocodileChecks`의 악어 박수 인식 검사다. 한 번의 벌리기/모으기와 재요청, 같은 자세 유지, 두 번째·세 번째 박수, 2P/3P/4P 기여, 추적 복구 후 이전 박수 재사용 방지 항목이다. 테스트 문구에 `real camera`가 있지만 실제 웹캠을 켠 검사가 아니라 카메라 판정 코드를 입력 샘플로 검증하는 검사다.

원인 범위를 구분하기 위해 구현 전 커밋 `989fbb7`의 테스트와 관련 소스를 별도 임시 폴더에 추출해 비교했다. 원본 프로젝트 파일은 `SeatGate.cs`의 Compile 항목 누락으로 먼저 빌드에 실패했다. 임시 비교본의 프로젝트 파일에 **SeatGate.cs 포함 한 줄만 보완**하자 112개 검사 중 동일한 악어 검사 8개가 실패했다. 카메라 판정 구현은 변경하지 않았다. 따라서 이 실패는 이번 아이템 코드 추가 이전에도 재현되는 문제로 분리하며, 현재 브랜치의 검사 전체가 통과한 것은 아니다. 144번 프로젝트 파일에는 해당 Compile 항목 추가가 이미 포함되어 있다.

이전 [flow-smoke-summary.txt](reviews/S15P31A206-144/flow-smoke-summary.txt)의 사진 촬영 실패 3개는 develop 병합 전 기록이다. 최신 develop은 씬 카메라 사진을 웹캠 사진으로 전환하고, 웹캠이 없는 검사에서는 사진 0장을 허용하도록 검사를 변경했다. 최신 결과는 위 재실행 보고서를 기준으로 판단한다.

Unity 배치 실행의 시작 로그에는 `UnityEditor.Search.SearchDatabase`의 `ArgumentOutOfRangeException`이 기록됐다. 스택은 Editor 검색 인덱스 초기화 경로이며 아이템 검사는 끝까지 실행돼 91개를 통과했다. 이 환경 로그를 게임 코드 예외 없음이나 모든 Console 오류 없음으로 표현하지 않는다.

기존 구현 자료는 [검증 폴더](reviews/S15P31A206-144/)에 있다. [날개 캡처](reviews/S15P31A206-144/wings.png), [기절 캡처](reviews/S15P31A206-144/stun.png)를 참고한다. 기존 캡처를 병합 이후 새 촬영 결과로 해석하지 않는다.

## 7. 이어서 수정할 때 주의할 점

- 실시간 효과 판정은 로컬 게임플레이 계층이 소유한다. UI에서 아이템 상태나 보트 물리를 별도로 만들지 않는다.
- `IsDazed`는 실제 기절 연출, `IsStunned`는 악어·탈출까지 포함한 입력 제한이다. 둘을 섞지 않는다.
- 기절 해제는 원인별로 처리하고, 한 효과가 다른 효과를 해제하지 않게 한다.
- 시각적 부양을 Rigidbody 이동이나 충돌체 상승으로 바꾸지 않는다. 원래 위치 복원을 유지한다.
- 새로운 .cs·에셋의 .meta와 씬·프리팹 참조를 함께 관리한다. 다른 담당자의 씬·프리팹 전체를 재생성하지 않는다.
- 공용 충돌 가능 지점은 보트 물리, `GameRules`, NodleihiFlow, StagePromotion, VisionRaft, Stage01_River다. 다른 브랜치 담당자와 수정 범위를 조율한다.
- 여기 남긴 미확정 규칙과 테스트 실패를 처리한 뒤 MR 리뷰와 실제 플레이 검증을 거쳐 완료 처리한다.

## 8. 후속 반영 — 2026-11-05 (아이템 연동 확정 규칙 + 부스터 발판 개선)

### 확정 규칙과 구현 (작업 A)

| 항목 | 반영 내용 | 위치 |
| --- | --- | --- |
| 사용 모션 | 팀원 2명 모두 2초 안에 `EAGLE`(독수리) → `TryUse(team)`, 가장 오래된 아이템 소비. 클릭 불필요 | `RaceItemEffects.OnTeamMotion`, `GameRules.itemUseMotion` |
| 사용 시점 | 요청 없이 상시(2026-11-09, S15P31A206-250). 노 젓기를 막지 않음. 룰렛·기절·번개 맞음·다른 동작 안내 중엔 무시 | `VisionInputRouter.TeamMotionReceived`. 예전 `itemUseIdleSeconds`·`itemUseMotionWindowSeconds` 삭제 |
| 중복 소비 방지 | 계속 들고 있는 자세는 한 번. 다음은 한 사람이 0.8초 넘게 풀었다가 다시. 0.4초 쿨다운 | `TeamMotion.RearmMs`, `itemUseCooldownSeconds` |
| 번개 방어 | 적중마다 5종 중 1종 무작위. 요청·안내·판정 모두 그 1종 | `LightningDefenceCode(team)` |
| 번개 정지·실패 | 5초 정지(방어 성공 시 즉시 해제), 실패 시 3초 기절(세이렌 초·연출 동일) | `FailDefence`. `lightningMaximumHoldSeconds` 삭제 |
| 슬롯 정책 | FIFO 유지(선택 사용 미확정). HUD 슬롯 클릭도 개발·키보드용으로 유지 | — |
| 서버 itemId | 실제 카탈로그 값 없음(`V15__item_motion_catalog.sql`은 테이블만, 시드는 테스트용 `LOCAL4_TEST_ITEM`뿐) → 빈 값 유지 | `GameRules.asset` |

한계: 카메라는 요청 중 그 팀의 노 젓기를 판정하지 않으므로, 아이템을 가진 팀이 노를 쉬면 최대 3초 동안 노 젓기 입력이 막힌다.

### 부스터 발판 (작업 B, 플레이 조정값이며 확정 기획값 아님)

| 항목 | 이전 | 이후 |
| --- | --- | --- |
| 속도 | 진입 속도 × 2.25, 정지 시 발동 거부 | 고정 목표 속도 12 m/s(정지·저속·고속 동일, 정지 발동) |
| 칸 크기(메시·트리거) | 3.2 m | 4.0 m |
| 같은 구역 좌우 간격 | 0.35 m | 1.2 m |
| 구역별 패턴(루트 순) | RYRYRYR / Y / Y / Y / YRYR / RYR / YRY | RYYR / Y / Y / Y / RYY / YYR / YYR |
| 칸 수(전진/역방향) | 20 (11 / 9) | 16 (11 / 5) |

- 가운데 칸은 모두 노랑이다. 중앙 역방향 칸은 중앙선 주행 시 밀려났다가 재진입하는 루프를 만들어 전체 흐름 검사가 시간 초과됐다(첫 시도 `YRY` 패턴에서 확인 후 수정).
- `RiverBoostRow.lanePattern`이 칸 방향을 저장하고 정리·재정렬 도구가 이를 유지한다. 재정렬을 반복해도 배치·씬이 같게 유지되는 것을 확인했다.
- 적용 경로: `RiverBoostSetup.ApplyLanePatternsBatch`(프리팹 재생성 → 패턴 → `Normalize` → `Verify`). Transform 배율은 쓰지 않았다.

### 이번 실행 결과 (2026-11-05, Unity 6000.6.7f1 배치, 가짜 입력)

| 검사 | 결과 | 자료 |
| --- | --- | --- |
| 발판 물리 `RiverBoostPlaytest` | 50개 통과, 실패 0 | [boost-playtest.txt](reviews/S15P31A206-144/followup-2026-11-05/boost-playtest.txt) |
| 아이템·발판 `ItemEffectsPlaytest` (실제 Stage01_River) | 110개 통과, 실패 0 | [item-playtest.txt](reviews/S15P31A206-144/followup-2026-11-05/item-playtest.txt) |
| Bootstrap 전체 흐름 (획득 시 독수리 안내·이후 안내 숨김·슬롯 아이콘 검사 포함) | 307개 통과, 실패 0 | [flow-smoke.txt](reviews/S15P31A206-144/followup-2026-11-05/flow-smoke.txt) |
| 배치 검증 | 7구역 수면 간격 0.06 m, 강둑 최소 여유 1.08 m(급류) | [boost-placement.csv](reviews/S15P31A206-144/followup-2026-11-05/boost-placement.csv), [캡처](reviews/S15P31A206-144/followup-2026-11-05/boost-row-455m-live.png) |
| 순수 C# 모션 검사 | **미실행** — 이 PC에 .NET SDK 없음 | — |
| 실카메라 4인 / Windows Player | **미검증** | — |

배치 Unity 실행 중 Mono 크래시(exit 127)가 3회 간헐적으로 발생했고, 같은 명령 재실행 시 정상 종료됐다. 원인은 조사하지 않았다.
