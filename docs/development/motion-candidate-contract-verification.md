# 후보 검토 웹 계약 통합 검증 (2026-11-16)

## 브랜치와 범위

- BE: `feature/S15P31A206-288-be-motion-candidate-contract`, develop `b9eff81b`에서 분기하고 `pull --ff-only origin develop` 확인.
- Web: `feature/S15P31A206-139-web-motion-candidate-api`, develop `cf01de2`에서 분기하고 동일 pull 확인.
- 기존 BE 구현 `4a4592ae`, 팀원 웹 PR #22의 `3bce3ed`를 새 브랜치에 병합해 작업 이력을 보존했다.
- 두 feature에 통합하는 과정의 충돌은 최신 마이그레이션 전체 검증과 랭킹 메뉴 활성 표시를 유지하며 해결했다. develop/master에는 직접 반영하지 않았다.
- 기존 Jira S15P31A206-288과 S15P31A206-139 범위이며 새 이슈를 중복 생성하지 않았다.

## 자동 검증

| 검사 | 결과 |
| --- | --- |
| 관련 BE 단위 테스트 | 5개 통과 (표시 변환·샘플 일치·누락 규칙·PC 인증 설정) |
| 관련 BE 통합 테스트 | 38개 통과: MotionImprove 12, CameraLog 24, MotionImproveMigration 1, Local4Migration 1 |
| OpenAPI | `validate-api-contract.py` 통과: 53 operations, 135 examples, 17 rejected inputs, 78 local links |
| 웹 | build·lint 통과, 공유 응답 샘플 변환·상태/페이지·구 계약 차단 테스트 3개 통과 |

BE는 격리된 `127.0.0.1:55488/motioncontract_test`를 사용했다. 인증/일반 계정 403/CSRF, 두 개발자의 동시 결정, 오래된 revision, 빈 거절 사유, 거절·MR 고정, PC 업로드 보존, 21개 후보 페이지 이동, 원본 payload/hash 불변을 확인했다.
V27→V28→V29 업그레이드 시 기존 경기·카메라 요약·파일 영수증도 보존됐다. 표시용 review 추가에는 별도 DB migration이 필요하지 않다.

```powershell
# 독립 PostgreSQL을 준비하고 로컬 DB_URL/DB_USERNAME/DB_PASSWORD만 지정한다.
cd backend
./mvnw.cmd -q -Pintegration "-Dtest=MotionCandidateReviewTest,MotionPcFilterTest" "-Dit.test=MotionImproveIntegrationIT,MotionImproveMigrationIntegrationIT,Local4MigrationIntegrationIT,CameraLogIntegrationIT" verify
cd ..
python scripts/validate-api-contract.py
```

## 브라우저·실제 HTTP·DB 대조

팀원 웹 화면을 새 API에 연결해 실제 웹 세션과 **로컬 DB의 개발자 권한 계정**으로 검증했다. 운영 사용자 계정이나 실제 개선 후보를 사용한 검증은 아니다.

1. 로그인 전 접근 제한, 로그인 후 `/dev-dashboard?tab=motion-candidates` 복귀.
2. 후보 목록의 비교표·단위·5개 규칙·경기/날짜/요청/자리/조건 표시.
3. 모델 후보 승인. 거절 사유 공백 시 버튼 비활성, 사유 입력 후 피하기 후보 거절 저장.
4. 웹이 revision 1을 표시하는 동안 PC가 악어 후보를 revision 2로 갱신. 예전 승인은 409, 최신 근거 표시 후 사용자가 다시 승인하여 revision 3.
5. 승인된 모델의 PC MR 예약 → 웹 `MR 생성 중`, 링크 기록 → `MR 생성`과 링크 표시. 동일 링크 재전송은 변경 없이 200.
6. 목록과 상태별 필터의 실제 HTTP 응답을 OpenAPI 스키마에 대조하고, 조회 전후 payload/hash가 같은지 DB 대조.
7. 모바일 390px에서 본문 잘림 없음. 긴 표는 내부 스크롤. 브라우저 오류 로그 없음.

최종 가상 후보:

| PC 키 | DB 상태 | revision |
| --- | --- | --- |
| contract-review-CrocDx=0.6 | approved | 3 |
| contract-review-DodgeDx=0.4 | rejected | 2 |
| contract-review-rowing-model | mr_created | 4 |

세 후보의 결정자와 결정 시각을 DB에서 확인했고 거절 사유도 일치했다. MR 번호 **2147483646은 링크 표시·재시도 검증용 가상 값**이다. GitLab에 이 MR을 생성하거나 열어보지 않았다. 실제 PC 학습·자동 MR 생성 프로세스는 이번 웹 연동 검증에 포함하지 않는다.

## 팀원 재현 환경

현재 작업 PC의 로컬 API는 `http://127.0.0.1:18089`, 웹은 `http://localhost:5189/dev-dashboard?tab=motion-candidates`, DB는 `127.0.0.1:55488/motioncontract_review`다. **localhost는 다른 PC에서 이 환경을 가리키지 않는다.** 공용 검증 서버나 운영 배포는 하지 않았다.

이 작업 PC에서는 아래 명령으로 독립 검증 서버와 가상 후보를 준비한다. 이미 실행 중이면 기존 서버를 사용한다. 재시작이 필요한 경우에만 `-RestartApi`를 붙인다.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "C:/Users/SSAFY/Desktop/PJT가보자/자율/.worktrees/motion-contract-game/scripts/review/start-motion-contract-review.ps1"
```

이 스크립트는 작업 PC의 로컬 PostgreSQL·JDK·Python과 `.worktrees/motion-contract-web` 설치를 전제로 한다. 다른 PC에서는 동일 브랜치의 API/웹을 각자 실행하고 로컬 PostgreSQL 및 `API_PROXY_TARGET`, `WEB_ORIGIN`을 맞춘다. DB나 PC 토큰을 운영 값으로 바꾸어 검증 스크립트를 실행하지 않는다.

- 로컬 계정: `Artifacts/MotionContract/review-credentials.json` — Git 제외, 비밀번호를 MR/채팅에 복사하지 않는다.
- 샘플: [PC 요청](../../backend/src/test/resources/motion-candidate-upload.json), [웹 응답](../../backend/src/test/resources/motion-candidate-web-page.json).
- 로컬 증거: `Artifacts/MotionContract/web-response.json`, `db-verification.json`, `desktop-approved.jpg`, `mobile-approved.jpg`.
- 실행 JAR은 Artifacts로 복사해 테스트 빌드와 분리했다. 이전 18088/5188 검증 환경은 유지했다.

## 통합·배포 인계

1. BE 새 feature를 develop으로 검토한다. 기존 288 BE 구현을 포함하므로 이전 브랜치를 별도 중복 반영할 필요가 없다.
2. 웹 새 feature는 PR #22 커밋을 포함한다. PR #22를 먼저 병합해도 공통 커밋은 중복 적용되지 않는다. 이전 288의 별도 웹 화면은 추가하지 않는다.
3. 배포 담당자가 V28→V29/API → 웹 → PC 연동 순서로 반영한다. 현재 develop에는 V28이 이미 포함돼 있다.
4. PC 담당은 기존의 revision·MR 예약·실패 복구 계약을 사용하고, 종류별 5개 규칙과 비교표·실패 상세를 함께 업로드한다.
5. 운영 배포 뒤 실제 계정의 권한/쿠키/Origin 설정과 실제 후보로 별도 확인한다. 이번 작업은 로컬 검증·리뷰 요청까지이며 머지는 담당자가 수행한다.
