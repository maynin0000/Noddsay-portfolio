# 경기 중 역방향 노젓기 경고

공통 Frontend HUD를 사용하며 맵 씬에 별도 UI를 복제하지 않는다.

## 역방향 노젓기 표시

`RaceWrongWayMonitor`는 기존 `StrokeAccepted` 이벤트와 보트의 실제 평면 속도를 관찰한다.
코스의 진행 접선과 반대 방향으로 노를 저었고, 실제 역방향 이동도 일정 시간 이어질 때 해당 팀에만
금지 표시를 켠다. 충돌로 잠깐 밀림·정지·경기 준비·완주 상태는 경고하지 않는다.
정상 방향으로 돌아오면 짧은 회복 지연 뒤 사라진다. 보트 물리나 진행도는 변경하지 않는다.

현재 보트와 동일한 `TropicalRiverCourse` 진행 접선을 사용한다. 향후 코스 표현을 교체할 때 보트와
이 모니터의 방향 기준도 함께 교체해야 한다.

- `Settings/UI/RaceWrongWay.asset`: 최소 속도·역방향 각도·발동/해제 시간·최근 스트로크 유지 시간·크기·색·부유 높이.
- `RaceWrongWayHud`: 해당 팀의 추적 카메라로 보트 위 위치를 투영하고 자기 분할 화면 안에 표시한다.
- `WrongWaySignGraphic`: 흰 테두리와 가로선이 있는 빨간 진입 금지 원을 그린다.
  천천히 위아래로 뜨고 약하게 크기가 변하며, 클릭을 가로채지 않는다.
- `noddsay > UI > Apply Wrong Way Signs`: 공통 경기 페이지에 위젯·모니터를 설치한다.

`noddsay > Product > Review Wrong Way Signs`에서 실제 입력 이벤트·제어된 역방향
속도·팀 분리·해제를 검사한다. 키보드 수동 확인은 해당 팀의 양쪽 노를 후진 키로 젓고 정상 전진으로
복귀한다. 키 설정은 `Settings/MotionKeyboardBindings.asset`을 따른다.
