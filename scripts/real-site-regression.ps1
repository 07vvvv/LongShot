param(
    [string]$Filter = "",
    [switch]$SkipCapture,
    [int]$Step = 0,
    [int]$MaxFrames = 0,
    [string]$DataRoot = "",
    [switch]$RequireAll
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$bridge = Join-Path $env:USERPROFILE ".codex\tools\firefox-bridge"
$node = Join-Path $bridge "runtime\node.exe"
$matrix = Join-Path $root "tools\real-sites-matrix.cjs"
$checker = Join-Path $root "tools\WebFrameCheck\WebFrameCheck.csproj"
$dataRoot = if (-not [string]::IsNullOrWhiteSpace($DataRoot)) {
    [System.IO.Path]::GetFullPath($DataRoot)
} elseif (-not [string]::IsNullOrWhiteSpace($env:REAL_SITE_ROOT)) {
    [System.IO.Path]::GetFullPath($env:REAL_SITE_ROOT)
} else {
    Join-Path $env:TEMP "longshot-real-sites"
}

if (-not (Test-Path -LiteralPath $node -PathType Leaf)) {
    throw "Firefox bridge node runtime not found: $node"
}
if (-not (Test-Path -LiteralPath $checker -PathType Leaf)) {
    throw "WebFrameCheck project not found: $checker"
}

if (-not $SkipCapture) {
    $env:NODE_PATH = Join-Path $bridge "node_modules"
    $previousFilter = $env:REAL_SITE_FILTER
    $previousStep = $env:REAL_SITE_STEP
    $previousMaxFrames = $env:REAL_SITE_MAX_FRAMES
    $previousRoot = $env:REAL_SITE_ROOT
    try {
        $env:REAL_SITE_FILTER = $Filter
        $env:REAL_SITE_ROOT = $dataRoot
        $env:REAL_SITE_STEP = if ($Step -gt 0) { [string]$Step } else { $null }
        $env:REAL_SITE_MAX_FRAMES = if ($MaxFrames -gt 0) { [string]$MaxFrames } else { $null }
        Write-Output "==> Capturing real sites with headless Firefox"
        if ($Step -gt 0) {
            Write-Output ("    scroll step: {0}px" -f $Step)
        }
        if ($MaxFrames -gt 0) {
            Write-Output ("    max frames: {0}" -f $MaxFrames)
        }
        & $node $matrix
        if ($LASTEXITCODE -ne 0) {
            throw "Real-site capture failed with exit code $LASTEXITCODE"
        }
    }
    finally {
        $env:REAL_SITE_FILTER = $previousFilter
        $env:REAL_SITE_STEP = $previousStep
        $env:REAL_SITE_MAX_FRAMES = $previousMaxFrames
        $env:REAL_SITE_ROOT = $previousRoot
    }
}

Write-Output "==> Building frame checker"
dotnet build $checker -c Debug --nologo | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "WebFrameCheck build failed."
}

$totalPairs = 0
$totalValid = 0
$totalRejected = 0
$totalExact = 0
$totalAbsoluteError = 0L
$maximumError = 0
$results = New-Object System.Collections.Generic.List[object]
$categoryBySite = @{
    "sina-news" = "news"; "thepaper" = "news"; "xinhua" = "news"; "people" = "news"
    "qq-news" = "news"; "netease" = "news"; "chinanews" = "news"; "cctv" = "news"
    "36kr" = "news"; "ithome" = "news"; "mydrivers" = "dynamic-news"; "eastmoney" = "dynamic-news"
    "sspai" = "news"; "gov-cn" = "gov"
    "baidu-search" = "search-docs"; "cnblogs" = "search-docs"; "juejin" = "search-docs"
    "icourse163" = "search-docs"; "baike" = "search-docs"
    "jd-item" = "ecommerce"; "suning" = "ecommerce"; "ctrip" = "ecommerce"
    "hupu" = "community"; "douban-movie" = "community"; "weibo-hot" = "community"
    "autohome" = "auto"; "yiche" = "auto"; "dongchedi" = "auto"
    "bilibili" = "video"; "iqiyi" = "video"; "youku" = "video"; "vqq" = "video"
    "51job" = "jobs"; "zhihu" = "login-wall"
}
$categoryTotals = @{}
foreach ($siteDir in Get-ChildItem -LiteralPath $dataRoot -Directory | Sort-Object Name) {
    $meta = Join-Path $siteDir.FullName "meta.json"
    if (-not (Test-Path -LiteralPath $meta -PathType Leaf)) {
        continue
    }
    $output = & dotnet run --project $checker -c Debug --no-build -- --meta $meta 2>&1 | Out-String
    $line = ($output -split "`n" | Where-Object { $_ -match "^SUMMARY " } | Select-Object -Last 1)
    if (-not $line) {
        Write-Output ("{0,-16} NO SUMMARY" -f $siteDir.Name)
        continue
    }
    $pairs = [int]([regex]::Match($line, "pairs=(\d+)").Groups[1].Value)
    $valid = [int]([regex]::Match($line, "valid=(\d+)").Groups[1].Value)
    $exact = [int]([regex]::Match($line, "exact=(\d+)").Groups[1].Value)
    $rejected = [int]([regex]::Match($line, "rejected=(\d+)").Groups[1].Value)
    $siteMeanError = [double]([regex]::Match($line, "meanErr=([\d.]+)").Groups[1].Value)
    $siteMaxError = [int]([regex]::Match($line, "maxErr=(\d+)").Groups[1].Value)
    $totalPairs += $pairs
    $totalValid += $valid
    $totalRejected += $rejected
    $totalExact += $exact
    $totalAbsoluteError += [long][Math]::Round($siteMeanError * $valid)
    $maximumError = [Math]::Max($maximumError, $siteMaxError)
    $category = if ($categoryBySite.ContainsKey($siteDir.Name)) { $categoryBySite[$siteDir.Name] } else { "other" }
    if (-not $categoryTotals.ContainsKey($category)) {
        $categoryTotals[$category] = @{ Pairs = 0; Valid = 0; Exact = 0 }
    }
    $categoryTotals[$category].Pairs += $pairs
    $categoryTotals[$category].Valid += $valid
    $categoryTotals[$category].Exact += $exact
    $results.Add([pscustomobject]@{ Site = $siteDir.Name; Pairs = $pairs; Valid = $valid; Exact = $exact; Rejected = $rejected })
    Write-Output ("{0,-16} pairs={1,3} valid={2,3} exact={3,3} rejected={4,3}" -f $siteDir.Name, $pairs, $valid, $exact, $rejected)
    foreach ($failure in ($output -split "`n" | Where-Object { $_ -match "^  FAILURE " })) {
        Write-Output ("  " + $failure.Trim())
    }
}

if ($totalPairs -eq 0) {
    Write-Output "FAIL: no real-site frames were checked."
    exit 1
}
$rate = $totalValid / [double]$totalPairs
$exactRate = $totalExact / [double]$totalPairs
$meanError = if ($totalValid -gt 0) { $totalAbsoluteError / [double]$totalValid } else { [double]::MaxValue }
Write-Output ("TOTAL pairs={0} valid={1} exact={2} rejected={3} acceptance={4:P1} exactRate={5:P1} meanErr={6:F2} maxErr={7}" -f $totalPairs, $totalValid, $totalExact, $totalRejected, $rate, $exactRate, $meanError, $maximumError)
$stablePairs = 0
$stableValid = 0
$stableExact = 0
foreach ($category in ($categoryTotals.Keys | Sort-Object)) {
    $entry = $categoryTotals[$category]
    $categoryRate = if ($entry.Pairs -gt 0) { $entry.Valid / [double]$entry.Pairs } else { 1.0 }
    Write-Output ("CATEGORY {0,-12} pairs={1,3} valid={2,3} exact={3,3} acceptance={4:P1}" -f $category, $entry.Pairs, $entry.Valid, $entry.Exact, $categoryRate)
    if ($category -ne "video" -and $category -ne "jobs" -and $category -ne "login-wall" -and $category -ne "dynamic-news") {
        $stablePairs += $entry.Pairs
        $stableValid += $entry.Valid
        $stableExact += $entry.Exact
    }
}
$stableRate = if ($stablePairs -gt 0) { $stableValid / [double]$stablePairs } else { 1.0 }
Write-Output ("STABLE pairs={0} valid={1} exact={2} acceptance={3:P1}" -f $stablePairs, $stableValid, $stableExact, $stableRate)
if ($RequireAll) {
    if ($stableRate -lt 1.0) {
        Write-Output "FAIL: stable content-site acceptance is not 100%."
        exit 1
    }
    if ($rate -lt 1.0) {
        Write-Output "FAIL: overall real-site acceptance is not 100%."
        exit 1
    }
    if ($totalExact -lt $totalPairs) {
        Write-Output "FAIL: at least one accepted pair has a non-exact scroll offset."
        exit 1
    }
    Write-Output "PASS: all captured real-site pairs were accepted."
}
else {
    if ($stableRate -lt 0.90) {
        Write-Output "FAIL: stable content-site acceptance below 90%."
        exit 1
    }
    if ($rate -lt 0.80) {
        Write-Output "FAIL: overall real-site acceptance below 80%."
        exit 1
    }
    Write-Output "PASS: stable content-site acceptance is at least 90%."
}
