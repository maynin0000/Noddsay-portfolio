# 문서 안내

게임 실행, 로컬 API 기동, 모션 학습 테스트는 [저장소 README](../README.md)에서 시작한다.

## 기존 체크아웃에서 바뀐 경로

| 찾는 파일 | 이전 경로 | 현재 경로 |
| --- | --- | --- |
| Unity Hub에 추가할 폴더 | 저장소 루트 | `unity/` |
| Spring Boot 서버 | `Backend/` | `backend/` |
| 모션 학습·평가 | `scripts/motion-improve/` | `ai/motion-improve/` |
| 카메라 인식률 리포트 | `scripts/camera-recognition-report.py` | `ai/reports/camera-recognition-report.py` |
| C# 모션 검사 | `tests/MotionSignal/` | `unity/tests/MotionSignal/` |
| Windows 설치 파일 생성 | `scripts/build-installer.ps1` | `unity/installer/build-installer.ps1` |

Unity Editor에서 여는 씬의 경로는 `Assets/`로 시작한다. 같은 씬을 저장소에서 찾을 때는 앞에 `unity/`를 붙인다. 기존 Windows 예약 작업으로 모션 모델을 평가하던 PC는 새 스크립트 경로로 작업을 다시 등록한다. [모션 학습 도구 안내](../ai/motion-improve/README.md)

## 분류와 읽는 순서

| 분류 | 문서 | 확인할 내용 |
| --- | --- | --- |
| 팀 개발 | [Unity 씬 구성·실행 규칙](development/unity-scene-workflow.md) | 맵 기본 Play의 공통 HUD 자동 진입, Bootstrap 전체 흐름, 씬 이름·저장 규격, Sandbox 정리, 새 맵 등록과 필수 검증 |
| 인계 | [로컬 4인 전환 작업 총정리](development/local4-work-summary.md) | 구현 8개 Story·병합 이력·API·DB·Unity·검증·남은 담당 작업 |
| API | [현재 로컬 4인 API 계약](api/local4-api-contract.md) · [OpenAPI](api/openapi.yaml) | 계정·콘텐츠·업적·해금 API와 요청·응답 스키마 |
| API | [카메라 ↔ 게임 모션 신호 규격(검토용 제안)](api/motion-signal-contract.md) | Unity 안 카메라 모듈 ↔ 게임 코드의 C# 이벤트·함수, 모션 코드, 게임 요청 방식, 측정한 속도·감지 시간, 협의할 항목 |
| 임시 인계 | [실제 비전 모듈 연결·카메라 검증](development/TEMP-vision-integration-checklist.md) | 비전 담당자 연결·A/B 실카메라 검증. 구현·검증 완료 후 담당자가 문서와 링크 삭제 |
| 개발 | [비전 입력 수신 기반·인계](development/motion-input-handoff.md) | IMotionSource v0.1, 가짜 입력·화이트박스 코스, 실제 비전 컴포넌트 연결과 남은 검증 |
| 개발 | [카메라 인식 모듈 CameraMotionSource](development/camera-motion-module.md) | 웹캠 4인 인식·노 젓기·모션 판정 C# 모듈 구성, 카메라 ↔ 키보드 전환 메뉴, 내는 신호, 검증 결과, 한계, 모델 라이선스 |
| 개발 | [Unity 로컬 4인 API 연결](development/unity-local4-api.md) | 공통 계정 세션·Google 연결·로컬 콘텐츠 연동 |
| 개발 | [비전 입력 기반 보트 조작 연동](development/vision-boat-control.md) | 카메라 모듈 신호 수신, 1P~4P·팀·노 배정, 보트 연결, 팀별 카메라·입력 확인 화면, 씬 설정 메뉴, 가짜 카메라, 4인 테스트 절차 |
| 개발 | [로컬 4인 API 전환 착수 계획](development/local4-api-migration-plan.md) | 2026-10-30 변경된 사용자 흐름, 계정 인증 전환, Jira별 브랜치·의존성·검증 범위. 구현 완료 명세와 구분 |
| 기획 | [이전 온라인 MVP 범위](planning/mvp-scope.md) | 다운로드형 앱·로그인·방·맵 선택 흐름, 기존 Web 설계와의 차이 및 담당 경계 |
| API | [이전 온라인 API 계약](api/mvp-api-contract.md) | 인증·방·판·결과·랭킹 요청/응답, 로컬 모션 이벤트, 검토할 정책 |
| 기획 | [게임 설계 v1](planning/game-design-v1.md) | 콘셉트, 공통 규칙, 노트북 1대의 2인 흐름, 후속 휴대폰·모드 범위, 미정 항목 |
| 기획 | [클라이언트 구현 범위](planning/client-scope.md) | 1차 노트북 게임·카메라·HUD·서버 연동과 후속 폰 웹의 구현 항목 |
| 개발 | [Unity 개발 안내](development/unity-guide.md) | 환경 설치, 프로젝트 열기, 폴더 사용법, 설정 데이터, 실행·빌드 |
| 개발 | [Unity API 연동 안내](development/unity-api-guide.md) | 공통 HTTP 클라이언트, 인증 세션과 안전한 로그인 유지, 연동 검증 |
| 개발 | [API 구현·MR 인계표](development/api-integration-handoff.md) | Jira별 누적 브랜치, 병합 방법, 실행 준비와 검증 범위 |
| 개발 | [메인 백엔드 실행 안내](development/backend-guide.md) | Java 21·Spring Boot·PostgreSQL, 포트, 로컬 실행·상태 확인·검증 범위 |
| 개발 | [운영 서버 안내](development/server-guide.md) | HTTPS 도메인, 포트·공개 범위, Compose·Nginx 설정 위치, 배포·상태 확인 |
| 개발 | [인증 API 연동 안내](development/auth-guide.md) | 회원가입·로그인·갱신·로그아웃·내 정보, PostgreSQL 세션, 개발 기본값·Unity 호출 순서 |
| 개발 | [Google 로그인 안내](development/google-login-guide.md) | Google Cloud 설정, Windows 브라우저 로그인, 최초 계정 등록·기존 계정 연결, 검증 범위 |
| 개발 | [noddsay 명칭·DB 전환](development/noddsay-migration.md) | 확정 이름, 기존 DB·계정·Docker 볼륨·Flyway 이력 보존 |
| 협업 | [Git 협업 컨벤션](convention/git-convention.md) | 브랜치·커밋·MR·출시 절차, 부록의 브랜치 이름 전환 안내 |
| 협업 | [Jira 협업 컨벤션](convention/jira-convention.md) | Epic·Story, 담당자·SP, 검토와 완료 조건 |

새 팀원은 Unity 개발 안내로 실행 환경을 준비하고 [씬 구성·실행 규칙](development/unity-scene-workflow.md)으로 팀 공통 작업 방식을 확인한다. 서버 연동은 로컬 4인 전환 작업 총정리와 현재 API 계약을 읽는다. 이전 온라인 MVP·Web·비로그인 문서는 현재 기획과 달라진 부분을 구분하여 읽는다.

카메라 진단 수집·지표·SSH 조회·보관 정책은 [카메라 진단 계약](api/camera-logs.md)을 따른다. 운영 경기의 동작별 인식률은 [카메라 인식률 리포트](development/camera-recognition-report.md)로 본다.

## 문서 관리 원칙

- `convention/`: 현재 팀이 따를 협업 규칙을 둔다.
- `planning/`: 게임 요구사항과 구현 범위를 둔다. 플랫폼·인증·사용자 흐름·서버 범위는 `mvp-scope.md`, 나머지 게임 규칙은 게임 설계 문서를 참고한다.
- `api/`: API·이벤트의 명세와 OpenAPI를 함께 갱신한다. 검토용 제안과 구현 완료를 구분한다.
- `development/`: 설치·실행·구조·빌드 등 개발 지침을 둔다.
- 이전 내용은 Git 이력으로 확인하고, 계속 참고할 전환 절차는 관련 문서의 부록에 둔다.
- 파일명은 영문 소문자와 하이픈을 사용한다. Jira 번호·담당자는 본문이나 Jira에 기록한다.
- 계속 갱신하는 안내 문서는 버전 접미사 없이 관리한다. `game-design-v1.md`는 명시적으로 구분한 v1 설계 초안이며, 설계 세대를 별도로 남길 때만 v2 등의 문서를 추가한다.
- 기획 확정과 구현 완료를 구분한다. 구현 완료는 검증 및 Jira 완료 조건을 기준으로 표시한다.
- 문서를 이동하거나 이름을 바꾸면 루트 README와 관련 문서의 링크도 함께 수정한다.
