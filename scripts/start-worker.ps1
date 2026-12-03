# Starts the OMR worker. It reads its key from the API's local settings file.
$root = Split-Path $PSScriptRoot -Parent
$cfg = Get-Content (Join-Path $root 'backend\BMPatel.Api\appsettings.Local.json') -Raw | ConvertFrom-Json
$env:OMR_API_KEY = $cfg.OmrWorker.ApiKey
Set-Location (Join-Path $root 'omr-worker')
& .\.venv\Scripts\python.exe -m uvicorn main:app --host 127.0.0.1 --port 8100 --log-level warning
