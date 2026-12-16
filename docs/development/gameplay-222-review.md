# 게임 로그·콘텐츠 등록 검증 — 2026-11-06

관련 Story: S15P31A206-125, S15P31A206-221, S15P31A206-222.

시작 전에 별도 worktree에서 develop을 pull해 `89e94f48`까지 갱신했다. 마무리 중 추가된
로그인 트랜잭션 변경 `94d3732f`도 세 브랜치에 병합하고 회귀 검증했다.
기존 작업 폴더의 변경 사항은 건드리지 않았다. 의존 순서는 125 → 221 → 222이며 병합 대상은 develop이다.

## 환경과 범위

- Unity 6000.6.7f1의 실제 Bootstrap/Frontend/Stage01_River/Stage02_Desert Play 모드.
- 입력은 실제 FakeMotionSource/입력 라우터를 통한 `AUTOMATED_TEST`. 카메라를 사용하는 사람 4인의 플레이 검증은 아니다.
- 최초 아이템 인벤토리와 임시 바위/벽은 테스트 fixture. 이동, 효과, 방어, 충돌, 도착, 유예 시간 판정은 실제 게임 코드를 사용했고 도착 지점으로 순간이동시키지 않았다.
- 실제 로컬 Spring Boot HTTP API `127.0.0.1:18081` → PostgreSQL `127.0.0.1:55439`, DB `noddsay_gameplay_dev`, 계정 `noddsay`.
- V1~V24 적용 후 서버 재시작 시 마이그레이션 재삽입 없음. 인증된 /maps, /items, /motions 및 두 맵 상세 조회 성공.
- 운영 서버/운영 DB 배포는 이 검증에 포함하지 않는다. 서버에 V23/V24를 먼저 반영한 뒤 Unity 클라이언트를 배포한다.

## 실제 플레이 증거

| 맵/상황 | 경기 UUID | 결과 | 아이템 사건 | 충돌 |
| --- | --- | --- | ---: | ---: |
| 강 | cda5c2b1-0e37-4303-a49a-b06f64dfe203 | 2팀 115,770ms 완주, 1팀 DNF | 21 | 24 |
| 강 중단 | 727fd5db-7e44-4ea5-ab17-2c818b8d229a | ABORTED, 양 팀 시간 null | 0 | 0 |
| 사막 | 42af207c-2be0-4d22-be1a-f2997a131928 | 1팀 125,370ms 완주, 2팀 DNF | 13 | 11 |
| 사막 중단 | 478eceb8-a77b-418b-9421-795bc48646b6 | ABORTED, 양 팀 시간 null | 0 | 0 |

아이템 사건은 USE와 COUNTER_SUCCESS/COUNTER_FAILED의 합이다. 강은 사용 15건/방어 성공 6건,
사막은 사용 10건/방어 성공 3건이다. 사막 충돌은 장애물 4회/지형 7회이며,
팀별 집계와 충돌 사건 원본을 각각 대조했다. 완주 후 15초 내 다른 팀이 도착하지 않은 두 경기는 GRACE_TIMEOUT이다.

`scripts/review/verify-gameplay-review.py`로 네 경기의 Unity 기대 JSON, DB 원본(날짜는 같은 시각인지 비교),
CSV 8종을 대조해 PASS했다. 사건 수, 팀별 아이템/충돌 횟수, null 완주 시간, 실제 규칙 스냅샷,
완주 평균의 DNF 제외, 기본 CAMERA 통계에서 자동 테스트 제외, UTF-8 BOM을 확인했다.
최종 사막 실행에는 날짜 문자열의 시간대 자동 변환 방지와 씬 최상위 바위 분류 수정이 포함된다.

로컬 증거는 `Artifacts/Gameplay222/` 아래에 있다.

- `Stage01_River/`, `Stage02_Desert/`: status.txt, 전송 전 expected.json, Play 화면.
- `verified-csv/verification.json`: 네 경기 검증 결과.
- `verified-csv/<경기 UUID>/`: 실제 내보낸 CSV 8종과 export.json.
- `catalog-review.json`: 인증된 콘텐츠 API 응답.
- `backend-final.log`: 최신 develop 통합 후 회귀 검사.

## 회귀 검사

- Backend 기본 단위 테스트 24개 + PostgreSQL 통합 테스트 13개 PASS, 패키징 성공.
- 통합 대상: GameplayLogIntegrationIT(4), LocalMapIntegrationIT(1), ItemMotionIntegrationIT(1), LoginTransactionIntegrationIT(7).
- 동일 경기 동시 재전송 8회 → 1행, 다른 계정의 동일 UUID 분리, 계정 삭제 CASCADE,
  미인증/본문 초과/본문 userId/잘못된 시간·버전·연결 검증 포함.
- Unity API 검사 142개 PASS. 소유자 불일치 시 HTTP 전송 없음, 날짜 문자열/오프셋 보존 검사 포함.
- 콘텐츠 생성물 drift 검사 PASS. OpenAPI 38개 operation/114개 예시/17개 잘못된 입력 검사 PASS.
- 추가 응답 유실 프록시를 사용하는 Play 검증은 자동 승인 검토가 실행을 차단해 미실행이다.
  재전송의 서버 중복 방지는 위 통합 테스트로 확인했다. 실제 일시정지/응답 유실/카메라 4인 시나리오는 별도 검증이 남는다.

사용 방법과 충돌 집계 정의는 [게임 로그·CSV 계약](../api/gameplay-logs.md)을 따른다.
