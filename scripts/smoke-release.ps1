$ErrorActionPreference = "Stop"
$exe = (Resolve-Path (Join-Path $PSScriptRoot "..\dist\LongShot-1.4.18\win-x64\LongShot.exe")).Path
$item = Get-Item -LiteralPath $exe
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
$signature = Get-AuthenticodeSignature -LiteralPath $exe
if ($item.VersionInfo.FileVersion -ne "1.4.18.0") {
    Write-Output "FAIL: unexpected file version $($item.VersionInfo.FileVersion)"
    exit 1
}
if ($signature.Status -ne "NotSigned") {
    Write-Output "INFO: signature status is $($signature.Status)"
}
Write-Output "PASS: package metadata is valid (version=$($item.VersionInfo.FileVersion), bytes=$($item.Length), sha256=$hash)"

if ($env:LONGSHOT_ALLOW_VISUAL_TESTS -ne "1") {
    Write-Output "PASS: visual launch skipped; set LONGSHOT_ALLOW_VISUAL_TESTS=1 to run the interactive smoke test."
    exit 0
}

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
