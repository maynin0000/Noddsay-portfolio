param(
    [Parameter(Mandatory=$true)][string]$CredentialsPath,
    [string]$ApiUrl = 'http://127.0.0.1:18083/api/v1',
    [string]$UnityPath = 'C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Unity.exe',
    [ValidateSet('Stage01_River','Stage02_Desert')][string]$Stage = 'Stage01_River'
)
$ErrorActionPreference = 'Stop'
$uri = [Uri]$ApiUrl
if (!$uri.IsLoopback) { throw 'Only a local review API is allowed.' }
$project = (Resolve-Path (Join-Path $PSScriptRoot '../../unity')).Path
$creds = Get-Content -LiteralPath $CredentialsPath -Raw | ConvertFrom-Json
if (!$creds.email -or !$creds.password) { throw 'Credentials JSON needs email and password.' }
$env:NODDSAY_REVIEW_API = $ApiUrl
$env:NODDSAY_REVIEW_EMAIL = $creds.email
$env:NODDSAY_REVIEW_PASSWORD = $creds.password
$env:NODDSAY_REVIEW_STAGE = $Stage
$env:NODDSAY_REVIEW_MODE = 'DASHBOARD'
$env:NODDSAY_REVIEW_TEAM_NAMES = '1'
$artifacts = Join-Path $project 'Artifacts/TeamName261'
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null
$log = Join-Path $artifacts ($Stage+'.log')
try {
    $process = Start-Process -FilePath $UnityPath -ArgumentList @('-batchmode','-projectPath',('"'+$project+'"'),'-executeMethod','Noddsay.Editor.GameplayLogPlayReview.RunBatch','-logFile',('"'+$log+'"')) -WindowStyle Hidden -PassThru
    Write-Output "Unity review PID $($process.Id). Log: $log"
} finally {
    Remove-Item Env:NODDSAY_REVIEW_EMAIL,Env:NODDSAY_REVIEW_PASSWORD -ErrorAction SilentlyContinue
}
