$ErrorActionPreference = "Stop"
$exe = (Resolve-Path (Join-Path $PSScriptRoot "..\dist\LongShot-1.3.7\win-x64\LongShot.exe")).Path
$process = Start-Process -FilePath $exe -PassThru -WindowStyle Hidden
Start-Sleep -Seconds 3
$process.Refresh()
if ($process.HasExited) {
    Write-Output "FAIL: released process exited early with code $($process.ExitCode)"
    exit 1
}
Write-Output "PASS: released process is running (pid=$($process.Id))"
$null = $process.CloseMainWindow()
if (-not $process.WaitForExit(5000)) {
    Stop-Process -Id $process.Id -Force
    Write-Output "PASS: process closed after forced cleanup"
}
else {
    Write-Output "PASS: main window closed normally"
}
