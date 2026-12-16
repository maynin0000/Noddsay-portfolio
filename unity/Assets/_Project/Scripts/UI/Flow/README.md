# 새 UI Flow API 연결 (Story197)

`Assets/_Project/Scenes/Sandbox/Sandbox_UIFlow.unity`를 열어 실행한다. 기존 화면 프리팹 9개의 디자인과 직렬화 연결을 유지하면서 공통 `AppSession` API를 연결했다.

## 실행 설정

- `UIFlow.useServerAuth = false`: 기본값은 HTTP 없는 모의 인증이다. API 연동 검사 때만 true로 설정한다.
- `UIFlow.apiUrl`: 기본 `http://localhost:8080/api/v1`. 로컬 백엔드를 실행하거나 테스트 서버 배포 확인 후 `https://k15a206.p.ssafy.io/dev/api/v1`를 명시한다. 공통 세션이 초기화되기 전에 설정해야 한다. 운영 주소로 자동 fallback하지 않는다.
- `UIFlow.simulateGameplay = true`: 기본은 화면 검증용 모의 경기다. 실제 계정으로 로그인해도 모의 경기에서는 업적 이벤트를 생성하지 않는다.
- 실제 게임/AI 담당자는 `simulateGameplay = false`로 바꾸고 시작/중지 이벤트와 추적·결과 콜백을 연결한다. 아래 문서의 계약을 따른다.
- `useServerAuth = false`는 HTTP를 사용하지 않는 화면 미리보기다. `sandboxShortcuts`를 별도로 켜면 화면 건너뛰기를 허용한다. 서버 모드에서는 건너뛰기가 항상 비활성화된다.
- `useWebcam`은 UI 카메라 미리보기만 제어한다. 실제 추적기가 카메라를 소유하면 이 옵션을 끄고 해당 모듈의 출력 텍스처를 사용한다.

## 화면 흐름

스플래시 → 타이틀 → 로그인/회원가입 → 캐릭터 4명 선택 → 맵 선택 → 카메라·모션 확인 → 플레이 → 결과.

- 다시하기: 선택을 유지하고 카메라·모션 확인으로 돌아간다.
- 카메라 확인의 맵 다시 고르기: 카운트다운·게임 준비·인식 상태를 정리하고 캐릭터 선택은 유지한다.
- 선택으로: 캐릭터·맵 선택으로 돌아간다. 재조회한 목록에서 여전히 유효한 캐릭터 선택만 유지한다.
- 결과에서 나갈 때 임시 사진은 해제한다. 사진 다운로드 버튼을 눌렀을 때만 Windows 사진 폴더의 `Noddsay` 하위에 저장한다.
- 미전송 업적은 같은 eventId/본문으로 재시도한다. 로그아웃·앱 종료 시 사라지며 계정 간 공유되지 않는다.
- 진행 저장 계약의 영구 실패 409/422는 해당 판만 재시도 목록에서 제외한다. 이번 판 저장 불가·저장 완료·미저장을 구분한다. 네트워크·429·5xx·알 수 없는 오류는 재시도 대상으로 유지한다.

## 모의 경기 단축키

| 키 | 동작 |
|---|---|
| 1~4 | 카메라 확인에서 각 슬롯 준비 완료 |
| Q/W, O/P | 모의 경기의 1P/2P, 3P/4P 노 젓기 |
| A/L | 모의 경기의 팀 SOS |
| B | 2팀 자동 젓기 |
| End | 결승 직전으로 이동 |

실제 경기에서는 위 입력으로 추적 성공이나 결과를 만들 수 없다.

## 빌더

`noddsay → UI Flow (3차) → Build Sandbox`는 프리팹과 씬을 **다시 생성한다**. 팀원이 직접 다듬은 프리팹을 덮어쓰므로 일반 연동 작업에서는 기존 씬을 연다. 생성기의 기본 설정도 모의 인증 + 모의 경기이며 API 주소 기본값은 로컬이다.

상세 API, 게임 연결 코드, 검증과 남은 작업은 [새 UI Flow 연동 문서](../../../../../../docs/development/unity-uiflow-api.md)를 참고한다.

## 모션 입력 샌드박스 (Story179)

카메라 입력 테스트 도구와 실제 게임 연결 범위는 [비전 입력 안내](../../../../../../docs/development/vision-boat-control.md)를 참고한다. UI Flow의 RaceScreen은 모의 경기 전용이다. 실제 3D 경기는 별도 게임 연결과 결과 콜백을 사용한다.


## 제품 Frontend와의 관계

제품 화면은 `Scenes/Frontend.unity`(`NodleihiFlow`)이며 이 샌드박스는 API/UI 회귀 검증용으로 보존하고 빌드에는 넣지 않습니다. 계정·콘텐츠·한 판 상태 처리는 두 UI가 같은 `MatchService`(`Flow/Core/MatchService.cs`)를 쓰고, `RiverStage`는 `StageDefinition`으로 `Stage01_River`를 추가 로드해 그 씬의 `RaceStageRoot`에만 연결합니다(보트 생성·카메라 복제 없음). 실행·조작·검증은 [Frontend 안내](../Nodleihi/README.md)를 참고하세요.
