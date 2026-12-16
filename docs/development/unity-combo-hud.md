# 콤보·SOS·카메라 HUD


- `RaceSession`이 팀별 `RowingCombo`를 소유한다. 보트가 실제로 수락한 전진 스트로크 두 개를 한 번씩 짝지어 충전한다. 같은 사람 연속 입력·짝 타임아웃·후진으로 이미 쌓인 칸이 줄어들지 않는다. 혼자 젓기와 박자가 맞지 않은 입력은 추가 충전 없이 현재 수치를 유지하며, 두 사람의 새 전진 입력이 허용 간격 안에서 짝지어져야 다음 칸을 채운다. 추적 소실·기절·통과 모션 중에는 대기 중인 짝을 지워 오래된 입력을 연결하지 않는다. MAX 발동 시 충전을 소비하며, 재시작·리스폰·완주는 초기화한다.
- `Settings/GameRules.asset`: 기본 10칸, 짝 허용 간격 0.25초, MAX 속도 1.5배, 지속 3초. MAX를 발동하면 충전을 소비하고 보트의 실제 물리 속도를 높인다. 기존 수면 부스터는 별도로 유지하며 겹치면 수면 부스터의 방향·속도를 우선하여 중첩 배속을 막는다.
- `Settings/UI/RaceActions.asset`: 콤보/MAX 문구, 원형 게이지 색·두께·칸 간격, 무지개 효과, SOS 빨강, 점선 길이·간격·색. `RaceComboView`는 판정 없이 상태를 표시한다.
- 같은 설정의 `comboCaptionSprite`와 `sosWarningSprite`는 Hyper Casual UI 팩의 노란 버튼 받침과 경고 아이콘을 참조한다. 공통 프리팹의 두 팀 HUD에 적용되며 장식 이미지는 입력을 가로채지 않는다. `noddsay > UI > Apply Race Sprite Accents`로 이 장식만 다시 적용할 수 있다.
- MAX가 실제 발동한 팀의 게이지 뒤에만 부드러운 무지개 오라를 표시한다. `maxGlowOpacity`, `maxGlowSpread`, `maxGlowCyclesPerSecond`, `maxGlowFadeSeconds`로 밝기·퍼짐·속도·전환 시간을 조정한다. 종료 시 페이드아웃하며 화면을 나가면 잔광을 초기화한다. `RaceActionGraphic`의 정점 색과 투명도만 사용하므로 별도 텍스처·머티리얼 인스턴스·포스트 프로세싱은 필요 없다. 게이지와 SOS 클릭 영역은 바뀌지 않는다.
- 카메라 점선은 영상 `Feed`의 형제 UI다. 실제 영상·대체 포즈 모두 위에 보이며 확대→축소 이동과 플레이어 구역을 따라간다. 카메라를 추가로 열지 않는다.

- 긴급 SOS는 성공한 순간부터 **20초** 뒤에 다시 사용할 수 있다. 탈출 직후 3초 정지도 이 20초에 포함된다. `GameRules.asset`의 `emergencyCooldownSeconds`가 등록된 경기의 공통 규칙이며 `RaceSession`이 두 보트에 주입한다. 각 보트는 자기 팀의 사용 시각만 관리하고, 실패한 재시도는 남은 시간을 연장하지 않는다. 경기 재시작 시 두 팀 모두 준비 상태로 초기화한다.
- 중앙 복귀는 즉시 수행하고 깜빡임·조작 정지는 3초만 유지한다. HUD는 물리 복귀 중에는 `복귀 중 · N초 후 노 젓기 재개`, 버튼의 20초 쿨타임에는 `재사용`을 표시해 두 시간을 구분한다. SOS 검증은 복귀 위치·깜빡임과 3초 후 실제 노 젓기·이동 재개도 검사한다.
- 버튼·요청된 두 사람의 X 동작·개발용 직접 입력은 모두 보트의 `CanEscape`/`TryEscape`를 통과한다. 공중·완주·탈출 정지·쿨타임 중에는 재발동하지 않는다. 쿨타임은 경기 시간(`Time.time`)을 따르므로 게임을 일시 정지하면 함께 멈춘다.
- `RaceSosView`는 보트의 남은 시간과 전체 시간을 읽는 표시 전용 컴포넌트다. SOS는 금속 받침과 빨간 유리 덮개의 경고등으로 표시한다. 준비 상태에는 흰색 SOS 글자, 부드러운 회전 반사광, 금빛 테두리와 작은 빛 입자가 보인다. 쿨타임 중에는 경고등이 어두워지고 받침 위에 남은 초를 표시하며 테두리가 시계 방향으로 차오른다. 공중·완주 등 사용 불가 상태에서도 준비 광원은 꺼진다. `SosCooldownGraphic`은 UI 정점으로 그리며 별도 이미지·재질 인스턴스·게임플레이 타이머를 만들지 않는다.
- 경고등 색·초 표시 형식·완료 반짝임 시간은 `RaceActions.asset`의 SOS 항목에서 조정한다. `sosReadyGlowOpacity`는 준비 후광, `sosBeaconCyclesPerSecond`는 경고등 반사광, `sosRimCyclesPerSecond`는 테두리 빛의 속도다. 준비 효과는 UI의 unscaled time을 사용하고, 실제 20초 판정은 보트의 경기 시간을 계속 따른다. 공통 프리팹의 두 84×84 버튼을 갱신하며 카메라·콤보 게이지를 새로 만들지 않는다.

- 적용: `noddsay > UI > Apply Combo SOS Camera Widgets`.
- 검증: `noddsay > Product > Review Combo HUD`. 결과: `Artifacts/RaceActions/review.txt`.
- SOS만 적용: `noddsay > UI > Apply SOS Cooldown Widgets`. 공통 UI 프리팹의 두 SOS 위젯만 갱신한다.
- SOS 검증: `noddsay > Product > Review SOS Cooldown`. 등록된 맵의 공통 HUD 키보드 진입으로 실제 20초 경과·재입력 차단·팀별 독립·재시작·공중 거절·두 사람의 X 입력을 검사한다. 결과와 화면 캡처는 `Artifacts/SosCooldown/`에 저장한다. 실제 카메라 인식률 검증은 포함하지 않는다.
