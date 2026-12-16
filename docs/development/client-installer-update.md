# 게임 설치 프로그램과 앱 안 필수 업데이트

[S15P31A206-264](https://ssafy.atlassian.net/browse/S15P31A206-264). 1.3.0부터 게임은 zip 대신 설치 프로그램 `noddsay-setup-<버전>.exe`로 배포한다. 웹 게임 시작으로 열린 게임은 서버에 등록된 최신 버전과 다르면 업데이트해야 시작할 수 있다. 백엔드 변경은 없다(기존 `GET /api/v1/client-releases/latest`).

## 사용자 흐름

| 상황 | 동작 |
| --- | --- |
| 처음 받기 | 웹 "게임 다운로드" → `noddsay-setup-<버전>.exe` 실행 → `%LocalAppData%\Programs\noddsay`에 설치(관리자 권한 없음), 시작 메뉴, `noddsay://` 등록. 코드 서명이 없어 Windows SmartScreen이 뜨면 "추가 정보 → 실행" |
| 게임 시작, 최신 버전 | 웹 게임 시작 → 버전 확인 → 기존 웹 계정 연결 → 게임 |
| 게임 시작, 다른 버전 | "새 버전이 나왔어요" → [업데이트] → 내려받기(진행률) → 크기·SHA-256 확인 → 설치 진행 창 → 새 게임이 같은 게임 시작 요청으로 다시 열림. 요청 유효 시간(3분)이 지났으면 실패 안내 후 웹이 열리고 게임 시작을 다시 누른다 |
| 시작 메뉴로 직접 실행 | 지금처럼 웹사이트를 열고 종료 |
| 제거 | Windows 설정 → 앱 → noddsay. 로그인·로그 대기열(`%USERPROFILE%\AppData\LocalLow\A206\noddsay`)은 남는다 |

- 버전 확인은 계정 연결(bind) **전에** 한다. bind는 요청을 그 프로세스의 PKCE에 묶어서, 먼저 하면 업데이트된 게임이 같은 요청을 쓸 수 없다.
- 서버 버전과 **다르면**(높든 낮든) 업데이트한다. 서버 활성 최신 줄이 기준이라 롤백 때 게임도 내려간다.
- 확인 실패(네트워크, 시간 초과 10초, 활성 릴리스 없음)나 설치할 수 없는 줄(zip 주소, 다른 호스트, 형식 오류)이면 막지 않고 진행한다.
- 같은 업데이트는 한 번만 시도한다. 설치 뒤에도 버전이 다르면 `%TEMP%\noddsay-update\pending.txt` 기록으로 알아채고 "웹사이트에서 설치 파일을 다시 받아 주세요"로 안내한다.
- 에디터와 개발 빌드는 확인하지 않는다(`WebLaunchGate.Required`).

## 코드와 파일

| 위치 | 역할 |
| --- | --- |
| `Assets/_Project/Scripts/Networking/ClientUpdate.cs` | 판단(`NeedsUpdate`, `IsInstallable`), 내려받기(리다이렉트 거부, 30초 무응답 실패, 크기 상한, SHA-256), 설치 인자, 반복 방지(`PendingMarker`). UnityEngine을 쓰지 않아 `unity/tests/UnityApi`에서 검사한다 |
| `Assets/_Project/Scripts/Core/ClientUpdateGate.cs` | 버전 확인·안내·진행률, 설치 프로그램 실행 후 종료. `WebLaunchGate`가 bind 직전에 실행한다 |
| `Assets/_Project/Scripts/Core/LaunchScreen.cs`, `Assets/_Project/Resources/LaunchScreen/` | 게임 UI가 뜨기 전 화면(업데이트·웹사이트 연결)의 모습: 시작 화면 배경(`MenuRiver` 사본 1600x900), 게임 로고(사본 1200x616), Jua 글꼴, 카드·진행 막대·버튼(IMGUI). 배경·로고를 바꾸면 이 사본도 바꾼다(4의 배수 크기로 해야 압축된다). 빌드 증가 약 3.4MB |
| `Assets/_Project/Editor/ProjectSetup.cs` | `noddsay > Build Windows`: 빌드 전 `Builds/Windows` 비우기, 빌드 후 `Builds/build-info.json`(version, apiBaseUrl, commit) |
| `unity/installer/noddsay.iss` | Inno Setup 6 설정. `AppId`는 바꾸지 않는다(바뀌면 업데이트가 아니라 새 앱이 된다) |
| `unity/installer/build-installer.ps1` | 설치 파일 만들기. 버전·API 주소·빌드 시각을 확인하고 SHA-256·크기를 출력 |

설치 인자(게임이 넘김): `/SILENT /NOCANCEL /NORESTART /CLOSEAPPLICATIONS /LOG="…" /LAUNCH="noddsay://launch?requestId=…"`. 진행 창은 보이되 [취소]는 없다(설치 중 취소하면 지운 `noddsay_Data`가 되살아나지 않는다). `/LAUNCH`가 `noddsay://launch?`로 시작할 때만 설치 뒤 그 주소로 게임을 연다.

## 설치 파일 만들기 (내 PC)

1. Inno Setup 6이 없으면 설치한다: `winget install --id JRSoftware.InnoSetup -e --scope user`
2. `ProjectSettings`의 `bundleVersion`을 출시 버전(`x.y.z`)으로 맞춘다. 서버에 등록할 버전과 정확히 같아야 한다.
3. `Assets/_Project/Resources/noddsay-api.json`이 운영 주소(`https://k15a206.p.ssafy.io/api/v1`)인지 확인한다.
4. Unity에서 `noddsay > Build Windows`(Build Profiles 창으로 빌드하지 않는다: `build-info.json`이 갱신되지 않아 스크립트가 멈춘다).
5. 저장소 루트에서:

```powershell
powershell -ExecutionPolicy Bypass -File unity\installer\build-installer.ps1
```

`unity\Builds\Installer\noddsay-setup-<버전>.exe`와 `sha256`·`size`가 출력된다. 약 3분, 1.1.1 기준 zip 432MB → 설치 파일 327MB.

## 운영 등록

설치 파일은 **버전마다 다른 이름**으로 올리고 덮어쓰지 않는다. 등록한 파일은 지우지 않는다(롤백 때 이전 줄이 가리킨다).

```powershell
# 내 PC (pem이 있는 폴더에서)
scp -i K15A206T.pem <저장소>\unity\Builds\Installer\noddsay-setup-1.3.0.exe ubuntu@k15a206.p.ssafy.io:/var/www/download/noddsay-setup-1.3.0.exe.part
```

```bash
# 서버: 해시·크기가 내 PC 출력과 같은지 본 뒤 이름을 바꾼다(-n: 이미 있으면 덮어쓰지 않음)
cd /var/www/download && sha256sum noddsay-setup-1.3.0.exe.part && stat -c %s noddsay-setup-1.3.0.exe.part
mv -n noddsay-setup-1.3.0.exe.part noddsay-setup-1.3.0.exe && ls -l noddsay-setup-1.3.0.exe
# 공개 주소로 받은 파일도 같은지
curl -s https://k15a206.p.ssafy.io/download/noddsay-setup-1.3.0.exe | sha256sum
```

```bash
# 등록: 이 순간부터 모든 게임이 업데이트한다. SHA·SIZE는 위에서 확인한 값
docker exec -i noddsay-db sh -c 'exec psql -X -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"' <<< "INSERT INTO noddsay.client_releases(platform, architecture, version, download_url, sha256, size_bytes, published_at, active) VALUES ('WINDOWS', 'X64', '1.3.0', 'https://k15a206.p.ssafy.io/download/noddsay-setup-1.3.0.exe', 'SHA', SIZE, now(), true);"
curl -s 'https://k15a206.p.ssafy.io/api/v1/client-releases/latest?platform=WINDOWS&architecture=X64'; echo
```

- 서버는 **활성 줄 중 가장 높은 버전**을 준다. 이전 버전 줄은 끄지 않고 둔다.
- 버전은 `x.y.z`, 주소는 `https://`만 등록된다(V9 CHECK). 같은 버전은 다시 등록할 수 없다(기본 키) → 고친 빌드는 다음 패치 버전으로 낸다.
- 웹 다운로드 버튼은 이 줄의 `downloadUrl`을 쓰므로 웹 배포 없이 설치 파일로 바뀐다.

## 롤백

새 줄을 끈다. 이전 활성 줄이 최신이 되고, 게임은 "다른 버전"으로 보고 그 버전으로 내려간다(설치 파일이 `ignoreversion`으로 덮어쓴다).

```bash
docker exec -i noddsay-db sh -c 'exec psql -X -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"' <<< "UPDATE noddsay.client_releases SET active=false WHERE platform='WINDOWS' AND architecture='X64' AND version='1.3.1';"
```

- **1.3.0 자체는 롤백할 수 없다.** 1.3.0 줄을 끄면 1.1.1 zip 줄이 최신이 되는데, 게임은 zip을 설치할 수 없는 줄로 보고 1.3.0 그대로 진행한다(웹 버튼만 zip으로 돌아간다). 1.3.0 문제는 1.3.1로 고쳐 낸다.
- 1.3.0 이후 게임이 쓰는 API를 바꾸는 백엔드 롤백은 게임 버전과 맞는지 먼저 본다(예: 1.3.0 게임은 `teamName`을 보내므로 1.1.0 API로 되돌리면 경기 기록이 400으로 거절된다).

## 이전 zip 사용자 (1.0.0·1.1.1)

업데이트 기능이 없으므로 웹에서 설치 파일을 한 번 받는다. 설치하면 `noddsay://`가 새 위치로 바뀐다. 옛 압축 폴더의 exe를 직접 실행하면 `noddsay://`가 옛 exe로 돌아가 게임 시작이 옛 버전을 열므로, 옛 폴더는 지워도 된다(웹 안내: "예전에 zip으로 받은 게임 폴더는 이제 지워도 돼요").

## 로컬 왕복 시험

운영 앱·웹에 영향 없이 0.0.1 → 0.0.2 업데이트와 롤백을 확인한다.

1. [운영과 같은 버전으로 로컬 실행](backend-guide.md#운영과-같은-버전으로-로컬-실행)으로 API(8081)를 띄우고, 웹을 로컬(5173)로 띄워 그 API에 붙인다.
2. 커밋하지 않고 `noddsay-api.json`을 `http://localhost:8081/api/v1`로, `bundleVersion`을 `0.0.1`로 바꿔 `Build Windows` → `build-installer.ps1 -Test`. `0.0.2`도 같은 방법으로 만든다.
3. 두 설치 파일을 운영 서버 `/var/www/download/noddsay-setup-0.0.1.exe`, `…0.0.2.exe`로 올린다(시험 중 https 주소가 필요. 운영 DB에는 등록하지 않으므로 운영 앱·웹 버튼에는 영향 없음).
4. 로컬 DB에 0.0.1 줄을 넣고 0.0.1을 설치 → 0.0.2 줄을 넣는다 → 로컬 웹에서 게임 시작 → 업데이트 → 0.0.2로 같은 요청 진입. 0.0.2 줄을 끄고 다시 게임 시작 → 0.0.1로 내려간다.
5. 정리: noddsay 제거, 운영 서버의 0.0.x 파일 삭제, `noddsay-api.json`·`bundleVersion` 되돌리기(`git status`로 확인), 원래 쓰던 게임을 한 번 직접 실행해 `noddsay://` 재등록.

## 검증 기록

| 날짜 | 대상 | 결과 |
| --- | --- | --- |
| 2026-11-10 | `unity/tests/UnityApi` | 판단·경로·호스트·포트·형식, 내려받기(정상, SHA 불일치, 크기 초과, 302, 404, 무응답, 헤더 전·받는 중 닫기 취소), 반복 방지, 정리 범위 포함 185개 통과. Unity DLL 참조 컴파일(ClientUpdateGate·WebLaunchGate·ProjectSetup) 오류 0 |
| 2026-11-10 | 설치 프로그램(1.1.1 빌드로 만든 시험 파일) | 조용한 설치·재설치·제거, `*_DoNotShip`·`*_ButDontShipItWithYourGame` 제외, `noddsay://`·시작 메뉴·앱 목록 등록과 제거 후 삭제, `/LAUNCH`가 다른 주소면 실행 안 함·게임 시작 주소면 그 인자로 실행 |
| 2026-11-10 | Mono 6.13(Unity와 같은 계열) `Process.Start` | 공백이 든 폴더의 exe와 따옴표 인자(`/LOG="…"`)를 그대로 실행 |
| 2026-11-10 | 로컬 왕복(develop `a0e63d1e` + 이 변경, 시험 빌드 0.0.1·0.0.2, 로컬 API 8081, 운영 `/download/`의 시험 설치 파일) | **업데이트 0.0.1→0.0.2**: 안내 → 내려받기·검증 → `/SILENT` 설치 24초 → 같은 요청으로 0.0.2 실행, 반복 방지 기록 삭제. [업데이트]를 늦게 눌러 요청이 12초 먼저 만료돼 실패 안내로 끝남(설계대로). **롤백 0.0.2→0.0.1**(0.0.2 줄 끔): 안내 → 327MB 17초 → 설치 23초 → 같은 요청으로 bind·승인·로그인(CONSUMED), [업데이트]부터 진입까지 약 52초. 설치 뒤 시작 때 이전 설치 파일 정리 |

## 알려진 문제

- **(정정) "Chrome이 예전 zip 게임만 연다"고 보였던 것(2026-11-10)**: 문제가 아니었다. 시험 설치 파일을 자동화 도구(Claude) 안에서 실행했는데, 그 도구의 레지스트리 쓰기가 실제 Windows에 반영되지 않아 실제 `noddsay://` 등록은 예전 zip 그대로였고 Chrome은 그 등록을 따랐다. 2026-11-11 연호가 웹에서 받아 직접 설치하자 Chrome에서 설치한 게임이 열렸고, 다른 PC에서도 같았다. 설치·`noddsay://` 등록 시험은 사람이 직접 설치해서 하고, 등록 확인은 그 PC의 PowerShell `reg query HKCU\Software\Classes\noddsay\shell\open\command /ve`로 한다.
