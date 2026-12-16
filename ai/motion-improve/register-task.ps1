# 밤 작업(nightly.ps1)을 Windows 작업 스케줄러에 등록한다. 지금 사용자로, 로그인해 있을 때 매일 -At 시각에 돈다.
#   powershell -NoProfile -ExecutionPolicy Bypass -File ai\motion-improve\register-task.ps1 -At 03:00
#   확인: Get-ScheduledTask -TaskName noddsay-motion-improve | Get-ScheduledTaskInfo
#   바로 한 번 돌리기: Start-ScheduledTask -TaskName noddsay-motion-improve
#   지우기: Unregister-ScheduledTask -TaskName noddsay-motion-improve -Confirm:$false
# Unity 에디터가 이 프로젝트를 열고 있으면 배치 벤치가 못 돈다. 퇴근할 때 에디터를 닫거나, Logs/motion-improve/config.json "project"에
# 벤치 전용 작업 폴더(git worktree)를 두고 "updateProject": true로 둔다.
param(
    [string]$At = "03:00",
    [string]$TaskName = "noddsay-motion-improve",
    [switch]$CreateMr
)
$ErrorActionPreference = "Stop"
$python = (Get-Command python -ErrorAction Stop).Source
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$script = Join-Path $PSScriptRoot "nightly.ps1"
$taskArgs = "-NoProfile -ExecutionPolicy Bypass -File `"$script`" -Python `"$python`""
if ($CreateMr) { $taskArgs += " -CreateMr" }
$action = New-ScheduledTaskAction -Execute "powershell.exe" -Argument $taskArgs -WorkingDirectory $repo
$trigger = New-ScheduledTaskTrigger -Daily -At $At
# -WakeToRun: 절전 중이면 깨워서 돈다(Windows 전원 설정상 충전기를 꽂았을 때만 깨움). 도는 동안 절전 막기는 motion_improve.py(keep_awake).
# 최신 대기(Modern Standby) 노트북은 깨운 뒤 바로 다시 대기로 들어가 작업이 멈췄다가 아침에 PC를 켤 때 이어진다(2026-11-17: 03:30 시작 → 08:58 이어짐).
# 그래서 시간 제한을 20시간으로 둔다(3시간이면 멈춰 있던 시간까지 세서 아침에 이어지자마자 작업 스케줄러가 끊음).
$settings = New-ScheduledTaskSettingsSet -WakeToRun -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 20)
Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings -Force `
    -Description "noddsay 모션 인식 자동 개선 밤 작업(ai/motion-improve). 기록: Logs/motion-improve/nightly.log" | Out-Null
Write-Output "등록했어요: $TaskName (매일 $At, python: $python, MR 만들기: $([bool]$CreateMr))"
