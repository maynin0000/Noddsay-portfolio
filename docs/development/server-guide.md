# 운영 서버 안내

- Story: [S15P31A206-87](https://ssafy.atlassian.net/browse/S15P31A206-87) (서버 환경), [S15P31A206-63](https://ssafy.atlassian.net/browse/S15P31A206-63) (백엔드 첫 배포), [S15P31A206-99](https://ssafy.atlassian.net/browse/S15P31A206-99) (Jenkins 자동 배포)
- 설정 파일: [infra/](../../infra/)
- 백엔드 실행·상태 확인: [메인 백엔드 실행 안내](backend-guide.md)

1차 MVP의 API·DB와 내부 테스트 빌드 다운로드를 제공하는 SSAFY EC2 서버의 구성과 운영 방법이다. 접속 키·DB 비밀번호·인증서 개인 키는 이 문서와 저장소에 두지 않는다.

## 서버 정보

| 항목 | 값 |
| --- | --- |
| 도메인 | `https://k15a206.p.ssafy.io` |
| 사양 | x86_64, 4 vCPU, 메모리 15GB, 스왑 4GB, 디스크 309GB |
| OS | Ubuntu 24.04 LTS |
| 접속 | SSH, `ubuntu` 계정, SSAFY 제공 `.pem` 키. 웹 콘솔 없음 |
| 제공 기간 | 프로젝트 종료 후 7일 이내 삭제 |

## 구성

```text
Unity ─HTTPS 443─▶ Nginx (호스트) ─┬─ /api/v1/      ─▶ 127.0.0.1:8080  noddsay-api      (운영, master)
                                   ├─ /dev/api/v1/  ─▶ 127.0.0.1:8081  noddsay-dev-api  (테스트, develop)
                                   ├─ /download/    ─▶ /var/www/download
                                   ├─ /jenkins/     ─▶ 127.0.0.1:9090  jenkins (Docker)
                                   └─ /             ─▶ /var/www/web    웹사이트 (SPA, GitHub noddsaywebpage)
            noddsay-api ─▶ noddsay-db / noddsay-dev-api ─▶ noddsay-dev-db (Docker, PostgreSQL 18.6, 데이터 분리)
```

| 포트 | 공개 범위 | 용도 |
| --- | --- | --- |
| 22 | 외부 | SSH |
| 80 | 외부 | https로 301 전환 |
| 443 | 외부 | HTTPS 진입점 |
| 8080 | 서버 내부(127.0.0.1) | Spring Boot API (운영) |
| 8081 | 서버 내부(127.0.0.1) | Spring Boot API (테스트) |
| 9090 | 서버 내부(127.0.0.1) | Jenkins (컨테이너 안 8080) |
| 5432 | 서버 내부(127.0.0.1) | PostgreSQL (운영) |
| 5433 | 서버 내부(127.0.0.1) | PostgreSQL (테스트) |

- UFW는 22, 80, 443만 허용한다. `ufw disable`, `ufw reset`, 22번 차단은 접속 불가로 이어지며 복구 수단이 없다.
- Docker가 게시한 포트는 UFW 규칙을 우회한다. Compose의 `ports`는 반드시 `127.0.0.1:`로 시작한다.
- `/actuator/**`는 Nginx에서 전달하지 않는다. 상태 확인은 서버 안에서 8080으로 직접 요청한다.
- Nginx는 `X-Forwarded-For`(`$remote_addr`), `X-Forwarded-Proto`, `X-Forwarded-Host`, `X-Forwarded-Port`를 직접 설정한다. 사용자가 보낸 같은 이름의 헤더는 API까지 전달되지 않는다.
- API는 `backend/src/main/resources/application.yaml`의 `server.forward-headers-strategy: native`로 Tomcat의 IP 복원을 활성화한다. 신뢰 프록시(기본값: 사설 IP·루프백 대역)에서 온 요청만 이 헤더로 접속자를 판단한다. 인증 필터는 계속 `getRemoteAddr()`를 사용하며 8080을 외부에 공개하지 않는다. 설정은 API 재빌드·재시작 후 적용된다. 백엔드 작업: [S15P31A206-124](https://ssafy.atlassian.net/browse/S15P31A206-124).
- 1차는 신뢰 프록시 기본값을 유지한다. `noddsay` Docker 네트워크에 컨테이너를 추가하거나, 8080을 공개하거나, API 서버를 분리할 때는 `infra/compose.yaml`에서 네트워크 대역을 고정하고 백엔드의 `server.tomcat.remoteip.internal-proxies`를 그 게이트웨이 주소로 좁힌다.

## 파일 위치

| 저장소 | 서버 | 설명 |
| --- | --- | --- |
| `infra/compose.yaml` | 저장소 클론의 `infra/compose.yaml` | DB·API 컨테이너 |
| `infra/.env.example` | `infra/.env` (권한 600, Git 제외) | DB 이름·계정·비밀번호, 인증 설정 |
| `infra/nginx/default.conf` | `/etc/nginx/sites-available/default` | HTTPS, 리버스 프록시, 다운로드 경로, 웹사이트 |
| — | `/etc/letsencrypt/` | 인증서. 저장소에 포함하지 않음 |
| — | `/var/www/download/` | 게임 빌드(`noddsay-win64.zip`) |
| — | `/var/www/web/`, `/var/www/web.prev/` | 웹사이트 빌드 결과와 바로 전 배포본 |
| — | `~/noddsaywebpage/`, `~/deploy-web.sh`, `~/.noddsay-web-deployed` | 웹 저장소 클론, 웹 배포 스크립트, 웹 성공 기록([웹사이트 배포](#웹사이트-배포)) |
| `infra/scripts/backup-db.sh` | `~/backups/db/` (권한 700), 로그 `~/backups/backup.log` | DB 백업 스크립트와 백업 파일 |
| `infra/scripts/deploy.sh` | 각 클론의 `infra/scripts/deploy.sh` | 자동 배포 스크립트. API·테스트 배포 키(`deploy_key`, `deploy_key_dev`)가 실행할 수 있는 유일한 명령 |
| — | `~/S15P31A206-dev/` | 테스트 서버(develop) 클론. 자체 `infra/.env`, 백업은 `~/backups/noddsay-dev-db/` |
| — | `/home/ubuntu/jenkins-data/` | Jenkins 데이터(`/var/jenkins_home`). 배포 키는 `.ssh/deploy_key`(운영 API), `.ssh/deploy_web_key`(웹), `.ssh/deploy_key_dev`(테스트) |

서버의 Nginx 설정을 바꾸면 같은 MR에서 `infra/nginx/default.conf`도 갱신한다.

## 최초 구성 기록

2026-10-26에 아래 순서로 구성했다. 서버를 초기화한 경우 같은 순서로 다시 구성한다.

1. 스왑 4GB 생성 후 `/etc/fstab` 등록
2. Docker 공식 저장소에서 `docker-ce`, `docker-compose-plugin` 설치, `ubuntu` 계정을 `docker` 그룹에 추가
3. `sudo ufw allow 80/tcp`, `sudo ufw allow 443/tcp`
4. `sudo apt-get install -y nginx certbot python3-certbot-nginx`
5. `sudo certbot --nginx -d k15a206.p.ssafy.io` (자동 갱신은 certbot 타이머가 수행)
6. `/var/www/download` 생성 후 소유자를 `ubuntu`로 변경
7. `infra/nginx/default.conf`의 `location = /api/v1/web/auth/google/callback`(Google 인가 코드가 접근 로그에 남지 않게 함, `GOOGLE_WEB_*` 입력 전에 반영), `location /api/v1/`, `location /download/` 블록 반영 후 `sudo nginx -t && sudo systemctl reload nginx`
8. (2026-11-05 추가) [웹사이트 배포](#웹사이트-배포)의 준비와 첫 배포 후 `location /`·`location /assets/` 반영, `/download/`의 `autoindex off`

## 배포

서버는 `~/S15P31A206`에 저장소를 클론해 출시 버전인 `master`를 따르고, 백엔드 배포에 필요한 `backend`, `infra`, `docs`만 받는다. 첫 출시 전까지는 `develop`이 배포돼 있다. [master 전환](#master-전환-최초-1회) 참고.

```bash
cd ~/S15P31A206 && git pull --ff-only
cd infra
docker compose up -d --build
docker compose ps
```

[자동 배포](#자동-배포-jenkins)를 쓰기 시작한 뒤에는 위 명령 대신 `~/S15P31A206/infra/scripts/deploy.sh`를 실행한다. 백업·readiness 확인·성공 기록이 함께 처리된다.

### 최초 클론

GitLab Deploy Token(`read_repository`만)으로 받는다. 토큰은 Git이 묻는 프롬프트에만 입력하고 URL·명령어·문서·채팅에 쓰지 않는다. 토큰은 발급 화면에서 한 번만 보이므로 잃어버리면 Revoke 후 다시 발급한다.

```bash
git config --global credential.helper store
cd ~ && git clone --filter=blob:none --sparse https://lab.ssafy.com/s15-final/S15P31A206.git
cd ~/S15P31A206 && git sparse-checkout set backend infra docs
```

기존 서버에서 `Backend`만 선택해 둔 경우, 이 구조를 처음 배포하기 전에 운영·테스트 클론 각각에서 `git sparse-checkout add backend`를 실행한다. 이전 브랜치와 새 브랜치를 모두 체크아웃할 수 있다.

- `--filter=blob:none`은 이력과 파일 내용을 나눠 받으므로 최초 클론에서 인증을 두 번 묻는다. 같은 값을 입력한다.
- `credential.helper store`는 인증 성공 후 `~/.git-credentials`(권한 600)에 저장한다. 이후 `git pull`은 묻지 않는다. 클론 전에 설정하지 않았다면 설정 후 `git pull`을 한 번 실행해 저장한다.
- 서버가 침해되면 GitLab에서 해당 Deploy Token을 Revoke한다.

처음 한 번은 `.env`를 만든다.

```bash
cp .env.example .env && chmod 600 .env
sed -i "s/^DB_PASSWORD=.*/DB_PASSWORD=$(openssl rand -hex 24)/" .env
sed -i "s|^GAME_RESPONSE_KEY=.*|GAME_RESPONSE_KEY=$(openssl rand -base64 32)|" .env
```

PostgreSQL은 데이터 볼륨을 처음 만들 때만 `.env`의 DB 이름·계정·비밀번호를 적용한다. 이후 값을 바꿔도 기존 DB에는 반영되지 않으며, 설정 문제를 해결하려고 볼륨을 삭제하지 않는다.

`GAME_RESPONSE_KEY`는 판 생성 응답을 암호화해 DB에 보관하는 32바이트 키(Base64)다.

- 값이 없으면 `docker compose`가 시작을 거부한다. 판 생성 API가 `503 GAME_KEY_NOT_CONFIGURED`로 실패하는 상태를 배포하지 않기 위함이다.
- 한 번 정한 값은 바꾸지 않는다. 바꾸면 이미 저장된 응답을 복호화하지 못해 응답 유실 후 재시도가 실패한다. DB 백업을 복원할 때도 같은 키를 쓴다.
- 서버 `infra/.env`(권한 600) 외에 팀의 비밀 보관 수단 한 곳에 보관한다. 저장소·문서·채팅·로그에 쓰지 않는다.

## 자동 배포 (Jenkins)

```text
master 병합(release·hotfix) ─▶ 웹훅 ─▶ /jenkins/project/noddsay-deploy     ─SSH(deploy_key)─────▶ ~/S15P31A206/infra/scripts/deploy.sh      (운영)
develop 병합               ─▶ 웹훅 ─▶ /jenkins/project/noddsay-deploy-dev ─SSH(deploy_key_dev)─▶ ~/S15P31A206-dev/infra/scripts/deploy.sh  (테스트)
GitHub 웹 master push      ─▶ 웹훅 ─▶ /jenkins/github-webhook/ → noddsay-web-deploy ─SSH(deploy_web_key)─▶ ~/deploy-web.sh      (웹사이트)
```

운영은 Git Flow의 `master`를 따른다. `release-*`·`hotfix-*`가 `master`에 병합될 때만 운영에 배포되고, 2차 개발이 진행되는 `develop` 병합은 [테스트 서버](#테스트-서버-develop)에만 배포된다(2026-11-02 결정). 웹사이트(GitHub `<team>/noddsaywebpage`)도 `master` push 때 [웹사이트 배포](#웹사이트-배포)가 자동으로 실행된다(2026-11-09 결정, 2026-11-10 적용. 같은 날 1.2.0 웹 PR 병합으로 실제 push 배포를 확인했다). 서버 키는 GitHub에 두지 않는다. 웹훅은 알림만 하고 코드는 서버가 직접 받는다.

API와 웹이 함께 바뀌는 릴리스는 **GitLab `master` 병합 → `noddsay-deploy` 성공 확인 → GitHub `master` 병합** 순서로 한다. 웹이 먼저 나가면 새 API를 찾지 못한다(1.1.0의 개발자 권한 조회처럼 로그인한 방문자마다 401 → 세션 재확인이 반복될 수 있다). 배포 사이에 DB 작업(예: 최초 관리자 등록)이 있으면 그 작업 뒤에 웹을 병합한다.

`deploy.sh` 동작:

- 자기 클론의 `infra/.env`에서 `DEPLOY_BRANCH`(기본 `master`), `COMPOSE_PROJECT_NAME`(기본 `noddsay`)을 읽는다. `.env`를 실행하지 않고 `KEY=값` 줄만 읽으며, 읽은 프로젝트 이름을 compose에도 그대로 넘긴다. 운영 클론은 이 값을 두지 않는다.
- `master`가 아닌 브랜치가 `noddsay` 스택에 배포하려 하면, 클론이 그 브랜치가 아니거나 추적 파일에 로컬 수정이 있으면, 같은 스택의 배포가 실행 중이면 실패한다.
- `origin/<브랜치>`로 fast-forward한 뒤, readiness까지 통과한 마지막 커밋(`~/.<프로젝트>-deployed`, 운영은 `~/.noddsay-deployed`)과 비교한다. `backend`·`infra` 변경이 없으면 재빌드하지 않는다.
- 변경이 있으면 먼저 `docker compose config`의 컨테이너·볼륨·네트워크 이름이 모두 자기 프로젝트 이름으로 시작하는지 확인한다. 병합 실수로 테스트 스택이 운영 DB 볼륨을 여는 것을 막는다.
- 이어서 `docker compose build`(기존 API는 계속 동작) → DB 컨테이너가 없으면 생성(있으면 그대로) → DB 백업 → `docker compose up -d` → readiness를 3분 기다린다. readiness 주소는 compose가 게시한 포트로 정한다. Flyway가 API 시작 때 DB를 바꾸므로 시작 직전 백업을 생략하지 않는다.
- 준비되지 않으면 API 로그 80줄을 남기고 실패 코드로 끝나 Jenkins 빌드가 실패한다. 성공 기록은 바뀌지 않으므로 다음 실행이 다시 배포한다.
- 이미지 태그: readiness를 통과한 이미지는 `<프로젝트>-api:deployed`, 그 직전 성공 이미지는 `<프로젝트>-api:previous`(운영은 `noddsay-api:*`, 테스트는 `noddsay-dev-api:*`). 실패한 이미지나 캐시로 똑같이 만들어진 이미지는 `previous`를 옮기지 않는다. 빌드하는 동안에는 기존 이미지를 `<프로젝트>-api:build-base`로 붙잡아 둔다. 서버 Docker의 containerd 이미지 저장소는 빌드가 `latest`를 옮겨 이름이 모두 사라진 이미지를 ID로 다시 태그할 수 없어서, 첫 배포에서 `previous`를 붙이다 `No such image`로 멈췄기 때문이다(2026-11-05). 빌드가 실패했거나 실행 중인 API가 그 이미지를 쓰고 있으면 `build-base`는 다음 실행까지 남을 수 있고, 다음 실행이 새로 붙인다.
- 백업은 운영 `~/backups/db/`, 테스트 `~/backups/noddsay-dev-db/`에 남는다.
- `deploy.sh` 자체가 바뀐 커밋은 그다음 실행부터 새 내용이 적용된다. 호스트 Nginx 설정은 반영하지 않으므로 `infra/nginx/default.conf`를 바꾸면 서버에 직접 적용한다.

### Jenkins

- 컨테이너 `jenkins`(Jenkins 2.580.2 LTS), 서버 `127.0.0.1:9090` → 컨테이너 8080, 경로 `/jenkins`. 서버 8080은 API가 쓴다. 외부는 Nginx의 `/jenkins/`로만 접속하고 UFW에 포트를 추가하지 않는다.
- 보안: Jenkins' own user database, 가입 차단, Logged-in users can do anything, 익명 읽기 차단. 관리자 비밀번호는 팀 비밀 보관 수단에만 둔다. Jenkins URL은 `https://k15a206.p.ssafy.io/jenkins/`로 설정한다.
- 컨테이너를 다시 만들 때는 아래처럼 버전 태그를 고정한다. `lts` 태그는 버전이 바뀌어 설치된 플러그인과 어긋날 수 있다. 지금 컨테이너는 `jenkins/jenkins:lts`로 만들어져 있다(2.580.2). 다음에 다시 만들 때 고정 태그로 바꾼다.
- 업데이트 사이트는 공식 `https://updates.jenkins.io/update-center.json`을 쓴다(2026-11-10 변경). 처음에는 SSAFY 설치 가이드대로 lework 미러(tencent)를 썼으나, 미러가 Jenkins 버전과 무관하게 최신 플러그인만 줘서 Pipeline Graph View가 실패했고(1053으로 수동 설치), 2026-11-10에는 `jersey3-api` 다운로드가 `HTTP 525`로 실패했다. 공식 사이트는 이 서버와 컨테이너에서 접속된다(플러그인 파일은 공식 사이트가 다른 미러 주소로 넘겨준다). Plugins > Updates의 일괄 업데이트는 하지 않는다.

```bash
mkdir -p /home/ubuntu/jenkins-data
docker run -d --name jenkins --restart unless-stopped -p 127.0.0.1:9090:8080 -v /home/ubuntu/jenkins-data:/var/jenkins_home -e JENKINS_OPTS="--prefix=/jenkins" jenkins/jenkins:2.580.2-lts
```

설정 변경 후 재시작은 `docker restart jenkins`로 한다. 같은 이름으로 `docker run`을 다시 실행하지 않는다.

### 배포 키 (최초 1회)

Jenkins 컨테이너 안에서 키를 만들고, 서버 `authorized_keys`에 정해진 스크립트 하나만 실행하도록 제한해 등록한다. 운영 API 키(`deploy_key`)는 `deploy.sh`만, 웹 키(`deploy_web_key`)는 `~/deploy-web.sh`만 실행한다. `restrict`로 포워딩·터미널을 막고 `from`으로 Docker 브리지 대역에서만 받는다. Jenkins가 침해되어도 이 키로는 그 스크립트 외의 명령을 실행할 수 없다. 실제 신뢰 경계는 병합 권한이다. `master`(운영)와 `develop`([테스트 서버](#테스트-서버-develop))에 병합된 `infra`·스크립트는 Docker 권한을 가진 `ubuntu`로 이 서버에서 실행되고, 마운트를 추가하면 운영 `.env`·Deploy Token·배포 키까지 읽을 수 있다. 그래서 GitLab에서 두 브랜치 모두 보호 브랜치(직접 push 금지, MR 승인 후 병합)로 두고, `infra/` 변경 MR은 인프라 담당이 리뷰한다. GitHub 웹 저장소의 `master`도 서버에서 빌드·반영되므로 PR로만 병합하게 보호한다([배포 Job과 웹훅](#배포-job과-웹훅) 9번).

### master 전환 (최초 1회)

`deploy.sh`는 `master`에 들어 있어야 서버가 받을 수 있다. 순서: 이 스크립트가 포함된 `release-*`가 `master`에 병합 → 서버 클론을 `master`로 전환하고 `deploy.sh`를 한 번 직접 실행 → 아래 키 등록.

```bash
cd ~/S15P31A206 && git fetch -q origin && git switch master && infra/scripts/deploy.sh
```

성공 기록이 없으므로 백업 후 재빌드하고, readiness를 통과하면 `deploy ok none -> <커밋>`을 출력하며 기록을 남긴다. 성공 기록을 손으로 쓰지 않는다. 실제로 배포되지 않은 커밋이 기록되면 자동 배포가 그 커밋을 건너뛴다.

### 배포 키 등록

`authorized_keys`를 고치기 전에 지금 SSH 창은 닫지 않고, 등록 후 **새 창에서** `.pem` 로그인이 되는지 확인한다. 첫 줄은 파일 끝 줄바꿈을 보장해 기존 키 줄과 붙지 않게 한다.

```bash
docker exec jenkins sh -c 'mkdir -p -m 700 /var/jenkins_home/.ssh && ssh-keygen -q -t ed25519 -N "" -C jenkins-deploy -f /var/jenkins_home/.ssh/deploy_key && ssh-keygen -q -t ed25519 -N "" -C jenkins-deploy-web -f /var/jenkins_home/.ssh/deploy_web_key'
mkdir -p ~/backups && cp ~/.ssh/authorized_keys ~/backups/authorized_keys.$(date +%Y%m%d-%H%M) && sed -i -e '$a\' ~/.ssh/authorized_keys
echo "restrict,from=\"172.17.0.0/16\",command=\"/home/ubuntu/S15P31A206/infra/scripts/deploy.sh\" $(cat /home/ubuntu/jenkins-data/.ssh/deploy_key.pub)" >> ~/.ssh/authorized_keys
echo "restrict,from=\"172.17.0.0/16\",command=\"/home/ubuntu/deploy-web.sh\" $(cat /home/ubuntu/jenkins-data/.ssh/deploy_web_key.pub)" >> ~/.ssh/authorized_keys
ssh-keygen -lf ~/.ssh/authorized_keys
```

`ssh-keygen -lf`는 기존 `.pem` 키와 `jenkins-deploy`, `jenkins-deploy-web`(ED25519) 지문을 보여야 한다. 새 창 로그인을 확인한 뒤 키로 실행되는지 시험한다. 두 명령 모두 **실제 배포 스크립트를 실행**하므로 먼저 원격 `master`와 성공 기록이 같은지 본다. 다르면 그 자리에서 운영 배포가 일어난다.

```bash
git -C ~/S15P31A206 ls-remote origin refs/heads/master; cat ~/.noddsay-deployed; echo
git -C ~/noddsaywebpage ls-remote origin refs/heads/master; cat ~/.noddsay-web-deployed
docker exec jenkins ssh -T -i /var/jenkins_home/.ssh/deploy_key -o BatchMode=yes -o StrictHostKeyChecking=accept-new ubuntu@172.17.0.1
docker exec jenkins ssh -T -i /var/jenkins_home/.ssh/deploy_web_key -o BatchMode=yes -o StrictHostKeyChecking=accept-new ubuntu@172.17.0.1
```

`deploy skip: already at ...`과 `웹 배포 건너뜀: 이미 ...`이 나오면 정상이다. 처음 접속 때 `Permanently added '172.17.0.1'`이 함께 나온다. 웹 키 시험 전에 [웹사이트 배포](#웹사이트-배포)의 스크립트와 성공 기록(`~/.noddsay-web-deployed`)이 준비돼 있어야 한다.

### 배포 Job과 웹훅

1. Jenkins 관리 > Plugins에서 **GitLab** 플러그인을 설치한다. 의존 플러그인 `Jersey 3 API`가 함께 설치돼야 로드된다(Installed plugins에 `Failed to load … jersey3-api`가 보이면 그것만 다시 설치).
2. 새 Item `noddsay-deploy`(Pipeline)을 만든다.
   - Triggers: **Build when a change is pushed to GitLab** → Push Events만 남기고 나머지 이벤트는 해제한다. 고급에서 Allowed branches를 **Filter branches by name** → Include `master`로 제한하고 Secret token을 생성한다. 이 칸은 입력 확인 때 `HTTP 500`(`This project does not use git`)을 보여 주지만 저장·동작에는 문제없다(이 Job은 저장소를 받지 않아 확인할 브랜치 목록이 없다).
   - Pipeline script:

   ```groovy
   pipeline {
       agent any
       options {
           disableConcurrentBuilds()
           timeout(time: 20, unit: 'MINUTES')
       }
       stages {
           stage('Deploy') {
               steps {
                   sh 'ssh -T -i /var/jenkins_home/.ssh/deploy_key -o BatchMode=yes -o StrictHostKeyChecking=accept-new ubuntu@172.17.0.1'
               }
           }
       }
   }
   ```

   저장 후 **Build Now**로 `deploy skip` 또는 `deploy ok`, `Finished: SUCCESS`를 확인한다.
3. GitLab 프로젝트 Settings > Webhooks에 URL `https://k15a206.p.ssafy.io/jenkins/project/noddsay-deploy`, 2번의 Secret token, Push events(Wildcard pattern `master`), SSL 검증 사용으로 등록한다. Secret token은 저장소·문서·채팅에 쓰지 않는다.
4. 웹훅의 Test > Push events가 `HTTP 200`이면 연결과 토큰은 맞다. 시험 이벤트는 기본 브랜치(`develop`)로 오므로 Jenkins 로그에 `Source branch develop … is not allowed`가 남고 빌드는 생기지 않는 것이 정상이다. 실제 확인은 다음 `master` 병합에서 빌드 원인이 `GitLabWebHookCause`인 빌드가 생기는지로 한다.
5. 웹 Job: GitHub 웹훅 서명용 비밀값을 Jenkins 관리 > Credentials에 `Secret text`(ID `github-webhook-secret`)로 만들고, Jenkins 관리 > System > GitHub > 고급 > **Shared secrets**에 지정한다(SHA-256). 값은 서버에서 `openssl rand -hex 32`로 만들고 저장소·문서·채팅에 쓰지 않는다.
6. 새 Item `noddsay-web-deploy`(Pipeline)을 만든다.
   - General: **GitHub project** → `https://github.com/<team>/noddsaywebpage/`
   - Triggers: **GitHub hook trigger for GITScm polling**
   - Pipeline script(첫 단계 `git`은 Jenkins가 지켜볼 저장소·브랜치를 알게 하는 용도다. 빌드는 서버의 `deploy-web.sh`가 한다):

   ```groovy
   pipeline {
       agent any
       options {
           disableConcurrentBuilds()
           timeout(time: 15, unit: 'MINUTES')
       }
       stages {
           stage('Source') {
               steps {
                   git url: 'https://github.com/<team>/noddsaywebpage.git', branch: 'master'
               }
           }
           stage('Deploy') {
               steps {
                   sh 'ssh -T -i /var/jenkins_home/.ssh/deploy_web_key -o BatchMode=yes -o StrictHostKeyChecking=accept-new ubuntu@172.17.0.1'
               }
           }
       }
   }
   ```

   저장 후 **Build Now**를 한 번 꼭 실행한다. 이 첫 빌드가 있어야 웹훅이 이 Job을 찾는다.
7. GitHub 저장소 Settings > Webhooks에 Payload URL `https://k15a206.p.ssafy.io/jenkins/github-webhook/`(끝 `/` 포함), `application/json`, 5번의 비밀값, SSL verification, **Just the push event**로 등록한다. Recent Deliveries의 `ping`이 200이고 Jenkins 로그에 `PING webhook received`가 남으면 된다. URL 칸에 다른 글자가 붙지 않았는지 본다(`failed to connect to host`). 수정 후에는 Redeliver로 다시 보낸다.
8. 웹 Job은 웹훅이 오면 GitHub `master`를 마지막 빌드의 커밋과 비교해 바뀌었을 때만 빌드한다. 그래서 실패한 커밋을 Redeliver해도 다시 빌드되지 않는다. 실패하면 원인을 고친 뒤 **Build Now**를 누른다.
9. 보호 브랜치: GitHub `master`는 **Require a pull request before merging**(승인 수는 해제, 혼자서도 병합 가능), GitLab `master`·`develop`은 push **No one**, merge **Maintainers**. 웹훅을 켠 뒤에는 `master` push가 곧 운영 배포다.

### 롤백

1. Jenkins의 `noddsay-deploy` 화면에서 **Disable Project**를 눌러 롤백하는 동안 자동 배포를 멈춘다. 멈추지 않으면 다음 push가 잘못된 코드를 다시 배포한다. Disable은 이미 실행 중인 빌드를 멈추지 않으므로 진행 중인 빌드가 끝날 때까지 기다린다.
2. 직전 성공 이미지로 되돌리고 `deployed`도 같은 이미지로 맞춘 뒤 readiness를 확인한다.

   ```bash
   cd ~/S15P31A206/infra
   docker tag noddsay-api:previous noddsay-api:latest && docker tag noddsay-api:previous noddsay-api:deployed
   docker compose up -d --no-build api
   curl -s http://127.0.0.1:8080/actuator/health/readiness
   ```

   `noddsay-api:previous`가 없다는 오류(`No such image`)가 나면 되돌아갈 이전 이미지가 없는 상태다. 최초 배포 직후 등이다.

3. 원인을 고친 `hotfix-*`(또는 revert)가 `master`에 병합되면 Job을 **Enable**하고 **Build Now**를 한 번 실행한다. Disable 동안 들어온 웹훅은 버려진다. 성공 기록(`~/.noddsay-deployed`)은 지우지 않는다. 수정 커밋이 `backend`를 바꾸므로 이 실행이 다시 빌드해 배포한다. revert 없이 원인을 고쳤다면 Enable 후 서버에서 `rm ~/.noddsay-deployed && ~/S15P31A206/infra/scripts/deploy.sh`를 실행한다.

이미지 롤백은 코드만 되돌린다. 이미 적용된 Flyway 마이그레이션이 이전 코드와 맞지 않으면 [운영 DB 복원](#운영-db-복원-장애-시)으로 배포 직전 백업을 복원한다. 웹이 새 API를 쓰는 릴리스였다면 API보다 **웹을 먼저** 되돌린다.

웹 롤백:

1. `noddsay-web-deploy`를 **Disable Project**로 멈춘다(실행 중인 빌드가 있으면 끝날 때까지 기다린다).
2. `rsync -a --delete /var/www/web.prev/ /var/www/web/`
3. `~/.noddsay-web-deployed`는 그대로 둔다. 지우면 Enable 뒤 첫 실행이 문제의 커밋을 다시 배포한다.
4. 고친 커밋이 GitHub `master`에 병합되면 Enable → Build Now. 고친 커밋 없이 같은 커밋을 다시 올릴 때만 `rm ~/.noddsay-web-deployed` → Enable → Build Now. 롤백 뒤에는 `web`과 `web.prev`가 같아져 한 번 더 되돌릴 수 없다.

GitLab 플러그인은 커밋 메시지에 `[ci-skip]`이 있으면 빌드하지 않는다. Jenkins가 멈췄을 때는 서버에서 `~/S15P31A206/infra/scripts/deploy.sh`나 `~/deploy-web.sh`를 직접 실행한다(둘 다 잠금이 있어 Jenkins와 겹치지 않는다). [배포](#배포)의 수동 명령은 백업·readiness 확인·성공 기록이 없으므로 자동 배포를 쓰기 시작한 뒤에는 쓰지 않는다.

### 테스트 서버 (develop)

`develop` 병합을 같은 서버의 별도 스택에 자동 배포한다. 팀 테스트용이며 운영과 DB·계정·이미지를 공유하지 않는다.

| 항목 | 운영 | 테스트 |
| --- | --- | --- |
| 브랜치·클론 | `master`, `~/S15P31A206` | `develop`, `~/S15P31A206-dev` |
| 주소 | `/api/v1/` → 8080 | `/dev/api/v1/` → 8081 |
| 컨테이너 | `noddsay-db`, `noddsay-api` | `noddsay-dev-db`, `noddsay-dev-api` |
| DB | 5432, 볼륨 `noddsay-postgres-data` | 5433, 볼륨 `noddsay-dev-postgres-data` |
| 배포 키·Job | `deploy_key`, `noddsay-deploy` | `deploy_key_dev`, `noddsay-deploy-dev` |
| 백업 | 매일 04:00 + 배포 직전, `~/backups/db/` | 배포 직전만, `~/backups/noddsay-dev-db/` |

`deploy.sh`가 `develop`에 병합된 뒤 한 번 구성한다. `master` 전환과 무관하게 먼저 할 수 있다.

1. 서버 Nginx에 `infra/nginx/default.conf`의 `location /dev/api/v1/` 블록을 `/api/v1/` 블록 아래에 넣고 `sudo nginx -t && sudo systemctl reload nginx`로 적용한다.
2. 클론과 `.env`를 만든다. Deploy Token은 운영 클론 때 저장돼 있어 묻지 않는다.

   ```bash
   cd ~ && git clone --filter=blob:none --sparse --branch develop https://lab.ssafy.com/s15-final/S15P31A206.git S15P31A206-dev
   cd ~/S15P31A206-dev && git sparse-checkout set backend infra docs
   (set -e; cd ~/S15P31A206-dev/infra; test ! -e .env; cp .env.example .env; chmod 600 .env
    sed -i "s/^DB_PASSWORD=.*/DB_PASSWORD=$(openssl rand -hex 24)/" .env
    sed -i -E 's/^#(DEPLOY_BRANCH|COMPOSE_PROJECT_NAME|API_PORT|DB_PORT)=/\1=/' .env)
   grep -E '^(DEPLOY_BRANCH|COMPOSE_PROJECT_NAME|API_PORT|DB_PORT)=' ~/S15P31A206-dev/infra/.env
   ```

   괄호 안은 테스트 클론에 `.env`가 이미 있으면 아무것도 바꾸지 않고 멈춘다. 마지막 명령은 정확히 `DEPLOY_BRANCH=develop`, `COMPOSE_PROJECT_NAME=noddsay-dev`, `API_PORT=8081`, `DB_PORT=5433` 네 줄이어야 한다. 값에 따옴표·공백·주석을 붙이지 않는다. Google 로그인은 loopback 방식이라 운영과 같은 클라이언트를 쓴다. 필요하면 `sed -i '/^GOOGLE_CLIENT_/d' ~/S15P31A206-dev/infra/.env && grep '^GOOGLE_CLIENT_' ~/S15P31A206/infra/.env >> ~/S15P31A206-dev/infra/.env`로 옮긴다.

3. 첫 배포를 직접 실행한다. DB 컨테이너도 `deploy.sh`가 만든다.

   ```bash
   ~/S15P31A206-dev/infra/scripts/deploy.sh
   ```

   `deploy ok none -> <커밋>`이 나오면 `curl -s -o /dev/null -w "%{http_code}\n" https://k15a206.p.ssafy.io/dev/api/v1/users/me`가 401이어야 한다.

4. 배포 키를 등록한다. 주의사항은 [배포 키 등록](#배포-키-등록)과 같다.

   ```bash
   docker exec jenkins sh -c 'mkdir -p -m 700 /var/jenkins_home/.ssh && ssh-keygen -q -t ed25519 -N "" -C jenkins-deploy-dev -f /var/jenkins_home/.ssh/deploy_key_dev'
   cp ~/.ssh/authorized_keys ~/.ssh/authorized_keys.bak-dev && sed -i -e '$a\' ~/.ssh/authorized_keys
   echo "restrict,from=\"172.17.0.0/16\",command=\"/home/ubuntu/S15P31A206-dev/infra/scripts/deploy.sh\" $(cat /home/ubuntu/jenkins-data/.ssh/deploy_key_dev.pub)" >> ~/.ssh/authorized_keys
   docker exec jenkins ssh -i /var/jenkins_home/.ssh/deploy_key_dev -o BatchMode=yes -o StrictHostKeyChecking=accept-new ubuntu@172.17.0.1
   ```

5. [배포 Job과 웹훅](#배포-job과-웹훅)과 같은 방법으로 Job `noddsay-deploy-dev`를 만든다. 다른 점은 Allowed branches `develop`, 별도 Secret token, Pipeline의 키 파일 `/var/jenkins_home/.ssh/deploy_key_dev`다. GitLab 웹훅은 URL `https://k15a206.p.ssafy.io/jenkins/project/noddsay-deploy-dev`, 브랜치 `develop`으로 하나 더 등록한다.

- 테스트 스택에 `docker compose`를 직접 실행할 때는 항상 `-p noddsay-dev`를 붙인다. `.env`의 프로젝트 이름이 잘못되면 `deploy.sh`는 배포를 거부하지만, 붙이지 않은 수동 명령은 운영 컨테이너를 다시 만들 수 있다.
- Unity는 처음 `AppSession.Configure`를 부른 값으로 서버를 정한다. 지금은 `StartScreen_River` 씬의 `EntryFlow.apiUrl`이 먼저 실행되고, `noddsay-api.json`·`AppSession.DefaultApiUrl`도 운영 주소를 갖고 있다. 테스트 서버 주소는 `https://k15a206.p.ssafy.io/dev/api/v1`이며, 빌드 종류에 따라 이 주소를 고르는 방법은 Unity 쪽에서 한 곳으로 정한다. 테스트 주소를 `master`에 병합하지 않는다.
- 웹 로그인(Story 126)은 쿠키 `__Host-noddsay-web`(경로 `/`)와 Google 웹 콜백이 `/api/v1` 기준이라 운영과 겹친다. 백엔드에서 설정으로 분리하기 전까지 테스트 서버에서 웹 로그인은 쓰지 않는다.
- 문제가 생기면 `develop`에 revert를 병합해 다시 배포한다. 그 전에 바로 되돌려야 하면 Job `noddsay-deploy-dev`를 Disable하고 아래를 실행한 뒤, revert 병합 후 Enable과 Build Now를 한다. 성공 기록 `~/.noddsay-dev-deployed`는 지우지 않는다.

  ```bash
  cd ~/S15P31A206-dev/infra
  docker tag noddsay-dev-api:previous noddsay-dev-api:latest && docker tag noddsay-dev-api:previous noddsay-dev-api:deployed
  docker compose -p noddsay-dev up -d --no-build api
  curl -s http://127.0.0.1:8081/actuator/health/readiness
  ```

## 상태 확인

| 확인 | 명령 | 정상 |
| --- | --- | --- |
| 컨테이너 | `docker compose ps` | `noddsay-db`가 healthy, `noddsay-api`가 실행 중 |
| API 준비 상태 | `curl -s http://127.0.0.1:8080/actuator/health/readiness` | `{"status":"UP"}` |
| 외부 경로 | `curl -s -o /dev/null -w "%{http_code}\n" https://k15a206.p.ssafy.io/api/v1/users/me` | 401 (API 미실행 시 502) |
| API 로그 | `docker compose logs --tail 100 api` | 오류 없음 |
| 인증서 갱신 | `sudo certbot renew --dry-run` | simulated renewals succeeded |
| DB 외부 차단 | 노트북에서 `Test-NetConnection k15a206.p.ssafy.io -Port 5432` | `TcpTestSucceeded : False` |

### 인증 요청 제한 (접속자 IP별)

교육장처럼 같은 공인 IP를 공유해도 개인별 인증·조회 한도를 나눠 사용한다. 인증 POST·Google 콜백은 IP당 600회/분(`AUTH_REQUESTS_PER_MINUTE`), 웹 POST·콜백은 검증된 계정/익명 세션당 60회/분을 추가 적용한다. 일반 웹 GET은 개인당 120회와 IP당 3,000회의 별도 한도로 계산한다. 세션 없는 조회는 IP당 120회, 로그인 실패는 대상 이메일당 10회/분이다. 성공·오류 응답 모두 해당 요청 카운터에 포함하며, 비밀번호 재설정의 계정 오류도 예외가 아니다.

- 여섯 환경변수, 세션 검증, Google 콜백, 초기화 정책과 배포 절차는 [공유 IP 요청 제한](request-limits.md)을 따른다. 운영의 임시 `AUTH_REQUESTS_PER_MINUTE=600`은 새 개인 한도와 함께 유지한다. 이를 60으로 되돌리면 같은 IP의 여러 사용자가 다시 막힌다.
- 비밀번호 로그인은 DB 연결을 반환한 뒤 최대 4개씩 계산한다. 최대 64개가 DB 연결 없이 기다리고, 대기 30초 초과/대기 공간 포화는 503이다. 새 환경변수 없이 적용되며 경합 처리·EC2 동시 로그인 검증과 클라이언트 시간 제한은 [로그인 트랜잭션 안내](login-transactions.md)를 참고한다.
- `.env` 변경은 컨테이너 재생성이 필요하다. 자동 배포를 사용 중이면 `infra/scripts/deploy.sh`의 DB 백업·빌드·readiness 절차로 반영한다. 새 코드 배포 전에 개인 보호 없이 IP 상한만 올리는 것을 영구 대책으로 삼지 않는다.
- Nginx는 외부 `X-Forwarded-For`를 실제 접속 주소로 덮어쓰고, native Tomcat은 신뢰 프록시만 허용한다. API 포트는 외부에 공개하지 않는다. IP 상한은 같은 NAT 전체가 공유하므로 실제 동시 사용 인원·429·DB 지연을 관찰해 조정한다.
- 로컬 50명 동시 HTTP 검증은 `SharedIpWebRateLimitIntegrationIT`, IP 상한과 Google 콜백 검증은 `SharedIpCeilingIntegrationIT`에서 수행한다. 기존 `ForwardedIpIntegrationIT`, `UntrustedForwardedIpIntegrationIT`, `PasswordResetRateLimitIntegrationIT`의 명시적인 IP 60회 테스트는 작은 테스트 설정으로 남긴다. 운영 기본값이 60이라는 뜻은 아니다.

운영 프록시 검증은 사용자 없는 시간에만 진행한다. 인증 IP 상한이 600인 배포에서는 같은 분 안에 `POST /api/v1/auth/login`에 빈 JSON을 601회 보내면 600회는 422, 마지막은 429여야 한다. 요청마다 임의 전달 헤더를 바꿔도 우회되지 않아야 하며, 다른 공인 IP에서 한 번 보낸 요청은 422여야 한다. 환경값이 다르면 설정 한도+1회로 조정한다. 실제 교육장 50대 브라우저·운영 EC2 용량 검증은 로컬 정책 테스트와 별도로 기록한다.

## 내부 테스트 빌드 업로드

올리는 동안 잘린 파일이 받아지지 않게 임시 이름으로 올린 뒤 이름을 바꾼다.

```bash
scp -i K15A206T.pem noddsay-win64.zip ubuntu@k15a206.p.ssafy.io:/var/www/download/noddsay-win64.zip.part
ssh -i K15A206T.pem ubuntu@k15a206.p.ssafy.io "mv /var/www/download/noddsay-win64.zip.part /var/www/download/noddsay-win64.zip"
```

`https://k15a206.p.ssafy.io/download/noddsay-win64.zip`에서 받는다. 목록 보기는 꺼져 있어 `/download/`는 403이다. 웹사이트 다운로드 버튼이 이 주소를 쓰며, 파일이 없으면 "출시 준비 중"을 보여 주고 파일을 올리면 웹을 다시 배포하지 않아도 켜진다.

## 웹사이트 배포

웹사이트는 GitHub `<team>/noddsaywebpage`의 `master`를 서버에서 빌드해 `/var/www/web`에 둔다. 2026-11-10부터 `master` push 때 Jenkins `noddsay-web-deploy`가 [웹 배포 키](#배포-키-등록)로 `~/deploy-web.sh`를 실행한다(2026-11-04의 "자동 배포 대상 아님" 결정을 2026-11-09에 바꿈. 실제 push 배포는 2026-11-10 1.2.0에서 확인). 백엔드 API가 바뀌는 배포라면 백엔드를 먼저 배포한다([자동 배포](#자동-배포-jenkins)의 순서).

`deploy-web.sh`는 잠금(`~/.noddsay-web-deploy.lock`)으로 Jenkins와 손 실행이 겹치지 않게 하고, 성공 기록(`~/.noddsay-web-deployed`)과 같은 커밋이면 빌드하지 않는다. 같은 커밋을 두 번 배포하면 `web.prev`(되돌리기용)가 같은 버전으로 덮이기 때문이다. 기록은 반영이 끝난 뒤에만 쓰므로, 실패한 커밋은 다음 실행이 다시 빌드한다.

처음 한 번:

```bash
git clone https://github.com/<team>/noddsaywebpage.git ~/noddsaywebpage
sudo mkdir -p /var/www/web /var/www/web.prev && sudo chown ubuntu:ubuntu /var/www/web /var/www/web.prev
cat > ~/deploy-web.sh <<'EOF'
#!/usr/bin/env bash
# noddsay 웹사이트 배포: GitHub master를 받아 Docker(node)로 빌드하고 /var/www/web에 반영한다.
# 바로 전 배포본은 /var/www/web.prev에 남긴다(되돌리기: rsync -a --delete /var/www/web.prev/ /var/www/web/).
# Jenkins(noddsay-web-deploy)가 SSH 강제 명령으로 실행한다. 손으로 실행해도 된다.
# - 동시에 두 개가 돌지 않게 잠근다.
# - 마지막으로 배포한 커밋(~/.noddsay-web-deployed)과 같으면 빌드하지 않는다. 같은 커밋을 다시 배포해 web.prev를 덮어쓰는 것을 막는다.
set -euo pipefail
REPO="$HOME/noddsaywebpage"
TARGET=/var/www/web
PREV=/var/www/web.prev
RECORD="$HOME/.noddsay-web-deployed"
exec 9>"$HOME/.noddsay-web-deploy.lock"
flock -n 9 || { echo "$(date -Is) 웹 배포 실패: 다른 웹 배포가 실행 중"; exit 1; }
cd "$REPO"
# fd 9(잠금)는 git에 넘기지 않는다. git이 뒤에서 정리 작업(auto gc)을 돌리면 그 프로세스가 잠금을 쥐어 다음 배포가 막힌다.
git fetch --quiet origin master 9>&-
git checkout --quiet master 9>&-
git merge --ff-only --quiet origin/master 9>&-
COMMIT=$(git rev-parse HEAD)
if [ -f "$RECORD" ] && [ "$(cat "$RECORD")" = "$COMMIT" ]; then
  echo "$(date -Is) 웹 배포 건너뜀: 이미 ${COMMIT:0:7}"
  exit 0
fi
docker run --rm --user "$(id -u):$(id -g)" -e HOME=/tmp -v "$REPO":/app -w /app node:24-slim \
  sh -c 'npm ci --no-audit --no-fund && npm run build'
rsync -a --delete "$TARGET/" "$PREV/"
rsync -a --delete "$REPO/dist/" "$TARGET/"
echo "$COMMIT" > "$RECORD"
echo "$(date -Is) 배포 완료: ${COMMIT:0:7} -> $TARGET"
EOF
chmod +x ~/deploy-web.sh
```

이미 웹이 배포된 서버에 이 스크립트를 처음 넣을 때는, 지금 `/var/www/web`이 `~/noddsaywebpage`의 `HEAD`로 만든 것임을 확인한 뒤 그 커밋을 기록에 한 번 적는다(`git -C ~/noddsaywebpage rev-parse HEAD > ~/.noddsay-web-deployed`). 적지 않으면 첫 자동 실행이 같은 커밋을 다시 빌드해 `web.prev`를 덮는다. 빈 서버라면 기록 없이 첫 실행이 배포한다.

손으로 배포할 때(Jenkins가 멈췄을 때): `nohup ~/deploy-web.sh > ~/deploy-web.log 2>&1 &` 후 `tail -f ~/deploy-web.log`. Nginx 설정은 `infra/nginx/default.conf`의 `location /`·`location /assets/`이며, 웹 파일을 먼저 올린 뒤 Nginx를 바꾼다. 되돌리기는 [롤백](#롤백)의 웹 롤백을 따른다.

## 설정 되돌리기

Nginx 설정을 바꾸기 전에 `sudo cp /etc/nginx/sites-available/default ~/nginx-default.bak`으로 백업한다. `sudo nginx -t`가 실패하면 reload하지 않고 백업으로 되돌린다.

## DB 백업

- Story: [S15P31A206-83](https://ssafy.atlassian.net/browse/S15P31A206-83)
- `infra/scripts/backup-db.sh`가 `noddsay-db`에서 `pg_dump -Fc`로 백업해 `~/backups/db/noddsay-날짜-시각.dump`(권한 600)에 저장한다. 7일이 지난 파일은 지운다.
- DB 계정·비밀번호는 컨테이너 환경변수를 쓰며 명령줄·로그에 남기지 않는다.
- 백업은 같은 서버 디스크에 있다. 서버 자체를 잃으면 백업도 함께 잃는다. 외부 보관은 후속 작업이다.

cron으로 매일 04:00 KST에 실행한다. 서버 시간대는 UTC이므로 19:00으로 등록한다.

```bash
chmod +x ~/S15P31A206/infra/scripts/backup-db.sh
(crontab -l 2>/dev/null; echo '0 19 * * * /home/ubuntu/S15P31A206/infra/scripts/backup-db.sh >> /home/ubuntu/backups/backup.log 2>&1') | crontab -
crontab -l
```

수동 실행과 결과 확인:

```bash
~/S15P31A206/infra/scripts/backup-db.sh
ls -l ~/backups/db/ && tail -n 5 ~/backups/backup.log
```

### 복원 테스트

운영 DB를 건드리지 않고 같은 컨테이너의 임시 DB(`restore_check`)에 복원해 확인한 뒤 지운다.

```bash
latest=$(ls -t ~/backups/db/noddsay-*.dump | head -n 1)
docker exec noddsay-db sh -c 'createdb -U "$POSTGRES_USER" restore_check'
docker exec -i noddsay-db sh -c 'pg_restore -U "$POSTGRES_USER" -d restore_check --no-owner' < "$latest"
docker exec noddsay-db sh -c 'psql -U "$POSTGRES_USER" -d restore_check -c "\dt noddsay.*"'
docker exec noddsay-db sh -c 'dropdb -U "$POSTGRES_USER" restore_check'
```

`noddsay` 스키마의 테이블 목록이 보이면 통과다.

### 운영 DB 복원 (장애 시)

운영 데이터를 덮어쓰므로 팀에 알린 뒤 실행한다. 복원 전에 현재 상태를 한 번 더 백업한다. 자동 배포를 쓰는 중이면 먼저 Jenkins `noddsay-deploy`를 Disable하고, 복원과 확인이 끝나면 Enable한다.

```bash
~/S15P31A206/infra/scripts/backup-db.sh
cd ~/S15P31A206/infra && docker compose stop api
docker exec noddsay-db sh -c 'dropdb -U "$POSTGRES_USER" --force "$POSTGRES_DB" && createdb -U "$POSTGRES_USER" "$POSTGRES_DB"'
docker exec -i noddsay-db sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB"' < ~/backups/db/복원할파일.dump
docker compose start api
```

복원 후 [상태 확인](#상태-확인)의 readiness와 외부 401을 확인한다.

### 검증 결과 (2026-10-27)

- 수동 실행: `noddsay-20261027-061722.dump` 11,753바이트, 권한 `-rw-------`
- 복원 테스트: `restore_check`에 복원 후 `noddsay` 스키마 테이블 5개(`access_tokens`, `accounts`, `auth_sessions`, `refresh_tokens`, `teams`) 확인, 임시 DB 삭제
- cron: `0 19 * * *` 등록 확인. 첫 자동 실행 결과는 `~/backups/backup.log`에서 확인한다
- 7일 보관 삭제: 로컬에서 10일 지난 파일이 삭제되고 최근 파일은 남는 것을 확인. 서버에서는 첫 백업 후 8일째부터 동작한다

## 구현 상태

| 완료 | 남은 작업 |
| --- | --- |
| 스왑, Docker, UFW, Nginx, HTTPS·자동 갱신, http→https 전환 | DB 백업 외부 보관 |
| PostgreSQL 18.6, 외부 5432 차단 확인 | |
| Jenkins 자동 배포: GitLab(API)·GitHub(웹) 웹훅, 배포 키 2개, 실제 master 병합 배포 확인 (2026-11-10, 1.2.0) | |
| `/api/v1/` 프록시, `/download/`, 웹사이트(`/`) 배포 (2026-11-05, 0.1.0) | |
| 백엔드 첫 배포 (`infra/compose.yaml`) | 배포 실패 알림 |
| DB 일일 백업 (서버 디스크, 7일 보관) | |
| 로컬 4인 전환 서버 배포 (Flyway V11~V16) | |
| Jenkins 설치, `/jenkins/` 프록시, 배포 스크립트 | 테스트 서버(develop) 서버 구성 |

## 검증 기록

| 날짜 | 대상 | 결과 |
| --- | --- | --- |
| 2026-10-26 | HTTPS·Nginx·DB | `certbot renew --dry-run` 성공, http→https 301, `/download/` 200, API 미실행 상태 `/api/v1/` 502, 외부 5432 `TcpTestSucceeded : False` |
| 2026-10-27 | 백엔드 첫 배포 (`develop` `d0f9ce2`) | `noddsay-db` healthy, `noddsay-api` 실행, 서버 내부 readiness `{"status":"UP"}` 200, 외부 `GET /api/v1/users/me` 401. 2026-10-26의 임시 DB(`nodyssey-db`)와 볼륨은 삭제했고 데이터는 없었다 |
| 2026-10-27 | 인증 요청 제한 | 서버에서 61회 요청 후 다른 IP(노트북)의 요청도 `429`. 모든 사용자가 분당 60회를 공유함을 확인 ([S15P31A206-64](https://ssafy.atlassian.net/browse/S15P31A206-64)) |
| 2026-10-27 | Nginx 전달 헤더 | `X-Forwarded-For`·`Proto`·`Host`·`Port` 설정 반영, `nginx -t` 통과. 검증 1번(요청마다 다른 위조 `X-Forwarded-For`로 61회): `422` 60회 후 `429`. 검증 2번은 백엔드 `forward-headers-strategy: native` 배포 후 실행 |
| 2026-10-27 | develop 리허설 배포 (`ee6295b` = develop `a9f2d08` + 게임 설정 전달) | 배포 전 DB 백업, `GAME_RESPONSE_KEY`를 서버 `.env`에 추가, `docker compose up -d --build`로 게임 API 21개·Flyway V4~V10 반영. 인증 제한 검증 2번: 서버 61회 후 `429`인 같은 분 안에 다른 네트워크(노트북) `422`. 접속자 IP별 제한 확인 ([S15P31A206-98](https://ssafy.atlassian.net/browse/S15P31A206-98), [S15P31A206-124](https://ssafy.atlassian.net/browse/S15P31A206-124)) |
| 2026-11-02 | 로컬 4인 전환 배포 (`develop` `63638f2`, 백엔드는 `92ec00e`와 동일) | 배포 전 수동 백업 `noddsay-20261102-022020.dump`, 롤백용 이미지 태그 `noddsay-api:rollback-ee6295b`. 서버 클론을 `develop` 브랜치로 전환 후 `docker compose up -d --build`. Flyway V11~V16이 PostgreSQL 18.6에서 성공, readiness `UP`. 외부: `/users/me` 401, 빈 로그인 422, `/maps`·`/characters` 토큰 없이 401, `/leaderboards`·`/rooms` 410, `/client-releases/latest` 404. 계정 0, 활성 맵 0, 캐릭터 6 |
| 2026-11-02 | Jenkins 설치 | `127.0.0.1:9090`, `/jenkins/` 프록시 반영 후 `nginx -t` 통과. 익명 `/jenkins/`·`/jenkins/api/json` 403, `/jenkins/signup` 404. 미러에서 받은 Pipeline Graph View 1078이 Jenkins 2.585 요구로 실패해 1053으로 설치 |
| 2026-11-09 | Nginx `/api/v1/` (1.0.0 배포) | `client_max_body_size 6m` 추가, `proxy_read_timeout` 30s→60s(219 동시 로그인 대기). 적용 전 2MB PUT `413`, 적용 후 `401`. `nginx -T`: 콜백 30s, `/api/v1/` 60s, `/jenkins/` 90s |
| 2026-11-09 | Jenkins 배포 키·웹 배포 스크립트 | 키 2개를 강제 명령으로 등록(이전 `authorized_keys`는 `~/backups/authorized_keys.<시각>`)하고 새 창 `.pem` 로그인 확인. `~/deploy-web.sh`를 잠금·성공 기록판으로 교체(이전본 `~/backups/deploy-web.sh.<시각>`), 떠 있는 웹 커밋 `6142f93…`을 확인한 뒤 `~/.noddsay-web-deployed`에 한 번 직접 기록. 키 시험 `deploy skip: already at 77fe51f0…`, `웹 배포 건너뜀: 이미 6142f93` |
| 2026-11-10 | Jenkins 자동 배포 | 미러에서 `jersey3-api`가 `HTTP 525`로 실패해 GitLab 플러그인이 로드되지 않음 → 업데이트 사이트를 공식으로 바꿔 설치. 두 Job의 Build Now 모두 `SUCCESS`(건너뜀). GitHub `ping` 200(Jenkins `PING webhook received`), GitLab Test 200(Jenkins 로그 `Source branch develop or target branch develop is not allowed`). `release-1.1.1` → `master` 병합 때 `noddsay-deploy` #2가 `GitLabWebHookCause`로 실행되어 `deploy skip`, 기록 `789c8a79…` |
| 2026-11-10 | 1.2.0 자동 배포 (API·웹) | GitLab !167(`release-1.2.0` → `master`, `ec3d911f`) 병합 때 `noddsay-deploy` #3이 GitLab push로 실행: `backup ok …/noddsay-20261110-081656.dump`, `deploy ok 789c8a79… -> ec3d911f…`. Flyway 26 그대로(마이그레이션 없음), readiness `UP`, previous = 1.1.0 이미지. 이어서 GitHub PR #10(`15553c2`) 병합 때 `noddsay-web-deploy` #2가 GitHub push로 실행: `배포 완료: 15553c2 -> /var/www/web`(웹 첫 실제 push 배포). 태그 push로는 두 Job 모두 다시 돌지 않음 ([S15P31A206-265](https://ssafy.atlassian.net/browse/S15P31A206-265)) |

## 카메라 진단 원본 (S15P31A206-215)

[카메라 진단 운영 절차](../api/camera-logs.md)를 따른다. 요약은 PostgreSQL, 원본은 운영/개발 별도 camera-log-data 볼륨(EC2 디스크)에 둔다. 최대 90일 일일 정리, 서버 반납 후 미보존, 조회는 SSH. 기본 용량 상한 10GiB/최소 여유 5GiB는 배포 전 실제 디스크 여유를 확인해 조정한다. Nginx API·개발 API 경로에 6MiB multipart 한도를 적용한다. Unity 수집 설정 기본값은 OFF다.

## 모션 개선 후보 (S15P31A206-288)

[후보 API·복구 계약](motion-improve-api.md)을 따른다. V28(카메라 저장 병목 개선)을 먼저 반영하고 V29를 적용한다. DB 백업 후 API, 웹 순서로 배포한다. 기존 카메라/경기 로그는 변경하지 않는다.

서버와 PC에 동일한 무작위 비밀값 `MOTION_IMPROVE_PC_TOKEN`을 설정한다(예: 비밀번호 관리 도구로 32바이트 이상 생성). 서버 `.env`는 기존 서버 전용 파일에 저장하고 권한을 제한한다. Compose가 API 컨테이너에 전달한다. **웹 VITE_ 환경변수에 넣지 않는다.** 미설정 시 PC API만 503으로 닫히며 기존 게임과 개발자 로그인은 그대로 동작한다.

`MOTION_IMPROVE_GITLAB_PROJECT_URL` 기본값은 `https://lab.ssafy.com/s15-final/S15P31A206`. 실제 후보 MR 프로젝트를 바꿀 때만 변경한다. 서버에는 GitLab 토큰이 필요하지 않다. PC 담당은 revision·mr-claim 절차를 적용한 후 연동하며, 기존 로컬 approvals.json과 서버를 동시에 승인 원본으로 쓰지 않는다.
