[CmdletBinding()]
param(
    [string]$ClientRoot = (Split-Path $PSScriptRoot -Parent),
    [string]$ServerRoot = (Resolve-Path (Join-Path (Split-Path $PSScriptRoot -Parent) '../xuanming-server-mmo-cpp')).Path,
    [string]$OutJson = '',
    [string]$SkipFilesPath = '',
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
$ClientRoot = (Resolve-Path -LiteralPath $ClientRoot).Path
$ServerRoot = (Resolve-Path -LiteralPath $ServerRoot).Path

$sdkDir = Get-ChildItem 'C:/Program Files/dotnet/sdk' -Directory |
    Where-Object { Test-Path (Join-Path $_.FullName 'Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll') } |
    Sort-Object Name -Descending | Select-Object -First 1
if (-not $sdkDir) { throw '未找到带 Roslyn 编译器 SDK 的 dotnet 目录。' }

$roslynDir = Join-Path $sdkDir.FullName 'Roslyn/bincore'
$csc = Join-Path $roslynDir 'csc.dll'
$netRuntimeDir = Get-ChildItem 'C:/Program Files/dotnet/shared/Microsoft.NETCore.App' -Directory |
    Where-Object { $_.Name.StartsWith('8.0.') } |
    Sort-Object Name -Descending | Select-Object -First 1
if (-not $netRuntimeDir) { throw '未找到 .NET 8.0 Runtime 目录。' }

$workDir = Join-Path ([IO.Path]::GetTempPath()) ('loc_extractor_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $workDir | Out-Null

try {
    # 1. Export existing UiText.xlsx + ServerText.xlsx entries to JSON for ID reuse
    $existingJson = Join-Path $workDir 'existing.json'
    $locDir = Join-Path $ServerRoot 'data/localization'
    $pyScript = @"
import json
from pathlib import Path
import openpyxl

loc_dir = Path(r'$locDir')
items = []
for name in ('UiText.xlsx', 'ServerText.xlsx', 'UiText_Game.xlsx', 'UiText_Ui.xlsx', 'UiText_WorldAndCore.xlsx'):
    p = loc_dir / name
    if not p.is_file():
        continue
    wb = openpyxl.load_workbook(p, read_only=True, data_only=True)
    ws = wb.active
    hdr = [str(c).strip().lower() if c is not None else '' for c in next(ws.iter_rows(min_row=1, max_row=1, values_only=True))]
    idx_id = hdr.index('id')
    idx_const = hdr.index('const_name')
    idx_mod = hdr.index('module')
    idx_zh = hdr.index('zh_cn')
    for row in ws.iter_rows(min_row=3, values_only=True):
        if not row or row[idx_id] is None:
            continue
        items.append({
            'Id': int(row[idx_id]),
            'ConstName': str(row[idx_const]).strip(),
            'Module': str(row[idx_mod] or '').strip(),
            'ZhCn': '' if row[idx_zh] is None else str(row[idx_zh]),
        })
    wb.close()
Path(r'$existingJson').write_text(json.dumps(items, ensure_ascii=False), encoding='utf-8')
print(f'Loaded {len(items)} existing localization entries for deduplication')
"@
    $pyScript | python -
    if ($LASTEXITCODE -ne 0) { throw '读取现有多语言源表失败。' }

    # 2. Extract DefineConstants from MmorpgClient.csproj so Roslyn parses exact Unity active branches
    [xml]$project = Get-Content -LiteralPath (Join-Path $ClientRoot 'MmorpgClient.csproj') -Raw
    $defines = @($project.Project.PropertyGroup | ForEach-Object { $_.DefineConstants } | Where-Object { $_ } | Select-Object -First 1)
    $definesStr = if ($defines.Count) { $defines[0] } else { '' }

    # 3. Compile LocalizationExtractor.cs against .NET 8 + Roslyn SDK DLLs
    $exeDll = Join-Path $workDir 'LocalizationExtractor.dll'
    $refDlls = @(
        (Join-Path $netRuntimeDir.FullName 'System.Private.CoreLib.dll'),
        (Join-Path $netRuntimeDir.FullName 'System.Runtime.dll'),
        (Join-Path $netRuntimeDir.FullName 'System.Console.dll'),
        (Join-Path $netRuntimeDir.FullName 'System.Collections.dll'),
        (Join-Path $netRuntimeDir.FullName 'System.Collections.Immutable.dll'),
        (Join-Path $netRuntimeDir.FullName 'System.Linq.dll'),
        (Join-Path $netRuntimeDir.FullName 'System.Text.RegularExpressions.dll'),
        (Join-Path $netRuntimeDir.FullName 'System.Text.Json.dll'),
        (Join-Path $netRuntimeDir.FullName 'System.Text.Encodings.Web.dll'),
        (Join-Path $netRuntimeDir.FullName 'System.Memory.dll'),
        (Join-Path $netRuntimeDir.FullName 'netstandard.dll'),
        (Join-Path $roslynDir 'Microsoft.CodeAnalysis.dll'),
        (Join-Path $roslynDir 'Microsoft.CodeAnalysis.CSharp.dll')
    )
    $rsp = Join-Path $workDir 'build.rsp'
    $compileArgs = @('-nologo', '-target:exe', '-langversion:10.0', "-out:`"$exeDll`"") +
        @($refDlls | ForEach-Object { "-r:`"$_`"" }) +
        @("`"$(Join-Path $PSScriptRoot 'LocalizationExtractor.cs')`"")
    $compileArgs | Set-Content -LiteralPath $rsp -Encoding utf8
    & dotnet exec $csc "@$rsp"
    if ($LASTEXITCODE -ne 0) { throw "LocalizationExtractor.cs 编译失败 ($LASTEXITCODE)" }

    # Copy Roslyn DLLs + runtimeconfig next to executable
    Copy-Item -Force (Join-Path $roslynDir 'Microsoft.CodeAnalysis.dll') $workDir
    Copy-Item -Force (Join-Path $roslynDir 'Microsoft.CodeAnalysis.CSharp.dll') $workDir
    Copy-Item -Force (Join-Path $roslynDir 'System.Collections.Immutable.dll') $workDir -ErrorAction SilentlyContinue
    Copy-Item -Force (Join-Path $roslynDir 'System.Reflection.Metadata.dll') $workDir -ErrorAction SilentlyContinue
    $runtimeConfig = @{
        runtimeOptions = @{
            tfm = 'net8.0'
            framework = @{
                name = 'Microsoft.NETCore.App'
                version = $netRuntimeDir.Name
            }
        }
    } | ConvertTo-Json -Depth 4
    Set-Content -LiteralPath (Join-Path $workDir 'LocalizationExtractor.runtimeconfig.json') -Value $runtimeConfig -Encoding utf8

    $runArgs = @(
        'exec', $exeDll,
        '--scripts-root', (Join-Path $ClientRoot 'Assets/Scripts'),
        '--tests-root', (Join-Path $ClientRoot 'Assets/Tests'),
        '--existing-json', $existingJson,
        '--defines', $definesStr
    )
    if ($SkipFilesPath) { $runArgs += @('--skip-files', $SkipFilesPath) }
    if ($OutJson) { $runArgs += @('--out-json', $OutJson) }
    if ($Apply) { $runArgs += '--apply' }

    & dotnet @runArgs
    if ($LASTEXITCODE -ne 0) { throw "LocalizationExtractor 运行失败 ($LASTEXITCODE)" }
}
finally {
    Remove-Item -Recurse -Force $workDir -ErrorAction SilentlyContinue
}
