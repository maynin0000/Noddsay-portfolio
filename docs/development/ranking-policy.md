# 공개 랭킹 보정·제외 규칙

Story: [S15P31A206-279](https://ssafy.atlassian.net/browse/S15P31A206-279). 선행 API: Story 267.

같은 계정으로 개발팀과 참가자가 플레이했으므로 계정을 차단하지 않고 경기의 각 팀을 독립적으로 판정한다. 변경 범위는 `GET /api/v1/rankings`의 조회 집계다. 원본 `gameplay_logs`의 JSON·해시·접수 시각, 개발자 대시보드와 CSV는 보존한다.

## 확인한 원본과 표시명

2026-11-13 10:29 KST 공용 DB를 READ ONLY 트랜잭션으로 조회했다. 아래 세 팀 모두 활성 계정, CAMERA 완주, 현재 맵/룰 버전 1.0.0에 해당한다. 경기 ID의 앞 8자리는 조회에만 사용했으며 실제 보정 키에는 전체 UUID를 넣는다.

| user_id | event_id | teamId | mapId | 원본 팀명 | 공개 표시명 | finishTimeMs |
| --- | --- | --- | --- | --- | --- | --- |
| e94cb426-bba1-4637-a0af-fd809333c442 | 67fadedd-f0f8-4b72-b40f-4f390c444529 | 2 | tropical-river | 미수집 | BLG | 138050 |
| e94cb426-bba1-4637-a0af-fd809333c442 | 74a9e03e-6c43-4378-9dce-f92b1c420eae | 1 | tropical-river | 미수집 | 황덕 | 144709 |
| 5f901ddb-911d-4404-9805-e468e91bf7dc | e5786024-c9e8-42a2-9bdc-90fcce477e23 | 2 | desert-oasis | 아무거나 | 아무거나 | 135362 |

V27은 `ranking_team_name_overrides`를 만들고 BLG·황덕 두 행만 등록한다. 아무거나는 이미 이름이 있으므로 보정 행이 필요 없다. PK는 `(user_id, event_id, team_id)`이고 조회 시 확인된 맵과 완주 시간도 일치해야 한다. 원본이 없는 신규/로컬 DB에서도 적용되고 원본이 나중에 들어와도 사용할 수 있도록 원본 로그/계정 FK는 두지 않는다. 보정값은 해당 원본이 실제 존재하고 기존 랭킹 대상 조건을 통과해야만 사용된다. `reason`에 Story를, `created_at`에 보정 등록 시각을 보관한다.

## 집계 순서

1. 기존 조건: 활성 계정, 요청 맵의 활성 mapVersion/rulesVersion, CAMERA, 팀별 완주 및 숫자 완주 시간.
2. 정확한 보정 키와 맵·완주 시간이 일치하면 표시명을 보정한다. 그 외에는 원본 팀명을 사용하고 이름 없는 팀은 제외한다.
3. 보정 후 이름이 **정확히 `개발자`**인 팀을 접수 시각과 무관하게 제외한다. 부분 일치나 계정 단위 제외는 하지 않는다.
4. 아래 과거 기록 조건에 해당하는 팀만 제외한다.
5. 살아남은 기록에서 `(user_id, 보정 후 teamName)`별 최고 기록을 고른다.
6. 기존 순서 `finishTimeMs → received_at → user_id → event_id → team_id`로 순위와 limit을 적용한다. 동점에 공동 순위를 새로 도입하지 않는다.

V32부터 이 순서는 업로드 시점에 SQL 함수 `noddsay.ranking_best_candidates`가 계정·맵 단위로 적용하고, 결과를 `ranking_best_records`에 저장한다. 조회는 활성 계정 조건만 붙여 저장된 순서대로 읽는다. 자세한 구조는 [랭킹 요약 테이블과 Kafka 갱신](ranking-read-model.md)에 있다.

과거 기록 제외 조건:

```text
received_at <= 2026-11-13T00:59:57Z
AND (
  (mapId = tropical-river AND finishTimeMs < 138050)
  OR (mapId = desert-oasis AND finishTimeMs < 135362)
)
```

- 기준 시각은 KST 2026-11-13 **09:59:57.000000**이다. PostgreSQL timestamptz로 비교하고 클라이언트 startedAt/endedAt은 사용하지 않는다.
- 정확히 기준 시간과 같은 완주 기록은 남는다. 기준 시각 1마이크로초 이후 접수된 신기록도 남는다.
- 다른 맵에는 이 완주 시간 기준을 적용하지 않는다.
- e5786024…의 1팀 `우리팀나와`(126342ms)는 제외되지만 2팀 `아무거나`(135362ms)는 유지된다.
- 기준 시각 이전의 빠른 기록은 참가자 이름이어도 이 요청의 시간 규칙에 따라 제외된다. 원본 삭제나 부정행위 판정이 아니다.

## 검증

전용 로컬 PostgreSQL 16.14 DB `noddsay_ranking279_test`, JDK 21에서 검증한다. 실제 운영 DB에는 조회 외 작업을 수행하지 않는다.

2026-11-13 검증 완료: 단위 테스트 **26개**, 통합 테스트 **33개**(정책 24, V26→V27 이관 1, 기존 랭킹/호출 제한 3, 로그 저장 5), 실패·오류·건너뜀 모두 0. OpenAPI 3.0.3 계약 검사도 통과했다(47 operations, 121 examples, 17 rejected inputs, 75 local links). 새 Unity 플레이나 운영 배포 검증을 의미하지 않는다.

```powershell
./mvnw.cmd -q -Pintegration '-Dit.test=RankingIntegrationIT,RankingRateLimitIntegrationIT,RankingPolicyIntegrationIT,RankingPolicyMigrationIntegrationIT,GameplayLogIntegrationIT' verify
python scripts/validate-api-contract.py
```

첫 명령은 `backend/`, 둘째 명령은 저장소 루트에서 실행한다. `DB_URL`, `DB_USERNAME`, `DB_PASSWORD`는 전용 테스트 DB로 설정한다.

- `RankingPolicyIntegrationIT`: 두 맵 × 접수 시각 전/동일/후 × 기록 미만/동일/초과 18개 경계 사례. 정확한 팀 키 격리, 맵·완주 시간 검증, 보정 전후 원본 유지, 개발자 팀만 제외, 필터 후 최고 기록 선택, 동률 및 이후 신기록, 기존 모드·버전·완주·계정 조건을 검증한다.
- `RankingPolicyMigrationIntegrationIT`: V26 DB에 원본을 넣고 V27을 적용해 원본 모든 컬럼 보존, 보정 두 행, 재실행 시 중복 마이그레이션 없음 확인. 대상 경기 하나가 없어도 정상 적용된다.
- 기존 `RankingIntegrationIT`, `RankingRateLimitIntegrationIT`, `GameplayLogIntegrationIT`: 공개 HTTP 계약·정렬·한도 및 로그 저장 계약 회귀 검증.
- 사전 READ ONLY 시뮬레이션에서는 이름 있는 후보 중 강 2건·사막 5건이 과거 시간 조건으로 제외되고 BLG·황덕 2건이 추가됐다. 강 BLG 1위/황덕 2위, 사막 아무거나 1위였다. 이후 신기록에 따라 순위는 바뀔 수 있다.

## 반영 범위

이 Feature는 develop 대상 MR까지만 제공한다. MR 병합·운영 배포는 수행하지 않는다. 이후 이 커밋을 배포하면 Flyway V27이 별도 보정 테이블만 추가하고 API 조회 규칙이 적용된다. DB의 원본 로그를 UPDATE/DELETE하는 수동 작업은 필요 없다. 기존 API 응답 형식은 유지되어 이 변경만을 위한 웹·Unity 재빌드는 필요 없다.

## 2차 성능 개선의 랭킹 조회 실험

앞선 혼합 시험에서 1,000건 중 400건이 동일 IP 분당 600건 한도로 HTTP 429를 받았다. 이번 시험에서는 로컬 랭킹 HTTP 요청을 초당 최대 5건으로 보내 요청 제한의 영향을 제거했다. PostgreSQL 쿼리 자체는 API를 거치지 않고 기존 서비스의 SQL에 `EXPLAIN (ANALYZE, BUFFERS)`를 적용했다. [혼합 시험 결과](test-results/mixed-perf-v2-local.json)

전용 DB `noddsay_ranking_perf`에 합성 플레이 기록을 2만·10만·30만 건까지 적재했다. 활성 맵과 규칙 버전의 CAMERA 기록은 `tropical-river`에 전체의 5%, `desert-oasis`에 45%가 해당하도록 만들었다. 시험 환경은 기존 로컬 기준선과 같은 Windows PC와 PostgreSQL 18.6이다. 캐시를 예열한 뒤 DB 실행 시간 중앙값을, 최대 데이터셋에서는 HTTP 성공 응답의 p95와 상위 10개 항목의 해시를 기록했다.

실험은 V30까지 마이그레이션한 로컬 전용 DB와 해당 DB를 바라보는 API로 재현할 수 있다. `psql` 접속용 `PGUSER`와 비밀번호는 기존 로컬 시험과 동일하게 전달한다. [재현 스크립트](../../scripts/perf/ranking-query-baseline.py)

```powershell
py scripts/perf/ranking-query-baseline.py --db-port 55432 --api-port 18080 --revision (git rev-parse HEAD) --output Artifacts/ranking-query.json
```

### 인덱스 후보와 최종 선택

부분 인덱스는 CAMERA 기록의 맵·맵 버전·규칙 버전을 키로 사용한다. 인덱스만 적용한 30만 건 시험에서는 `tropical-river`의 DB 실행 중앙값이 409.030 ms에서 215.130 ms로 줄었지만, `desert-oasis`는 2,204.620 ms에서 2,544.920 ms로 늘어 채택하지 않았다. [부분 인덱스 단독 실험 JSON](test-results/ranking-query-index-only-perf-v2-local.json)

V31은 부분 인덱스와 네 JSONB 필터의 다변량 최빈값 통계를 함께 생성한다. PostgreSQL이 조건의 결합 빈도를 반영해 계획을 선택하도록 `ANALYZE`를 실행한다. 30만 건을 재사용한 최종 시험의 결과는 다음과 같다. DB 실행은 조건별 5회, HTTP는 조건별 15회를 집계했다. [최종 실험 JSON](test-results/ranking-query-perf-v2-local.json)

| 맵 | DB 중앙값 전 → 후 | HTTP p95 전 → 후 | DB 공유 블록 전 → 후 |
| --- | ---: | ---: | ---: |
| `tropical-river` | 319.804 → 150.724 ms | 371.565 → 279.511 ms | 112,100 → 15,537 |
| `desert-oasis` | 2,148.726 → 1,019.406 ms | 2,360.352 → 1,392.047 ms | 709,900 → 30,641 |

`tropical-river`의 "적용 전" DB 중앙값은 인덱스 단독 실험에서 409.030 ms, 최종 실험에서 319.804 ms로 같은 조건인데도 28% 차이가 났다. 조건별 5회와 전후를 순서대로 잰 방식으로는 이 맵의 개선 폭을 확정하기 어렵다. 아래 [반복 재측정](#반복-횟수를-늘린-재측정)에서 30회로 다시 확인했다.

최종 비교의 HTTP 요청 60건은 모두 200이었고, 각 맵의 상위 10개 항목과 순서가 전후에 일치했다. 인덱스는 30만 건 데이터셋에서 약 1.46 MiB였다. 이 시험은 조회 비용을 측정했으며 인덱스 유지에 따른 업로드 쓰기 비용은 다음 혼합 시험에서 확인한다.

같은 DB에 API 시작 시 Flyway V31을 실제 적용했다. 기존 기록 30만 건, 유효한 인덱스, 생성된 통계, 두 맵의 동일한 상위 10개 응답을 확인했다. 단위 테스트 33개와 랭킹 정책·요청 제한·업로드 관련 통합 테스트 33개를 통과했다.

### V31의 기록 업로드 비용 재시험

같은 JAR을 로컬에서 두 번 실행하고, 빈 전용 DB `noddsay_mixed_v30`과 `noddsay_mixed_v31`을 각각 연결했다. `--spring.flyway.target=30`과 `--spring.flyway.target=31`로 기존 구조와 인덱스·통계가 추가된 구조를 구분했다. 두 인스턴스 모두 API·관리 포트를 별도로 사용했고, 각 비교에서는 한 인스턴스씩 부하를 보냈다.

같은 합성 계정과 요청을 각 DB에 사용했다. 20명의 사전 시험을 측정에서 제외하고, 25초 동안 50명, 500명, 1,000명, 1,000명 순서로 측정했다. 각 단계에서 V30·V31의 실행 순서를 번갈아 바꿨고 동일한 분 단위 제한 창에서 각 인스턴스에 요청을 보냈다. 업로드 성공률, 시작 시점의 기록 수, 랭킹 정책의 예상 응답이 전후에 일치해야 비교에 포함했다.

별도의 PostgreSQL 시험에서는 같은 기록 1,000건을 복사해 삽입하고 매번 롤백했다. `EXPLAIN (ANALYZE, BUFFERS, WAL)`로 삽입 실행 시간과 WAL 양을 5회 측정했다. HTTP 인증과 본문 검증 시간은 이 시험에 포함되지 않는다.

재현할 때는 빈 두 DB를 준비하고 API 포트 `18080/18081`, 관리 포트 `19090/19091`, `perf` 프로필과 각 Flyway 목표 버전으로 API를 실행한다. DB 접속용 `PGUSER`와 비밀번호를 기존 시험과 같이 전달한다.

```powershell
py scripts/perf/mixed-index-comparison.py --db-port 55432 --revision (git rev-parse HEAD) --output Artifacts/mixed-index-comparison.json
```

| 플레이어 수 | 시작 시 기록 수 | 업로드 p95 V30 | 업로드 p95 V31 | V31 − V30 |
| ---: | ---: | ---: | ---: | ---: |
| 50 | 20 | 35.596 ms | 35.853 ms | +0.257 ms |
| 500 | 70 | 28.699 ms | 29.087 ms | +0.388 ms |
| 1,000 (1회차) | 570 | 25.914 ms | 24.884 ms | −1.030 ms |
| 1,000 (2회차) | 1,570 | 23.568 ms | 27.459 ms | +3.891 ms |

V30·V31에서 측정 구간의 업로드가 각각 2,550건 모두 성공했다. 1,000명 구간의 p95 차이는 실행에 따라 방향이 달랐다. 네 비교 모두 랭킹에서 기존 요청 제한 응답 수가 일치했다. [혼합 부하 및 삽입 결과 JSON](test-results/mixed-ranking-index-comparison-local.json)

PostgreSQL에서 1,000건 삽입의 실행 시간 중앙값은 28.382 → 34.526 ms(+21.6%), WAL 생성량 중앙값은 1,224,353 → 1,313,681바이트(+7.3%)였다. V31의 DB 쓰기 비용은 이 시험에서 늘었으며, 같은 규모의 혼합 부하에서 업로드 p95 차이는 −1.030~+3.891 ms였다. 삽입 시험이 끝난 뒤 두 DB의 기록 수가 2,570건으로 일치해 롤백을 확인했다. 이 쓰기 시험의 데이터 규모는 앞선 30만 건 조회 시험과 다르다.

### 반복 횟수를 늘린 재측정

같은 스크립트를 `--samples 30 --http-samples 30`으로 30만 건 데이터에서 다시 실행했다. 환경은 Windows PC가 아니라 Linux 컨테이너(Intel Xeon 2.30GHz 4 vCPU, PostgreSQL 16.15)이므로 위 표의 수치와 직접 비교하지 않는다. [30회 측정 JSON](test-results/ranking-query-index-30x-container.json)

| 맵 | V31 전 중앙값 (사분위 범위) | V31 후 중앙값 (사분위 범위) | HTTP p95 전 → 후 |
| --- | ---: | ---: | ---: |
| `tropical-river` | 116.6 ms (106.1–129.5) | 79.6 ms (73.1–84.1) | 168.7 → 87.1 ms |
| `desert-oasis` | 1,190.9 ms (1,117.1–1,335.3) | 545.3 ms (506.3–567.6) | 1,462.0 → 590.3 ms |

30회에서 두 맵 모두 전후의 사분위 범위가 겹치지 않았다. 이 환경에서 V31은 `tropical-river`를 약 32%, `desert-oasis`를 약 54% 줄였다. 다만 이 스크립트는 "전"을 모두 잰 뒤 "후"를 재므로 시간에 따른 변화가 한쪽에만 들어갈 수 있다. V32 비교 스크립트는 이를 피하려고 두 쿼리를 번갈아 실행한다.

V31을 적용해도 `desert-oasis`는 요청마다 맵 기록 전체를 펼쳐 집계하므로 기록 수에 비례해 느려진다. 이 구조를 바꾼 V32 요약 테이블은 [랭킹 요약 테이블과 Kafka 갱신](ranking-read-model.md)에 정리했다.
