param([switch]$SkipBuild,[switch]$RestartApi)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$workspace = Split-Path (Split-Path $repo -Parent) -Parent
$web = Join-Path $workspace '.worktrees/motion-contract-web'
$javaHome = Join-Path $workspace '.local4-tools/jdk/zulu21.54.107-ca-jdk21.0.13-win_x64'
$python = Join-Path $workspace '.local4-tools/python/Scripts/python.exe'
$artifacts = Join-Path $repo 'Artifacts/MotionContract'
New-Item -ItemType Directory -Path $artifacts -Force | Out-Null
$reviewJar = Join-Path $artifacts 'backend-review.jar'
if ($RestartApi) {
    $pidFile = Join-Path $artifacts 'api.pid'
    if (!(Test-Path -LiteralPath $pidFile)) { throw 'No review API ownership record exists.' }
    $reviewPid = [int](Get-Content -LiteralPath $pidFile)
    $ownedApi = Get-CimInstance Win32_Process -Filter "ProcessId=$reviewPid"
    if ($ownedApi) {
        $oldJar = Join-Path $repo 'backend/target/backend-0.0.1-SNAPSHOT.jar'
        if ($ownedApi.Name -ne 'java.exe' -or !($ownedApi.CommandLine.Contains($oldJar) -or $ownedApi.CommandLine.Contains($reviewJar))) { throw 'PID does not belong to this review API. No process was stopped.' }
        Stop-Process -Id $reviewPid
        Wait-Process -Id $reviewPid -ErrorAction SilentlyContinue
    }
}
if (Get-NetTCPConnection -LocalPort 18089 -State Listen -ErrorAction SilentlyContinue) { throw 'Review API port 18089 is occupied.' }
$webRunning = Get-NetTCPConnection -LocalPort 5189 -State Listen -ErrorAction SilentlyContinue
if ($webRunning) {
    $webPidFile = Join-Path $artifacts 'web.pid'
    if (!$RestartApi -or !(Test-Path -LiteralPath $webPidFile) -or $webRunning.OwningProcess -ne [int](Get-Content -LiteralPath $webPidFile)) { throw 'Web port 5189 is occupied by another process.' }
}
$env:JAVA_HOME=$javaHome
$env:Path="$javaHome/bin;$env:Path"
$env:JAVA_TOOL_OPTIONS='-Djava.net.preferIPv4Stack=true'
$env:DB_URL='jdbc:postgresql://127.0.0.1:55488/motioncontract_review'
$env:DB_USERNAME='noddsay'
$env:DB_PASSWORD=''
$env:SERVER_ADDRESS='127.0.0.1'
$env:SERVER_PORT='18089'
$env:WEB_ORIGIN='http://localhost:5189'
$env:WEB_SECURE_COOKIE='false'
$env:CAMERA_LOG_DIRECTORY=Join-Path $artifacts 'camera-logs'
$env:CAMERA_LOG_CLEANUP_ENABLED='false'
$env:MOTION_IMPROVE_PC_TOKEN='local-motion-contract-review-only'
$env:API_PROXY_TARGET='http://127.0.0.1:18089'
$env:PYTHONIOENCODING='utf-8'
& $python (Join-Path $PSScriptRoot 'seed-motion-contract-review.py') --database-only
if ($LASTEXITCODE -ne 0) { throw 'Local test PostgreSQL on 127.0.0.1:55488 is required.' }
if (!$SkipBuild) {
    Push-Location (Join-Path $repo 'backend')
    try { & ./mvnw.cmd -q -DskipTests package; if ($LASTEXITCODE -ne 0) { throw 'API build failed' } }
    finally { Pop-Location }
}
Copy-Item -LiteralPath (Join-Path $repo 'backend/target/backend-0.0.1-SNAPSHOT.jar') -Destination $reviewJar -Force
$apiArgs = @('-jar', ('"' + $reviewJar + '"'))
$api = Start-Process -FilePath (Join-Path $javaHome 'bin/java.exe') -ArgumentList $apiArgs -WorkingDirectory $repo -RedirectStandardOutput (Join-Path $artifacts 'api.log') -RedirectStandardError (Join-Path $artifacts 'api.err') -WindowStyle Hidden -PassThru
$api.Id | Set-Content -LiteralPath (Join-Path $artifacts 'api.pid')
$ready=$false
for ($attempt=0; $attempt -lt 45; $attempt++) {
    try { $health=Invoke-RestMethod -Uri 'http://127.0.0.1:18089/actuator/health/readiness'; if ($health.status -eq 'UP') { $ready=$true; break } } catch {}
    Start-Sleep -Seconds 1
}
if (!$ready) { throw "Review API did not become ready. Inspect $artifacts/api.log" }
& $python (Join-Path $PSScriptRoot 'seed-motion-contract-review.py')
if ($LASTEXITCODE -ne 0) { throw 'Review fixture setup failed' }
if (!$webRunning) {
    $node=(Get-Command node.exe).Source
    $webProcess=Start-Process -FilePath $node -ArgumentList @('node_modules/vite/bin/vite.js','--host','127.0.0.1','--port','5189','--strictPort') -WorkingDirectory $web -RedirectStandardOutput (Join-Path $artifacts 'web.log') -RedirectStandardError (Join-Path $artifacts 'web.err') -WindowStyle Hidden -PassThru
    $webProcess.Id | Set-Content -LiteralPath (Join-Path $artifacts 'web.pid')
}
Write-Host "Local API PID $($api.Id). Web port 5189 is ready."
Write-Host 'Open http://localhost:5189/dev-dashboard?tab=motion-candidates'
Write-Host "Local test credentials: $artifacts/review-credentials.json"
