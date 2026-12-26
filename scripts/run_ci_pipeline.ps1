param(
    [ValidateSet("QuickVerify", "Full")]
    [string]$Mode = "QuickVerify",
    [string]$BaseUrl = "http://localhost:8001"
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Write-Host "=== UNO ERP CI PIPELINE ($Mode) ===" -ForegroundColor Cyan

Write-Host "[1/3] Running Backend xUnit Suite (incl. #64 QuantumAI 160-case & #157 SecOps & #160 HardBooking Safety)..." -ForegroundColor Yellow
dotnet test "$RepoRoot\Uno_API\Uno_API.Tests\Uno_API.Tests.csproj" -p:BuildUnoCrmOnBuild=false --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw "dotnet test failed with exit code $LASTEXITCODE" }

Write-Host "[2/3] Running Next.js TypeScript Check..." -ForegroundColor Yellow
Push-Location "$RepoRoot\Uno_CRM"
try {
    npx tsc --noEmit --ignoreDeprecations 6.0
    if ($LASTEXITCODE -ne 0) { throw "TypeScript check failed with exit code $LASTEXITCODE" }
    if ($Mode -eq "Full") {
        $env:NEXT_BUILD = "true"
        npm run build
        if ($LASTEXITCODE -ne 0) { throw "Next.js static build failed" }
    }
}
finally {
    Pop-Location
}

if ($Mode -eq "Full") {
    Write-Host "[3/3] Running Sprint 16 Health/E2E Suites, Tour-Centric E2E (#43) & Full tests_20261129 against $BaseUrl ..." -ForegroundColor Yellow
    $env:NO_PROXY = "localhost,127.0.0.1"
    $env:no_proxy = "localhost,127.0.0.1"
    $env:PYTHONIOENCODING = "utf-8"
    $env:UNO_BASE_URL = $BaseUrl

    $sprint16Tests = @(
        "tests\e2e\test_itinerary_hotel_provider_modes.py",
        "tests\e2e\test_soft_booking_italian_samples.py",
        "tests\e2e\test_route_guide_daily_plans.py",
        "tests\e2e\test_sprint16_production_health_and_reachability.py",
        "tests\e2e\test_tour_centric_e2e_43.py"
    )
    foreach ($scriptPath in $sprint16Tests) {
        python "$RepoRoot\$scriptPath"
        if ($LASTEXITCODE -ne 0) { throw "$scriptPath failed with exit code $LASTEXITCODE" }
    }

    python "$RepoRoot\tests\e2e\Full tests_20261129\run_full_tests_20261129.py" --base-url $BaseUrl
    if ($LASTEXITCODE -ne 0) { throw "Full tests_20261129 failed with exit code $LASTEXITCODE" }
} else {
    Write-Host "[3/3] QuickVerify complete (Full E2E skipped unless -Mode Full)." -ForegroundColor Green
}

Write-Host "=== UNO ERP CI PIPELINE PASSED (EXIT 0) ===" -ForegroundColor Green
