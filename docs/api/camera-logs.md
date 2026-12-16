# 카메라 인식 진단 로그

- Story: [S15P31A206-215](https://ssafy.atlassian.net/browse/S15P31A206-215)
- API: [OpenAPI](openapi.yaml), [로컬 4인 계약](local4-api-contract.md)
- 복사해서 사용할 [schema 1 JSON 예시](../../backend/src/test/resources/camera-summary-v1.json). 자동 통합 테스트도 이 파일을 읽는다.
- 사용자 합의: 2026-11-05. 요약은 PostgreSQL, gzip 원본은 EC2 디스크. 조회는 SSH. 서버 반납 후에는 요약과 원본을 보존하지 않는다.
- 관절 좌표 수집: 2026-11-10 팀 합의([S15P31A206-258](https://ssafy.atlassian.net/browse/S15P31A206-258)). 영상 · 사진은 계속 남기지 않고, 판정에 쓰는 관절 좌표만 원본에 더한다(아래 [관절 · 근접 점수 줄](#관절--근접-점수-줄)). 서버 검증 · 저장 방식은 그대로다.
- 수집 설정 변경: 2026-11-06 팀 결정([S15P31A206-223](https://ssafy.atlassian.net/browse/S15P31A206-223)). 처음 합의한 '수집 설정 기본 OFF'를 없애고, 로그인한 앱에서 카메라 입력으로 한 경기는 **늘 수집**한다(끄기 설정 없음). 로그인하지 않은 앱은 수집하지 않는다.

## 측정 구간과 의미

경기 로그의 값은 **경기 출발부터 종료 또는 그만두기까지**의 한 경기에서 계산한다. 경기 요약에는 준비·튜토리얼·결과 화면과 일시정지 구간을 포함하지 않는다. `durationMs`는 이 유효 구간의 길이이며 웹캠 중단 시간은 포함한다. `startedAt`은 오프셋이 있는 출발 시각, `endReason`은 `completed` 또는 `aborted`다. 출발 직후 중단은 0ms도 허용한다.

튜토리얼도 별도 UUID eventId로 같은 API에 업로드할 수 있다(S15P31A206-284/288). `mapId=Tutorial`, `mapVersion=rulesVersion=local`, seats 4개, requests 빈 배열, highlight teams 2개 형식을 쓴다. 요약과 CSV 첫 줄 `#meta`의 `raceEventId`는 연결 경기 UUID 문자열 또는 null이며 그대로 보존한다. 최초 업로드 전에 확정하고 재전송 시 변경하지 않는다. null에서 UUID로 바꿔 같은 eventId에 재전송하면 409다. 별도 맵 DB 등록은 필요하지 않다. 튜토리얼 원본은 학습용으로 유지하되 경기 대시보드·CSV·인식 리포트 집계에서는 제외한다. [후보 API와 연동 주의점](../development/motion-improve-api.md)을 참고한다.

| 필드 | schema 1 정의 |
| --- | --- |
| `camera.frameCount` | 유효 구간에서 실제로 받은 카메라 장면 수. 중단·일시정지 때 프레임을 가상으로 늘리지 않는다. |
| `camera.cameraDownMs` | 유효 구간 중 웹캠이 멈춰 장면을 받지 못한 시간. 프레임 기반 비율의 분모에는 넣지 않는다. |
| `seats[].presentFrames`, `presentRatio` | 슬롯이 플레이어로 잡힌 장면 수와 `presentFrames / camera.frameCount`. 전체 카메라 장면이 0이면 비율은 `null`. 소수점 반올림 오차 0.0001까지 허용한다. |
| `seats[].lostCount` | 잡힌 플레이어를 놓친 횟수. 처음부터 빈 자리는 놓침으로 세지 않는다. |
| `seats[].rowSeconds` | `forward`, `backward`, `none` 상태별 시간(초). 관측하지 못한 구간을 임의 상태로 채우지 않아 합계가 경기 길이보다 작을 수 있다. |
| `seats[].rowEntries` | 같은 세 상태로 진입한 횟수. `HeldRowRepeater`가 보트에 적용한 실제 젓기 횟수가 아니다. |
| `forwardToBackwardFlips` | Forward 종료 후 1초 **이내** 시작한 Backward가 1초 **미만** 지속하고 끝난 횟수. 종료 시 닫힌 마지막 상태에도 같은 기준을 적용한다. 오판 의심 지표이며 확정 오판 수가 아니다. |
| `sustainedBackwardCount` | 1초 **이상** 지속한 Backward 구간 수. Forward로부터 얼마나 떨어졌는지는 무관하다. |
| `requests[].motion`, `target`, `targetId` | 동작별·대상별 집계. `target=slot`은 자리 1~4, `target=team`은 팀 1~2. 팀 요청 하나를 두 자리 요청으로 중복 집계하지 않는다. 동작 코드가 현재 카탈로그에 없어도 과거 로그를 수락한다. |
| `asked`, `recognized`, `timedOut`, `cancelled` | 요청마다 성공·시간 초과·취소 중 하나. `asked = recognized + timedOut + cancelled`. 장애물 통과·요청 교체·경기 전환으로 회수한 요청은 취소다. 단 창이 끝나기 0.25초 안에 회수한 요청은 시간 초과다(번개 방어는 방어 시간이 끝나는 장면에서 창보다 수십 ms 일찍 회수한다 — 2026-11-10 운영 기록, 그전 빌드는 이 실패를 취소로 셌다). |
| 성공률 | `recognized / (recognized + timedOut)`. 취소는 분모에서 제외. 분모 0이면 `null`; 서버에 별도 성공률을 중복 저장하지 않고 원천 횟수로 조회한다. |
| `trackingLostTimeouts` | 시간 초과 중 요청 창 시간의 **절반 초과** 동안 대상을 카메라가 못 본 건수. `timedOut`의 부분집합. 팀 요청에서 필요한 두 자리의 부재를 합치는 방식은 팀 요청 판정과 맞춰 Unity에서 적용·문서화한다. |
| `medianMs`, `p90Ms` | 요청 수신부터 처음 성공 인식까지, 성공한 요청만 대상으로 한 ms. 성공 0건이면 둘 다 `null`. 서버는 재계산하지 않는다. 분산된 경기의 중앙값/p90을 평균하여 전체 분위수로 발표하지 않는다. 분위수 보간 방식은 클라이언트 버전과 함께 고정한다. |
| `highlight.teams[].smileMoments` | 팀 두 사람 웃음 점수 합이 0.6 이상인 순간을, 직전 해당 순간과 간격이 1초 이내이면 같은 덩어리로 묶은 횟수. 임계값/간격은 하이라이트 집계와 동일하다. |
| `smileSeconds`, `peakSmileScore`, `clipSeconds` | 웃은 시간 합(초), 팀 점수 합의 최댓값(0~2), 실제 하이라이트 길이(초). 웃은 시간에 덩어리 사이 빈 간격을 포함할지는 하이라이트의 동일 집계 함수를 사용해 일치시킨다. |

카메라 이름·해상도·fps, 평균 인식 시간과 게임 fps, 클라이언트/맵/규칙 버전도 예시대로 보낸다. 관측값이 없는 fps/평균 인식 시간은 0, 웃음 관측이 없으면 횟수·시간·최대 점수는 0으로 보낸다. `seats`는 4자리, `highlight.teams`는 2팀을 중복 없이 포함한다. 일시정지 전후를 넘겨 시간·반응 지연을 세지 않는다.

서버는 크기·형식·범위·개수 합계를 검증한다. 숫자가 실제 동작의 정답인지 검증하지 않는다. 알려지지 않은 확장 필드는 16KiB 안에서 JSONB에 그대로 보존한다. 의미나 단위를 바꾸는 변경은 schema 버전 합의가 필요하며 현재 서버는 1만 받는다.

## 업로드와 재시도

`PUT /api/v1/users/me/camera-logs/{eventId}`

- Bearer access token, `multipart/form-data`. `summary`는 `application/json` 필수, `log`는 `application/gzip` 선택. 같은 이름의 part 반복·추가 part는 거부한다. summary에는 filename이 없어도 된다.
- summary **16KiB**, gzip **5MiB**, 전체 HTTP multipart **6MiB**. gzip 검증 중 압축 해제 크기는 **50MiB**로 제한한다. 원본은 압축된 채로 저장하며 해제한 CSV를 디스크에 쌓지 않는다.
- 원본은 첫 줄 `#meta {"schema":1,"eventId":"<경기 UUID>",...}`, 두 번째 줄은 아래 CSV 헤더다. gzip CRC·완전성·팽창 한도·메타/헤더를 검사한다. 각 데이터 행의 판정 값을 서버에서 재계산하지 않는다.

```csv
t,kind,slot,present,verdict,tracking,row,bowHit,nose,torso,scale,upright,moves,pFwd,pBack,pNone,sdy,sdz,smile
```

- 서버는 첫 두 줄만 검사하므로 데이터 행에 새 줄 종류를 더해도 schema 1 그대로 받는다(아래 관절 · 근접 점수 줄).
- 경로·summary·원본 meta의 eventId가 일치해야 한다. UUID는 소문자 표준 형식으로 보내며 소유자는 토큰에서 결정한다. 전송 filename은 저장 경로에 사용하지 않는다.
- 업적과 같은 eventId를 사용하지만 업적 영수증이 먼저 존재할 필요는 없다. 현재 활성 맵 버전과 달라도 과거/오프라인 진단은 저장한다.
- 계정당 60초 창에서 10회. 컨트롤러 진입 후 잘못된 요약·gzip, 중복·저장 실패도 시도로 센다. multipart 파싱 단계의 크기 오류와 미인증 요청은 이 카운터 전에 거절될 수 있다. 429의 `Retry-After: 60`을 따른다.

| 상황 | HTTP | 응답 |
| --- | --- | --- |
| 새 요약 또는 새 요약+원본 | 201 | `{"stored":true,"duplicate":false,"logStored":false 또는 true}` |
| 같은 요약에 누락 원본 추가 | 200 | `{"stored":true,"duplicate":false,"logStored":true}` |
| 동일 내용 재시도 | 200 | `{"stored":false,"duplicate":true,"logStored":원본 보존 여부}` |
| 같은 ID에 다른 요약 또는 다른 원본 | 409 | `IDEMPOTENCY_CONFLICT` |
| 요약만 있던 경기의 보관 기한이 지난 뒤 처음 원본 추가 | 410 | `CAMERA_LOG_EXPIRED` |

JSON 키 순서는 중복 비교에 영향을 주지 않는다. 숫자 표현은 정규화한다. 원본은 **gzip 바이트의 SHA-256**으로 비교하므로 재시도할 때 gzip을 다시 만들지 말고 대기열에 같은 압축 파일을 보존한다. 만료된 원본의 동일 재시도는 200 duplicate로 끝내고 파일을 다시 저장하지 않는다. 최초 수신 시각·만료일을 재시도로 연장하지 않는다.

400은 `MALFORMED_REQUEST`, `INVALID_UUID`, `INVALID_CAMERA_SUMMARY`, `INVALID_CAMERA_LOG`; 413은 `PAYLOAD_TOO_LARGE` 또는 `CAMERA_LOG_EXPANSION_LIMIT`; 415는 `UNSUPPORTED_MEDIA_TYPE`; 429는 `CAMERA_LOG_RATE_LIMITED`; 503은 `CAMERA_STORAGE_BUSY`, `CAMERA_STORAGE_FULL`, `CAMERA_STORAGE_UNAVAILABLE`, `SERVICE_UNAVAILABLE`. 기존 공통 401/403 인증 오류 형식을 따른다. 업로드 실패가 게임 결과·업적 수락을 되돌리면 안 된다. `CAMERA_STORAGE_BUSY`는 저장 대기열 포화/대기 시간 초과로, 기존 503 재시도 정책을 사용하며 성공으로 취급하지 않는다.

## Unity 담당 인계

- 수집은 **늘 켜짐**(2026-11-06 변경, 처음 합의는 기본 OFF). 로그인한 앱의 카메라 입력 경기마다 수집·업로드한다. 끄기 설정은 두지 않는다.
- 기존 `CameraMotionLog.Open()`은 카메라 모듈 생명주기 단위·개발 빌드 전용이다. 한 경기 단위로 닫고 분리하며 출시 빌드 지원, 공통 경기 eventId/시각, 위 집계 규칙을 연결해야 한다.
- 로그인한 원래 계정의 대기열만 보내고 계정 전환 시 다른 계정 토큰으로 보내지 않는다. 로그아웃 시 진단 대기열은 삭제한다. PC 대기열은 최대 20판·100MiB, 초과 시 오래된 것부터 삭제한다.
- 성공 200/201 후 PC 사본 삭제. 401은 정상 인증 갱신 후 원래 계정에서 재시도, 429는 Retry-After, 네트워크/503은 지수 backoff. 400/409/410/413/415는 같은 파일을 무한 재전송하지 않고 원인 기록 후 폐기한다.
- 로그인하지 않았거나 키보드 입력(개발용)으로 한 경기는 클라이언트가 요청 자체를 보내지 않는다.

### Unity 구현(2026-11-06, 카메라 모듈)

| 하는 일 | 어디서 |
| --- | --- |
| 경기 구간: `RaceSession`의 출발 · 끝 · 그만둠이 `CameraMotionSource.BeginRace` · `EndRace` · `AbortRace`를 부른다(웃음 하이라이트도 같이) | `RaceSession.cs` 세 줄 |
| 요약 계산: 위 표의 정의 그대로. 서버 검증 규칙을 옮긴 시험과 지난 실제 로그 4개로 확인 | `CameraRaceStats` |
| 경기 원본: 첫 줄 `#meta`, 둘째 줄 헤더, `t`는 경기 출발부터 초. 줄 형식은 개발용 기록과 같다 | `CameraMotionLog.BeginRace` |
| 대기열 · 전송 · 재시도 · 삭제: 위 인계 규칙 그대로(20판 · 100MiB, 로그아웃 때 삭제, 계정별 폴더) | `CameraLogUploader` |
| 토큰 갱신: 업적 저장과 같은 `AuthSessionManager`(만료 토큰 자동 갱신, 계정이 바뀌면 중단) | `AuthSessionManager.SendContentAsync` |

- **경기 ID**: 업적 저장이 같은 판을 진행 중이면(`LocalGameClient.Phase == Playing`) 그 `EventId`, 아니면(오프라인 · 시험) 새 UUID.
- **맵 · 버전**: 서버 맵을 골랐으면 그 `mapId` · `mapVersion` · `rulesVersion`, 아니면 씬 이름과 `local`. `clientVersion`은 `Application.version`.
- **결정한 세부**:
  - 팀 요청의 `trackingLostTimeouts`는 두 자리가 다 잡혀 있어야 '봄'으로 센다(팀 동작은 둘 다 해야 해서).
  - 웹캠이 0.5초 넘게 장면을 안 주면 그 틈 전체를 `cameraDownMs`로 센다. `camera.fps`는 멈춘 시간을 뺀 실제 속도다.
  - 분위수는 선형 보간(numpy 기본)으로 계산하고 정수 ms로 보낸다.
  - `smileSeconds`는 웃음 덩어리마다 첫 장면부터 마지막 장면까지 시간을 더한 값이다(1초 안의 끊김 포함).
  - 경기 끝에 아직 걸려 있던 요청은 창이 다 지났으면 시간 초과, 아니면 취소로 센다.
- **결과를 받는 시점**: 게임은 인식 알림과 요청 회수를 같은 장면에서 처리한다. 그래서 회수는 다음 장면에서 결과를 정한다. 창 시간이 다 지나서 거둔 것은 시간 초과, 그 전에 거둔 것은 취소다.
- **프론트가 할 일**: 없음. 설정 화면의 켜기/끄기는 두지 않는다(`CameraLogUploader.Enabled`는 2026-11-06에 없앴다). 상태 문구가 필요하면 `CameraLogUploader.LastResult`를 쓴다.
- **개발 확인**: 에디터 · 개발 빌드에서는 로그인하지 않아도 경기마다 요약을 `Logs/camera/race-날짜-시각.json`에 남긴다. 이 파일은 서버로 보내지 않는다. 에디터 · 개발 빌드도 로그인했으면 서버로 보낸다.

### 관절 · 근접 점수 줄

2026-11-10 팀 합의로 원본에 아래 줄을 더한다([S15P31A206-258](https://ssafy.atlassian.net/browse/S15P31A206-258)). 형식은 `CameraLogFormat`, 쓰는 곳은 `CameraMotionLog.Input` · `CameraMotionSource.LogNear` · `RowingCueTracker`(출발 준비 화면의 노 젓기 지시)다. 첫 칸은 다른 줄과 같은 경기 시각(초)이다.

| 줄 | 칸 | 뜻 |
| --- | --- | --- |
| `P` | `ar,lag` | 판정기에 장면을 넣기 직전. 영상 세로 ÷ 가로, 장면을 받은 뒤 이 줄까지 ms(판정기 장면 시각 = 줄 시각 - lag) |
| `J` | `자리, x,y,v ×15, wx,wy,wz ×10` | `P` 장면에서 사람이 있는 자리마다. 2D는 영상 비율 × 10000, 보임 × 1000. 3D는 mm |
| `NEAR` | `요청,자리,동작,비율,여유,조건,값,>또는<,기준` | 요청이 끝날 때 대상 자리마다, 요청 동작에 가장 가까웠던 정도. 비율 = 요청 동안 그 동작 장면 비율의 최댓값(0.3 이상이면 켜짐). 여유 = 가장 덜 모자란 장면에서 가장 모자란 조건의 여유(+ 맞음, - 모자람). 조건 이름은 `MoveThresholds` 필드 이름 |
| `RREQ` | `자리,방향,창ms` | 노 젓기 지시 시작(S15P31A206-284, 출발 준비 화면). 방향 = `Forward` 또는 `Backward`(대소문자 그대로), 창 = 지시 최대 시간. 자리 1~4마다 한 줄씩 |
| `RREQEND` | `자리,방향,끝` | 지시 끝. 끝 = `done`(그 자리가 횟수를 채움) · `timeout`(창이 다 됨) · `skip`(보이는 자리가 모두 채워 먼저 넘어감 · 스킵 버튼 / Space · 지시 중 출발) · `cancel`(화면 나감 · 입력 바꿈). 모든 `RREQ`에 하나씩 짝이 맞는다 |

- **남기는 관절**: 판정에 쓰는 것만. 2D 15개 = 코 · 두 눈(탈출 X와 눈 가리기를 가른다) · 어깨 · 팔꿈치 · 손목 · 검지 · 골반 · 무릎. 3D 10개 = 어깨 · 팔꿈치 · 손목 · 골반 · 무릎. 입 · 귀 · 눈꼬리 · 새끼손가락 · 엄지 · 발은 남기지 않는다.
- **장면 순서**: `P` · `J` → 그 장면 판정에서 생긴 `GES` · `ROW` · `TEAMX` 등 → `F`. 재생 벤치는 이 순서대로 판정기를 다시 돌린다.
- **크기**: 4명 3분 경기 원본 약 4.6MB, gzip 약 1.6MB(관절이 없을 때 약 0.13MB). gzip이 5MiB를 넘으면(약 9분 넘는 경기) Unity가 `J` 줄만 빼고 다시 압축해 올린다. 그래도 넘으면 요약만 보낸다.
- **쓰는 곳**: [카메라 인식률 리포트](../development/camera-recognition-report.md)(근접 점수), Unity `noddsay > Motion > Replay Camera Logs`(재생 벤치 — 관절을 판정기에 다시 넣어 일치율 · 근접 점수 · 후보 기준 비교).
- 이 줄이 없는 예전 로그(S15P31A206-258 전 버전)는 재생 벤치가 건너뛴다.

### 인식 문제 장면 줄 ITEM · PROT · PNEAR(2026-11-18)

카메라 로그 재생기(경기마다 인식 문제 장면을 뼈대로 다시 보기)가 '왜 안 됐나'를 로그만으로 가르려고 더했다. 서버는 그대로 받는다(schema 1).

| 줄 | 칸 | 뜻 |
| --- | --- | --- |
| `ITEM` | `팀,종류,아이템,보유` | 팀 아이템 보유가 바뀔 때만(경기 중). 팀 = `1` · `2`(`TEAM` 줄과 같음). 종류 = `start`(출발 때 보유) · `roll`(룰렛 시작 — 도는 동안 게임은 독수리를 무시) · `got`(룰렛 끝, 새 아이템) · `used`(가장 오래된 것을 씀) · `set`(그 밖의 변화). 아이템 = `Wings` · `Siren` · `LightningArrow`(`start` · `roll` · `set`은 `-`). 보유 = 오래된 것부터 `|`로, 없으면 `-`. 카메라 모듈이 경기 무대(`RaceStageRoot`)의 두 팀 `ItemInventory`를 읽어 적는다(게임 코드는 그대로) |
| `PROT` | `자리,start,까닭` | 숙이기 보호(관절 입력 위 37.5%를 가림) 시작. 까닭 = `turn`(숙이기 전환이 이어져 보임) · `reject`(숙이기 전환 뒤 거절) · `recheck`(거절 즉시 가림 재확인으로 숙인 주인을 찾음) |
| `PROT` | `자리,끝난 방식,ms,해제 검사 수,못 푼 까닭` | 보호 끝. 방식 = `release`(가리지 않은 입력이 똑바로 선 주인 — 정상) · `timeout`(6초 지남) · `stand`(서서 통과) · `refind`(사람을 새로 찾음) · `fails`(연속 15장면 실패). ms = 보호한 시간. 못 푼 까닭 = 해제 검사에서 처음 걸린 조건별 횟수(많은 순, `owner=5\|unstable=2`): 주인 검사 실패 까닭 그대로(`presence` · `share` · `owner` · `hold`) · `unstable`(똑바로 안 섬) · `color`(옷 색 어긋남) · `far`(서 있던 자리에서 멂) |
| `PNEAR` | `요청,동작,비율,자리,몫,자리,몫` | 두 사람 동작(울라울라 · 패트와매트 · 퓨전 · 짜란) 요청이 끝날 때 동작마다. 비율 = 요청 동안 팀 판정 비율의 최댓값(패트와매트 · 퓨전 · 짜란은 0.3, 울라울라는 두 사람 중 낮은 쪽 0.8이면 켜짐). 몫 = 그 사람이 잡힌 장면 중 자기 몫(퓨전 = 높고 낮은 손, 짜란 = 높고 낮은 손 또는 포즈, 패트와매트 = 안쪽 손 가슴 · 바깥 손 아래 · 멈춤, 울라울라 = 한쪽 울라울라)이 맞은 비율, 한 번도 안 잡혔으면 빈칸. 자리는 작은 번호부터 |
| `PERF` | `단계,이전 단계,전원,까닭` | 자동 성능 조절(2026-11-23, PC만). 출발 때 한 줄(이전 단계 = `start`, 까닭 빈칸)과 단계가 바뀔 때마다. **3.2.1부터 조절을 꺼 둬서 출발 때 `0,start,전원,` 한 줄만 남는다**(3.2.0에서 30 fps에 묶여 인식이 나빠짐, `docs/development/camera-motion-module.md`). 단계 0~2: 0 = 화면 60 fps 상한, 1 = 45 fps · 웃음 점수 2배 드물게, 2 = 30 fps · 웃음 점수 3배 드물게 · 후처리 끔. 전원 = `battery`(충전기 없이 배터리) · `ac` · `unknown`(데스크톱 등). 까닭 = `느림 · 인식 N장/초 · 건너뜀 a/b · 지연 Nms` 또는 `회복 · …` |

예: `51.200,PROT,4,timeout,6012,9,owner=6|color=3` = 4P 보호가 해제 검사 9번을 못 넘기고 6초 만에 시간 끝으로 풀렸다(주인 검사 실패 6번, 옷 색 3번). `88.400,PNEAR,31,Fusion,0.00,3,0.05,4,0.92` = 2팀 퓨전 요청에서 4P는 자기 몫을 했고 3P가 거의 안 했다.

### 사람 찾기 줄 DET(S15P31A206-266)

자리 칸에서 사람을 새로 찾을 때마다(처음 · 놓친 뒤 · 뒷사람으로 걸러 1초마다 다시 찾을 때) 한 줄을 남긴다. 뒷사람 때문에 인식이 끊기는지 로그로 보려고 더했다.

| 칸 | 뜻 |
| --- | --- |
| `slot` | 자리 1~4 |
| `people` · `inShare` | 점수가 충분한 서로 다른 사람 수 · 그중 이 칸 몫 안에 있는 사람 수 |
| `size` · `score` | 고른 사람의 크기(원본 영상 높이 비율, 가까울수록 큼) · 점수 |
| `topSize` · `topScore` | 점수가 가장 높은 사람(예전 방식이 골랐을 사람)의 크기 · 점수 |
| `switched` | 1이면 예전 방식과 다른 사람(더 가까운 사람)을 골랐다 |

예: `12.345,DET,2,2,2,0.214,0.71,0.081,0.95,1` = 2P 칸에 두 사람이 있었고, 더 또렷한 뒷사람(크기 0.081) 대신 가까운 플레이어(0.214)를 골랐다.

### 자리 주인 줄 OWN(S15P31A206-268)

자리 주인 고정 추적(한 번 인식한 플레이어를 끝까지 따라가기, [카메라 모듈](../development/camera-motion-module.md))이 판단을 바꿀 때마다 한 줄. 운영 경기에서 뒷사람으로 넘어가기를 몇 번 막았는지 · 교대가 몇 번 있었는지 센다.

| 칸 | 뜻 |
| --- | --- |
| `slot` | 자리 1~4(0 = 모든 자리: `CLEAR` 경기 끝에 주인을 모두 잊음, `SWITCH` 켜기 · 끄기) |
| `kind` | `REG` 등록(O) · `REFRESH` 같은 사람이 다시 O · `ADOPT` 새 주인(교대 대기에서 O) · `IGNORE` 주인이 있는 자리에서 다른 사람의 O · `HOLD` 보류 시작 · `SAME` 보류 끝, 같은 사람 · `REJECT` 다른 사람(판정에 안 넣고 놓음) · `FOUND` 놓친 주인을 다시 찾음 · `OPEN` 주인이 3초 넘게 없어 교대 대기 · `OPENMISS` 교대 대기에서 주인으로 못 돌아온 까닭(1초에 한 번) · `BACK` 주인(owner) · 원래 주인(prev)이 돌아옴 · `RECHECK` 거절 즉시 가림 재확인 결과(위치 · 척도 · 색 칸은 비움) |
| `why` | `O` · `log`(재생), 보류 까닭 `move`(어깨 가운데가 뚝 뜀), 보류 끝 `color` · `place`, 거절 까닭 `color`(옷 색 2장면 연속) · `place` · `box`(얼굴 · 엉덩이가 서 있던 때보다 위 = 더 멀리 선 키 큰 사람), `ADOPT`면 `O` · `stand`(자리에 1초 서 있음), `OPEN`이면 주인을 못 본 시간, `OPENMISS`면 `x` · `scale` · `box` · `color` · `nocolor`, `RECHECK`면 `hit`(가린 결과가 숙인 주인 — 이 장면에 쓰고 보호 시작) · `miss-presence/share/owner/hold/upright/far/check` · `stale-<서 있던 영역 나이 초>-<마지막 갱신을 거른 까닭>`(영역이 없거나 4초 넘음) · `masked`(이미 가리는 중) |
| `x` · `hipy` | 그 사람 어깨 가운데 가로 위치 · 엉덩이 세로 위치(원본 영상 비율, 보류 끝은 보류 동안 중간값) |
| `scaleRatio` | 그 사람 거리 척도 ÷ 주인 기준(1보다 작으면 더 멀리), 못 재면 빈칸 |
| `colorShare` | 몸통 색 분포에서 주인 옷 색과 겹치는 비율(1 같음 ~ 0 전혀 다름, 0.25 미만이면 경보), 못 재면 빈칸 |

예: `48.120,OWN,2,HOLD,color+pose,0.610,0.680,0.90,0.00` → `48.535,OWN,2,REJECT,color,0.610,0.680,0.90,0.00` = 2P가 숙이는 순간 관절이 더 멀리(0.90배) 선 다른 옷 사람에게 뚝 넘어가 보류했다가 거절했다. 같은 순간 `LOST` 까닭은 `hold` · `owner`(판정에서 뺀 장면). 숙이는 동안 영역을 주인에게 붙여 두는 동작(보호 · 가림)은 OWN 줄에 따로 남기지 않고 `LOST` 까닭 `protect`(보호 시간 초과)만 있다.

### 반응 시간 · 근접 점수 확장 칸(S15P31A206-263)

요약에 서버가 그대로 보관하는 확장 칸 두 개를 더한다. 16KiB를 넘게 되면 `near` → `shadow` → `latency` 순서로 뺀다(기본 요약은 그대로).

- `latency`: `[{motion, target, targetId, ms:[정수 ms…]}]`. 성공한 요청마다 요청→첫 인식 ms(경기 전체 최대 400개). 경기를 넘어 중앙값 · p90을 모을 때 쓴다(경기별 `medianMs`를 평균하지 않는다).
- `near`: `[{motion, target, targetId, slot, share, slack, cond, value, above, threshold}]`. **시간 초과한** 요청의 대상 자리마다 `NEAR` 줄과 같은 값(최대 64개). 판정기가 그 자리를 못 봤으면 항목이 없고, 조건을 못 쟀으면 `slack` · `cond` · `value` · `above` · `threshold`가 null이다.
- 예시: 실제 코드가 만든 요약은 `unity/tests/MotionSignal`을 `SUMMARY_DUMP=<경로>`로 돌리면 남는다.

### 그림자 판정(S15P31A206-259)

`Assets/_Project/Resources/camera-shadow.txt`에 후보 기준이 있으면(최대 2개) 경기 동안 실제 판정기 옆에서 후보 기준 판정기와 비교용 '지금 기준' 판정기를 같이 돌린다. 결과는 게임에 보내지 않는다.

- 원본 줄: `SHADOW,번호,SET,이름,기준`(경기 출발 때), `SHADOW,번호,GES,요청,자리,동작` · `SHADOW,번호,TEAMX,팀` · `SHADOW,번호,TEAM,팀,동작`. 번호 0이 '지금 기준'이다.
- 요약 확장 칸 `shadow`(서버가 그대로 보관): 그림자마다 `{name, thresholds, requests[{motion,target,targetId,asked,recognized,timedOut,cancelled,medianMs}], offRequestOnSec{동작:초}, forwardSec[4], teamEscapes, teamEagles}`. 요청 결과는 위 표와 같은 정의다. 다만 실제 판정기가 잡아 게임이 거둔 요청은 그림자에게는 거두지 않는다(그림자가 스스로 잡거나 창이 끝날 때까지 본다). 요약이 16KiB를 넘게 되면 `shadow`를 뺀다.
- 그림자 판정기는 경기 출발 때 새로 켜서 처음 0.4초쯤은 실제 판정기와 다를 수 있다.

## EC2 운영·SSH 조회

Docker API의 `/var/lib/noddsay/camera-logs`를 전용 named volume에 연결한다. 이 볼륨의 실제 저장 장치는 EC2 디스크이며, API 컨테이너를 교체해도 유지된다. 운영 `noddsay-camera-log-data`, 개발 `noddsay-dev-camera-log-data`, 로컬 `noddsay-backend-camera-log-data`를 분리한다. root 디렉터리는 앱 사용자 소유 0700이며 Nginx의 공개 다운로드 경로에 노출하지 않는다.

| 설정 | 기본값 |
| --- | --- |
| `CAMERA_LOG_QUOTA_BYTES` | 10GiB. 연결된 원본과 미완료 업로드 예약의 크기를 합산한다. 계정 삭제 후 고아 파일·서블릿 임시 파일은 별도로 디스크를 사용할 수 있다. |
| `CAMERA_LOG_MIN_FREE_BYTES` | 기본 5GiB. 파일 쓰기 직전 미완료 예약 전체를 차감해 여유 공간을 보수적으로 검사한다. 같은 디스크를 쓰는 외부 프로그램의 사용량까지 예약하지는 못한다. |
| `CAMERA_LOG_REQUESTS_PER_MINUTE` | 계정별 10 |
| `CAMERA_LOG_CONCURRENT_UPLOADS` | API 프로세스별 4(1~32). gzip 검증·파일 쓰기를 동시 처리하는 수. |
| `CAMERA_LOG_QUEUED_UPLOADS` | API 프로세스별 128(0~1024). DB 연결 없이 대기하는 최대 요청 수. |
| `CAMERA_LOG_ADMISSION_WAIT_MS` | 10000ms(1~15000). 대기 초과 시 503. |
| `CAMERA_LOG_DIRECTORY` | Compose 안에서는 고정 경로. 호스트 JVM 기본은 `./var/camera-logs`이며 Git 제외. |

배포 전 `df -h`, `docker system df`로 실제 여유를 확인해 할당량을 조정한다. 새 볼륨에는 이미지의 소유권을 복사한다. 기존 수동 생성 볼륨을 쓰면 앱 사용자의 쓰기 권한도 확인한다. `docker compose down -v`는 DB와 진단 원본을 삭제하므로 재배포에 사용하지 않는다. Nginx API 두 경로의 `client_max_body_size 6m`도 호스트에 반영한다. 413은 Nginx에서 발생하면 공통 JSON 형태가 아닐 수 있다.

아래는 서버 SSH 접속 후 **조회** 예시다. 테스트 스택이면 컨테이너 이름에 `-dev`를 넣는다. 실제 비밀번호는 컨테이너 환경 안에서만 사용한다.

```bash
docker exec -i noddsay-db sh -c 'exec psql -X -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"' <<'SQL'
SELECT created_at, user_id, event_id, client_version, camera_name,
       log_bytes, log_key, raw_expires_at
FROM noddsay.camera_log_summaries ORDER BY created_at DESC LIMIT 30;

-- 슬롯/팀·동작별 성공률: 취소 제외. 사용자 진단이며 정답 대비 정확도가 아니다.
SELECT r->>'motion' AS motion, r->>'target' AS target, r->>'targetId' AS target_id,
       sum((r->>'recognized')::bigint) AS recognized,
       sum((r->>'timedOut')::bigint) AS timed_out,
       sum((r->>'cancelled')::bigint) AS cancelled,
       sum((r->>'recognized')::numeric) /
         NULLIF(sum((r->>'recognized')::numeric + (r->>'timedOut')::numeric),0) AS success_ratio
FROM noddsay.camera_log_summaries s,
     jsonb_array_elements(s.summary->'requests') r
GROUP BY 1,2,3;
SQL
```

동작별 · 버전별 인식률과 시간 초과 원인은 [카메라 인식률 리포트](../development/camera-recognition-report.md) 스크립트가 같은 조회(읽기 전용)로 받아 HTML로 만든다.

원본은 조회한 **서버 생성 log_key**를 사용해 `docker cp noddsay-api:/var/lib/noddsay/camera-logs/<log_key> ./경기.csv.gz`로 복사한 후 SCP로 가져온다. 일반 사용자에게 SSH 키를 공유하지 않는다. 요약은 psql에서 대상 계정/eventId를 지정한 `SELECT jsonb_pretty(summary)`로 확인할 수 있다.

## 만료·삭제·실패 복구

- 최초 서버 수신부터 90일 후 만료, 매일 한국 시간 03:20에 정리한다. 실제 파일 삭제는 다음 정리까지 늦어질 수 있다. 요약과 원본의 해시·크기 영수증은 남기고 `log_key`를 NULL로 바꾼다. 서버가 반납되면 모두 보존 종료한다.
- 요약은 `accounts` 외래키 `ON DELETE CASCADE`. 계정을 실제 삭제하면 요약은 즉시 없어지고, 원본은 다음 정리 때 고아 파일로 제거한다. 고아·임시 파일은 수정 시각 기준 1시간 유예 후 지운다. 즉시 물리 삭제가 필요한 운영 절차는 아래와 같다.
- **계정별 수동 삭제:** 계정을 비활성화하고 기존 인증 세션을 폐기한 뒤, 해당 계정의 진행 중 업로드가 끝난 것을 확인한다. 해당 user_id의 진단 요약/요청 제한/`camera_storage_reservations` 행을 삭제하고, 원본 전용 볼륨의 같은 UUID 디렉터리만 삭제한다. 계정 재활성화는 파일 삭제 후 진행한다. 경로를 직접 조합할 때 UUID인지·전용 볼륨 하위인지 확인한다. 운영 계정 자체를 지우는 신규 탈퇴 API는 이 Story의 범위가 아니다.
- 파일은 서버 생성 `<user UUID>/<event UUID>/<gzip SHA-256>.csv.gz`에 임시 파일 쓰기→sync→원자 이동 후 DB와 연결한다. **용량 예약 → 파일 저장 → DB 연결 확정**으로 나누고, DB advisory lock은 짧은 예약/확정 트랜잭션에만 사용한다. 파일 대기·쓰기·정리에는 DB 연결을 잡아두지 않는다. 파일 작업은 계정+경기에 대응하는 `.locks` 파일 잠금으로 보호하며, 다른 경기는 병렬 처리한다(4096개 잠금 구간의 충돌은 직렬 처리).
- 파일 저장 뒤 DB commit 실패/프로세스 종료가 발생하면 예약과 완전한 파일을 보존한다. 같은 요청의 재시도는 내용을 검증해 재사용하고, 마지막 예약 갱신에서 1시간 지난 미완료 건은 일일 정리 때 파일과 예약을 제거한다. 실행 중 파일 잠금은 정리가 건너뛰므로 느린 업로드를 중간에 삭제하지 않는다. 활성 DB 행이 가리키는 파일이 없으면 업로드 재시도에 503을 반환한다. 만료 정리 도중 DB 오류가 나도 다음 정리는 이미 없는 파일 삭제를 허용해 복구한다.
- 서버 여러 개는 **같은 DB와 파일 잠금이 지원되는 같은 로컬 파일 볼륨**을 공유하고 모두 새 저장 프로토콜을 사용해야 한다. 구버전 API와 혼재 배포하면 안 된다. `.locks` 파일은 대기자가 공유하므로 운영 중 지우지 않는다. 빈 경기 디렉터리는 보존한다.
- 디스크 한도·여유 부족 시 원본 포함 업로드는 503으로 거절하고 새 요약도 불완전한 성공으로 남기지 않는다. 요약만 보내는 요청은 DB가 정상인 동안 수락할 수 있다. 실패가 게임을 멈추면 안 된다.
- 일일 정리 실패는 서버 경고 로그에 남는다. 로그 확인 후 원인을 수정한다. 외부 백업이나 S3 이전은 이번 정책에 포함하지 않는다.

변경 구조, 검증 결과 및 교체/롤백 순서는 [카메라 로그 저장 병목 개선](../development/camera-storage-concurrency.md)을 참고한다.

## 검증 범위

백엔드 검증은 합성 JSON/gzip과 실제 PostgreSQL·HTTP로 수행한다. 실제 4인 카메라 수집값, Windows 출시 빌드의 상시 수집·대기열 동작, EC2 Docker 재배포와 호스트 Nginx 적용은 각각 담당 환경에서 확인해야 한다. 검증 결과와 MR은 Story에 기록한다.

2026-11-05 검증: Windows / Java 21.0.13 / 격리된 PostgreSQL 16.14에서 `mvnw -B -ntp -Pintegration clean verify` 통과(단위 15개·통합 88개, 실패·누락 0). 새 카메라 통합 13개는 HTTP/chunked multipart, unknown JSON 보존, 요약 후 원본 추가, 동시 중복·계정 격리, 손상/과대 gzip, 파일·DB 실패 복구, 두 계정의 동시 디스크 한도, 동시 요청 제한, 만료·계정 삭제 뒤 고아 정리를 검사한다. 기존 V11 데이터의 V22 이관 보존 검사도 통과했다.

OpenAPI 37개 API·106개 예제·기존 거부 입력 17개·카메라 추가 거부 입력 4개·JSON 예시 일치·문서 링크 66개 통과. 로컬/운영/개발 Compose 파싱과 개발 볼륨 분리 확인. Docker 엔진이 실행 중이 아니어서 이미지 빌드·컨테이너 재생성·운영 PostgreSQL 18.6 검증은 수행하지 않았다. 실제 EC2 배포·Nginx 적용·Unity 전송 연결도 아직 수행하지 않았다.

### 튜토리얼 노 젓기 지시 로그 (S15P31A206-284)

> **현재 꺼 둠(2026-11-20 팀 결정).** 2026-11-17에 껐다가 11-18에 다시 켰고, 11-20에 화면에서 빼기로 해서 다시 껐다. 지금은 출발 준비 화면의 "앞으로 3번 · 뒤로 3번" 지시와 이 로그가 나오지 않는다(O 확인 → 화면 분할 → 바로 카운트다운). 코드는 그대로 남아 있으며 `Assets/_Project/Settings/UI/TutorialPresentation.asset`의 `rowingCheckEnabled`를 켜면 아래 설명대로 다시 동작한다.

모션 인식 자동 개선 파이프라인(S15P31A206-288)이 노 젓기 모델을 다시 학습할 정답으로 쓴다. 게임은 지시한 그대로만 적고, 라벨 정리(지시 뒤 버리기 · 움직임 없는 구간 빼기)는 PC 파이프라인이 한다.

- **언제**: 출발 준비(카메라 확인) 화면에서 네 명이 모두 O(원)로 확인하고 출발 카메라 연출로 화면이 좌우로 나뉜 뒤, 카운트다운 **전에** 화면 가운데 카드(튜토리얼과 같은 노 젓기 시범)로 "앞으로 3번 저어 보세요" → "뒤로 3번 저어 보세요"를 지시한다. 이미 켜진 경기 카메라(`CameraMotionSource.BeginRowingCheck` ~ `FinishRowingCheck`)로 기록하며 튜토리얼 화면은 카메라를 쓰지 않는다(시연만). 경기는 출발 전 대기(노 젓기 반영 꺼짐)라 배는 움직이지 않는다. 키보드 입력 · 카메라 없음이면 지시 없이 넘어간다. 경기마다(다시 하기 포함) 준비 화면에 들어올 때 한 번.
- **판정**: 경기와 같은 판정기(`CameraMotionCore`, 판 Start)로 노 젓기 상태를 보고, 경기와 같은 방식(지시 방향으로 바뀌면 한 번, 이어 저으면 0.8초마다 한 번)으로 자리마다 센다.
- **끝 조건 — 시간이 아니라 횟수**(`TutorialPresentation.asset`의 `rowingStrokes` · `rowingWindowSeconds`): 자리마다 3번을 채우면 그 자리만 먼저 `done`. 보이는 자리가 모두 3번을 채우면 화면이 바로 다음 단계(뒤로 → 카운트다운)로 넘어가고, 사람이 없던 자리는 `skip`으로 닫는다. `rowingWindowSeconds`(30초)는 끝까지 인식이 안 될 때 멈추지 않게 하는 안전 상한일 뿐이며 화면에 시간으로 보이지 않는다. 그때 남은 자리는 `timeout`(`RREQ` 창ms = 30000). 가운데 카드의 **스킵 버튼 또는 Space**는 노 젓기 확인 전체를 바로 끝내고 카운트다운으로 간다(열린 자리는 `skip`, 다음 지시는 내지 않음). 화면 나감 · 입력 방식 바꿈은 `cancel`. 시범 캐릭터는 단계마다 딱 3번만 젓고 `3 / 3`에서 멈춘다.
- **줄**: `RREQ` · `RREQEND`(위 줄 표), 그 사이 `P` · `J`(관절) · `F` · `ROW` · `TRK`(판정). `TUTORIAL,begin|end,…`은 개발 확인용이며 재생 벤치는 모르는 줄로 건너뛴다. 첫 칸은 지시 기록을 연 뒤 초(`P` 줄과 같은 시계). O 확인 장면은 이 로그에 들어가지 않는다(확인이 끝난 뒤 연다).
- **서버 업로드**: 경기 로그와 **따로** 같은 `PUT /users/me/camera-logs/{튜토리얼 eventId}`로 보낸다(서버가 계정 · eventId마다 로그 하나만 받아서).
  - `#meta` · 요약의 `eventId` = 튜토리얼마다 새 UUID, `mapId` = `"Tutorial"`, `startedAt` = 지시 기록을 연 시각.
  - `raceEventId` = 이어진 경기의 eventId(`#meta` · 요약 둘 다). 경기를 안 하고 준비를 떠나면 `null`. 경기 ID는 출발 때 정해지므로 지시가 끝나면 기록을 잡아 두었다가 경기 출발(`CameraMotionSource.BeginRace`) 또는 준비를 떠날 때 보낸다. 게임을 그 사이에 끄면 그 튜토리얼 로그는 보내지 않는다.
  - 요약은 요청 0개인 경기 요약과 같은 모양(`seats` 4개, `endReason` = 두 지시를 마쳤으면 `completed`, 중간에 화면을 떠났으면 `aborted`). 서버가 모르는 칸 `raceEventId`는 그대로 보관한다(백엔드 확인 필요).
  - 로그인하지 않았으면 경기 로그처럼 보내지 않는다.
- **로컬 사본**(에디터 · 개발 빌드, 로그인 안 해도): 서버로 보내는 것과 같은 파일을 `Logs/camera/camera-tutorial-날짜-시각.csv`(빌드 `persistentDataPath/camera-logs/`)에 따로 남긴다. 첫 줄 `#meta`(`mapId` `"Tutorial"`), 둘째 줄 헤더, `t` = 지시 기록을 연 뒤 초. 같은 이름 `.json`에 `#meta` · 요약. 지시 기록은 경기 출발 또는 준비 화면을 떠날 때 파일로 쓴다.
  - 개발용 `camera-*.csv`(카메라 모듈이 켜진 동안 한 파일, `t` = 그 파일을 연 뒤 초)에는 `RREQ` · `RREQEND` · `TUTORIAL` 줄을 쓰지 않는다(지시가 두 번 세어지지 않게). 다만 O 확인 · 지시 구간의 `P` · `J` · `F` · `ROW` · `TRK` 줄은 원래처럼 `RACE,begin` 줄 앞에 들어 있다. 서버로 보내는 경기 로그는 출발(`t = 0`)부터만이다.
- **거르기**: 재생 벤치는 `mapId`가 `Tutorial`인 로그를 지시 채점 · 학습 창에만 쓰고 경기 지표에서 뺀다. 대시보드 · 리포트도 이 값으로 거른다.


## 개발자 웹 원본 다운로드 (S15P31A206-296)

`GET /api/v1/web/developer/games/{userId}/{eventId}/camera-log`

- 기존 경기 상세와 동일한 웹 세션 쿠키 및 개발자 권한을 사용한다. 개발자는 다른 계정의 경기도 조회할 수 있다. GET에는 CSRF 토큰이 필요하지 않다.
- 성공: `200 application/gzip`, `Cache-Control: no-store`, `Content-Disposition: attachment; filename="camera-log-{eventId}.csv.gz"`, 정확한 Content-Length.
- 저장된 gzip CSV를 압축 해제/재압축 없이 그대로 반환한다(최대 5 MiB). `Content-Encoding: gzip`을 붙이지 않으므로 브라우저가 자동으로 HTTP 압축을 해제하지 않는다. 웹에서 Blob/ArrayBuffer로 읽고 필요할 때 gzip을 해제한다.
- `401`: 웹 로그인 필요. `403`: 개발자 권한 없음. 인증/권한 확인 후 UUID와 파일을 검사한다.
- `404 CAMERA_LOG_NOT_FOUND`: 해당 userId/eventId의 카메라 요약이 없거나 Tutorial 로그이거나 실제 파일이 누락됨.
- `410 CAMERA_LOG_EXPIRED`: raw_expires_at이 현재 서버 시각 이하이거나 log_key가 null/빈 문자열. 요약만 업로드된 경우도 포함한다.
- `503`: 저장소 읽기 불가/잘못된 경로/크기 초과/처리 대기 초과. 원본 파일과 요약은 읽기로 변경하지 않는다.
- 기존 저장·정리와 같은 이벤트 잠금 아래에서 읽고, 최대 크기로 메모리 사용을 제한한다. 파일 I/O 중 DB 트랜잭션을 유지하지 않는다.

경기 상세 응답(`GET /api/v1/web/developer/games/{userId}/{eventId}`)에 다음 필드를 추가한다. 목록 응답은 변경하지 않는다.

```json
{"cameraLogAvailable": true, "rawExpiresAt": "2027-02-16T05:00:00Z"}
```

`cameraLogAvailable`은 **DB 메타데이터 기준 버튼 표시 힌트**다. 유효한 보관 기한과 비어 있지 않은 log_key가 있으면 true다. 요약이 없으면 false/null, 요약만 있거나 만료되면 false/기존 만료 시각이다. 상세 조회 후 파일 누락·만료가 발생할 수 있으므로 웹은 다운로드의 404/410도 처리해야 한다. 내부 저장 경로는 응답에 노출하지 않는다.

이 API는 이미 수집된 좌표 로그를 전달한다. 뼈대 재생 화면·CSV 파서와 좌표가 없던 과거 로그의 재구성은 포함하지 않는다.
