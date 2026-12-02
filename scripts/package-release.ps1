param(
    [Parameter(Mandatory = $true)]
    [string]$Version
)

$ErrorActionPreference = "Stop"

if ($Version -notmatch "^[0-9]+\.[0-9]+\.[0-9]+$") {
    throw "Invalid release version: $Version"
}

$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$dist = Join-Path $root "dist\LongShot-$Version"
$publishedExe = Join-Path $dist "win-x64\LongShot.exe"
if (-not (Test-Path -LiteralPath $publishedExe -PathType Leaf)) {
    throw "Published EXE is missing: $publishedExe"
}

$expectedFileVersion = "$Version.0"
$actualFileVersion = (Get-Item -LiteralPath $publishedExe).VersionInfo.FileVersion
if ($actualFileVersion -ne $expectedFileVersion) {
    throw "Published EXE version mismatch: expected $expectedFileVersion, got $actualFileVersion"
}

function Get-Sha256Hex([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace("-", "")
    }
    finally {
        $sha.Dispose()
        $stream.Dispose()
    }
}

$zipName = "LongShot-v$Version-win-x64.zip"
$zipPath = Join-Path $dist $zipName
$tempZip = Join-Path $dist (".$zipName.tmp-" + [Guid]::NewGuid().ToString("N"))

try {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stream = [IO.File]::Open($tempZip, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            $entry = $archive.CreateEntry("LongShot.exe", [IO.Compression.CompressionLevel]::Optimal)
            $entryStream = $entry.Open()
            try {
                $source = [IO.File]::OpenRead($publishedExe)
                try {
                    $source.CopyTo($entryStream)
                }
                finally {
                    $source.Dispose()
                }
            }
            finally {
                $entryStream.Dispose()
            }
        }
        finally {
            $archive.Dispose()
        }
    }
    finally {
        $stream.Dispose()
    }

    if (Test-Path -LiteralPath $zipPath) {
        $backupZip = Join-Path $dist (".$zipName.old-" + [Guid]::NewGuid().ToString("N"))
        [IO.File]::Replace($tempZip, $zipPath, $backupZip, $true)
        [IO.File]::Delete($backupZip)
    }
    else {
        [IO.File]::Move($tempZip, $zipPath)
    }
}
finally {
    if (Test-Path -LiteralPath $tempZip) {
        [IO.File]::Delete($tempZip)
    }
}

$zipHash = Get-Sha256Hex $zipPath
$exeHash = Get-Sha256Hex $publishedExe
[IO.File]::WriteAllText(
    (Join-Path $dist "$zipName.sha256"),
    "$zipHash  $zipName`r`n",
    [Text.Encoding]::ASCII)
[IO.File]::WriteAllText(
    (Join-Path $dist "LongShot.exe.sha256"),
    "$exeHash  LongShot.exe`r`n",
    [Text.Encoding]::ASCII)

Write-Output "PASS: release package created"
Write-Output "  EXE SHA256 $exeHash"
Write-Output "  ZIP SHA256 $zipHash"
