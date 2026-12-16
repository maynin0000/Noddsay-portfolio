# 새 UI Flow Play Mode smoke

운영 API나 실제 계정에 접근하지 않는 루프백 HTTP fixture 검사다. 실제 카메라/Google 동의 화면/게임 물리 검증과 구분한다.

1. **원본이 아닌 격리 Unity 프로젝트/복사본**을 준비한다. 저장소 권장 버전은 6000.6.7f1이다. 이 작업 PC에서는 6000.6.5f1로 검사했다.
2. 저장소의 Packages 설정과 UI Flow 의존성을 복사한다: `_Project/Scripts`, `_Project/Editor/UIFlow`, `_Project/StartScreen` 코드, `StartScreen/UI/Fonts`, `StartScreen/UI/Shaders`, `StartScreen/UI/Resources`, `Art/Textures/Characters`, `Art/Textures/UIFlow`, `Prefabs/UI/Screens`, `Scenes/Sandbox/Sandbox_UIFlow.unity`. GUID 참조를 유지하도록 `.meta`도 복사한다. 전체 프로젝트 복사본도 가능하다.
3. 이 디렉터리의 `UiFlowSmoke.cs`를 격리 프로젝트 `Assets/Editor/`에 복사한다.
4. 격리 프로젝트 루트에 빈 `UIFLOW_SMOKE_ONLY` 파일을 만든다. 테스트는 이 표식이 없으면 실행하지 않는다. 원본에 만들지 않는다.
5. Unity Editor로 아래를 실행한다. `-quit`은 사용하지 않는다. Play Mode 실행 후 스스로 종료한다.

```powershell
& $unityExe -batchmode -projectPath $isolatedProject -executeMethod UiFlowSmoke.Start -logFile $logPath
```

테스트는 격리 프로젝트의 회사/제품명을 `noddsay-test/uiflow-smoke`로 설정하여 계정 저장 위치를 분리한다. 씬의 주소를 임시 loopback 포트로, 웹캠을 꺼짐으로 바꾸고 저장한다. 원본 씬에서 실행하면 안 된다.

성공 로그: `UIFLOW_SMOKE_PASS checks=...`. 2026-11-02 원본은 24개 통과했으며 11-03 리뷰 시나리오 추가 후 전체 fixture 재실행은 Mono HttpListener 오류로 중단됐다. 과거 결과를 새 변경의 통과로 간주하지 않는다. `UiFlowEvidence`에는 1280×720 Canvas 렌더가 남는다. Canvas 렌더에는 IMGUI 계정 바/업적 저장 상태가 포함되지 않는다. 사진은 합성 2×2 PNG로 검사하며 실제 사람의 사진이 아니다.

## 리뷰 수정 검증 (2026-11-03)

- `UiFlowOfflineReviewSmoke.cs`를 격리 프로젝트 Assets/Editor에 복사하고 `-batchmode -nographics -disablePackageManager -executeMethod UiFlowOfflineReviewSmoke.Start`로 실행한다. HTTP/가입/카메라를 사용하지 않는다. 오류 문구·프리팹 뒤로가기·맵 복귀·카운트다운 취소·API 미접속 **12개 통과**. Headless 실행으로 시각적 배치는 검증하지 않는다.
- 순수 C# API 프로젝트에는 `ProgressQueueChecks`를 추가했다. 전체 **106개 통과**. 영구 실패 5종 이후 후속 저장, 재시도 동일 ID·본문, 취소·인증·소유자 변경, 20개 큐 해소를 검증한다.
- 실제 HTTP 검사는 별도의 폐기 가능한 로컬 PostgreSQL DB에 백엔드 마이그레이션 적용 후 `local-backend-fixture.sql`을 실행한다. `NODDSAY_LOCAL4_TEST_API_URL=http://127.0.0.1:18080/api/v1`을 설정하고 `dotnet run --project unity/tests/UnityApi/UnityApi.Tests.csproj`를 실행한다. `LiveLocal4Flow`가 임의 테스트 계정을 만들고 가입·로그인·카탈로그·업적·해금·로그아웃을 검사한다. **이 값에 운영 서버를 넣지 않는다.**
- 실제 Spring + PostgreSQL 16.14의 위 HTTP 검사는 통과했다. Unity 화면+실제 백엔드 검증과는 다르다. 추가 Unity 실제 백엔드 실행은 자동 승인 검토가 차단했다.
- 전체 `UiFlowSmoke`에는 영구 실패 표시·다음 판 성공·뒤로가기 검사를 추가했다. 이번 환경의 HttpListener SocketException(10014)을 해결한 뒤 재실행해야 한다. 카메라·3D·Google·6000.6.7f1 전체 빌드는 별도다.

검사 항목: 자체 가입/로그인, 콘텐츠 조회 실패/재조회, 잠금, API 응답 순서와 독립적인 캐릭터 매핑, 빈 맵, 맵 순환과 최신 상세, 실제 게임의 추적 게이트/연결 콜백, 아이템 사용/파훼, 사진 1장 제한, 결과 503 재시도와 동일 본문/ID, 해금, 다시하기/선택 유지, 사진 해제, 모의 경기 업적 차단, 로그아웃, 화면 이탈 후 늦은 로그인 차단.
