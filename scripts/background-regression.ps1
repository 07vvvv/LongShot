$ErrorActionPreference = "Stop"

$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$exe = Join-Path $root "src\LongShot\bin\Debug\net10.0-windows10.0.19041.0\LongShot.exe"
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw "Debug build not found. Run: dotnet build src\LongShot\LongShot.csproj -c Debug"
}

$modes = @(
    "--stitchtest",
    "--stitchstress",
    "--tearprobe",
    "--datatest",
    "--pathtest",
    "--headlesscapturetest",
    "--uitest",
    "--startuptest",
    "--uishot",
    "--uiborder"
)
$timeoutSeconds = 180

function Get-DirectorySnapshot([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Container)) {
        return "MISSING"
    }
    $entries = @()
    foreach ($file in Get-ChildItem -LiteralPath $Path -File -Force | Sort-Object Name) {
        $entries += [pscustomobject][ordered]@{
            Name = $file.Name
            Length = $file.Length
            LastWriteTimeUtc = $file.LastWriteTimeUtc.ToString("o")
            Sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        }
    }
    return ([ordered]@{
        Exists = $true
        Files = $entries
    } | ConvertTo-Json -Depth 4 -Compress)
}

$userPaths = [ordered]@{
    Settings = Join-Path $env:APPDATA "LongShot"
    Logs = Join-Path $env:LOCALAPPDATA "LongShot"
    Captures = Join-Path $env:USERPROFILE "Pictures\LongShot"
}
$userStateBefore = [ordered]@{}
foreach ($entry in $userPaths.GetEnumerator()) {
    $userStateBefore[$entry.Key] = Get-DirectorySnapshot $entry.Value
}

$previousVisualOptIn = $env:LONGSHOT_ALLOW_VISUAL_TESTS
$previousConfigDir = $env:LONGSHOT_CONFIG_DIR
$previousLogDir = $env:LONGSHOT_LOG_DIR
$previousOutputDir = $env:LONGSHOT_TEST_OUTPUT_DIR
$testRoot = Join-Path $env:TEMP ("LongShot-background-tests-" + [Guid]::NewGuid().ToString("N"))
$testConfig = Join-Path $testRoot "config"
$testLog = Join-Path $testRoot "log"
$testOutput = Join-Path $testRoot "output"
$failed = New-Object System.Collections.Generic.List[string]

try {
    $env:LONGSHOT_ALLOW_VISUAL_TESTS = $null
    New-Item -ItemType Directory -Path $testConfig -Force | Out-Null
    New-Item -ItemType Directory -Path $testLog -Force | Out-Null
    New-Item -ItemType Directory -Path $testOutput -Force | Out-Null
    $env:LONGSHOT_CONFIG_DIR = $testConfig
    $env:LONGSHOT_LOG_DIR = $testLog
    $env:LONGSHOT_TEST_OUTPUT_DIR = $testOutput

    function Invoke-TestMode([string]$testMode) {
        $startInfo = New-Object System.Diagnostics.ProcessStartInfo
        $startInfo.FileName = $exe
        $startInfo.Arguments = $testMode
        $startInfo.UseShellExecute = $false
        $startInfo.CreateNoWindow = $true
        $startInfo.RedirectStandardOutput = $true
        $startInfo.RedirectStandardError = $true
        $startInfo.StandardOutputEncoding = [Text.Encoding]::UTF8
        $startInfo.StandardErrorEncoding = [Text.Encoding]::UTF8
        $process = New-Object System.Diagnostics.Process
        $process.StartInfo = $startInfo
        $null = $process.Start()
        $outputTask = $process.StandardOutput.ReadToEndAsync()
        $errorTask = $process.StandardError.ReadToEndAsync()
        $finished = $process.WaitForExit($timeoutSeconds * 1000)
        if (-not $finished) {
            try {
                $process.Kill()
            }
            catch {
            }
            $null = $process.WaitForExit(10000)
            $process.Dispose()
            return [pscustomobject]@{ ExitCode = -1; Output = ""; Error = ""; TimedOut = $true }
        }
        $message = $outputTask.Result
        $errorText = $errorTask.Result
        $exitCode = $process.ExitCode
        $process.Dispose()
        return [pscustomobject]@{ ExitCode = $exitCode; Output = $message; Error = $errorText; TimedOut = $false }
    }

    foreach ($mode in $modes) {
        $result = Invoke-TestMode $mode
        if ($result.ExitCode -ne 0 -and -not $result.TimedOut) {
            # 性能用例偶发超阈值（并发/CPU 波动），失败重跑一次再判定。
            Write-Output "RETRY $mode"
            $result = Invoke-TestMode $mode
        }
        if ($result.TimedOut) {
            $failed.Add("$mode (timeout)")
            Write-Output "FAIL $mode (timeout after $timeoutSeconds s)"
            continue
        }
        if ($result.ExitCode -ne 0) {
            $failed.Add($mode)
            Write-Output "FAIL $mode (exit $($result.ExitCode))"
            if ($result.Output) {
                Write-Output $result.Output
            }
            if ($result.Error) {
                Write-Output $result.Error
            }
        }
        else {
            Write-Output "PASS $mode"
        }
    }
}
catch {
    $failed.Add("Regression runner exception")
    Write-Output "FAIL regression runner exception: $($_.Exception.GetType().Name) $($_.Exception.Message)"
}
finally {
    $env:LONGSHOT_ALLOW_VISUAL_TESTS = $previousVisualOptIn
    $env:LONGSHOT_CONFIG_DIR = $previousConfigDir
    $env:LONGSHOT_LOG_DIR = $previousLogDir
    $env:LONGSHOT_TEST_OUTPUT_DIR = $previousOutputDir
    if (Test-Path -LiteralPath $testRoot) {
        try {
            $resolvedTestRoot = (Resolve-Path -LiteralPath $testRoot).Path
            $resolvedTemp = (Resolve-Path -LiteralPath $env:TEMP).Path
            if (-not $resolvedTestRoot.StartsWith($resolvedTemp, [StringComparison]::OrdinalIgnoreCase)) {
                throw "Refusing to remove test directory outside TEMP: $resolvedTestRoot"
            }
            Remove-Item -LiteralPath $resolvedTestRoot -Recurse -Force
        }
        catch {
            $failed.Add("Unable to clean test directory")
            Write-Output "FAIL unable to clean test directory: $($_.Exception.Message)"
        }
    }
}

foreach ($entry in $userPaths.GetEnumerator()) {
    $after = Get-DirectorySnapshot $entry.Value
    if ($after -ne $userStateBefore[$entry.Key]) {
        $failed.Add("User state changed: $($entry.Key)")
        Write-Output "FAIL user state changed: $($entry.Value)"
    }
    else {
        Write-Output "PASS user state unchanged: $($entry.Value)"
    }
}

if ($failed.Count -gt 0) {
    Write-Output "FAILED: $($failed -join ', ')"
    exit 1
}

Write-Output "PASS: all background regression checks completed."
Write-Output "No window, pointer, screen-read, or system-input test was run."
exit 0
