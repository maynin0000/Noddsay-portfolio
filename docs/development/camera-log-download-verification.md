# 경기 카메라 원본 다운로드 API 검증

- Story: S15P31A206-296
- 기준: develop 1b314696 (2026-11-18 pull --ff-only 후 분기)
- 브랜치: feature/S15P31A206-296-be-camera-log-download

## 변경 내용

개발자 웹 경기 상세에서 저장된 카메라 gzip CSV를 직접 받는 GET API를 제공한다. 기존 웹 세션/개발자 권한을 재사용하고, application/gzip 및 Cache-Control: no-store로 원본 바이트를 반환한다. 요약 또는 파일 없음은 404, 만료/비어 있는 log_key는 410이다. 상세에 cameraLogAvailable과 rawExpiresAt을 추가한다.

파일 읽기는 DB 트랜잭션 밖에서 수행하며 기존 저장 허가 및 이벤트 파일 잠금을 사용한다. 보관 기한을 잠금 전/획득 후/읽은 후 확인하고 5 MiB보다 큰 파일은 503으로 거절한다. 기존 파일/DB 요약은 다운로드로 변경하지 않는다. 스키마 마이그레이션은 없다.

## 검증 환경과 결과

2026-11-18 Windows, Java 21, 격리 로컬 PostgreSQL 16.14의 camera_download_296_test DB(127.0.0.1:55488), 테스트 HTTP 서버는 127.0.0.1 임의 포트.

```powershell
# DB_URL/DB_USERNAME/DB_PASSWORD는 위 로컬 테스트 DB로 지정
cd backend
./mvnw.cmd -B -ntp -Pintegration '-Dit.test=CameraLogIntegrationIT,LiveGameplayIntegrationIT' verify
```

- 단위 테스트 33개, 관련 통합 테스트 39개(새 다운로드 테스트 7개 포함), 실패/오류/건너뜀 0.
- 실제 HTTP: 다른 계정의 경기 원본 gzip 바이트 일치, Content-Type/Length/Disposition, no-store, Content-Encoding 없음.
- 비로그인 401, 일반 계정/권한 회수 403, 잘못된 UUID 400; 권한 검사 우선.
- 요약 없음/파일 누락/다른 소유자 조합/Tutorial 404; 요약만 존재/빈 키/만료 410.
- 보관 기한과 현재 시각이 정확히 같으면 만료. 상세 필드의 유무/만료 상태 확인.
- 잘못된 저장 경로/다른 계정의 키/크기 초과 503, 최대 5 MiB 읽기 경계.
- 읽기 중 만료 처리와 cleanup 경합: 활성 읽기 파일은 삭제하지 않고, 읽은 후 만료는 410 처리, 잠금 해제 뒤 정리하며 요약 보존.
- 기존 100개 동시 저장·중복·복구 테스트와 실시간 경기/CSV 회귀 테스트 포함.
- validate-api-contract.py: 54 operations, 135 examples, 17 rejected inputs, 78 local links 통과.

## 웹 연동 시 확인

- API 계약: [camera-logs.md](../api/camera-logs.md), [OpenAPI](../api/openapi.yaml).
- 기존 웹 세션 쿠키로 GET 요청한다. CSRF 토큰은 필요 없다.
- JSON이 아닌 Blob/ArrayBuffer로 받고 웹에서 gzip을 해제해 재생 데이터를 읽는다.
- cameraLogAvailable은 DB 기준 힌트이므로 다운로드 시 404/410도 처리한다. 상세 조회 이후 만료/파일 누락이 가능하다.
- rawExpiresAt은 요약만 있는 경우에도 시각을 제공하고, 카메라 요약 자체가 없으면 null이다.
- 기존 CSV 내보내기와 목록 응답은 유지한다.
- 운영 서버 접속/배포/데이터 변경 및 실제 웹 뼈대 재생은 수행하지 않았다. 이 MR은 다운로드 API만 제공하며 MR 병합은 사용자가 진행한다.
