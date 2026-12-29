@echo off
setlocal
set LONGSHOT_TRACE=1
set LONGSHOT_STRESS_FOCUS=%~1
set MODE=%~2
if "%MODE%"=="" set MODE=--stitchstress
dotnet run --project "%~dp0..\src\LongShot\LongShot.csproj" -c Debug -- %MODE%
