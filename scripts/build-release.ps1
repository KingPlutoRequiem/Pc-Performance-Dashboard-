<#
.SYNOPSIS
    Builds, tests, and packages PC Performance Dashboard for Windows distribution.
#>
param(
    [string]$Version = "1.0.0",
    [switch]$SelfContained,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root

try {
    Write-Host "==> Restoring & Building v$Version..." -ForegroundColor Cyan
    dotnet restore PcPerfDashboard.sln -r win-x64
    dotnet build src\PcPerfDashboard.App\PcPerfDashboard.App.csproj --no-restore -c Release

    if (-not $SkipTests) {
        Write-Host "==> Running Automated Tests..." -ForegroundColor Cyan
        dotnet test tests\PcPerfDashboard.Tests\PcPerfDashboard.Tests.csproj --no-restore -c Release
        if ($LASTEXITCODE -ne 0) { throw "Tests failed. Aborting release packaging." }
    }

    $distDir = Join-Path $root "dist"
    if (Test-Path $distDir) { Remove-Item $distDir -Recurse -Force }
    New-Item -ItemType Directory -Force $distDir | Out-Null

    $pubDir = Join-Path $distDir "stage"
    $scFlag = if ($SelfContained) { "true" } else { "false" }
    $flavor = if ($SelfContained) { "standalone" } else { "portable" }

    Write-Host "==> Publishing win-x64 ($flavor)..." -ForegroundColor Cyan
    dotnet publish src\PcPerfDashboard.App\PcPerfDashboard.App.csproj `
        --no-restore -c Release -r win-x64 --self-contained $scFlag -o $pubDir

    $zipName = "PcPerfDashboard-v$Version-win-x64-$flavor.zip"
    $zipPath = Join-Path $distDir $zipName
    Compress-Archive -Path "$pubDir\*" -DestinationPath $zipPath -Force

    $hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $zipName" | Set-Content (Join-Path $distDir "SHA256SUMS.txt")
    Remove-Item $pubDir -Recurse -Force

    Write-Host "==> Created $zipPath" -ForegroundColor Green
    Write-Host "    SHA256: $hash"

    $iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    if (Test-Path $iscc) {
        Write-Host "==> Building Inno Setup Installer..." -ForegroundColor Cyan
        & $iscc "/DMyAppVersion=$Version" "installer\PcPerfDashboard.iss"
    }
    else {
        Write-Host "==> Inno Setup 6 (ISCC.exe) not found; skipping .exe installer build." -ForegroundColor Yellow
    }
}
finally {
    Pop-Location
}
