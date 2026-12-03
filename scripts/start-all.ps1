# Starts the database, the OMR worker, the API and the website in hidden windows.
# Open http://localhost:5180 afterwards. Use stop-all.ps1 to stop everything.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
New-Item -ItemType Directory -Force (Join-Path $root 'logs') | Out-Null
& (Join-Path $PSScriptRoot 'db-init.ps1')
# First start, or after a clean checkout: download what is missing.
if (-not (Test-Path "$root\omr-worker\.venv")) { python -m venv "$root\omr-worker\.venv"; cmd /c "`"$root\omr-worker\.venv\Scripts\python.exe`" -m pip install -q -r `"$root\omr-worker\requirements.txt`" 2>&1" }
if (-not (Test-Path "$root\frontend\node_modules")) { Push-Location "$root\frontend"; cmd /c "npm ci > `"$root\logs\npm.txt`" 2>&1"; $bad = $LASTEXITCODE; Pop-Location; if ($bad) { throw 'npm ci failed. See logs\npm.txt.' } }
function Test-Up($url) { try { Invoke-WebRequest -UseBasicParsing $url -TimeoutSec 3 | Out-Null; $true } catch { $false } }
function Wait-Up($name, $url) {
  for ($i = 0; $i -lt 120; $i++) { if (Test-Up $url) { "$name is running: $url"; return }; Start-Sleep 1 }
  throw "$name did not start. See the logs folder."
}
if (-not (Test-Up 'http://127.0.0.1:8100/health')) {
  Start-Process powershell -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSScriptRoot\start-worker.ps1`""
}
if (-not (Test-Up 'http://127.0.0.1:5100/api/health')) {
  $env:ASPNETCORE_ENVIRONMENT = 'Development'; $env:ASPNETCORE_URLS = 'http://127.0.0.1:5100'
  Start-Process cmd -WindowStyle Hidden -WorkingDirectory "$root\backend\BMPatel.Api" -ArgumentList '/c', 'dotnet run --no-launch-profile > ..\..\logs\api-console.txt 2>&1'
}
if (-not (Test-Up 'http://localhost:5180/')) {
  Start-Process cmd -WindowStyle Hidden -WorkingDirectory "$root\frontend" -ArgumentList '/c', 'npx vite > ..\logs\web.txt 2>&1'
}
Wait-Up 'OMR worker' 'http://127.0.0.1:8100/health'
Wait-Up 'API' 'http://127.0.0.1:5100/api/health'
Wait-Up 'Website' 'http://localhost:5180/'
