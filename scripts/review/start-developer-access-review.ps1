param(
    [string]$WebPath = (Join-Path $PSScriptRoot '..\..\..\developer-access-web'),
    [string]$JavaHome = $env:JAVA_HOME,
    [string]$DbUrl = 'jdbc:postgresql://127.0.0.1:5432/noddsay_gameplay_dev',
    [string]$DbPassword = $env:DB_PASSWORD,
    [int]$ApiPort = 18082,
    [int]$WebPort = 5180,
    [switch]$Restart
)
$ErrorActionPreference = 'Stop'
if (!$JavaHome -or !$DbPassword) { throw 'Set JAVA_HOME and DB_PASSWORD for the local review database first.' }
if ($DbUrl -notmatch '^jdbc:postgresql://(127\.0\.0\.1|localhost):[0-9]+/noddsay_gameplay_dev$') { throw 'This script only uses the loopback review database.' }
$gameRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$webRoot = (Resolve-Path $WebPath).Path
$outputRoot = Join-Path $gameRoot 'Artifacts\DeveloperAccess'
New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
$env:JAVA_HOME = $JavaHome
$env:JAVA_TOOL_OPTIONS = '-Djava.net.preferIPv4Stack=true'
Push-Location (Join-Path $gameRoot 'backend')
try { & .\mvnw.cmd -q -DskipTests package; if ($LASTEXITCODE -ne 0) { throw 'API build failed' } }
finally { Pop-Location }
$apiJar = Join-Path $outputRoot 'developer-access-api.jar'
$vite = Join-Path $webRoot 'node_modules\vite\bin\vite.js'
$processFile = Join-Path $outputRoot 'processes.json'
$previous = if (Test-Path -LiteralPath $processFile) { Get-Content -Raw -LiteralPath $processFile | ConvertFrom-Json } else { $null }
foreach ($target in @(@{port=$ApiPort;key='apiPid';path=$apiJar},@{port=$WebPort;key='webPid';path=$vite})) {
    $listener = Get-NetTCPConnection -LocalPort $target.port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$listener) { continue }
    $running = Get-CimInstance Win32_Process -Filter "ProcessId=$($listener.OwningProcess)"
    if (!$Restart -or !$previous -or $previous.($target.key) -ne $listener.OwningProcess -or !$running.CommandLine.Contains($target.path)) { throw "Port $($target.port) is owned by another process or -Restart is missing." }
    Stop-Process -Id $listener.OwningProcess
    Wait-Process -Id $listener.OwningProcess -Timeout 15 -ErrorAction SilentlyContinue
}
$env:DB_URL = $DbUrl; $env:DB_USERNAME = 'noddsay'; $env:DB_PASSWORD = $DbPassword
$env:SIGNUP_CODE_KEY = [Guid]::NewGuid().ToString('N')+[Guid]::NewGuid().ToString('N')
$env:PASSWORD_RESET_CODE_KEY = [Guid]::NewGuid().ToString('N')+[Guid]::NewGuid().ToString('N')
$env:SERVER_ADDRESS = '127.0.0.1'; $env:SERVER_PORT = "$ApiPort"
$env:WEB_ORIGIN = "http://localhost:$WebPort"; $env:WEB_SECURE_COOKIE = 'false'
Copy-Item -LiteralPath (Join-Path $gameRoot 'backend\target\backend-0.0.1-SNAPSHOT.jar') -Destination $apiJar
$api = Start-Process -FilePath (Join-Path $JavaHome 'bin\java.exe') -ArgumentList @('-Djava.net.preferIPv4Stack=true','-jar',('"'+$apiJar+'"')) -WorkingDirectory $gameRoot -WindowStyle Hidden -RedirectStandardOutput (Join-Path $outputRoot 'api.log') -RedirectStandardError (Join-Path $outputRoot 'api-error.log') -PassThru
@{apiPid=$api.Id;webPid=$null} | ConvertTo-Json | Set-Content -LiteralPath $processFile
$env:API_PROXY_TARGET = "http://127.0.0.1:$ApiPort"
$web = Start-Process -FilePath (Get-Command node).Source -ArgumentList @(('"'+$vite+'"'),'--host','localhost','--port',"$WebPort",'--strictPort') -WorkingDirectory $webRoot -WindowStyle Hidden -RedirectStandardOutput (Join-Path $outputRoot 'web.log') -RedirectStandardError (Join-Path $outputRoot 'web-error.log') -PassThru
@{apiPid=$api.Id;webPid=$web.Id} | ConvertTo-Json | Set-Content -LiteralPath $processFile
Write-Host "API PID $($api.Id); web PID $($web.Id). Open http://localhost:$WebPort/developer-access after startup."
