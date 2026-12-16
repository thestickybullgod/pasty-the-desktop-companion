@echo off
REM Development runner batch wrapper
REM This allows running dev-run.ps1 by double-clicking from Explorer

setlocal
cd /d "%~dp0"

REM Use PowerShell to run the dev-run.ps1 script
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0dev-run.ps1" %*

pause
