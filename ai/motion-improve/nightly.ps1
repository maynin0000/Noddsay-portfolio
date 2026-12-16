# 모션 인식 자동 개선 밤 작업(작업 스케줄러가 부름 — register-task.ps1). 기록: Logs/motion-improve/nightly.log
# 순서: 승인된 후보 MR → 새 로그 받기 · 인식률 리포트 → 기준 벤치 · 후보 만들기 → 후보 벤치 → 채택 규칙 · 승인 대기 등록
# 비밀값은 사용자 환경 변수로만 둔다(저장소 · 작업 폴더에 쓰지 않음):
#   NODDSAY_SSH_KEY  운영 로그를 받을 EC2 키 파일 경로(없으면 받아 둔 로그로 진행)
#   GITLAB_TOKEN     MR 만들기(api 권한, -CreateMr일 때만)
param(
    [string]$Python = "python",
    [switch]$CreateMr
)
$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
Set-Location $repo
$argList = @("-I", "-X", "utf8", (Join-Path $PSScriptRoot "motion_improve.py"), "nightly")
if ($CreateMr) { $argList += "--create-mr" }
& $Python @argList | Out-Null
exit $LASTEXITCODE
