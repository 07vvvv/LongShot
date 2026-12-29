# Run after release-audit.ps1 -BeforeInstall. Pin the audited build with -ExpectedSha256.
# Example: .\scripts\install-desktop.ps1 -WaitForExitSeconds 90 -Start
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$Version,
    [ValidatePattern('^[0-9a-fA-F]{64}$')]
    [string]$ExpectedSha256,
    [ValidateRange(0, 3600)]
    [int]$WaitForExitSeconds = 0,
    [switch]$Start,
    [string]$DesktopDirectory = [Environment]::GetFolderPath('DesktopDirectory')
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$project = [xml](Get-Content -LiteralPath (Join-Path $root 'src\LongShot\LongShot.csproj') -Encoding UTF8 -Raw)
$projectVersion = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if (!$Version) { $Version = $projectVersion }
if ($Version -notmatch '^\d+\.\d+\.\d+$' -or $Version -ne $projectVersion) {
    throw "Expected the current project version ($projectVersion)."
}
$release = Join-Path $root "dist\LongShot-$Version"
$source = Join-Path $release 'win-x64\LongShot.exe'
$destination = Join-Path (Resolve-Path -LiteralPath $DesktopDirectory).Path 'LongShot.exe'
if ($source -eq $destination) { throw 'Use a separate destination directory.' }

function Get-LongShotHash([string]$Path) {
    # Hash a read-only stream so Windows PowerShell -WhatIf can still verify the release.
    $inputFile = [IO.File]::OpenRead($Path)
    try {
        $algorithm = [Security.Cryptography.SHA256]::Create()
        try { return [BitConverter]::ToString($algorithm.ComputeHash($inputFile)).Replace('-', '') }
        finally { $algorithm.Dispose() }
    }
    finally { $inputFile.Dispose() }
}

function Get-LongShotVersion([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    $info = $item.VersionInfo
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $info.ProductName -ne 'LongShot' -or $info.ProductVersion -notmatch '^\d+\.\d+\.\d+$' -or
        $info.FileVersion -ne "$($info.ProductVersion).0") {
        throw "Expected a regular LongShot executable at $Path."
    }
    return $info.ProductVersion
}

function Save-LongShotBackup([string]$Path, [string]$OldVersion, [string]$OldHash) {
    $folder = Join-Path $root 'dist\rollback'
    [void][IO.Directory]::CreateDirectory($folder)
    $backup = Join-Path $folder "LongShot-$OldVersion.exe"
    if ([IO.File]::Exists($backup) -and (Get-LongShotHash $backup) -ne $OldHash) {
        $backup = Join-Path $folder "LongShot-$OldVersion-$OldHash.exe"
    }
    if (![IO.File]::Exists($backup)) { [IO.File]::Copy($Path, $backup, $false) }
    if ((Get-LongShotHash $backup) -ne $OldHash) { throw "Backup verification failed: $backup" }
    Write-Output "Backup verified: $backup"
}

function Get-LongShotInstances {
    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    Get-Process -Name LongShot -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session }
}

$hash = Get-LongShotHash $source
$manifest = (Get-Content -LiteralPath (Join-Path $release 'LongShot.exe.sha256') -Raw -Encoding ASCII).Trim()
if ((Get-LongShotVersion $source) -ne $Version -or $manifest -ne "$hash  LongShot.exe" -or
    ($ExpectedSha256 -and $hash -ne $ExpectedSha256)) {
    throw 'The published executable does not match the selected release and checksum.'
}
Write-Output "Verified release $Version SHA256 $hash"
if (!$PSCmdlet.ShouldProcess($destination, "Install LongShot $Version")) { return }

# Closing the settings window can leave LongShot in the tray. Never close or kill
# another process; a user may still be selecting, capturing or exporting.
if ($WaitForExitSeconds -gt 0 -and @(Get-LongShotInstances).Count) {
    Write-Output 'Finish any captures and choose Exit LongShot from the tray menu.'
    $deadline = [DateTime]::UtcNow.AddSeconds($WaitForExitSeconds)
    while ([DateTime]::UtcNow -lt $deadline -and @(Get-LongShotInstances).Count) {
        Start-Sleep -Milliseconds 500
    }
}

$oldHash = $null
if (Test-Path -LiteralPath $destination) {
    $oldVersion = Get-LongShotVersion $destination
    $oldHash = Get-LongShotHash $destination
    if ([version]$oldVersion -gt [version]$Version) { throw "Refusing to downgrade LongShot $oldVersion." }
}

if ($oldHash -ne $hash) {
    foreach ($instance in Get-LongShotInstances) {
        if (!$instance.Path -or $instance.Path -eq $destination) {
            throw "LongShot PID $($instance.Id) may be using the desktop EXE. Finish capturing and exit from the tray first."
        }
    }
    if ($oldHash) { Save-LongShotBackup $destination $oldVersion $oldHash }
    # Stage next to the destination so that the final rename is on one volume.
    $stage = "$destination.$([Guid]::NewGuid().ToString('N')).tmp"
    $rescue = "$stage.previous"
    try {
        [IO.File]::Copy($source, $stage, $false)
        if ((Get-LongShotHash $stage) -ne $hash) { throw 'Staged EXE verification failed.' }
        if ($oldHash) {
            if ((Get-LongShotHash $destination) -ne $oldHash) { throw 'Desktop EXE changed during installation.' }
            [IO.File]::Replace($stage, $destination, $rescue)
            try {
                if ((Get-LongShotHash $rescue) -ne $oldHash -or (Get-LongShotHash $destination) -ne $hash) {
                    throw 'Desktop EXE verification failed.'
                }
            }
            catch {
                [IO.File]::Replace($rescue, $destination, $stage)
                throw
            }
            [IO.File]::Delete($rescue)
        }
        else {
            [IO.File]::Move($stage, $destination)
            if ((Get-LongShotHash $destination) -ne $hash) { throw 'Desktop EXE verification failed.' }
        }
    }
    finally {
        if ([IO.File]::Exists($stage)) { [IO.File]::Delete($stage) }
        if ([IO.File]::Exists($rescue)) { Write-Warning "Previous desktop file preserved at $rescue" }
    }
}
Write-Output "Desktop verified: $destination ($Version, SHA256 $hash)"

$running = @(Get-LongShotInstances)
if ($running.Count) {
    foreach ($instance in $running) {
        Write-Warning "PID $($instance.Id) remains active at $($instance.Path). No restart attempted. Finish capturing, exit from the tray and start the desktop EXE to switch builds."
    }
}
elseif ($Start) {
    $launched = Start-Process -FilePath $destination -WindowStyle Hidden -PassThru
    if ($launched.WaitForExit(2000)) { throw "LongShot exited during startup (code $($launched.ExitCode))." }
    Write-Output "Started desktop LongShot PID $($launched.Id)"
}
