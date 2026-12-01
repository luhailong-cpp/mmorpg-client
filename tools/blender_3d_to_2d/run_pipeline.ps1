<#
.SYNOPSIS
  《五行奇谈》3D→2D 角色序列帧一键流水线入口（自动探测 Blender，全程使用仓库相对路径，换电脑零改造即可运行）。

.EXAMPLE
  # 方式 A：使用内置标定素体完整跑通母版构建 + 俯角对比 + 渲染 + 打包 + 叠图验收
  pwsh -File tools/blender_3d_to_2d/run_pipeline.ps1 -CharacterId 01_ice_sword_girl -WithCalibrationHero -PitchCompare "35,38,42"

  # 方式 B：导入 AI-3D / 美术 .glb 或 .fbx 模型并一键出图打包
  pwsh -File tools/blender_3d_to_2d/run_pipeline.ps1 -CharacterId 01_ice_sword_girl -ModelPath "tools/blender_3d_to_2d/poc_01_ice_sword_girl/01_ice_sword_girl.glb"
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$CharacterId,
    [string]$ModelPath = "",
    [switch]$WithCalibrationHero,
    [string]$WorkDir = "",
    [double]$Pitch = 24.0,
    [double]$ModelYawOffset = 0.0,
    [int]$RenderResolution = 1024,
    [ValidateSet(512, 1024)]
    [int]$PackSize = 512,
    [string]$Actions = "idle,run,attack,cast,hit",
    [string]$PitchCompare = "",
    [int]$FrameLimit = 0,
    [string]$CompositeBg = "Docs/VerificationEvidence/world-hud-20261022/00-closed_1920x1080.png",
    [string]$CompositeBattleBg = "../docs/assets/battle-formation-preview.jpg",
    [string]$BlenderExe = ""
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path

function Resolve-BlenderExe([string]$Explicit) {
    if ($Explicit -and (Test-Path -LiteralPath $Explicit)) { return (Resolve-Path $Explicit).Path }
    $cmd = Get-Command blender -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $roots = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Blender"),
        "C:\Program Files\Blender Foundation",
        "D:\Program Files\Blender Foundation"
    )
    foreach ($r in $roots) {
        if (Test-Path -LiteralPath $r) {
            $found = Get-ChildItem -Path $r -Recurse -Filter "blender.exe" -ErrorAction SilentlyContinue |
                Sort-Object FullName -Descending | Select-Object -First 1
            if ($found) { return $found.FullName }
        }
    }
    throw "未找到 blender.exe，请先安装 Blender 4.2/4.5 LTS 或通过 -BlenderExe 指定路径。"
}

$blender = Resolve-BlenderExe $BlenderExe
Write-Host "[Qdao3Dto2D] Using Blender: $blender"

$targetWork = if ([string]::IsNullOrWhiteSpace($WorkDir)) {
    Join-Path $RepoRoot "tools/blender_3d_to_2d/work_$CharacterId"
} elseif ([IO.Path]::IsPathRooted($WorkDir)) {
    $WorkDir
} else {
    Join-Path $RepoRoot $WorkDir
}
New-Item -ItemType Directory -Force -Path $targetWork | Out-Null

$blendPath = Join-Path $targetWork "$CharacterId`_stage.blend"
$rawDir = Join-Path $targetWork "raw_renders"
$packedDir = Join-Path $targetWork "packed_$PackSize"

$buildScript = Join-Path $PSScriptRoot "build_master_stage.py"
$renderScript = Join-Path $PSScriptRoot "render_qdao_character.py"
$packScript = Join-Path $PSScriptRoot "pack_qdao_delivery.py"

$buildArgs = @("-b", "--python", $buildScript, "--", "--output", $blendPath, "--pitch", "$Pitch", "--resolution", "$RenderResolution", "--model-yaw-offset", "$ModelYawOffset")
if (-not [string]::IsNullOrWhiteSpace($ModelPath)) {
    $resolvedModel = if ([IO.Path]::IsPathRooted($ModelPath)) { $ModelPath } else { Join-Path $RepoRoot $ModelPath }
    $buildArgs += @("--import-model", $resolvedModel)
} elseif ($WithCalibrationHero) {
    $buildArgs += "--with-calibration-hero"
} else {
    throw "请指定 -ModelPath <.glb/.fbx> 或 -WithCalibrationHero。"
}

Write-Host "[Qdao3Dto2D] Step 1/3: Building master stage..."
& $blender @buildArgs
if ($LASTEXITCODE -ne 0) { throw "build_master_stage.py failed with exit code $LASTEXITCODE" }

$renderArgs = @(
    "-b", $blendPath, "--python", $renderScript, "--",
    "--character-id", $CharacterId,
    "--output-dir", $rawDir,
    "--actions", $Actions,
    "--pitch", "$Pitch"
)
if (-not [string]::IsNullOrWhiteSpace($PitchCompare)) {
    $renderArgs += @("--pitch-compare", $PitchCompare)
}
if ($FrameLimit -gt 0) {
    $renderArgs += @("--frame-limit", "$FrameLimit")
}

Write-Host "[Qdao3Dto2D] Step 2/3: Rendering sprites in Blender..."
& $blender @renderArgs
if ($LASTEXITCODE -ne 0) { throw "render_qdao_character.py failed with exit code $LASTEXITCODE" }

$packArgs = @($packScript, "--raw-dir", $rawDir, "--output-dir", $packedDir, "--size", "$PackSize")
if (-not [string]::IsNullOrWhiteSpace($CompositeBg)) {
    $resolvedBg = if ([IO.Path]::IsPathRooted($CompositeBg)) { $CompositeBg } else { Join-Path $RepoRoot $CompositeBg }
    if (Test-Path -LiteralPath $resolvedBg) {
        $packArgs += @("--composite-bg", $resolvedBg)
    }
}
if (-not [string]::IsNullOrWhiteSpace($CompositeBattleBg)) {
    $resolvedBattleBg = if ([IO.Path]::IsPathRooted($CompositeBattleBg)) { $CompositeBattleBg } else { Join-Path $RepoRoot $CompositeBattleBg }
    if (Test-Path -LiteralPath $resolvedBattleBg) {
        $packArgs += @("--composite-battle-bg", $resolvedBattleBg)
    }
}

Write-Host "[Qdao3Dto2D] Step 3/3: Post-processing, foot-pivot locking, and QA packing..."
& python @packArgs
if ($LASTEXITCODE -ne 0) { throw "pack_qdao_delivery.py failed with exit code $LASTEXITCODE" }

Write-Host "[Qdao3Dto2D] DONE -> $packedDir"
