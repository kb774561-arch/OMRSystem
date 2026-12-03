# Closes the internet link made by share-link.ps1. Other programs and other links are left alone.
$root = Split-Path $PSScriptRoot -Parent
$f = Join-Path $root 'logs\share-pids.txt'
if (Test-Path $f) {
  foreach ($id in (Get-Content $f -Raw).Trim().Split(',')) {
    $p = Get-Process -Id $id -ErrorAction SilentlyContinue
    if ($p -and $p.ProcessName -in 'BMPatel.Api', 'cloudflared') { Stop-Process -Id $id -Force }
  }
  Remove-Item $f
  'Sharing stopped.'
}
Remove-Item (Join-Path $root 'CURRENT_LINK.txt') -ErrorAction SilentlyContinue
