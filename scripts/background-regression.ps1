$ErrorActionPreference = "Stop"

$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$exe = Join-Path $root "src\LongShot\bin\Debug\net10.0-windows10.0.19041.0\LongShot.exe"
if (-not (Test-Path -LiteralPath $exe)) {
    throw "Debug build not found. Run: dotnet build src\LongShot\LongShot.csproj -c Debug"
}

$modes = @(
    "--stitchtest",
    "--stitchstress",
    "--datatest",
    "--pathtest",
    "--headlesscapturetest",
    "--uitest",
    "--startuptest",
    "--uishot"
)

$previousVisualOptIn = $env:LONGSHOT_ALLOW_VISUAL_TESTS
$tempFiles = New-Object System.Collections.Generic.List[string]
$failed = New-Object System.Collections.Generic.List[string]
try {
    $env:LONGSHOT_ALLOW_VISUAL_TESTS = $null
    foreach ($mode in $modes) {
        $outputFile = [IO.Path]::GetTempFileName()
        $errorFile = [IO.Path]::GetTempFileName()
        $tempFiles.Add($outputFile)
        $tempFiles.Add($errorFile)
        $process = Start-Process -FilePath $exe -ArgumentList $mode -WindowStyle Hidden -PassThru -Wait `
            -RedirectStandardOutput $outputFile -RedirectStandardError $errorFile
        $message = [IO.File]::ReadAllText($outputFile, [Text.Encoding]::GetEncoding(936))
        $errorText = [IO.File]::ReadAllText($errorFile, [Text.Encoding]::GetEncoding(936))
        if ($process.ExitCode -ne 0) {
            $failed.Add($mode)
            Write-Output "FAIL $mode (exit $($process.ExitCode))"
            if ($message) {
                Write-Output $message
            }
            if ($errorText) {
                Write-Output $errorText
            }
        }
        else {
            Write-Output "PASS $mode"
        }
    }
}
finally {
    $env:LONGSHOT_ALLOW_VISUAL_TESTS = $previousVisualOptIn
    foreach ($file in $tempFiles) {
        if (Test-Path -LiteralPath $file) {
            Remove-Item -LiteralPath $file -Force
        }
    }
}

if ($failed.Count -gt 0) {
    Write-Output "FAILED: $($failed -join ', ')"
    exit 1
}
Write-Output "PASS: all background regression checks completed."
Write-Output "No window, pointer, screen-read, or system-input test was run."
