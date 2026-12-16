# 경기 아이템 — 날개·세이렌·번개 화살 (S15P31A206-144)

`Stage01_River`의 실제 경기 경로(`RaceStageRoot` → `RaceSession` → `KeyboardRowingBoat`, 입력은 `VisionInputRouter`)에서
세 아이템이 동작한다. 획득·룰렛·보관은 기존 `ItemInventory` 그대로이고, 이 문서는 **사용·효과·방어**와 발판 부스터의 선수 정렬을 다룬다.

## 사용 흐름

```
팀 2명 EAGLE(독수리) 상시 모션(TeamMotionReceived) 또는 HUD 슬롯 클릭(NodleihiFlow.UseItem) ─▶ RaceItemEffects.TryUse(team)
   검증(경기 중·미완주·쿨다운) ─▶ 효과 적용(보트 API) ─▶ ItemInventory.TryTakeOldest ─▶ Used 이벤트 ─▶ HUD·서버 기록
```

- `RaceItemEffects`는 스테이지 루트(`Race | stage root`)에 있고 `StagePromotion`(`promote-scenes`)이 배선한다. 효과 판정과 보트 제어는 여기서만 한다.
- 소비 정책은 **가장 오래된 아이템부터**(`TryTakeOldest`). 어느 슬롯을 눌러도 같은 요청이며, 효과가 성립한 뒤에만 한 개를 뺀다.
  빈 슬롯, 완주 팀, 경기 외 상태, 효과 불가(날개 중복·기절 중·상대 완주·상대가 악어/탈출 중) 는 거부하고 아이템을 지키며,
  `GameRules.itemUseCooldownSeconds` 안의 연속 입력은 무시한다.
- 성공 시 `Used(team, item)`·`Struck(target, item)`·`Countered(team)` 이벤트가 정확히 한 번씩 난다. `NodleihiFlow`가 이를 받아
  `MatchService.ReportItem(itemId, counter)`로 기록한다. 서버 `itemId`는 `GameRules`의 `wingsItemId`·`sirenItemId`·`lightningArrowItemId`에
  넣는다. 비어 있으면 기록하지 않으며 임의 ID를 만들지 않는다. 키보드(시뮬레이션) 입력은 `ReportItem`이 자체적으로 무시한다.
- 사용 모션(2026-11-05 확정, 2026-11-09 상시로 바꿈 · S15P31A206-250): 팀원 **2명 모두** 2초 안에 `EAGLE`(독수리)을 하면 가장 오래된 아이템을 쓴다.
  슬롯 클릭은 필요 없다. 요청이 없어서 아이템을 들고 있어도 노 젓기가 막히지 않는다(예전 0.5초 쉬면 3초 요청 방식은 그동안 노 젓기를 막아
  11-09 운영 기록에서 강 경기 노 젓기 약 82초가 무시됐다). 입력은 `VisionInputRouter.TeamMotionReceived(team, Eagle)`, 규칙은
  [모션 신호 규격](../api/motion-signal-contract.md) 5항.
- 한 자세를 계속 들고 있으면 한 번만 쓴다. 다음 아이템은 둘 중 한 사람이 0.8초 넘게 풀었다가 다시 해야 한다. 같은 결과가 0.4초
  (`itemUseCooldownSeconds`) 안에 또 와도 하나만 쓴다. 룰렛 중, 기절 · 번개 맞음, 다른 동작 안내(장애물 · 악어 · 퀴즈 · 번개 방어)가 그 팀에 걸려 있으면
  조용히 무시한다. 카메라도 요청이 걸린 사람의 독수리는 요청이 끝나고 1초 뒤까지 세지 않는다.
- 안내: 아이템을 얻을 때마다 `RaceMotionGuideOverlay`가 독수리 안내를 2.5초(`itemHintSeconds`) 표시만 한다. 인식과는 상관없는 안내다.
  다른 요청(장애물 · 번개 방어 등)이 있으면 그 안내가 우선한다.
  HUD 슬롯은 보유 아이템을 `Art/UI/Items`의 아이콘으로 표시한다(`NodleihiFlow`의 아이템 아이콘 필드, 없으면 이름 표시). HUD 슬롯 클릭(개발·키보드용)도 같은 `TryUse`로 유지한다. 키보드 개발 플레이에서 모션으로 쓰려면 `FakeMotionSource`의 Simulated Gesture를 `Eagle`로 두고 1팀 `H/J`, 2팀 `K/L`을 2초 안에 누른다(요청이 걸린 자리는 그 요청 답이 먼저).

## 날개 — 시각 부양 + 자동 전진

- 보트: `KeyboardRowingBoat.TryStartWings(cruiseSpeed, duration)`. `GameRules.wingsCruiseSpeed`(m/s)·`wingsDurationSeconds`.
  `FixedUpdate`에서 발판 부스터 > 콤보 부스터 > 날개 순으로 수평 속도를 쓴다. 날개 중 노 젓기는 **조향만** 하고 속도를 더하지 않는다.
  충돌체·Rigidbody·장애물 판정은 그대로다(비행 시스템 아님). 기절(세이렌·번개)·악어·탈출·리스폰·재시작·완주에서 끝난다.
  통나무 충격의 짧은 기절은 추진만 멈추고 남은 시간은 이어진다(`IsWingsGranted` vs `IsWingsActive`). 벽 · 바위 충돌은
  2026-11-09(S15P31A206-255)부터 튕기기만 하고 기절이 없다.
- 연출: 뗏목 프리팹(`VisionRaft`)의 `WingsLiftView`. 직접 자식 중 렌더러가 있고 **활성 충돌체가 없는** 것(뗏목 모델·노·탑승자 피벗)만
  로컬 Y로 띄운다. 하이트 박스·머리 트리거·카메라 타깃(루트)은 움직이지 않는다. 휴식 위치를 기준으로 절대값을 쓰므로 반복 사용에
  누적이 없고, 하강이 끝나면 정확히 복원한다. 날개 모델은 `WingsPickup`의 날개 메시(`WingV6_IvoryCyan`)를 재사용한다.
  높이·상승/하강 시간·흔들림·날개 위치는 `Settings/ItemEffects.asset`(`ItemEffectStyle`)에서 조정한다.

## 세이렌 — 상대 팀 3초 기절

- `KeyboardRowingBoat.ApplyStun(StunSource.Siren, GameRules.sirenStunSeconds)`. 3초는 `GameRules`의 한 값이다.
- 기절 소스는 `TimedStunSources`가 소스별로 관리한다. 같은 소스의 짧은 적중은 긴 기절을 줄이지 못하고, `ClearStun(source)`는 그 소스만
  푼다. 통나무 충격 기절(`stunnedUntil`)과도 독립이다. `IsStunned`(노 젓기 차단) = `IsDazed`(통나무 충격·아이템 기절) ∪ 탈출 홀드 ∪ 악어 홀드.
  벽 · 강둑 · 바위 · 상자 충돌은 S15P31A206-255부터 튕겨 나오기만 하고 기절 · 노 막기 · 기절 별이 없다.

## 기절 이펙트

- `StunDazeView`(뗏목 프리팹)가 `boat.IsDazed`만 보고 각 탑승자 머리 위에 별 3개·새 2마리·고리를 돌린다. 이 캐릭터들의 머리뼈는 목 높이에
  있고 머리·모자가 그 위 약 1.6 m까지 올라가므로, 리그를 만들 때 포즈가 적용된 스킨 메시를 한 번 구워(`BakeMesh`) 실제 윗면을 재고
  그 위 `dazeHeight`만큼 띄운다(렌더러 bounds는 0.5 m 이상 과대).
  악어·탈출 홀드는 `IsDazed`가 아니므로 표시하지 않는다. 자리마다 리그 하나를 만들어 켜고 끄기만 하므로 중복 적중에도 겹치지 않는다.
  재질은 `Art/Materials/Items/StunDaze.mat`(URP Unlit, 양면), 색·크기·속도는 `ItemEffects.asset`.

## 번개 화살 — 공격과 모션 방어

- 규칙(2026-11-05 확정): 적중하면 상대 팀은 `lightningDefenseWindowSeconds`(5초) 동안 **멈춘다**(`StunSource.LightningArrow`, 기절 연출 포함).
  적중마다 `lightningDefenseMotions` 5종 중 **1종을 무작위로** 골라, 그 코드 하나만 팀 요청(`playerSlot = 0`, `windowMs` = 남은 방어 시간)으로 낸다.
  안내 오버레이는 이 요청을 그대로 보여 주므로 안내와 판정이 같은 1종이다. 라우터가 요청을 거부·폐기하면 방어 시간 안에서만
  `lightningRetryDelaySeconds` 뒤 다시 요청한다.
- 판정은 `LightningDefense`(순수 C#)가 한다: 요청 ID·팀·**뽑힌 코드**가 모두 맞는 팀 결과만 방어 성공이다. 다른 팀, 뽑히지 않은 다른 방어 동작,
  한 사람만, 만료·취소·중복 결과는 무시한다. 성공하면 번개 기절을 즉시 풀고 `Countered`를 한 번 낸다.
- 5초 안에 방어하지 못하면 번개 상태와 요청을 끝내고 `sirenStunSeconds`(3초) 기절을 건다(세이렌과 같은 기절 연출·입력 제한, 원인은 번개).
  이전 임시 정책 `lightningMaximumHoldSeconds`(10초 뒤 자동 해제)는 삭제했다.
- 상대가 악어에 잡혔거나 탈출 홀드 중이면 두 안내가 겹치므로 사용을 거부한다(아이템 유지). 완주·재시작·중단에서 요청을 취소하고 상태를 지운다.

## 발판 부스터 선수 정렬 (별도 수정)

- `RiverBoostSettings.headingFollowDegreesPerSecond`(기본 120). 발판이 `TryStartRiverBoost(..., headingFollowDegreesPerSecond)`로 넘긴다.
- 부스터 중 `FixedUpdate`가 매 물리 프레임 현재 루트 접선 yaw로 선수를 이 속도로 돌린다. 자동 정렬이 적용한 각도는 `riverBoostAutoYaw`에
  누적해 **플레이어 조향**(노 젓기·충돌 yaw)과 구분하므로 이동 방향 조향은 그대로다. 경사 pitch와 yaw는 `ApplyPitch`에서 한 번에 쓴다.
- 빨간(역방향) 발판에서도 선수는 하류를 보고 후진하므로 180도 뒤집힘이 없다. 발판 외 주행·콤보·날개에는 적용되지 않는다(요율 0).

## 획득 상자 — 크기·줄당 개수·재등장 (S15P31A206-154)

- 상자 프리팹 `Prefabs/Items/MysteryItemBox`의 외형 배율은 0.72 → 0.9(한 변 약 1.7 m → 2.1 m), 획득 트리거 반지름은 0.92 m → 1.5 m다(`ItemPickupBox.TriggerRadius`).
  두 맵의 모든 상자 인스턴스가 이 프리팹을 쓰므로 크기는 한 곳에서 바뀐다. Blender 재적용(`ItemBlenderBridge`)도 같은 배율을 쓴다.
- 강 게이트(`ItemRaceSetup`): 폭 18 m 이상 구간(28·145·224·370·410 m)은 한 줄 5개(-6/-3/0/3/6 m, `WideLaneOffsets`), 17 m 급류(274 m)는 4개(±1.5/±4.5 m, `NarrowLaneOffsets`).
  3 m 간격이면 1.5 m 트리거가 맞닿아 게이트 폭 안 어디로 지나도 획득되고, 회전하는 2.1 m 상자끼리는 겹치지 않는다.
  `noddsay > Items > Rebuild Route Item Boxes`(자동화 `rebuild-item-boxes`)로 다시 놓는다.
- 사막 줄(`Stage02_Desert`의 `Item row | 65m/265m/465m`): `noddsay > Items > Rebuild Desert Item Rows`(자동화 `desert-item-rows`)가
  기존 상자의 중심과 가로 방향을 유지한 채 같은 5개 배치로 다시 놓는다. 줄 자체의 위치는 손으로 옮기면 된다.
- 재등장: 한 팀이 가져간 상자는 모두에게 사라졌다가 `ItemPickupZone.refillSeconds`(기본 5초) 뒤 **그 게이트를 아직 얻지 않은 팀**에게만 다시 보이고 획득된다.
  게이트를 얻은 팀은 그 게이트의 상자를 다시 보지 않는다(팀당 게이트별 1개 규칙 유지). 0이면 이전처럼 돌아오지 않는다. 게이트 밖 단독 상자는 `respawnSeconds`로 돌아온다.
- 급류 오르막 부스터 `BoostArea_05_3_RYY`의 오른쪽 노랑 칸 위에 있던 `Rapids boulder 4`와 그 거품을 씬에서 제거했고, 코스 재생성(`BuildRapids`)도 그 자리를 비워 둔다.

## 검증

- `noddsay > Items > Validate Pickup and Inventory`(자동화 `item-checks`): 게이트 잠금, 가져간 상자만 닫힘, 재등장 뒤 얻은 팀 재획득 거부, 룰렛·FIFO.
  배치 회귀 `VisionGameplayRegressionCheck`는 재등장한 상자가 얻지 않은 팀에게만 보이고 획득되는지와 양 팀 카메라가 계속 숨기는지를 검사한다.
- `unity/tests/MotionSignal` (`dotnet run`): `TimedStunSources`·`LightningDefense` 검사(병합·소스별 해제·요청 ID/팀/코드/중복/만료).
- `noddsay > Items > Verify Item Effects in Play Mode` (자동화 `item-playtest` / `item-report`, 배치 `-executeMethod Noddsay.Editor.ItemEffectsPlaytest.RunBatch`):
  실제 `Stage01_River`에서 사용·소비·거부, 날개 추진/부양/복원, 세이렌 기절·이펙트·소스 독립, 번개 무작위 1종 요청·방어·5초 실패 후 3초 기절·중단 정리, EAGLE 2인 사용·중복 소비 방지,
  발판 정렬·조향 유지·역방향·종료 후 복귀를 검사한다. 보고서 `Artifacts/Items144/item-playtest.txt`, 캡처 `wings.png`·`stun.png`.
- `flow-smoke`(Bootstrap 전체 흐름)는 경기 중 HUD 슬롯으로 아이템을 쓰고 번개 방어를 가짜 입력으로 답하며, 종료 시 상태 정리를 검사한다.
