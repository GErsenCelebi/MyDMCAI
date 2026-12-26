# Run Apps Script for MyDMC.ai (isolated from UNO_ERP on ports 8000/8001)
# Dedicated MyDMC.ai ports:
#   - API & Monolith UI: http://localhost:8101
#   - Next.js Dev UI:    http://localhost:8100
#   - Optional Gateway:  http://localhost:8102

# 1. Kill any existing MyDMC.ai processes running on Port 8101 (API) and Port 8100 (Web) ONLY
Get-NetTCPConnection -LocalPort 8101, 8100 -State Listen -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique | ForEach-Object {
    Write-Host "Killing process tree on port PID: $_..." -ForegroundColor Yellow
    taskkill /PID $_ /F /T 2>$null
}

# 2. Specifically target and kill lingering dotnet or node processes belonging to MyDMCAI only
Write-Host "Cleaning up lingering MyDMC.ai processes..." -ForegroundColor Yellow
Get-CimInstance Win32_Process -Filter "Name = 'dotnet.exe' OR Name = 'MyDmc.Api.exe'" | Where-Object { $_.CommandLine -match "MyDmc\.Api" } | ForEach-Object {
    taskkill /PID $_.ProcessId /F /T 2>$null
}
Get-CimInstance Win32_Process -Filter "Name = 'node.exe'" | Where-Object { $_.CommandLine -match "MyDMCAI\\MyDmc\.Web" } | ForEach-Object {
    taskkill /PID $_.ProcessId /F /T 2>$null
}

Start-Sleep -Seconds 2

$rootDir = if ($PSScriptRoot) { $PSScriptRoot } else { Get-Location }

Write-Host "Starting MyDMC.ai Backend (.NET 10 Web API & Monolith UI on Port 8101)..." -ForegroundColor Green
Start-Process -FilePath "dotnet" -ArgumentList "run --project `"$rootDir\MyDmc.Api\MyDmc.Api.csproj`" --launch-profile http" -WorkingDirectory "$rootDir\MyDmc.Api"

Write-Host "Starting MyDMC.ai Frontend (Next.js Dev Server on Port 8100)..." -ForegroundColor Blue
Start-Process -FilePath "cmd.exe" -ArgumentList "/k npm run dev" -WorkingDirectory "$rootDir\MyDmc.Web"

Write-Host "Both MyDMC.ai applications have been launched in new windows!"
Write-Host "API & Monolith UI:           http://localhost:8101"
Write-Host "Next.js Dev UI:              http://localhost:8100"
Write-Host "Platform SuperAdmin Login:   http://localhost:8101/platform/login"
Write-Host "Uno DMC Login:               http://localhost:8101/uno-dmc/login"
Write-Host "Demo DMC Login:              http://localhost:8101/demo-dmc/login"
