# Noddsay

> **포트폴리오 공개용 사본입니다.** SSAFY 자율 프로젝트(6인 팀, 2026.10~11, 8주)의 원본 저장소는 비공개이고, 여기에는 커밋 기록 없이 `perf/backend-performance-v3` 기준 코드만 올렸습니다.
> 본인 담당: API 명세, Spring Boot REST API·DB 설계(계정·Google 로그인·업적·랭킹·경기·카메라 기록), Unity API 클라이언트·저장 큐, Docker·AWS EC2 서버 운영, 백엔드 성능·안정성 개선(동시 로그인, 카메라 파일 저장, 요청 제한).
> 외부 에셋(에셋스토어 모델·텍스처·사운드), 폰트, 이미지·사운드 원본은 라이선스와 용량 때문에 제외해서 Unity 프로젝트는 그대로 열리지 않습니다. 코드와 설정, 문서는 그대로입니다.

**신들도 당일배송을 원한다.** Noddsay는 네 사람이 카메라 한 대 앞에서 몸으로 노를 저어 겨루는 **2 대 2 로컬 레이싱 게임**이다. 한 팀의 두 사람은 같은 배를 움직이고, 화면 왼쪽과 오른쪽에는 같은 코스를 달리는 두 팀의 시점이 나란히 보인다. 먼저 결승선을 통과한 팀이 이긴다. SSAFY 프로젝트 `S15P31A206`으로 개발했다.

![화면 왼쪽에는 1P·2P, 오른쪽에는 3P·4P가 한 배에 타고 출발하는 실제 경기 화면](docs/development/reviews/S15P31A206-286/race.jpg)

[플레이 방식](#플레이-방식) · [폴더 구조](#폴더-구조) · [작업별 시작점](#작업별-시작점) · [처음 실행하기](#처음-실행하기)

## 플레이 방식

1. **경기 준비** — 네 명이 캐릭터를 고르고 맵을 선택한다. 튜토리얼에서 노 젓기를 연습한 뒤 카메라 확인 화면에서 각자의 자리가 인식되는지 확인한다.
2. **두 사람이 한 배 조종** — 카메라가 네 사람의 관절 움직임을 추적하면 게임이 각 자리의 전진·후진 입력을 판정한다. 강에서는 낮은 통나무를 만났을 때 같은 배의 두 사람이 함께 몸을 숙여 통과한다.
3. **결승과 결과** — 두 팀의 진행 상황은 경기 화면에 함께 표시된다. 결승선을 지나면 결과 화면에서 승리 팀을 확인하고 다시 플레이할 수 있다.

맵마다 탈것과 코스가 달라진다. 강(`Stage01_River`)에서는 뗏목으로 정글과 동굴을 지나고, 사막(`Stage02_Desert`)에서는 양탄자로 궁전과 오아시스를 지난다. 크리스마스 맵(`Stage03_Christmas`)은 눈길과 대형 트리 사이를 달리는 썰매 코스다.

## 시스템 구성

| 구성 요소 | 맡은 일 |
| --- | --- |
| 게임 클라이언트 · Unity 6, C# | 웹캠에서 자세를 추적하고 이를 노 젓기·팀 동작으로 판정한다. 보트 물리, 아이템, 승패, 화면 분할도 게임 안에서 처리한다. |
| 백엔드 · Java 21, Spring Boot, PostgreSQL | 웹 로그인과 Windows 게임 실행을 연결하고, 맵·캐릭터 정보, 경기 기록, 랭킹 API를 제공한다. [백엔드 안내](backend/README.md) |
| 모션 분석 · Python | 경기 로그로 어떤 동작을 놓쳤는지 집계하고, 튜토리얼 로그로 노 젓기 모델을 다시 학습한다. 후보 모델을 기존 모델과 비교해 검토할 수 있다. [학습·평가 과정](ai/motion-improve/README.md) |
| 웹 프론트엔드 · React | 웹 로그인, Windows **게임 시작** 버튼, 개발자 대시보드를 제공한다. 웹 소스는 별도 저장소에서 관리한다. [웹 저장소](https://github.com/<team>/noddsaywebpage) |

## 폴더 구조

아래는 Git에 포함된 주요 디렉터리다. 터미널 명령은 저장소 루트를 기준으로 하고, Unity Hub에서 열 폴더는 **`unity/`**다.

```text
Noddsay/
├── backend/                          # Spring Boot 서버와 로컬 개발 환경
│   ├── src/main/java/                # 인증, 게임, 카메라 로그, 모션 평가 API
│   ├── src/main/resources/db/migration/  # Flyway DB 스키마·기본 데이터 변경 이력
│   ├── src/test/                     # 서버 단위 테스트와 PostgreSQL 통합 테스트
│   ├── scripts/                      # 개발자 관리자 계정 설정 SQL
│   └── compose.yaml                  # 로컬 API와 PostgreSQL 실행
├── unity/                            # Windows와 Android가 공유하는 Unity 프로젝트
│   ├── Assets/                       # Unity가 임포트하는 게임 에셋과 플러그인
│   │   ├── _Project/                 # 팀이 개발하는 게임 콘텐츠
│   │   │   ├── Scenes/               # Bootstrap, Frontend, 경기 맵, 개발용 Sandbox
│   │   │   ├── Scripts/              # C# 게임 로직, 모션 인식, UI, 서버 통신
│   │   │   ├── Models/Motion/        # 게임에 탑재하는 자세 추적·노 젓기 모델
│   │   │   ├── Settings/             # 맵 카탈로그, 캐릭터 정의, 입력·게임 규칙
│   │   │   ├── Prefabs/              # 씬에서 재사용하는 보트·캐릭터·UI
│   │   │   ├── Art/                  # 게임에 사용하는 모델·텍스처·애니메이션
│   │   │   ├── Resources/            # 실행 중 읽는 설정, 콘텐츠 목록, Audio/ 음원
│   │   │   └── Editor/               # 씬 편집, 플레이 검증, 플랫폼별 빌드 메뉴
│   │   └── Plugins/Android/          # 하이라이트를 MP4로 저장하는 Java 플러그인
│   ├── Packages/                     # Unity 패키지 의존성과 잠금 파일
│   ├── ProjectSettings/              # Editor 버전, 입력, 렌더링, 빌드 대상 씬
│   ├── SourceArt/                    # 편집용 원본 아트, 시안과 생성 프롬프트
│   ├── tools/                        # 원본 아트를 게임 에셋으로 반영하는 도구
│   ├── tests/                        # 모션 판정, API 클라이언트, UI 흐름 검증
│   └── installer/                    # Windows 게임 빌드를 설치 파일로 패키징
├── ai/                               # 경기·튜토리얼 로그를 분석하는 Python 도구
│   ├── motion-improve/               # 동작 판정 기준 비교와 노 젓기 모델 재학습
│   └── reports/                      # 카메라 인식률 리포트 생성과 집계 테스트
├── infra/                            # 운영·테스트 서버 배포 구성
│   ├── nginx/                        # 웹 요청을 정적 사이트와 API로 분기
│   └── scripts/                      # 서버 배포와 PostgreSQL 백업
├── scripts/                          # API 계약 검사, 게임 콘텐츠 동기화, Git 훅 설정
│   └── review/                       # 게임·웹·서버를 함께 확인하는 리뷰 도구
├── tests/                            # 저장소 공통 Git 훅 테스트와 API 검사 의존성
├── docs/                             # 팀 문서와 검증 자료
│   ├── planning/                     # 게임 규칙과 개발 범위
│   ├── design/                       # 맵별 기믹, 카메라, 플랫폼 이식 설계
│   ├── api/                          # OpenAPI 명세와 데이터 계약
│   ├── development/                  # 개발 환경, 씬 구성, 기능별 검증 기록
│   └── releases/                     # 버전별 출시 인계 문서
├── .githooks/                        # 커밋 메시지 훅
└── .gitlab/                          # GitLab 머지 요청 템플릿
```

## 작업별 시작점

아래에서 `Scenes/`, `Scripts/`, `Settings/`, `Prefabs/`는 팀의 게임 에셋 폴더인 `unity/Assets/_Project/` 기준이다.

| 하고 싶은 일 | 먼저 열 곳 |
| --- | --- |
| 타이틀·캐릭터 선택·경기 HUD 수정 | `Frontend.unity`가 화면을 담당한다. UI 동작은 `Scripts/UI/`, 화면 구성은 `Prefabs/UI/`에서 찾는다. [게임 UI 안내](unity/Assets/_Project/Scripts/UI/Nodleihi/README.md) |
| 경기 맵 추가 | `Scenes/`에 맵을 만들고 `Settings/Stages/`에 맵 정의를 추가한다. 선택 화면에 표시되는 순서는 카탈로그에서 정한다. [맵 등록 절차](docs/development/unity-scene-workflow.md) · [StageCatalog](unity/Assets/_Project/Settings/Stages/StageCatalog.asset) |
| 노 젓기 인식 문제 조사 | 어떤 동작을 놓치는지는 `ai/reports/`에서 확인한다. 게임 안에서 카메라 입력을 해석하는 코드는 `Scripts/Motion/Camera/`에 있다. [인식률 리포트](docs/development/camera-recognition-report.md) · [카메라 판정 코드](unity/Assets/_Project/Scripts/Motion/Camera/CameraMotionSource.cs) |
| API 또는 DB 변경 | 요청·응답을 OpenAPI에서 확인하고 `backend/src/main/java/com/noddsay/backend/`의 해당 기능을 수정한다. DB 구조가 바뀌면 `backend/src/main/resources/db/migration/`에 새 마이그레이션을 추가한다. [OpenAPI 명세](docs/api/openapi.yaml) |
| 플랫폼별 빌드 | Windows와 Android 빌드 메뉴는 같은 Unity Editor 코드에 있고, Android의 하이라이트 MP4 저장 기능은 `unity/Assets/Plugins/Android/`에 있다. Windows 설치 파일을 만드는 후속 단계는 `unity/installer/`가 담당한다. [빌드 메뉴 구현](unity/Assets/_Project/Editor/ProjectSetup.cs) · [Windows 설치 파일 제작](docs/development/client-installer-update.md) |

## 처음 실행하기

이 폴더 구조를 처음 받는 경우 다음 명령으로 브랜치를 내려받는다.

```bash
git clone --branch refactor-project-layout https://github.com/Noddsay/Noddsay.git
cd Noddsay
```

### 게임을 플레이하려면

1. Unity Hub에 **Unity 6000.6.7f1**을 설치하고 `Add project from disk`에서 **`unity/`** 폴더를 선택한다. 첫 실행에는 패키지 준비와 에셋 임포트 시간이 필요하다.
2. Unity의 Project 창에서 `Assets/_Project/Scenes/Bootstrap.unity`를 열고 Play를 누른다. 타이틀의 **게임 시작**에서 캐릭터와 맵을 선택하면 튜토리얼과 카메라 확인을 거쳐 경기에 들어간다.
3. 카메라 없이 맵과 HUD를 확인할 때는 `Stage01_River.unity` 같은 등록된 맵 씬을 열고 Play를 누른다. Editor가 공통 HUD와 키보드 입력을 준비한다. [씬별 실행 안내](docs/development/unity-scene-workflow.md)

Windows 빌드는 **Windows Build Support (Mono)**를 준비하고 `noddsay > Switch To Windows`, `noddsay > Build Windows` 순서로 만든다. 결과는 `unity/Builds/Windows/`에 생성되며 배포에는 폴더 전체가 필요하다. 출시 빌드는 웹사이트의 **게임 시작**에서 실행한다. [웹에서 게임을 여는 흐름](docs/development/web-unity-handoff.md)

### 로컬 API를 띄우려면

Docker Desktop의 Linux 엔진을 켜고 `backend/.env.example`을 바탕으로 `backend/.env`를 준비한다. 기존 개발 환경에서는 사용하던 설정을 그대로 쓰고, 처음 설정할 때는 `DB_PASSWORD`에 로컬 DB 비밀번호를 지정한다. 아래 명령은 저장소 루트에서 실행한다.

```powershell
docker compose --project-directory backend -f backend/compose.yaml up --build -d
Invoke-RestMethod http://localhost:8080/actuator/health/readiness
```

기본 포트에서 응답의 `status`가 `UP`이면 API와 DB가 준비된 상태다. 가입 메일을 로컬에서 확인하는 방법도 별도로 제공한다. [백엔드 실행 안내](docs/development/backend-guide.md) · [메일 인증 테스트](docs/development/signup-email-verification.md)

### 모션 인식 코드를 수정했다면

게임에서 읽는 모델은 `unity/Assets/_Project/Models/Motion/`에 있고, 재학습 코드는 `ai/motion-improve/`에 있다. 아래 두 명령은 저장소 루트에서 Python 3.10 이상으로 실행한다. 첫 번째는 학습 후보의 생성·평가를, 두 번째는 튜토리얼 기록이 경기 리포트 집계에서 제외되는지를 검사한다.

```bash
python -I -X utf8 ai/motion-improve/test_motion_improve.py
python -I -X utf8 ai/reports/test_camera_report_tutorial.py
```

## 문서 찾아보기

- [로컬 4인 전환 작업 총정리 — 구현·DB·MR·검증·남은 작업](docs/development/local4-work-summary.md)
- [전체 문서 안내](docs/README.md)
- [로컬 4인 API — 계정·콘텐츠·업적·해금](docs/api/local4-api-contract.md)
- [현재 OpenAPI 명세](docs/api/openapi.yaml) · [이전 온라인 API 계약](docs/api/mvp-api-contract.md)
- [게임 설계 v1 — 규칙·화면 순서·개발 범위](docs/planning/game-design-v1.md)
- [클라이언트 구현 범위](docs/planning/client-scope.md)
- [Unity 개발 안내 — 폴더·실행·빌드·협업](docs/development/unity-guide.md)
- [Git 협업 컨벤션](docs/convention/git-convention.md)
- [Jira 협업 컨벤션](docs/convention/jira-convention.md)

## 협업과 작업 추적

GitLab에서 사용한 팀 브랜치 규칙은 다음과 같다.

- `master`: 배포 가능한 안정 버전
- `develop`: 개발 통합 브랜치
- `feature/*`: 최신 `develop`에서 생성하는 Jira Story별 작업 브랜치
- Feature 작업은 `develop` 대상 MR과 팀원 리뷰를 거쳐 반영한다.
- 커밋은 `type(scope): 변경 내용 (JIRA-KEY)` 형식을 사용한다. 설정한 훅이 Feature 브랜치에서 Jira 키를 추출한다.

[Jira 백로그](https://ssafy.atlassian.net/jira/software/c/projects/S15P31A206/boards/16606/backlog)에서 담당 이슈와 완료 조건을 확인한다. 세부 절차는 위 Git·Jira 컨벤션을 따른다.

Git 훅은 저장소 루트의 Git Bash에서 `bash scripts/setup-git-hooks.sh`로 설정한다.
