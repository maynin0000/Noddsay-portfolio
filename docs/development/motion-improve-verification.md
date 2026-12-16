# 모션 개선 후보·튜토리얼 로그 검증 (2026-11-16)

## 기준과 범위

- API: 최신 develop `f5af8aa8`에서 `feature/S15P31A206-288-be-motion-improve` 생성, `pull --ff-only origin develop` 확인.
- 웹: 최신 develop `cf01de2`에서 `feature/S15P31A206-288-web-motion-improve` 생성, 동일 pull 확인.
- 기존 S15P31A206-288을 참조하며 새 Jira 이슈는 생성하지 않았다.
- PostgreSQL: 127.0.0.1:55488의 독립 `motion288_test`, `motion288_review`. 운영 서버·운영 DB·실제 GitLab MR은 호출하지 않았다.

## 자동 검증

| 항목 | 결과 |
| --- | --- |
| 백엔드 단위 테스트 | 27개 통과 |
| 백엔드 통합 테스트 | 175개 통과. 전체 실행 후 마이그레이션 테스트 2개의 고정 대상 버전을 명시하고 관련 3개 재실행 통과 |
| OpenAPI 계약 | 53 operations, 131 examples, 기존 부정 입력 17개, 튜토리얼 4조합과 후보 계약 추가 검사, 로컬 문서 링크 77개 통과 |
| 카메라 리포트 | 튜토리얼 데이터는 입력 목록에 보존되고, 경기 수·시간·목록에서 제외. 튜토리얼만 있으면 0경기 리포트 |
| 웹 | `npm run build`, `npm run lint` 통과 |

후보 API 통합 테스트 10개는 일반 계정 403·비로그인/기계 토큰 401, 권한 회수, CSRF, no-store, 64 KiB(고정 길이·chunked), 모델 후보 보존, 동시 생성 중복 방지, 동시 수정, 오래된 revision 승인 방지, 승인·거절 경합, 거절 불변, MR 예약·거절 경합, 예약 복구, MR 링크 재시도·변경 차단을 포함한다. 미설정 기계 토큰 503은 필터 단위 테스트로 확인했다.

## 원본 보존·마이그레이션

- 실제 로컬 HTTP multipart로 Tutorial/local, requests=[], raceEventId null/UUID × completed/aborted의 4조합 업로드가 201이었다.
- 저장된 JSONB의 raceEventId와 gzip 원본 바이트가 제출한 값과 같았다. 동일 재전송은 200, null→UUID 변경은 409였다.
- 경기 1개+튜토리얼 4개가 DB에 보존되면서 대시보드는 경기 1개만 반환하고 CSV에 Tutorial이 포함되지 않았다. 잘못 연결된 Tutorial 카메라 요약도 경기 상세·집계에서 제외됐다.
- V27 DB에 기존 경기 body·카메라 summary·해시·파일 경로·크기 영수증을 넣고 V29 업그레이드 후 값이 동일함을 검증했다.
- 별도 임시 DB에서는 MR !196 브랜치의 V28 SQL 원문을 추가 migration location으로 사용해 **V27→V28→V29**도 같은 보존 검증을 통과했다. V28을 이 브랜치에 복사하거나 기존 MR을 병합하지 않았다.
- 기존 Local4/V27 마이그레이션 테스트는 각각 검증 대상인 V22/V27까지만 명시적으로 실행하도록 정리했다. 최신 V29 업그레이드는 새 `MotionImproveMigrationIntegrationIT`가 검증한다.

## 브라우저 + DB 검증

실제 Chromium 브라우저와 로컬 API를 연결하고 가상 후보를 사용했다.

1. 로그인 전 개발자 페이지 접근 제한, 로그인 후 원래 후보 페이지 복귀.
2. 노 젓기 모델 후보 승인 → DB approved, 결정자·시각 표시.
3. 거절 사유가 비어 있으면 확인 버튼 비활성. 사유 입력 후 거절 → DB rejected 및 사유 표시.
4. 승인 확인 화면을 연 상태에서 PC API로 후보 수치를 갱신 → 오래된 승인은 409 안내, DB는 pending 유지. 최신 내용 재검토 후 승인 성공.
5. 승인된 모델 후보의 PC 예약·MR 링크 기록·동일 재전송 → mr_created 표시와 링크 확인. **실제 MR 생성 대신 로컬 DB에 가상 링크(번호 2147483647)를 기록했다.**
6. 1280px 데스크톱과 390px 모바일에서 문서 가로 넘침 없음. 모바일 비교표는 표 컨테이너 안에서 스크롤. 브라우저 오류 로그 없음.

스크린샷은 로컬 `Artifacts/Motion288/approved-desktop.jpg`, `approved-mobile.jpg`에 보관하며 Git에는 포함하지 않는다. 검증 계정·원본 데이터·런타임 PID도 Artifacts에만 보관한다. 실행 JAR은 빌드 폴더와 분리해 실행 중 테스트 빌드가 파일을 덮어쓰지 않게 했다.

## 남은 담당 연동

- PC 담당은 [확정 서버 계약](motion-improve-api.md)의 revision·mr-claim·재전송 절차를 야간 작업에 연결해야 한다. 실제 학습 및 실제 GitLab MR 생성은 이번 검증 범위가 아니다.
- 병합·배포 시 V28 선행 → V29/API → 웹 → PC 설정 순서. 이번 작업에서는 운영 배포·머지를 실행하지 않았다.
