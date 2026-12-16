#!/usr/bin/env pwsh
# Development runner: builds and runs Pasty from source, always using the latest code.
# Usage: pwsh dev-run.ps1 [--no-build] [--debug]

param(
    [switch]$NoBuild,
    [switch]$Debug
)

$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src/Pasty.Desktop/Pasty.Desktop.csproj'
if ($Debug) { $config = 'Debug' } else { $config = 'Release' }
$tfm = 'net10.0-windows10.0.19041.0'
$output = Join-Path $root "bin/dev/$config/net10.0-windows10.0.19041.0"
$exe = Join-Path $output 'Pasty.exe'

function Build {
    Write-Host "Building Pasty ($config)..." -ForegroundColor Cyan
    & dotnet build $project -c $config -f $tfm --no-restore -v quiet
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Build failed" -ForegroundColor Red
        exit 1
    }
    Write-Host "✓ Build succeeded" -ForegroundColor Green
}

function Run {
    if (-not (Test-Path $exe)) {
        Write-Host "Executable not found at: $exe" -ForegroundColor Red
        exit 1
    }
    Write-Host "Running Pasty..." -ForegroundColor Cyan
    & $exe
}

# Always build unless --no-build is specified
if (-not $NoBuild) {
    Build
}

Run
