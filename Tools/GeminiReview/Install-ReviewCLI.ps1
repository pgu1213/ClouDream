# Download the pinned official CLI into the ignored local tools folder without modifying PATH.
$ErrorActionPreference = 'Stop'

$workspacePath = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$lock = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'cli-lock.json') -Raw | ConvertFrom-Json
$binaryDirectory = Join-Path $workspacePath '.utmp/GeminiReview'
$binaryPath = Join-Path $binaryDirectory 'agy.exe'

New-Item -ItemType Directory -Path $binaryDirectory -Force | Out-Null

if (-not (Test-Path -LiteralPath $binaryPath)) {
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -Uri $lock.binary_url -OutFile $binaryPath
}

$actualHash = (Get-FileHash -LiteralPath $binaryPath -Algorithm SHA512).Hash

if ($actualHash -ne $lock.sha512) {
    throw 'CLI checksum differs from cli-lock.json. Review the release before changing the lock.'
}

& $binaryPath --version

if ($LASTEXITCODE -ne 0) {
    throw 'CLI version check failed.'
}

Write-Output "Ready: $binaryPath"
