<#
.SYNOPSIS
    Sync binary config tables (*.pb) from the authoritative server repo into
    Assets/StreamingAssets/Tables/ and validate Unity .meta files on generated
    Table/RPC C# trees.

.DESCRIPTION
    Reads the authoritative binary table file list from
    Assets/Scripts/Table/Generated/*TableManager.cs (`BinaryFileName`) so the
    bundled data matches TableLoader.TableFileNames(useBinary: true) 1-to-1.
    Unchanged .pb files are skipped by SHA-256 to avoid noisy diffs/reimports;
    orphaned .pb files no longer referenced by TableLoader are removed.

.PARAMETER ServerRoot
    Path to the authoritative C++/Go server repo root. When omitted, auto-probes
    sibling directories (xuanming-server-mmo-cpp, xuanming-server-mmo, mmorpg)
    for proto/message_id.txt + generated/client_tables.
#>
param(
    [string]$ServerRoot = ""
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot  = (Resolve-Path (Join-Path $scriptDir "..")).Path
$tableCodeDir = Join-Path $repoRoot "Assets/Scripts/Table/Generated"
$locCodeDir   = Join-Path $repoRoot "Assets/Scripts/Localization/Generated"
$rpcCodeDir   = Join-Path $repoRoot "Assets/Scripts/Net/Generated/Rpc"
$dstDir       = Join-Path $repoRoot "Assets/StreamingAssets/Tables"
$locDstDir    = Join-Path $repoRoot "Assets/StreamingAssets/Localization"

if ([string]::IsNullOrWhiteSpace($ServerRoot)) {
    foreach ($candidate in @('xuanming-server-mmo-cpp', 'xuanming-server-mmo', 'mmorpg')) {
        $probe = [System.IO.Path]::GetFullPath((Join-Path $repoRoot "../$candidate"))
        if ((Test-Path -LiteralPath (Join-Path $probe 'proto/message_id.txt')) -and
            (Test-Path -LiteralPath (Join-Path $probe 'generated/client_tables'))) {
            $ServerRoot = $probe
            break
        }
    }
    if ([string]::IsNullOrWhiteSpace($ServerRoot)) {
        throw "Authoritative server repo with generated/client_tables not found (probed ../xuanming-server-mmo-cpp, ../xuanming-server-mmo, ../mmorpg); run server export or pass -ServerRoot explicitly."
    }
}
$ServerRoot = (Resolve-Path -LiteralPath $ServerRoot).Path
# Fail-closed: only consume server-filtered generated/client_tables (never fall back to unfiltered server generated/tables).
$srcDir = Join-Path $ServerRoot "generated/client_tables"
if (-not (Test-Path -LiteralPath $srcDir)) {
    throw "Server generated/client_tables directory not found: $srcDir (run server export first; refusing to read unfiltered generated/tables)."
}
if (-not (Test-Path -LiteralPath $tableCodeDir)) {
    throw "Client Table/Generated directory not found: $tableCodeDir (run server export first)."
}

# Collect exact BinaryFileName list from generated *TableManager.cs (fail-closed on mismatch).
$managers = @(Get-ChildItem -LiteralPath $tableCodeDir -File -Filter '*TableManager.cs' | Sort-Object Name)
if ($managers.Count -eq 0) {
    throw "No *TableManager.cs found under $tableCodeDir."
}

$expected = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$orderedNames = New-Object 'System.Collections.Generic.List[string]'
foreach ($mgr in $managers) {
    $text = Get-Content -LiteralPath $mgr.FullName -Raw
    if ($text -notmatch 'public const string BinaryFileName = "([^"]+)";') {
        throw "Missing BinaryFileName constant in $($mgr.FullName)"
    }
    $binName = $Matches[1]
    if ($expected.Add($binName)) { $orderedNames.Add($binName) }
}

$missing = @($orderedNames | Where-Object { -not (Test-Path -LiteralPath (Join-Path $srcDir $_)) })
if ($missing.Count -gt 0) {
    throw ("Missing binary table(s) in $srcDir : " + ($missing -join ", "))
}

if (-not (Test-Path -LiteralPath $dstDir)) {
    New-Item -ItemType Directory -Path $dstDir -Force | Out-Null
}

$copied = 0
$unchanged = 0
$totalBytes = 0L
foreach ($name in $orderedNames) {
    $srcFile = Join-Path $srcDir $name
    $dstFile = Join-Path $dstDir $name
    $srcHash = (Get-FileHash -LiteralPath $srcFile -Algorithm SHA256).Hash
    $needsCopy = $true
    if (Test-Path -LiteralPath $dstFile) {
        $dstHash = (Get-FileHash -LiteralPath $dstFile -Algorithm SHA256).Hash
        if ($srcHash -eq $dstHash) { $needsCopy = $false }
    }
    if ($needsCopy) {
        Copy-Item -LiteralPath $srcFile -Destination $dstFile -Force
        $copied++
    } else {
        $unchanged++
    }
    $totalBytes += (Get-Item -LiteralPath $dstFile).Length
}

# Prune stale .pb files (and their Unity .meta) removed from TableLoader.
$removed = 0
foreach ($existing in @(Get-ChildItem -LiteralPath $dstDir -File -Filter '*.pb')) {
    if (-not $expected.Contains($existing.Name)) {
        Remove-Item -LiteralPath $existing.FullName -Force
        $metaPath = $existing.FullName + '.meta'
        if (Test-Path -LiteralPath $metaPath) { Remove-Item -LiteralPath $metaPath -Force }
        $removed++
    }
}

# Sync per-language localization packs (locale_*.pb + locale_manifest.json) when server repo exports them.
$locSrcDir = Join-Path $ServerRoot "generated/client_localization"
$locSynced = $false
$locCopied = 0
$locUnchanged = 0
$locRemoved = 0
$locTotalBytes = 0L
$locCount = 0
if (Test-Path -LiteralPath $locSrcDir) {
    $catalogPath = Join-Path $locCodeDir "UiLanguageCatalog.cs"
    if (-not (Test-Path -LiteralPath $catalogPath)) {
        throw "Client Localization/Generated/UiLanguageCatalog.cs not found: $catalogPath (run server export first)."
    }
    $catalogText = Get-Content -LiteralPath $catalogPath -Raw
    $locMatches = [regex]::Matches($catalogText, 'new UiLanguageInfo\("[^"]+",\s*"[^"]+",\s*"([^"]+\.pb)"\)')
    if ($locMatches.Count -eq 0) {
        throw "No UiLanguageInfo binary filenames found in $catalogPath"
    }
    $locExpected = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $locOrdered = New-Object 'System.Collections.Generic.List[string]'
    foreach ($m in $locMatches) {
        $bin = $m.Groups[1].Value
        if ($locExpected.Add($bin)) { $locOrdered.Add($bin) }
    }
    $locMissing = @($locOrdered | Where-Object { -not (Test-Path -LiteralPath (Join-Path $locSrcDir $_)) })
    if ($locMissing.Count -gt 0) {
        throw ("Missing localization pack(s) in $locSrcDir : " + ($locMissing -join ", "))
    }
    if (-not (Test-Path -LiteralPath $locDstDir)) {
        New-Item -ItemType Directory -Path $locDstDir -Force | Out-Null
    }
    $locCopyList = New-Object 'System.Collections.Generic.List[string]'
    foreach ($n in $locOrdered) { $locCopyList.Add($n) }
    if (Test-Path -LiteralPath (Join-Path $locSrcDir "locale_manifest.json")) {
        $locCopyList.Add("locale_manifest.json")
    }
    foreach ($name in $locCopyList) {
        $srcFile = Join-Path $locSrcDir $name
        $dstFile = Join-Path $locDstDir $name
        $srcHash = (Get-FileHash -LiteralPath $srcFile -Algorithm SHA256).Hash
        $needsCopy = $true
        if (Test-Path -LiteralPath $dstFile) {
            $dstHash = (Get-FileHash -LiteralPath $dstFile -Algorithm SHA256).Hash
            if ($srcHash -eq $dstHash) { $needsCopy = $false }
        }
        if ($needsCopy) {
            Copy-Item -LiteralPath $srcFile -Destination $dstFile -Force
            $locCopied++
        } else {
            $locUnchanged++
        }
        $locTotalBytes += (Get-Item -LiteralPath $dstFile).Length
    }
    foreach ($existing in @(Get-ChildItem -LiteralPath $locDstDir -File -Filter '*.pb')) {
        if (-not $locExpected.Contains($existing.Name)) {
            Remove-Item -LiteralPath $existing.FullName -Force
            $metaPath = $existing.FullName + '.meta'
            if (Test-Path -LiteralPath $metaPath) { Remove-Item -LiteralPath $metaPath -Force }
            $locRemoved++
        }
    }
    $locSynced = $true
    $locCount = $locOrdered.Count
}

# Ensure newly exported Table/Generated, Localization/Generated, and Rpc C# files have valid Unity .meta GUIDs.
$metaScript = Join-Path $scriptDir 'sync_proto_script_meta.ps1'
$tableMeta = & $metaScript -GeneratedDirectory $tableCodeDir
$locMeta = if (Test-Path -LiteralPath $locCodeDir) { & $metaScript -GeneratedDirectory $locCodeDir } else { $null }
$rpcMeta = if (Test-Path -LiteralPath $rpcCodeDir) { & $metaScript -GeneratedDirectory $rpcCodeDir } else { $null }

Write-Host "[sync_tables] server: $ServerRoot"
Write-Host "[sync_tables] output: $dstDir ($($orderedNames.Count) tables, $([Math]::Round($totalBytes / 1KB, 1)) KB; copied=$copied, unchanged=$unchanged, removed=$removed)"
if ($locSynced) {
    Write-Host "[sync_tables] locale: $locDstDir ($locCount packs, $([Math]::Round($locTotalBytes / 1KB, 1)) KB; copied=$locCopied, unchanged=$locUnchanged, removed=$locRemoved)"
}
Write-Host "[sync_tables] table script meta: checked=$($tableMeta.Checked), created=$($tableMeta.Created), repaired=$($tableMeta.Repaired)"
if ($null -ne $locMeta) {
    Write-Host "[sync_tables] loc script meta:   checked=$($locMeta.Checked), created=$($locMeta.Created), repaired=$($locMeta.Repaired)"
}
if ($null -ne $rpcMeta) {
    Write-Host "[sync_tables] rpc script meta:   checked=$($rpcMeta.Checked), created=$($rpcMeta.Created), repaired=$($rpcMeta.Repaired)"
}
