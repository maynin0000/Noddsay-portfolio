# 사막 장식 및 기존 아이템 연결

- Stage02_Desert: Jar1/2/3 프리팹을 길 밖 6군집, 총18개 배치. 지상 지형 Raycast로 바닥 접지, 장식 충돌체 비활성.
- FINISH | palace of home은 균일0.85배. 출발/도착 게이트는 유지.
- 실제 출발점으로부터65/265/465m에 MysteryItemBox를 -5/0/+5m 횡열로 배치: 3구간 총9개.
- S15P31A206-154: 각 줄을 -6/-3/0/3/6m 5개(총15개)로 늘리고 상자·트리거를 키웠다. `noddsay > Items > Rebuild Desert Item Rows`가 기존 줄의 중심·방향을 유지한 채 다시 놓는다. 가져간 상자의 재등장 규칙은 [경기 아이템](race-items.md)의 획득 상자 절을 따른다.
- 기존 ItemPickupZone 규칙 재사용: 팀당 구간별1개, 동일상자는 먼저 닿은팀이 획득. Wings/Siren/LightningArrow 랜덤룰렛.
- 사용자가 지정한 item-use 로컬참조5708d45의 구현커밋 b45ded1에서 효과·스타일·공통HUD 사용연결 재사용. 원격branch는 조회시 없음. 기존 미커밋 사막모터 수정과 3-way 통합, 백업 프로젝트외부 desert-item-integration.
- 날개 추진은 사막 CourseMotor로 전달. 기존 아이템별 기절과 퀴즈정지는 모두 유지. 퀴즈중 상대에게 번개동작 요청은 거절하고 아이템은 보존.
- 사용은 기존 HUD 슬롯 클릭/FIFO. 실카메라 사용모션·서버ID는 원본브랜치의 미구현/미설정 상태 유지.

검증: 전체 runtime C# compiler exit0, scripts whitespace check 통과. 실제 노입력으로3구간 양팀획득, 랜덤사용·소모. 별도 열린도로에서날개6.57m이동/부양확인. output/desert/item-*-checks.txt 및 items-and-jars.png.
실패검사 로그 보존: 세이렌 직후 날개사용은 의도된거절(미소모확인), 조향없이굽은도로끝에서날개이동검사 실패는 열린도로 독립검사로 구분.
추가검증 item-defense-checks.txt 10PASS COMPLETE: 세이렌3초, 퀴즈중번개거부·미소모, 퀴즈후번개사용 및 팀방어해제. 저장씬재열기18항아리/9상자/3구간/궁전0.85배/효과연결 확인. 실제기기모션은 미검증.
