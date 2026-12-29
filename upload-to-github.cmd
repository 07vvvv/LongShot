@echo off
rem Double-click wrapper for upload-to-github.ps1 (bypasses RemoteSigned for this run).
rem Usage: upload-to-github.cmd [owner/repo] [tag]
setlocal
cd /d "%~dp0"

set "REPO=%~1"
set "TAG=%~2"
if "%REPO%"=="" set "REPO=07vvvv/LongShot"
rem Without an explicit tag, the PowerShell helper uses the project version.

echo Repo: %REPO%    Tag: %TAG%
echo.

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0upload-to-github.ps1" -Repo "%REPO%" -Tag "%TAG%"
set "CODE=%ERRORLEVEL%"

echo.
if "%CODE%"=="0" (
  echo [OK] Published.
) else (
  echo [FAILED] exit code %CODE%
)
echo.
pause
