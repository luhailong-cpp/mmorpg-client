#requires -Version 7.0
<#
.SYNOPSIS
  构建 mmorpg-client WebGL 客户端（默认 Development 档供本地多开 5v5 联调）。
.DESCRIPTION
  1. 自动按 ProjectSettings/ProjectVersion.txt 定位 Unity 7000 编辑器（需已安装 WebGL Build Support）。
  2. 可选 -CloseEditor：自动关闭当前打开本工程的 Unity 编辑器，解除 Temp/UnityLockfile 锁。
  3. 默认启用 -SlimResources（强烈推荐，否则 Assets/Resources 11.88GB 无损原图会突破 Unity resources.assets 4GB 及浏览器 2GB 上限）：
     在同盘 Builds/.webgl-stage/ 下按 O(1) 重命名暂移超重非必需目录（ShowcasePreview、地图 tiles/mid-autumn、
     归档动作、V14 HD 角色、2DRig、Pets、ModularMaps 等），保留全部 9 张地图 spring 底图、全套 UI/战斗/字体/音频与 V13 角色；
     无论构建成功或失败，finally 均无条件原位还原（带崩溃恢复清单）。
  4. 构建产物默认输出至 Builds/WebGL，并核验 index.html / Build/* / StreamingAssets / build-manifest.json。
#>
[CmdletBinding()]
param(
    [string]$UnityExe,
    [string]$OutDir,
    [switch]$Development,
    [switch]$CleanOutDir,
    [switch]$CloseEditor,
    [switch]$NoSlimResources,
    [switch]$KeepWebGLTarget,
    [ValidateSet('Auto', 'Landscape', 'Portrait')]
    [string]$Orientation = 'Auto',
    [string]$GatewayUrl,
    [string]$PassportOrigin,
    [string]$TermsUrl,
    [string]$PrivacyUrl
)

$ErrorActionPreference = 'Stop'
$projectPath = (Resolve-Path (Split-Path $PSScriptRoot -Parent)).Path
$projectVersion = Get-Content -LiteralPath (Join-Path $projectPath 'ProjectSettings/ProjectVersion.txt') -Raw
if ($projectVersion -notmatch '(?m)^m_EditorVersion:[ \t]*(\S+)') {
    throw '无法从 ProjectSettings/ProjectVersion.txt 读取 Unity 版本。'
}
$unityVersion = $Matches[1]

if (-not $UnityExe) {
    $candidates = @(
        (Join-Path $env:ProgramFiles "Unity/Hub/Editor/$unityVersion/Editor/Unity.exe")
        "E:\u3d\$unityVersion\Editor\Unity.exe"
        (Join-Path (Split-Path $projectPath -Parent) "tools/Unity/$unityVersion/Editor/Unity.exe")
    )
    $UnityExe = $candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (-not $UnityExe -or -not (Test-Path -LiteralPath $UnityExe -PathType Leaf)) {
    throw "找不到 Unity $unityVersion。请安装该版本，或用 -UnityExe 指定 Unity.exe。"
}
$UnityExe = (Resolve-Path -LiteralPath $UnityExe).Path
$webglModuleDir = Join-Path (Split-Path $UnityExe -Parent) 'Data\PlaybackEngines\WebGLSupport'
if (-not (Test-Path -LiteralPath $webglModuleDir -PathType Container)) {
    throw "Unity $unityVersion 缺少 WebGL Build Support 模块：$webglModuleDir"
}

if (-not $Development -and (-not $GatewayUrl -or -not $TermsUrl -or -not $PrivacyUrl)) {
    Write-Host "[build-webgl] 未传正式包外部域名参数，自动按 -Development 本地联调档构建。"
    $Development = $true
}
if ($Development) {
    if (-not $TermsUrl) { $TermsUrl = 'http://127.0.0.1:18100/legal/terms' }
    if (-not $PrivacyUrl) { $PrivacyUrl = 'http://127.0.0.1:18100/legal/privacy' }
}

$buildsRoot = Join-Path $projectPath 'Builds'
$null = New-Item -ItemType Directory -Path $buildsRoot -Force
if (-not $OutDir) { $OutDir = Join-Path $buildsRoot 'WebGL' }
$OutDir = [IO.Path]::TrimEndingDirectorySeparator(
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutDir))

# 检查并按需关闭占用当前工程的 Unity Editor
$normProject = $projectPath.Replace('\', '/').ToLowerInvariant()
$lockFile = Join-Path $projectPath 'Temp\UnityLockfile'
$runningEditors = @(Get-CimInstance Win32_Process -Filter "Name = 'Unity.exe'" -ErrorAction SilentlyContinue | Where-Object {
    $cmd = ($_.CommandLine ?? '').Replace('\', '/').ToLowerInvariant()
    $cmd.Contains($normProject) -and -not $cmd.Contains('-name "assetimportworker')
})
if ($runningEditors.Count -gt 0) {
    if (-not $CloseEditor) {
        throw "工程正被 Unity 编辑器打开（PID: $($runningEditors.ProcessId -join ',')）。请关闭编辑器或传 -CloseEditor。"
    }
    foreach ($ed in $runningEditors) {
        Write-Host "[build-webgl] Closing Unity Editor PID=$($ed.ProcessId) ..."
        $p = Get-Process -Id $ed.ProcessId -ErrorAction SilentlyContinue
        if ($p) {
            $null = $p.CloseMainWindow()
            if (-not $p.WaitForExit(15000)) {
                Write-Host "[build-webgl] Force-stopping Unity Editor PID=$($ed.ProcessId) ..."
                Stop-Process -Id $ed.ProcessId -Force -ErrorAction SilentlyContinue
            }
        }
    }
    # 等待所有关联子进程释放锁文件
    for ($i = 0; $i -lt 40; $i++) {
        $leftover = @(Get-CimInstance Win32_Process -Filter "Name = 'Unity.exe'" -ErrorAction SilentlyContinue | Where-Object {
            (($_.CommandLine ?? '').Replace('\', '/').ToLowerInvariant()).Contains($normProject)
        })
        if ($leftover.Count -eq 0 -and -not (Test-Path -LiteralPath $lockFile)) { break }
        Start-Sleep -Milliseconds 500
    }
    if (Test-Path -LiteralPath $lockFile) {
        $leftover = @(Get-CimInstance Win32_Process -Filter "Name = 'Unity.exe'" -ErrorAction SilentlyContinue | Where-Object {
            (($_.CommandLine ?? '').Replace('\', '/').ToLowerInvariant()).Contains($normProject)
        })
        if ($leftover.Count -gt 0) {
            foreach ($lp in $leftover) { Stop-Process -Id $lp.ProcessId -Force -ErrorAction SilentlyContinue }
            Start-Sleep -Seconds 2
        }
        if (Test-Path -LiteralPath $lockFile) {
            Remove-Item -LiteralPath $lockFile -Force -ErrorAction SilentlyContinue
        }
    }
} elseif (Test-Path -LiteralPath $lockFile) {
    Remove-Item -LiteralPath $lockFile -Force -ErrorAction SilentlyContinue
}

$stageRoot = Join-Path $buildsRoot '.webgl-stage'
$stageManifest = Join-Path $buildsRoot '.webgl-stage-manifest.json'

function Restore-StagedResources {
    if (-not (Test-Path -LiteralPath $stageManifest -PathType Leaf)) { return }
    Write-Host "[build-webgl] Restoring staged Resources from $stageRoot ..."
    $entries = @(Get-Content -LiteralPath $stageManifest -Raw | ConvertFrom-Json)
    [Array]::Reverse($entries)
    foreach ($e in $entries) {
        if ((Test-Path -LiteralPath $e.staged) -and -not (Test-Path -LiteralPath $e.original)) {
            $parent = Split-Path $e.original -Parent
            if (-not (Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Path $parent -Force }
            Move-Item -LiteralPath $e.staged -Destination $e.original
        } elseif ((Test-Path -LiteralPath $e.staged -PathType Container) -and (Test-Path -LiteralPath $e.original -PathType Container)) {
            Get-ChildItem -LiteralPath $e.staged -Force | ForEach-Object {
                $targetChild = Join-Path $e.original $_.Name
                if (-not (Test-Path -LiteralPath $targetChild)) {
                    Move-Item -LiteralPath $_.FullName -Destination $targetChild
                }
            }
        }
        if ($e.stagedMeta -and (Test-Path -LiteralPath $e.stagedMeta) -and -not (Test-Path -LiteralPath $e.originalMeta)) {
            Move-Item -LiteralPath $e.stagedMeta -Destination $e.originalMeta
        }
    }
    Remove-Item -LiteralPath $stageManifest -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $stageRoot) {
        Remove-Item -LiteralPath $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host "[build-webgl] All staged Resources restored intact."
}

# 若上次构建被异常强杀，先自动还原
Restore-StagedResources

if (Test-Path -LiteralPath $OutDir) {
    if ($CleanOutDir) {
        Remove-Item -LiteralPath $OutDir -Recurse -Force
    } elseif ((Get-ChildItem -LiteralPath $OutDir -Force -ErrorAction SilentlyContinue | Measure-Object).Count -gt 0) {
        throw "输出目录非空：$OutDir（可传 -CleanOutDir 覆盖重建或指定新的 -OutDir）"
    }
}

$stagedList = New-Object System.Collections.Generic.List[object]

function Add-StageEntry([string]$relPath) {
    $orig = Join-Path $projectPath $relPath
    if (-not (Test-Path -LiteralPath $orig)) { return }
    $idx = $stagedList.Count
    $dest = Join-Path $stageRoot ("item_{0:D4}" -f $idx)
    $origMeta = "$orig.meta"
    $destMeta = if (Test-Path -LiteralPath $origMeta -PathType Leaf) { "$dest.meta" } else { $null }
    Move-Item -LiteralPath $orig -Destination $dest
    if ($destMeta) { Move-Item -LiteralPath $origMeta -Destination $destMeta }
    $stagedList.Add([PSCustomObject]@{
        rel          = $relPath
        original     = $orig
        staged       = $dest
        originalMeta = if ($destMeta) { $origMeta } else { $null }
        stagedMeta   = $destMeta
    })
}

$buildId = "$(Get-Date -Format 'yyyyMMdd-HHmmss-fff')-$PID"
$logDir = Join-Path $projectPath 'Logs'
$null = New-Item -ItemType Directory -Path $logDir -Force
$logFile = Join-Path $logDir "build-webgl-$buildId.log"

try {
    if (-not $NoSlimResources) {
        $null = New-Item -ItemType Directory -Path $stageRoot -Force
        # 1. 超重非必需目录（运行期均有完整降级/回退）
        $fixedStagePaths = @(
            'Assets\Resources\World\ShowcasePreview',
            'Assets\Resources\World\Characters\QdaoArchivedActions20261005',
            'Assets\Resources\World\Characters\QdaoOriginalRosterV14',
            'Assets\Resources\World\Characters\2DRig',
            'Assets\Resources\World\Characters\QdaoRunVariants20261105',
            'Assets\Resources\World\Pets',
            'Assets\Resources\World\ModularMaps',
            'Assets\Resources\World\Tianyong\Textures'
        )
        foreach ($rp in $fixedStagePaths) { Add-StageEntry $rp }

        # 2. 地图目录：保留全部 9 张图的 catalog / spring 底图 (layout.png) 与导航掩码，暂移所有 mid-autumn 及高分 tiles/
        $mapsRoot = Join-Path $projectPath 'Assets\Resources\World\QdaoMaps20261102'
        if (Test-Path -LiteralPath $mapsRoot) {
            $midAutumnDirs = @(Get-ChildItem -LiteralPath $mapsRoot -Directory -Recurse | Where-Object { $_.Name -eq 'mid-autumn' })
            foreach ($d in $midAutumnDirs) {
                $rel = [IO.Path]::GetRelativePath($projectPath, $d.FullName)
                Add-StageEntry $rel
            }
            $tileDirs = @(Get-ChildItem -LiteralPath $mapsRoot -Directory -Recurse | Where-Object { $_.Name -eq 'tiles' })
            foreach ($d in $tileDirs) {
                $rel = [IO.Path]::GetRelativePath($projectPath, $d.FullName)
                Add-StageEntry $rel
            }
        }

        if ($stagedList.Count -gt 0) {
            ($stagedList | ConvertTo-Json -Depth 4) | Set-Content -LiteralPath $stageManifest -Encoding UTF8
            Write-Host "[build-webgl] Temporarily staged $($stagedList.Count) heavy Resource folder(s) to fit WebGL 2GB/.data budget."
        }
    }

    $unityArgs = @(
        '-batchmode', '-nographics', '-quit',
        '-job-worker-count', '4',
        '-projectPath', $projectPath,
        '-buildTarget', 'WebGL',
        '-executeMethod', 'MmorpgClient.Editor.WebGLPlayerBuild.Build',
        '-clientOutputDirectory', $OutDir,
        '-logFile', $logFile
    )
    if ($Development) { $unityArgs += '-clientDevelopment' }
    if ($GatewayUrl) { $unityArgs += '-clientGatewayUrl', $GatewayUrl }
    if ($PassportOrigin) { $unityArgs += '-clientPassportOrigin', $PassportOrigin }
    if ($TermsUrl) { $unityArgs += '-clientTermsUrl', $TermsUrl }
    if ($PrivacyUrl) { $unityArgs += '-clientPrivacyUrl', $PrivacyUrl }

    Write-Host "[build-webgl] Unity $unityVersion | $UnityExe"
    Write-Host "[build-webgl] output=$OutDir"
    Write-Host "[build-webgl] development=$([bool]$Development)"
    Write-Host "[build-webgl] log=$logFile"

    $startInfo = [Diagnostics.ProcessStartInfo]::new($UnityExe)
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    foreach ($argument in $unityArgs) { $startInfo.ArgumentList.Add($argument) }

    $process = [Diagnostics.Process]::Start($startInfo)
    try {
        $process.WaitForExit()
        $unityExitCode = $process.ExitCode
    } finally {
        $process.Dispose()
    }

    $indexPath = Join-Path $OutDir 'index.html'
    $buildSubDir = Join-Path $OutDir 'Build'
    if ($unityExitCode -ne 0 -or
        -not (Test-Path -LiteralPath $indexPath -PathType Leaf) -or
        -not (Test-Path -LiteralPath $buildSubDir -PathType Container)) {
        if (Test-Path -LiteralPath $logFile) {
            Get-Content -LiteralPath $logFile -Tail 60 | Out-Host
        }
        throw "WebGL 构建失败或产物不完整（Unity 退出码 $unityExitCode）。日志：$logFile"
    }

    Write-Host "[build-webgl] Build succeeded! Output artifacts:"
    if ($Orientation -ne 'Auto') {
        $deviceOrientation = if ($Orientation -eq 'Portrait') { 'portrait' } else { 'landscape' }
        $miniGameConfigPath = Join-Path $OutDir 'minigame-orientation.json'
        (@{
            deviceOrientation = $deviceOrientation
            orientationMode   = $Orientation
        } | ConvertTo-Json) | Set-Content -LiteralPath $miniGameConfigPath -Encoding UTF8
        Write-Host "[build-webgl] Wrote mini-game orientation manifest: $miniGameConfigPath ($deviceOrientation)"
    }
    Get-ChildItem -LiteralPath $buildSubDir -File | ForEach-Object {
        Write-Host ("  Build/{0,-42} {1,8:F2} MB" -f $_.Name, ($_.Length / 1MB))
    }
    $totalBytes = (Get-ChildItem -LiteralPath $OutDir -Recurse -File | Measure-Object Length -Sum).Sum
    Write-Host ("[build-webgl] Total output size: {0:F2} MB" -f ($totalBytes / 1MB))
}
finally {
    try {
        if (-not $KeepWebGLTarget -and -not $NoSlimResources) {
            # 先在轻量资源状态下切回 win64，再 O(1) 还原暂移目录，既避免 8 分钟全量重扫又保证编辑器打开仍在 win64。
            Write-Host "[build-webgl] Restoring active build target to win64 for fast Editor reopen ..."
            $restoreLog = Join-Path $logDir "restore-win64-$buildId.log"
            # 用 Process.WaitForExit 替代 Start-Process -Wait，避免 Unity 退出后残留 MSBuild /nodeReuse 子进程卡死脚本。
            $restoreStartInfo = [Diagnostics.ProcessStartInfo]::new($UnityExe)
            $restoreStartInfo.UseShellExecute = $false
            $restoreStartInfo.CreateNoWindow = $true
            foreach ($arg in @('-batchmode', '-nographics', '-quit', '-projectPath', $projectPath, '-buildTarget', 'win64', '-logFile', $restoreLog)) {
                $restoreStartInfo.ArgumentList.Add($arg)
            }
            $rp = [Diagnostics.Process]::Start($restoreStartInfo)
            try {
                $rp.WaitForExit()
                if ($rp.ExitCode -ne 0) {
                    Write-Warning "[build-webgl] Restore win64 target exited with $($rp.ExitCode); log: $restoreLog"
                }
            } finally {
                $rp.Dispose()
            }
        }
    }
    finally {
        Restore-StagedResources
    }
}
