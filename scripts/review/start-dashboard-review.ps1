param(
    [string]$WebPath = (Join-Path $PSScriptRoot '..\..\..\dev-dashboard-web'),
    [string]$DbUrl = 'jdbc:postgresql://127.0.0.1:5432/noddsay_gameplay_dev',
    [string]$JavaHome = 'C:\Users\SSAFY\Desktop\PJT가보자\자율\.local4-tools\jdk\zulu21.54.107-ca-jdk21.0.13-win_x64',
    [switch]$RestartApi
)
$ErrorActionPreference = 'Stop'
$gameRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$webRoot = (Resolve-Path $WebPath).Path
$env:JAVA_HOME = $JavaHome
$env:JAVA_TOOL_OPTIONS = '-Djava.net.preferIPv4Stack=true'
Write-Host 'Building the local review API...'
Push-Location (Join-Path $gameRoot 'backend')
try {
    & .\mvnw.cmd -q -DskipTests package
    if ($LASTEXITCODE -ne 0) { throw 'Backend build failed. See the Maven output.' }
} finally { Pop-Location }
$outputRoot = Join-Path $gameRoot 'unity\Artifacts\Dashboard248'
New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
$env:DB_URL = $DbUrl
$env:DB_USERNAME = 'noddsay'
$env:DB_PASSWORD = 'local-test'
function New-ReviewKey {
    $bytes = New-Object byte[] 32
    $random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $random.GetBytes($bytes); return [BitConverter]::ToString($bytes).Replace('-','') }
    finally { $random.Dispose() }
}
$env:SIGNUP_CODE_KEY = New-ReviewKey
$env:PASSWORD_RESET_CODE_KEY = New-ReviewKey
$env:SERVER_ADDRESS = '127.0.0.1'
$env:SERVER_PORT = '18081'
$env:WEB_ORIGIN = 'http://localhost:5178'
$env:WEB_SECURE_COOKIE = 'false'
$apiJar = Join-Path $outputRoot 'dashboard-api.jar'
$processFile = Join-Path $outputRoot 'processes.json'
$previous = if (Test-Path -LiteralPath $processFile) { Get-Content -Raw -LiteralPath $processFile | ConvertFrom-Json } else { $null }
$listener = Get-NetTCPConnection -LocalPort 18081 -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
if ($listener) {
    $running = Get-CimInstance Win32_Process -Filter "ProcessId=$($listener.OwningProcess)"
    if (!$RestartApi -or !$previous -or $previous.apiPid -ne $listener.OwningProcess -or !$running.CommandLine.Contains($apiJar)) {
        throw 'Port 18081 is in use. Use -RestartApi only for this script-owned review API.'
    }
    Stop-Process -Id $listener.OwningProcess
    Wait-Process -Id $listener.OwningProcess -Timeout 15 -ErrorAction SilentlyContinue
}
Copy-Item -LiteralPath (Join-Path $gameRoot 'backend\target\backend-0.0.1-SNAPSHOT.jar') -Destination $apiJar
$api = Start-Process -FilePath (Join-Path $JavaHome 'bin\java.exe') -ArgumentList @('-Djava.net.preferIPv4Stack=true','-jar',('"'+$apiJar+'"')) -WorkingDirectory $gameRoot -WindowStyle Hidden -RedirectStandardOutput (Join-Path $outputRoot 'api.log') -RedirectStandardError (Join-Path $outputRoot 'api-error.log') -PassThru
$env:API_PROXY_TARGET = 'http://127.0.0.1:18081'
$webListener = Get-NetTCPConnection -LocalPort 5178 -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
if ($webListener) {
    if (!$previous -or $previous.webPid -ne $webListener.OwningProcess) { throw 'Port 5178 belongs to another process.' }
    $web = Get-Process -Id $webListener.OwningProcess
} else {
    $web = Start-Process -FilePath (Get-Command node).Source -ArgumentList 'node_modules/vite/bin/vite.js --host localhost --port 5178 --strictPort' -WorkingDirectory $webRoot -WindowStyle Hidden -RedirectStandardOutput (Join-Path $outputRoot 'web.log') -RedirectStandardError (Join-Path $outputRoot 'web-error.log') -PassThru
}
@{ apiPid=$api.Id;webPid=$web.Id } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $outputRoot 'processes.json')
Write-Host "Local API PID $($api.Id); web PID $($web.Id). Logs: $outputRoot"
Write-Host 'Open http://localhost:5178/dev-dashboard after the API has started.'
