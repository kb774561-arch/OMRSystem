<#  Creates and starts a private PostgreSQL cluster for BM Patel on port 5544.
    It does not touch any other PostgreSQL service on this computer.
    To use an existing server instead, skip this script and set
    ConnectionStrings__Default (see docs/DEPLOYMENT.md). #>
param([string]$PgBin = 'C:\Program Files\PostgreSQL\18\bin', [int]$Port = 5544)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$data = Join-Path $root 'database\pgdata'
$secret = Join-Path $root 'database\.dbpassword'
if (-not (Test-Path $secret)) {
  $b = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
  [IO.File]::WriteAllText($secret, ([Convert]::ToBase64String($b) -replace '[^A-Za-z0-9]', 'x'))
}
$pw = [IO.File]::ReadAllText($secret).Trim()
if (-not (Test-Path (Join-Path $data 'PG_VERSION'))) {
  & "$PgBin\initdb.exe" -D $data -U bmpatel -A scram-sha-256 --pwfile=$secret -E UTF8 --locale=C
  if ($LASTEXITCODE -ne 0) { throw 'initdb failed' }
  Add-Content -Encoding ascii (Join-Path $data 'postgresql.conf') "`nport = $Port`nlisten_addresses = '127.0.0.1'`n"
}
& "$PgBin\pg_isready.exe" -q -h 127.0.0.1 -p $Port
if ($LASTEXITCODE -ne 0) {
  Start-Process -FilePath "$PgBin\pg_ctl.exe" -ArgumentList @('-D', "`"$data`"", '-l', "`"$root\database\postgres.log`"", 'start') -WindowStyle Hidden
  for ($i = 0; $i -lt 60; $i++) { Start-Sleep -Milliseconds 500; & "$PgBin\pg_isready.exe" -q -h 127.0.0.1 -p $Port; if ($LASTEXITCODE -eq 0) { break } }
  if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL did not start; see database\postgres.log' }
}
$env:PGPASSWORD = $pw
foreach ($db in 'bmpatel', 'bmpatel_test') {
  $exists = & "$PgBin\psql.exe" -h 127.0.0.1 -p $Port -U bmpatel -d postgres -tAc "select 1 from pg_database where datname='$db'"
  if ($exists -ne '1') { & "$PgBin\createdb.exe" -h 127.0.0.1 -p $Port -U bmpatel $db }
}
# write the local (git-ignored) settings file read by the API
$cfg = Join-Path $root 'backend\BMPatel.Api\appsettings.Local.json'
if (-not (Test-Path $cfg)) {
  $k = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($k)
  $w = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($w)
  $json = @{ ConnectionStrings = @{ Default = "Host=127.0.0.1;Port=$Port;Database=bmpatel;Username=bmpatel;Password=$pw" }
             Jwt = @{ Key = [Convert]::ToBase64String($k) }; OmrWorker = @{ ApiKey = ([Convert]::ToBase64String($w) -replace '[^A-Za-z0-9]', 'x') } } | ConvertTo-Json
  [IO.File]::WriteAllText($cfg, $json)
}
"PostgreSQL ready on 127.0.0.1:$Port (databases bmpatel, bmpatel_test)"
