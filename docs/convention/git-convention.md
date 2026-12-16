# Git 협업 컨벤션

본 프로젝트는 Vincent Driessen의 Git Flow 원안을 기준으로 브랜치의 역할과 생성·병합 경로를 정한다.

Jira 연결, 커밋 메시지, MR 리뷰 규칙은 Git Flow에 추가하여 적용하는 팀 협업 규칙이다.

> 현재 기본 개발 브랜치는 `develop`, 안정 버전 브랜치는 `master`이다. 기존 이름을 사용하던 환경의 전환 방법은 [부록: 브랜치 이름 변경 절차](#부록-브랜치-이름-변경-절차)를 참고한다.

---

## 1. 브랜치 전략

### 1.1. 브랜치 구조

영구 브랜치 2개와 임시 브랜치 3종류를 사용한다.

| 종류 | 목적 | 생성 기준 | 병합 대상 |
| --- | --- | --- | --- |
| `master` | 배포 가능한 안정 버전 유지 | 영구 유지 | — |
| `develop` | 다음 출시를 위한 개발 내용 통합 | 영구 유지 | — |
| Feature | 새로운 기능 개발 | `develop` | `develop` |
| Release | 출시 준비와 최종 오류 수정 | `develop` | `master`, `develop` |
| Hotfix | 출시된 버전의 긴급 오류 수정 | `master`의 해당 출시 버전 | `master`, `develop`¹ |

¹ 진행 중인 Release가 있으면 Hotfix를 해당 Release에 반영하고, Release 종료 시 `develop`에 전달한다. 개발 중에도 즉시 필요한 수정이면 `develop`에 먼저 반영할 수 있다.

### 1.2. Git Flow 운영 원칙

**master**

- 항상 배포 가능한 안정 상태를 유지한다.
- Release 또는 Hotfix 완료 시 변경 사항을 반영한다.
- 출시 버전을 식별할 수 있도록 태그를 남긴다.

**develop**

- 다음 출시를 위한 개발 내용을 통합한다.
- 완료된 Feature를 반영한다.
- Release·Hotfix의 수정 사항이 이후 버전에도 포함되도록 반영한다.

**Feature**

- `develop`에서 생성한다.
- 기능 개발을 완료하면 `develop`에 병합하고 삭제한다.
- 채택하지 않는 기능은 병합하지 않고 폐기할 수 있다.
- 여러 Feature 브랜치를 동시에 운영할 수 있다.

**Release**

- 출시할 기능이 `develop`에 통합된 시점에 생성한다.
- 최종 오류 수정과 버전 정보 등 출시 준비를 진행한다.
- 다음 출시용 신규 기능은 `develop`에서 개발한다.
- 완료 후 `master`에 병합하고 출시 태그를 생성한다.
- 수정 사항을 `develop`에도 병합한 뒤 삭제한다.

**Hotfix**

- 출시된 버전에 긴급한 수정이 필요할 때 생성한다.
- 수정 후 `master`에 병합하고 새 출시 태그를 생성한다.
- 수정 사항을 `develop` 또는 진행 중인 Release에도 반영한다.
- 필요한 반영을 완료한 뒤 삭제한다.

### 1.3. 팀 협업 규칙

1. 일반 작업 브랜치는 `feature/*`로 통일한다.
2. 기능 개발, 일반 오류 수정, 리팩터링, 테스트 및 문서 작업은 커밋 타입으로 구분한다.
3. `master`, `develop`에는 작업 커밋을 직접 Push하지 않고 MR을 통해 병합한다.
4. 일반 개발 Story는 Story 1개당 Feature 브랜치 1개, MR 1개를 기본 원칙으로 한다.
5. Release·Hotfix는 여러 대상에 반영해야 하므로 복수의 MR을 생성할 수 있다.
6. 공유 브랜치의 커밋 이력을 무단으로 재작성하거나 강제 Push하지 않는다.
7. 저장소 변경이 없는 기획·조사 Story는 브랜치와 MR 없이 결과물 검토로 진행할 수 있다.

---

## 2. 브랜치 네이밍 컨벤션

### 2.1. 작성 형식

| 종류 | 형식 | 예시 |
| --- | --- | --- |
| Feature | `feature/JIRA-KEY-role-description` | `feature/S15P31A206-91-git-convention` |
| Release | `release-버전` | `release-1.0.0` |
| Hotfix | `hotfix-버전` | `hotfix-1.0.1` |

Git Flow 원안은 Feature 이름을 예약된 이름 이외에서 자유롭게 정하도록 한다. 본 프로젝트는 그 범위 안에서 `feature/` 접두어와 Jira 키를 사용한다.

Release와 Hotfix는 원안의 `release-*`, `hotfix-*` 표기를 따른다.

### 2.2. Feature 작성 규칙

1. Jira Story 이슈 키를 필수로 포함한다.
2. `role`은 담당 분야를 나타내며 생략할 수 있다.
3. Jira 키는 대문자로 작성한다.
4. 담당 분야와 작업 설명은 영어 소문자로 작성한다.
5. 단어 구분에는 하이픈(`-`)을 사용한다.
6. 해당 Story와 무관한 변경은 포함하지 않는다.

**예시**

- `feature/S15P31A206-123-fe-login`
- `feature/S15P31A206-124-be-login-api`
- `feature/S15P31A206-125-login-error`
- `feature/S15P31A206-126-auth-refactoring`
- `feature/S15P31A206-128-api-docs`

### 2.3. Release·Hotfix 작성 규칙

1. 브랜치 이름에는 새로 출시할 버전을 사용한다.
2. 관련 작업은 Jira Story로 관리한다.
3. 브랜치 이름에는 Jira 키를 생략한다.
4. 작업 커밋과 MR에는 관련 Story 키를 포함한다.

### 2.4. Feature 브랜치 생성

```bash
git switch develop
git pull --ff-only origin develop

git switch -c feature/S15P31A206-123-fe-login
git push -u origin feature/S15P31A206-123-fe-login
```

### 2.5. develop 변경 사항 반영

작업 중인 Feature 브랜치에서 실행한다.

```bash
git fetch origin
git merge origin/develop
```

**주의**

- 충돌이 발생하면 양쪽 변경 의도를 확인하여 해결하고 테스트한다.
- 다른 팀원의 변경 사항을 임의로 삭제하지 않는다.
- 이 절차는 Feature 브랜치에 적용한다.
- Release·Hotfix에 다음 버전의 기능이 섞이지 않도록 `develop` 전체를 병합하지 않는다.

---

## 3. 커밋 메시지 컨벤션

Conventional Commits 기반의 팀 규칙을 사용한다.

### 3.1. 작성 형식

`type(scope): 변경 내용 (JIRA-KEY)`

| 구성 | 설명 |
| --- | --- |
| type | 변경 종류 — 필수 |
| scope | 변경 범위 또는 모듈 — 선택 |
| 변경 내용 | 실제 변경 내용 — 필수 |
| JIRA-KEY | 관련 Jira Story 키 — 필수 |

### 3.2. 커밋 타입

| Type | 설명 |
| --- | --- |
| `feat` | 새로운 기능 추가 |
| `fix` | 버그 수정 |
| `refactor` | 기능 변화 없는 코드 개선 |
| `style` | 공백·들여쓰기 등 코드 포맷 수정 |
| `docs` | 문서 추가 및 수정 |
| `test` | 테스트 코드 추가 및 수정 |
| `chore` | 프로젝트 설정 및 유지보수 |
| `build` | 빌드 시스템 및 의존성 수정 |
| `ci` | CI/CD 설정 |
| `perf` | 성능 개선 |

### 3.3. 작성 규칙

1. 타입과 Scope는 영어 소문자로 작성한다.
2. 변경 설명은 한글로 간결하고 구체적으로 작성한다.
3. 작업 커밋마다 관련 Story 키를 포함한다.
4. 논리적으로 연관된 변경 단위로 커밋한다.
5. UI 디자인·기능 변경은 변경 성격에 따라 `feat`, `fix` 등을 사용한다.
6. `style`은 코드 포맷 변경에 사용한다.
7. Hotfix의 오류 수정 커밋도 `fix` 타입을 사용한다.
8. 자동 생성되는 병합 커밋은 제목 형식의 예외로 두고 관련 이슈를 MR에서 추적한다.
9. 불필요한 파일은 커밋하지 않는다.

**예시**

```text
feat(auth): 로그인 화면 구현 (S15P31A206-123)
fix(auth): 입력값 검증 오류 수정 (S15P31A206-123)
test(auth): 로그인 테스트 추가 (S15P31A206-123)
docs(git): Git Flow 원안 기반 협업 컨벤션 수정 (S15P31A206-91)
chore(release): 1.0.0 출시 버전 정보 반영 (S15P31A206-140)
fix(auth): 운영 로그인 오류 수정 (S15P31A206-150)
```

커밋 훅은 Feature 브랜치명에서 Jira 키를 추출한다. Release·Hotfix처럼 브랜치명에 Jira 키가 없으면 작업 커밋에 관련 키를 직접 작성한다.

### 3.4. 커밋 및 Push

```bash
git status
git add <파일명>
git commit -m "docs(git): Git Flow 원안 기반 협업 컨벤션 수정 (S15P31A206-91)"
git push
```

---

## 4. Merge Request(MR) 컨벤션

### 4.1. MR 제목

`[JIRA-KEY] type: 작업 내용`

| 구분 | 예시 |
| --- | --- |
| Feature → develop | `[S15P31A206-91] docs: Git Flow 원안 기반 협업 컨벤션 수정` |
| Release → master | `[S15P31A206-140] chore: 1.0.0 출시` |
| Release → develop | `[S15P31A206-140] chore: 1.0.0 릴리스 수정 사항 반영` |
| Hotfix → master | `[S15P31A206-150] fix: 운영 로그인 오류 긴급 수정` |
| Hotfix → develop 또는 Release | `[S15P31A206-150] fix: 로그인 긴급 수정 개발 버전 반영` |

Release MR에는 배포 준비 Story 키를 사용하고, 포함된 기능·수정 Story 목록은 본문에 작성한다.

### 4.2. MR 본문 템플릿

```markdown
## 관련 Jira 이슈
- 대표 Story:
- 추가 관련 Story:

## 병합 정보
- 소스 브랜치:
- 대상 브랜치:

## 작업 내용
- 변경한 내용:
- 변경한 이유:

## 테스트
- 확인한 방법과 결과:
- 미확인 항목:

## 스크린샷 및 참고 사항
- 화면 변경 시 스크린샷:
- 리뷰어가 확인해야 할 사항:

## 배포 및 추가 반영
- Feature 작업이면 해당 없음으로 작성
- 출시 버전:
- 추가 반영 대상 브랜치와 관련 MR:
```

### 4.3. MR 운영 규칙

1. 브랜치 종류에 맞는 병합 대상을 선택한다.
2. 관련 Jira Story와 테스트 결과를 기록한다.
3. 검토 요청 시 해당 작업 Story를 `In Review`로 변경한다.
4. 최소 1명의 다른 팀원에게 리뷰를 요청하고 승인을 받는다.
5. 수정 요청 시 `In Progress`, 재검토 요청 시 `In Review`로 변경한다.
6. 리뷰 승인, 필요한 테스트 및 충돌 해결 후 병합한다.
7. MR 병합과 Jira의 Definition of Done 및 Story 완료 조건을 모두 충족한 뒤 Done 처리한다.
8. Release에 포함된 기존 완료 Story는 배포 MR 생성만으로 상태를 되돌리지 않는다.

### 4.4. 병합 방식

원안의 `--no-ff` 병합 방식에 따라 브랜치 병합 이력을 남긴다.

GitLab 설정은 다음과 같이 통일한다.

| 항목 | 설정 |
| --- | --- |
| Merge method | `Merge commit` |
| Squash commits when merging | `Do not allow` |

Release·Hotfix를 개발 통합 브랜치에 반영할 때 충돌이 발생하면, `develop` 전체를 원본 Release·Hotfix에 가져오지 않는다. 필요하면 대상 브랜치에서 분기한 별도의 반영용 Feature 브랜치에서 해결한다.

### 4.5. 브랜치 삭제

| 브랜치 | 삭제 시점 |
| --- | --- |
| Feature | `develop` 병합 완료 후 |
| Release | 필요한 병합 및 배포 검증 완료 후 |
| Hotfix | 필요한 병합 및 배포 검증 완료 후 |

Release·Hotfix의 첫 번째 MR에서는 소스 브랜치 자동 삭제를 선택하지 않는다.

---

## 5. Jira와 Git 연동 규칙

1. 실제 작업은 Jira Story로 관리하고 관련 Epic에 연결한다.
2. Feature 브랜치·작업 커밋·MR에는 해당 Story 키를 사용한다.
3. 일반 오류 수정과 긴급 수정도 Story로 등록한다.
4. Release·Hotfix는 브랜치 이름에 버전을 사용하고, 작업 커밋과 MR에 관련 Story 키를 기록한다.
5. 배포 준비 Story는 출시 범위, 검증 및 배포 작업을 관리한다. 포함된 기능 Story를 중복 생성하지 않는다.
6. Story당 MR 1개 원칙은 일반 Feature 작업에 적용한다.
7. Release·Hotfix 및 대상별 반영 작업은 여러 MR을 연결할 수 있다.
8. 여러 MR이 필요한 Story는 첫 번째 MR 병합만으로 Done 처리하지 않는다.
9. 배포·긴급 수정 Story는 운영 검증과 필요한 대상 반영까지 완료한다.
10. 저장소 변경이 없는 Story는 결과물과 관련 문서 링크를 첨부하고 Jira 컨벤션의 검토 기준을 따른다.

---

## 6. 전체 Git 협업 프로세스

### 6.1. 일반 개발

1. Story의 담당자, SP, 범위 및 완료 조건을 확인한다.
2. 실제 작업 시작 시 `In Progress`로 변경한다.
3. 최신 `develop`에서 Feature를 생성한다.
4. 작업을 수행하고 관련 Story 키를 포함하여 커밋한다.
5. 정상 동작, 예외 상황 및 기존 기능에 미치는 영향을 확인한다.
6. `develop` 대상 MR을 생성하고 `In Review`로 변경한다.
7. 리뷰 피드백과 필요한 문서 수정을 반영한다.
8. 승인 후 병합하고 Feature를 삭제한다.
9. 모든 완료 조건을 확인한 후 Story를 Done 처리한다.

### 6.2. 정식 출시

1. 배포 준비 Story에 출시 범위와 검증 항목을 기록한다.
2. 출시할 기능이 통합된 `develop`에서 `release-버전`을 생성한다.
3. 최종 검증과 필요한 오류 수정을 진행한다.
4. Release에서 `master`로 MR을 생성하고 리뷰받는다.
5. 승인 후 병합하고 출시 대상 커밋에 버전 태그를 생성한다.
6. 해당 태그의 버전을 배포하고 동작을 확인한다.
7. Release에서 `develop`으로 MR을 생성하여 수정 사항을 반영한다.
8. 필요한 병합과 배포 검증을 완료한 후 Release를 삭제한다.
9. 배포 준비 Story를 Done 처리한다.

### 6.3. 긴급 수정

1. 긴급 수정 Story에 증상, 수정 범위 및 검증 항목을 기록한다.
2. 실제 출시 버전에서 `hotfix-새버전`을 생성한다.
3. 오류를 수정하고 관련 기능을 테스트한다.
4. Hotfix에서 `master`로 MR을 생성하고 리뷰받는다.
5. 승인 후 병합하고 새 버전 태그를 생성하여 배포한다.
6. 운영 환경에서 수정 결과를 확인한다.
7. 진행 중인 Release가 없으면 Hotfix를 `develop`에 반영한다.
8. 진행 중인 Release가 있으면 해당 Release에 반영한다. 개발 중에도 즉시 필요하면 `develop`에도 반영한다.
9. 필요한 반영과 검증을 완료한 후 Hotfix를 삭제한다.
10. 긴급 수정 Story를 Done 처리한다.

`master`의 최신 커밋이 실제 운영 버전과 다르면 해당 출시 태그를 기준으로 Hotfix를 생성한다.

Release에 먼저 반영한 수정은 Release 종료 시 `develop`에도 전달됐는지 확인한다.

### 6.4. 출시 버전 기록

- 태그는 `v1.0.0`, `v1.0.1` 형식으로 작성한다.
- 실제 출시할 `master` 커밋에 태그를 생성한다.
- 배포 기록에 버전, 대상 커밋, 관련 MR과 검증 결과를 남긴다.
- 이미 출시한 태그를 다른 커밋으로 이동시키거나 재사용하지 않는다.

---

## 7. Git 핵심 원칙

1. 브랜치의 생성 기준과 병합 대상은 Git Flow 원안을 따른다.
2. 영구 브랜치는 `master`, `develop`을 사용한다.
3. 일반 작업은 `feature/*`, 출시 준비는 `release-*`, 긴급 수정은 `hotfix-*`를 사용한다.
4. 작업 성격은 커밋 타입으로 구분한다.
5. MR 리뷰와 테스트를 완료한 변경 사항만 병합한다.
6. 출시 과정의 수정 사항이 이후 개발 버전에도 포함되도록 한다.
7. 필요한 반영을 완료한 뒤 임시 브랜치를 삭제한다.
8. Jira 완료 처리는 병합 여부와 Story 완료 조건을 함께 확인한다.
9. 명명·리뷰·Jira 규칙은 팀 협업 규칙이며 Git Flow 원안 자체의 요구사항과 구분한다.

---

## 부록. 브랜치 이름 변경 절차

이 저장소의 공유 브랜치는 `master`, `develop`으로 전환됐다. 아래는 기존 `main`, `dev` 이름을 사용하던 환경의 전환 절차를 참고용으로 보관한 내용이다.

이미 전환을 마친 환경에서는 반복 실행하지 않는다. 아직 이전 이름을 사용하는 팀원은 아래의 팀원 로컬 저장소 갱신 항목에서 해당하는 조건을 먼저 확인한다.

### A.1. 변경 대상

| 현재 이름 | 변경할 이름 |
| --- | --- |
| `main` | `master` |
| `dev` | `develop` |

이름 변경 전까지는 기존 `main`, `dev`를 사용한다.

기존 Feature 브랜치는 다시 생성할 필요가 없다. `feature/S15P31A206-91-git-convention`도 이름을 유지한다.

### A.2. 담당자 로컬 변경 및 원격 등록

변경 사항을 커밋하여 작업 트리를 정리한 뒤 진행한다. 전환 동안 기존 `main`, `dev`에 대한 병합을 잠시 멈춘다.

새 이름의 브랜치가 이미 존재하면 덮어쓰지 않고 내용을 먼저 확인한다.

```bash
git fetch origin

git switch main
git pull --ff-only origin main
git branch -m main master
git push -u origin master

git switch dev
git pull --ff-only origin dev
git branch -m dev develop
git push -u origin develop

git switch feature/S15P31A206-91-git-convention
```

이름 변경은 기존 커밋 이력을 유지한다. 원격의 기존 `main`, `dev`는 별도로 삭제하기 전까지 남는다.

### A.3. GitLab 설정 변경

Maintainer 또는 Owner가 다음을 확인한다.

1. 새 `master`, `develop`에 필요한 보호 규칙과 권한을 적용한다.
2. `Settings → Repository → Branch defaults`에서 기본 브랜치를 `develop`으로 변경한다.
3. 열린 MR의 대상 `dev`를 `develop`, `main`을 `master`로 변경한다.
4. 기존 이름이 소스인 MR도 별도로 확인한다.
5. CI/CD, 배포 도구, Webhook 등에서 기존 이름을 참조하면 변경한다.
6. 새 브랜치의 이력과 필요한 검증 결과를 확인한다.

### A.4. 기존 원격 브랜치 정리

기존 이름을 참조하는 MR·설정이 없고 팀원의 전환 준비가 끝난 뒤 진행한다.

```bash
git fetch origin
git rev-parse origin/main origin/master
git rev-parse origin/dev origin/develop
```

각 쌍의 커밋 해시가 다르면 삭제하지 않고 누락된 변경을 먼저 확인한다.

동일한 이력이 보존됐는지 확인한 뒤 GitLab에서 기존 `main`, `dev`를 삭제한다. 보호 브랜치는 Maintainer 또는 Owner가 GitLab UI/API에서 삭제한다.

### A.5. 팀원 로컬 저장소 갱신

아래 명령은 로컬에 기존 `main`, `dev`가 있고 `master`, `develop`은 없는 경우에 사용한다.

```bash
git fetch origin --prune

git branch -m main master
git branch -m dev develop

git branch --set-upstream-to=origin/master master
git branch --set-upstream-to=origin/develop develop

git remote set-head origin -a
```

기존 로컬 브랜치가 없다면 해당 이름 변경 명령을 생략하고, 필요할 때 원격 브랜치를 추적하도록 생성한다.

```bash
git switch --track origin/master
git switch --track origin/develop
```

---

## 참고 자료

- [Git Flow 원안 — A successful Git branching model](https://nvie.com/posts/a-successful-git-branching-model/)
- [Git branch 공식 문서](https://git-scm.com/docs/git-branch)
- [GitLab 기본 브랜치 변경](https://docs.gitlab.com/user/project/repository/branches/default/)
- [GitLab Merge methods](https://docs.gitlab.com/user/project/merge_requests/methods/)
