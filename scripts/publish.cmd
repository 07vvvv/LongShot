@echo off
setlocal
set ROOT=%~dp0..
set VERSION=1.4.14
set DIST=%ROOT%\dist\LongShot-%VERSION%
set OUT=%DIST%\win-x64

if exist "%OUT%\LongShot.exe" (
  if /I not "%~1"=="--force" (
    echo [ERROR] Output already exists:
    echo         %OUT%
    echo Remove that directory, or rerun with --force to overwrite.
    exit /b 1
  )
  echo [INFO] Overwriting existing publish output.
)

if not exist "%OUT%" mkdir "%OUT%"

dotnet publish "%ROOT%\src\LongShot\LongShot.csproj" -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=false ^
  -p:PublishReadyToRun=true ^
  -p:DebugType=None ^
  -p:DebugSymbols=false ^
  -o "%OUT%"
if errorlevel 1 exit /b 1

copy /Y "%ROOT%\README.md" "%OUT%\README.md" >nul
copy /Y "%ROOT%\CHANGELOG.md" "%OUT%\CHANGELOG.md" >nul
if exist "%ROOT%\ROLLBACK.md" copy /Y "%ROOT%\ROLLBACK.md" "%OUT%\ROLLBACK.md" >nul
copy /Y "%ROOT%\SIGNING.md" "%OUT%\SIGNING.md" >nul

powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%\scripts\package-release.ps1" -Version "%VERSION%"
if errorlevel 1 exit /b 1

echo.
echo Published:
echo   %OUT%\LongShot.exe
echo   %DIST%\LongShot-v%VERSION%-win-x64.zip
echo   %DIST%\LongShot-v%VERSION%-win-x64.zip.sha256
echo.
echo The package is unsigned. See SIGNING.md before public distribution.
