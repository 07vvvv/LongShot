param(
    [string]$Repo = "07vvvv/LongShot",
    [string]$Version = "",
    [string]$Tag = "",
    [switch]$SkipBuild,
    [switch]$SkipRelease
)

$ErrorActionPreference = "Stop"
$projectRoot = $PSScriptRoot
$project = Join-Path $projectRoot "src\LongShot\LongShot.csproj"
$metadata = [xml](Get-Content -LiteralPath $project -Raw -Encoding UTF8)
$current = $metadata.SelectSingleNode("/Project/PropertyGroup/Version").InnerText
if ([string]::IsNullOrWhiteSpace($Version)) { $Version = $current }
if ([string]::IsNullOrWhiteSpace($Tag)) { $Tag = "v$Version" }
if ($Version -ne $current -or $Tag -cne "v$current") {
    throw "The project version and the requested tag must agree (v$current)."
}

Push-Location $projectRoot
try {
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        throw "git is required."
    }

    $publishDir = Join-Path $projectRoot "dist\LongShot-$Version\win-x64"
    if (-not $SkipBuild) {
        Write-Host "==> Publishing $Tag" -ForegroundColor Cyan
        dotnet publish $project -c Release -r win-x64 --self-contained true `
            -p:PublishSingleFile=true `
            -p:IncludeNativeLibrariesForSelfExtract=true `
            -p:EnableCompressionInSingleFile=false `
            -p:PublishReadyToRun=true `
            -p:DebugType=None `
            -p:DebugSymbols=false `
            -o $publishDir --nologo
        if ($LASTEXITCODE -ne 0) {
            throw "Build failed with exit code $LASTEXITCODE."
        }
    }

    $exe = Join-Path $publishDir "LongShot.exe"
    if (-not (Test-Path -LiteralPath $exe)) {
        throw "Missing $exe. Build the release first."
    }

    & (Join-Path $PSScriptRoot "scripts\package-release.ps1") -Version $Version
    if ($LASTEXITCODE -ne 0) {
        throw "Release packaging failed."
    }
    $zipName = "LongShot-v$Version-win-x64.zip"
    $zip = Join-Path $projectRoot "dist\LongShot-$Version\$zipName"
    $sha = $zip + ".sha256"
    if (-not (Test-Path -LiteralPath $zip) -or -not (Test-Path -LiteralPath $sha)) {
        throw "Release package or SHA-256 file is missing."
    }
    $hash = (Get-Content -LiteralPath $sha -Raw -Encoding ASCII).Trim().Split(" ")[0]
    Write-Host "    $zipName" -ForegroundColor Green
    Write-Host "    SHA256 $hash"

    Write-Host "==> Committing source" -ForegroundColor Cyan
    git add -- .gitignore CHANGELOG.md README.md README.en.md ROLLBACK.md SIGNING.md src scripts tools upload-to-github.cmd upload-to-github.ps1
    if ($LASTEXITCODE -ne 0) {
        throw "git add failed."
    }
    git diff --cached --quiet
    if ($LASTEXITCODE -ne 0) {
        git commit -m "Release $Tag"
        if ($LASTEXITCODE -ne 0) {
            throw "git commit failed."
        }
    }

    $branch = (git rev-parse --abbrev-ref HEAD).Trim()
    Write-Host "==> Pushing $branch" -ForegroundColor Cyan
    git push -u origin $branch
    if ($LASTEXITCODE -ne 0) {
        throw "Source push failed."
    }

    $head = (git rev-parse HEAD).Trim()
    $localTag = @(git tag --list $Tag)
    if ($localTag.Count -gt 0) {
        $tagSha = (git rev-list -n 1 $Tag).Trim()
        if ($tagSha -ne $head) {
            throw "Tag $Tag already points to a different commit. Use a new version."
        }
    }
    else {
        $remoteTag = @(git ls-remote --tags origin "refs/tags/$Tag")
        if ($remoteTag.Count -gt 0) {
            throw "Remote tag $Tag already exists at another commit. Use a new version."
        }
        git tag -a $Tag -m "LongShot $Tag"
        if ($LASTEXITCODE -ne 0) {
            throw "git tag failed."
        }
    }
    git push origin $Tag
    if ($LASTEXITCODE -ne 0) {
        throw "Tag push failed."
    }

    if ($SkipRelease) {
        return
    }
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
        throw "GitHub CLI not found. Push completed; upload assets manually."
    }

    $oldErrorAction = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    gh release view $Tag --repo $Repo 2>$null | Out-Null
    $releaseExists = $LASTEXITCODE -eq 0
    $ErrorActionPreference = $oldErrorAction
    if ($releaseExists) {
        Write-Host "==> Updating existing release $Tag" -ForegroundColor Cyan
        gh release upload $Tag $zip $sha --repo $Repo --clobber
    }
    else {
        Write-Host "==> Creating release $Tag" -ForegroundColor Cyan
        gh release create $Tag $zip $sha --repo $Repo --title "LongShot $Tag" --generate-notes
    }
    if ($LASTEXITCODE -ne 0) {
        throw "GitHub Release operation failed."
    }
    Write-Host "Done: https://github.com/$Repo/releases/tag/$Tag" -ForegroundColor Green
}
finally {
    Pop-Location
}
