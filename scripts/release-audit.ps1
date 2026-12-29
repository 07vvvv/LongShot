param(
    [string]$Version = "",
    [switch]$BeforeInstall,
    [string]$PreviousVersion = "1.4.56",
    [string]$PreviousExeSha256 = "D9EB84B41385D2E5DE12A367F0D9A7E146FD0A367AF42F8DDCC8BC7ECC2280B3"
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$project = Join-Path $root "src\LongShot\LongShot.csproj"

if ([string]::IsNullOrWhiteSpace($Version)) {
    $projectText = Get-Content -LiteralPath $project -Raw -Encoding UTF8
    $match = [regex]::Match($projectText, "<Version>([^<]+)</Version>")
    if (-not $match.Success) {
        throw "Unable to read project version."
    }
    $Version = $match.Groups[1].Value.Trim()
}

$failures = New-Object System.Collections.Generic.List[string]
function Check([bool]$Condition, [string]$Message) {
    if ($Condition) {
        Write-Output "PASS: $Message"
    }
    else {
        $failures.Add($Message)
        Write-Output "FAIL: $Message"
    }
}

function Invoke-Build([string]$Configuration) {
    $output = (& dotnet build $project -c $Configuration --nologo -warnaserror 2>&1 | Out-String)
    $exitCode = $LASTEXITCODE
    $ok = $exitCode -eq 0
    if (-not $ok) {
        Write-Host $output
    }
    return [pscustomobject]@{
        Ok = $ok
        ExitCode = $exitCode
    }
}

function Get-ZipEntrySha256([string]$ZipPath, [string]$EntryName) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        $entry = $archive.GetEntry($EntryName)
        if ($null -eq $entry) {
            return $null
        }
        $stream = $entry.Open()
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace("-", "")
        }
        finally {
            $sha.Dispose()
            $stream.Dispose()
        }
    }
    finally {
        $archive.Dispose()
    }
}

function Test-AsciiMarker([byte[]]$Data, [string]$Marker) {
    $needle = [Text.Encoding]::ASCII.GetBytes($Marker)
    if ($needle.Length -eq 0 -or $needle.Length -gt $Data.Length) {
        return $false
    }
    for ($index = 0; $index -le $Data.Length - $needle.Length; $index++) {
        $matched = $true
        for ($offset = 0; $offset -lt $needle.Length; $offset++) {
            if ($Data[$index + $offset] -ne $needle[$offset]) {
                $matched = $false
                break
            }
        }
        if ($matched) {
            return $true
        }
    }
    return $false
}

Write-Output "=== LongShot release audit: $Version ==="

$debugBuild = Invoke-Build "Debug"
Check $debugBuild.Ok "Debug build completes with zero warnings and zero errors"

$releaseBuild = Invoke-Build "Release"
Check $releaseBuild.Ok "Release build completes with zero warnings and zero errors"

$regressionOutput = (& (Join-Path $PSScriptRoot "background-regression.ps1") 2>&1 | Out-String)
$regressionExit = $LASTEXITCODE
if ($regressionExit -ne 0) {
    Write-Output $regressionOutput
}
Check ($regressionExit -eq 0) "Background regression suite passes"

$assemblyInfo = Get-Content -LiteralPath (Join-Path $root "src\LongShot\Properties\AssemblyInfo.cs") -Raw -Encoding UTF8
$manifest = Get-Content -LiteralPath (Join-Path $root "src\LongShot\app.manifest") -Raw -Encoding UTF8
$readme = Get-Content -LiteralPath (Join-Path $root "README.md") -Raw -Encoding UTF8
$signing = Get-Content -LiteralPath (Join-Path $root "SIGNING.md") -Raw -Encoding UTF8
$changelog = Get-Content -LiteralPath (Join-Path $root "CHANGELOG.md") -Raw -Encoding UTF8
$publishScript = Get-Content -LiteralPath (Join-Path $root "scripts\publish.cmd") -Raw -Encoding UTF8
$smokeScript = Get-Content -LiteralPath (Join-Path $root "scripts\smoke-release.ps1") -Raw -Encoding UTF8
$packageScript = Get-Content -LiteralPath (Join-Path $root "scripts\package-release.ps1") -Raw -Encoding UTF8
$projectText = Get-Content -LiteralPath $project -Raw -Encoding UTF8

Check ($projectText.Contains("<Version>$Version</Version>")) "Project version matches $Version"
Check ($assemblyInfo.Contains("AssemblyFileVersion(`"$Version.0`")")) "Assembly file version matches $Version"
Check ($assemblyInfo.Contains("AssemblyInformationalVersion(`"$Version`")")) "Assembly informational version matches $Version"
Check ($assemblyInfo.Contains("AssemblyVersion(`"$Version.0`")")) "Assembly version matches $Version"
Check ($manifest.Contains("version=`"$Version.0`"")) "Application manifest version matches $Version"
Check ($readme.Contains("# LongShot $Version")) "Development README title matches $Version"
Check ($readme.Contains("dist\LongShot-$Version\")) "Development README output directory matches $Version"
Check ($signing.Contains("LongShot $Version")) "Signing document version matches $Version"
Check ($changelog.Contains("## $Version -")) "CHANGELOG contains $Version"
Check ($publishScript.Contains("set VERSION=$Version")) "Publish script version matches $Version"
Check ($publishScript.Contains("package-release.ps1")) "Publish script uses deterministic package builder"
Check ($packageScript.Contains('CreateEntry("LongShot.exe"')) "Package builder writes only LongShot.exe"
Check ($smokeScript.Contains("LongShot-$Version")) "Smoke script path matches $Version"
Check ($smokeScript.Contains("`"$Version.0`"")) "Smoke script file version matches $Version"

$releaseAssembly = Join-Path $root "src\LongShot\bin\Release\net10.0-windows10.0.19041.0\LongShot.dll"
Check (Test-Path -LiteralPath $releaseAssembly -PathType Leaf) "Release application assembly exists"
if (Test-Path -LiteralPath $releaseAssembly -PathType Leaf) {
    $releaseAssemblyBytes = [IO.File]::ReadAllBytes($releaseAssembly)
    $forbiddenReleaseMarkers = @(
        "SetCursorPos",
        "SendInput",
        "mouse_event",
        "HeadlessCaptureTestRunner",
        "OverlayTestRunner",
        "LiveScrollTestRunner",
        "SelftestRunner",
        "GrabTestRunner",
        "StitchTestRunner",
        "DataTestRunner",
        "PathTestRunner",
        "UiSmokeRunner",
        "UiShotRunner",
        "StartupTestRunner",
        "AlignTestRunner",
        "ProbeRunner",
        "HiddenHost",
        "IconMaker"
    )
    foreach ($marker in $forbiddenReleaseMarkers) {
        Check (-not (Test-AsciiMarker $releaseAssemblyBytes $marker)) "Release assembly excludes $marker"
    }
}

$previousExe = Join-Path $root "dist\rollback\LongShot-$PreviousVersion.exe"
Check (Test-Path -LiteralPath $previousExe -PathType Leaf) "Previous release rollback EXE $PreviousVersion exists"
if (Test-Path -LiteralPath $previousExe -PathType Leaf) {
    $previousHash = (Get-FileHash -LiteralPath $previousExe -Algorithm SHA256).Hash
    Check ($previousHash -eq $PreviousExeSha256) "Previous release rollback EXE hash matches the frozen baseline"
    Check ((Get-Item -LiteralPath $previousExe).VersionInfo.FileVersion -eq "$PreviousVersion.0") "Previous release rollback EXE version matches $PreviousVersion"
}

$dist = Join-Path $root "dist\LongShot-$Version"
$publishedExe = Join-Path $dist "win-x64\LongShot.exe"
$desktop = Join-Path $env:USERPROFILE "Desktop\LongShot.exe"
Check (Test-Path -LiteralPath $publishedExe -PathType Leaf) "Published EXE exists"
Check (Test-Path -LiteralPath $desktop -PathType Leaf) "Desktop EXE exists"

$publishedHash = $null
if ((Test-Path -LiteralPath $publishedExe -PathType Leaf) -and (Test-Path -LiteralPath $desktop -PathType Leaf)) {
    $publishedHash = (Get-FileHash -LiteralPath $publishedExe -Algorithm SHA256).Hash
    $desktopHash = (Get-FileHash -LiteralPath $desktop -Algorithm SHA256).Hash
    if ($BeforeInstall) {
        Check ($PreviousExeSha256 -eq $desktopHash) "Pre-install desktop EXE matches the frozen previous version"
    }
    else {
        Check ($publishedHash -eq $desktopHash) "Desktop EXE matches published EXE hash"
    }

    $versionInfo = (Get-Item -LiteralPath $publishedExe).VersionInfo
    Check ($versionInfo.FileVersion -eq "$Version.0") "Published EXE file version matches $Version"
    Check ($versionInfo.ProductVersion -eq $Version) "Published EXE product version matches $Version"

    $signature = Get-AuthenticodeSignature -LiteralPath $publishedExe
    Check ($signature.Status -eq "NotSigned") "Published EXE is unsigned as documented in SIGNING.md"

    $exeShaPath = Join-Path $dist "LongShot.exe.sha256"
    Check (Test-Path -LiteralPath $exeShaPath -PathType Leaf) "Published EXE SHA256 file exists"
    if (Test-Path -LiteralPath $exeShaPath -PathType Leaf) {
        $exeShaLine = (Get-Content -LiteralPath $exeShaPath -Raw -Encoding ASCII).Trim()
        Check ($exeShaLine -eq "$publishedHash  LongShot.exe") "Published EXE SHA256 file matches the EXE"
    }
    Write-Output "INFO: EXE SHA256 $publishedHash"
}

$zip = Join-Path $dist "LongShot-v$Version-win-x64.zip"
Check (Test-Path -LiteralPath $zip -PathType Leaf) "Release ZIP exists"
if (Test-Path -LiteralPath $zip -PathType Leaf) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $entries = @($archive.Entries | ForEach-Object { $_.FullName })
        Check ($entries.Count -eq 1 -and $entries[0] -eq "LongShot.exe") "Release ZIP contains only LongShot.exe"
    }
    finally {
        $archive.Dispose()
    }

    $zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    $zipExeHash = Get-ZipEntrySha256 $zip "LongShot.exe"
    Check ($null -ne $publishedHash -and $zipExeHash -eq $publishedHash) "Release ZIP contains the exact published EXE"

    $shaPath = Join-Path $dist "LongShot-v$Version-win-x64.zip.sha256"
    Check (Test-Path -LiteralPath $shaPath -PathType Leaf) "Release ZIP SHA256 file exists"
    if (Test-Path -LiteralPath $shaPath -PathType Leaf) {
        $shaLine = (Get-Content -LiteralPath $shaPath -Raw -Encoding ASCII).Trim()
        Check ($shaLine -eq "$zipHash  LongShot-v$Version-win-x64.zip") "Release ZIP SHA256 file matches the ZIP"
    }
    Write-Output "INFO: ZIP SHA256 $zipHash"
}

$processes = @(Get-Process | Where-Object { $_.ProcessName -like "LongShot*" })
Check ($processes.Count -eq 0) "No LongShot process is running"

if ($failures.Count -gt 0) {
    Write-Output ""
    Write-Output "RELEASE_AUDIT_FAILED: $($failures.Count) issue(s)"
    exit 1
}

Write-Output ""
Write-Output "RELEASE_AUDIT_PASSED: $Version"
