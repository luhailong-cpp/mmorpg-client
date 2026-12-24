#requires -Version 7.0
<#
.SYNOPSIS
    一键托管《问道 MMORPG》10 个独立 Origin 的 WebGL 客户端（:18101..18110 + 5v5 控制台 :18100）。
    自动将每个端口的 /api/* 反向代理到本机 Java gateway_node (:8081)，免 CORS；若尚未构建可加 -Rebuild。
#>
[CmdletBinding()]
param(
    [int]$BasePort = 18100,
    [string]$GatewayUrl = "http://127.0.0.1:8081",
    [string]$BuildDir = "",
    [string]$AccountPrefix = "dev_pvp",
    [string]$Password = "123456",
    [switch]$Rebuild,
    [switch]$CloseEditor,
    [switch]$OpenPortal,
    [switch]$OpenTenTabs,
    [switch]$Background
)

$ErrorActionPreference = 'Stop'
$clientRoot = Split-Path $PSScriptRoot -Parent
if (-not $BuildDir) { $BuildDir = Join-Path $clientRoot 'Builds\WebGL' }
$serverScript = Join-Path $PSScriptRoot 'serve_10_webgl_5v5.py'
$buildScript = Join-Path $PSScriptRoot 'build_webgl.ps1'

function Test-Health([string]$url) {
    try {
        $resp = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 2
        return ($resp.StatusCode -eq 200)
    } catch {
        return $false
    }
}

if ($Rebuild -or -not (Test-Path -LiteralPath (Join-Path $BuildDir 'index.html') -PathType Leaf)) {
    $buildArgs = @('-NoProfile', '-File', $buildScript, '-Development', '-OutDir', $BuildDir, '-CleanOutDir')
    if ($CloseEditor) { $buildArgs += '-CloseEditor' }
    & pwsh @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "WebGL 构建失败（退出码 $LASTEXITCODE）。" }
}

if (-not (Test-Health "$($GatewayUrl.TrimEnd('/'))/api/server-list")) {
    Write-Warning "本机网关 $GatewayUrl/api/server-list 当前未响应，请确认 xuanming-server-mmo-cpp 本地服已启动。"
}

$startedProc = $null
if (-not (Test-Health "http://127.0.0.1:$BasePort/healthz")) {
    $python = Get-Command python -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $python) { $python = Get-Command py -ErrorAction SilentlyContinue | Select-Object -First 1 }
    if (-not $python) { throw "找不到 python，无法启动 WebGL 10 开托管服务。" }

    Write-Output "Starting 10-client 5v5 WebGL server on :$BasePort..:$($BasePort + 10) (proxy -> $GatewayUrl) ..."
    $startedProc = Start-Process -FilePath $python.Source -ArgumentList @(
        $serverScript,
        "--host", "127.0.0.1",
        "--base-port", "$BasePort",
        "--build-dir", $BuildDir,
        "--gateway-url", $GatewayUrl,
        "--account-prefix", $AccountPrefix,
        "--password", $Password
    ) -WorkingDirectory $clientRoot -WindowStyle Hidden -PassThru

    $ok = $false
    for ($i = 0; $i -lt 30; $i++) {
        if (Test-Health "http://127.0.0.1:$BasePort/healthz") { $ok = $true; break }
        Start-Sleep -Milliseconds 300
    }
    if (-not $ok) { throw "WebGL 托管服务启动超时：http://127.0.0.1:$BasePort/healthz" }
}

$health = Invoke-RestMethod -Uri "http://127.0.0.1:$BasePort/healthz" -TimeoutSec 5
Write-Output "=== 问道 MMORPG · 10 开 5v5 WebGL 客户端已就绪 ==="
Write-Output "5v5 总控台: $($health.portalUrl)"
foreach ($c in $health.clients) {
    Write-Output ("P{0:00} [{1}] {2} : {3}" -f $c.slot, $c.team, $c.account, $c.url)
}

if ($OpenPortal) {
    Start-Process $health.portalUrl
}
if ($OpenTenTabs) {
    foreach ($c in $health.clients) {
        Start-Process $c.url
        Start-Sleep -Milliseconds 250
    }
}

if (-not $Background -and $startedProc) {
    Write-Output "按 Enter 键停止本次启动的 WebGL 托管服务..."
    [void][Console]::ReadLine()
    Stop-Process -Id $startedProc.Id -Force -ErrorAction SilentlyContinue
}
