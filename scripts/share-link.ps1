# Makes a temporary internet link to the finished website. Only this site is shared;
# the database and the OMR reader stay on this computer. Stop it with stop-sharing.ps1.
# -Rebuild builds the newest version first.
param([switch]$Rebuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'publish\api'; $logs = Join-Path $root 'logs'
& (Join-Path $PSScriptRoot 'stop-sharing.ps1')
if ($Rebuild -or -not (Test-Path "$out\wwwroot\index.html")) {
  Push-Location "$root\frontend"; cmd /c "npm run build --silent >nul 2>&1"; if ($LASTEXITCODE) { throw 'The website did not build.' }; Pop-Location
  cmd /c "dotnet publish `"$root\backend\BMPatel.Api`" -c Release -o `"$out`" --nologo -v q > `"$logs\publish.txt`" 2>&1"
  if ($LASTEXITCODE) { throw 'The API did not build.' }
  if (Test-Path "$out\wwwroot") { Remove-Item -Recurse -Force "$out\wwwroot" }
  Copy-Item -Recurse "$root\frontend\dist" "$out\wwwroot"
}
# Production mode: no Swagger pages and no error details. The main API keeps processing the scans.
$env:ASPNETCORE_ENVIRONMENT = 'Production'; $env:ASPNETCORE_URLS = 'http://127.0.0.1:5200'; $env:Background__Enabled = 'false'
$api = Start-Process "$out\BMPatel.Api.exe" -WorkingDirectory $out -WindowStyle Hidden -PassThru -RedirectStandardOutput "$logs\share-api.txt" -RedirectStandardError "$logs\share-api-err.txt"
$ok = $false
for ($i = 0; $i -lt 60 -and -not $ok; $i++) { Start-Sleep 1; try { Invoke-WebRequest -UseBasicParsing 'http://127.0.0.1:5200/api/health' -TimeoutSec 3 | Out-Null; $ok = $true } catch {} }
if (-not $ok) { throw 'The shared site did not start. See logs\share-api.txt.' }
$exe = (Get-Command cloudflared -ErrorAction SilentlyContinue).Source
if (-not $exe) { $exe = 'C:\Program Files (x86)\cloudflared\cloudflared.exe' }
if (-not (Test-Path $exe)) { throw 'cloudflared was not found.' }
$tun = Start-Process $exe -WindowStyle Hidden -PassThru -ArgumentList 'tunnel', '--url', 'http://127.0.0.1:5200', '--no-autoupdate' -RedirectStandardError "$logs\share-link.txt" -RedirectStandardOutput "$logs\share-link-out.txt"
Set-Content "$logs\share-pids.txt" "$($api.Id),$($tun.Id)" -Encoding ascii
$link = $null
for ($i = 0; $i -lt 60 -and -not $link; $i++) { Start-Sleep 1; $m = [regex]::Match((Get-Content "$logs\share-link.txt" -Raw -ErrorAction SilentlyContinue), 'https://(?!api\.)[a-z0-9-]+\.trycloudflare\.com'); if ($m.Success) { $link = $m.Value } }
if (-not $link) { throw 'No link was made. See logs\share-link.txt.' }
Set-Content "$root\CURRENT_LINK.txt" $link -Encoding ascii
"LINK: $link"
