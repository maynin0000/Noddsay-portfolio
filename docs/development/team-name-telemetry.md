# 경기 시작 팀명 스냅샷 (S15P31A206-261)

`GameplayLogRecorder.Begin`에서 현재 MatchSession의 두 팀명을 읽어 고정하고, `LiveGameplayRecorder.Begin`이 같은 문자열을 복사한다. 최종 결과와 3초 주기 누적 로그의 `teams[].teamName`이 동일하다. 경기 중 UI 이름 변경은 해당 경기 기록을 바꾸지 않고 다음 경기에 반영된다. MatchSession이 없는 직접 테스트 씬은 null(미수집)을 보낸다. 기존 팀 번호/완주 시계/로그 재전송 방식은 유지한다.

**API 260을 먼저 반영해야 한다.** 구 API는 teamName을 알 수 없는 필드로 거절하므로 새로운 Unity 빌드를 먼저 배포하지 않는다. 별도 DB 마이그레이션은 없다. 새 경기부터만 실제 입력한 이름이 저장된다.

## 검증 방법

Unity 6000.6.7f1, API 260이 실행된 로컬 검증 서버, 검증 계정 JSON(`email`, `password`)을 준비한다. 자격 증명은 저장소 밖에 둔다.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File scripts/review/start-team-name-review.ps1 -CredentialsPath '<검증 계정 JSON 절대 경로>'
```

기본 API는 `http://127.0.0.1:18083/api/v1`이며 loopback만 허용한다. `-Stage Stage02_Desert`도 선택할 수 있다. 스크립트가 실제 Unity Play 모드에서 authored stage를 자동 조작하며 다음을 검사한다.

1. 시작 시 한강 노젓기 / 사막 탐험대 이름이 기록된다.
2. 경기 중 UI 이름을 바꿔도 완료 경기 final/live의 이름은 유지된다.
3. 실제 완주 판정·아이템 사용·충돌 이벤트·종료 로그 HTTP 수신 확인.
4. 다음 경기는 변경한 이름을 저장하고 중단 시에도 final/live 이름이 일치한다.

인벤토리·임시 충돌체는 검증 fixture이며 입력은 AUTOMATED_TEST다. 실제 사람/카메라 품질 테스트를 대체하지 않는다. 로그는 `unity/Artifacts/TeamName261`, 스냅샷/결과는 `unity/Artifacts/Dashboard248/<Stage>/`에 저장한다. API 260의 `verify-live-dashboard.py --stage Stage01_River`로 DB·CSV를 대조할 수 있다.

## 검증 결과 (2026-11-10)

사용자가 스크립트를 실행한 뒤 실제 Stage01_River Play가 PASS로 종료됐다. 시작 당시 한강 노젓기 / 사막 탐험대 이름은 경기 중 수정 이후에도 유지됐고, 다음 중단 경기에는 다음 경기 이름 / 사막 탐험대로 저장됐다. 실제 완주 시간은 69,595ms / 75,750ms, 중단 경기는 양쪽 미완주(null)다.

브라우저에서 플레이 중 상태와 네 자리 입력 갱신을 확인했다. 종료 뒤 다운로드한 두 경기의 CSV와 Unity final/live 원본 JSON·DB를 `verify-live-dashboard.py --stage Stage01_River`로 대조해 PASS를 확인했다. 총 적용 젓기 419회(전진 415 + 후진 4), 동작 성공 29 / 시간 초과 1, 아이템 사건 17건, 충돌 10건이다.

검증 증거는 위 ignored Artifacts 경로에만 저장한다. Unity 최초 임포트가 만든 무관한 video meta 공백 변경과 .vsconfig는 커밋하지 않는다. API의 팀명 저장·변경 방지·구버전 호환·CSV는 260 단위/통합 테스트에서도 검증했다. MR은 생성만 하고 승인·병합하지 않는다.
