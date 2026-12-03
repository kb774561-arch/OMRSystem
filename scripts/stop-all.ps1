# Stops the website, the API and the OMR worker of this project. The database keeps running.
foreach ($port in 5180, 5100, 8100) {
  foreach ($id in (Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique)) {
    $p = Get-CimInstance Win32_Process -Filter "ProcessId=$id"
    # Only programs that belong to this project are stopped.
    if ("$($p.CommandLine) $($p.ExecutablePath)" -match 'BMPatel|vite|uvicorn') { Stop-Process -Id $id -Force; "Stopped port $port" }
    else { "Port $port is used by another program; left alone" }
  }
}
