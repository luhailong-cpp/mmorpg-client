[CmdletBinding()]
param(
    [string]$ProjectPath = (Split-Path $PSScriptRoot -Parent),
    [string]$Filter = ''
)
$ErrorActionPreference = 'Stop'
$ProjectPath = (Resolve-Path -LiteralPath $ProjectPath).Path
$workDir = Join-Path ([IO.Path]::GetTempPath()) ('mmorpg_loc_tests_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $workDir | Out-Null

try {
    $compiler = Get-ChildItem 'C:/Program Files/dotnet/sdk' -Directory |
        Where-Object { Test-Path (Join-Path $_.FullName 'Roslyn/bincore/csc.dll') } |
        Sort-Object Name -Descending | Select-Object -First 1
    if (-not $compiler) { throw '未找到现有 Roslyn 编译器，不自动安装工具。' }
    $csc = Join-Path $compiler.FullName 'Roslyn/bincore/csc.dll'

    [xml]$project = Get-Content -LiteralPath (Join-Path $ProjectPath 'MmorpgClient.csproj') -Raw
    $options = @('-nologo', '-target:library', '-langversion:9.0', '-nowarn:0169,0649')
    if (@($project.Project.PropertyGroup | Where-Object { $_.AllowUnsafeBlocks -eq 'true' }).Count) { $options += '-unsafe' }
    $defines = @($project.Project.PropertyGroup | ForEach-Object { $_.DefineConstants } | Where-Object { $_ } | Select-Object -First 1)
    if ($defines.Count) { $options += '-define:' + ($defines[0] -replace ';', ',') }

    $references = @($project.Project.ItemGroup | ForEach-Object { $_.Reference } |
        Where-Object { $_ -and $_.HintPath } | ForEach-Object {
            if ([IO.Path]::IsPathRooted($_.HintPath)) { $_.HintPath } else { Join-Path $ProjectPath $_.HintPath }
        })
    $missing = @($references | Where-Object { -not (Test-Path -LiteralPath $_) })
    if ($missing.Count) { throw ('项目引用缺失：' + ($missing -join ', ')) }

    $nunit = Get-ChildItem -LiteralPath (Join-Path $ProjectPath 'Library/PackageCache') -Directory |
        Where-Object { $_.Name.StartsWith('com.unity.ext.nunit@') } |
        ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Recurse -Filter 'nunit.framework.dll' } | Select-Object -First 1
    if (-not $nunit) { throw '缺少项目已缓存的 NUnit。' }
    $protobuf = $references | Where-Object { [IO.Path]::GetFileName($_) -eq 'Google.Protobuf.dll' } | Select-Object -First 1
    if (-not $protobuf) { throw '当前项目没有 Google.Protobuf 引用。' }

    $referenceArgs = @($references | ForEach-Object { '-r:"' + $_ + '"' })
    $runtimeSources = @(Get-ChildItem -LiteralPath (Join-Path $ProjectPath 'Assets/Scripts') -Recurse -Filter '*.cs' | ForEach-Object FullName)
    $testSources = @(
        'Assets/Tests/EditMode/Localization/LocalizationTests.cs',
        'Assets/Tests/EditMode/Localization/DiagnosticTextScanner.cs',
        'Assets/Tests/EditMode/Localization/DiagnosticTextEnglishTests.cs',
        'Assets/Tests/EditMode/Localization/PlayerTextLiteralTests.cs',
        'Assets/Tests/EditMode/Role/RoleRenameClientTests.cs',
        'Assets/Tests/EditMode/Role/RewardedAdModelAndComplianceTests.cs'
    ) | ForEach-Object { Join-Path $ProjectPath $_ }

    $runtimeDll = Join-Path $workDir 'LocRuntime.dll'
    $runtimeRsp = Join-Path $workDir 'runtime.rsp'
    $options + $referenceArgs + ('-out:"' + $runtimeDll + '"') + @($runtimeSources | ForEach-Object { '"' + $_ + '"' }) |
        Set-Content -LiteralPath $runtimeRsp -Encoding utf8
    & dotnet exec $csc "@$runtimeRsp"
    if ($LASTEXITCODE -ne 0) { throw "运行时编译失败，退出码 $LASTEXITCODE。" }

    $testsDll = Join-Path $workDir 'LocTests.dll'
    $testRsp = Join-Path $workDir 'tests.rsp'
    $options + $referenceArgs + ('-r:"' + $runtimeDll + '"') + ('-r:"' + $nunit.FullName + '"') + ('-out:"' + $testsDll + '"') +
        @($testSources | ForEach-Object { '"' + $_ + '"' }) | Set-Content -LiteralPath $testRsp -Encoding utf8
    & dotnet exec $csc "@$testRsp"
    if ($LASTEXITCODE -ne 0) { throw "测试编译失败，退出码 $LASTEXITCODE。" }

    $prevDotNetCwd = [Environment]::CurrentDirectory
    [Environment]::CurrentDirectory = $ProjectPath
    Push-Location $ProjectPath
    try {
        $unityCore = $references | Where-Object { [IO.Path]::GetFileName($_) -eq 'UnityEngine.CoreModule.dll' } | Select-Object -First 1
        foreach ($path in @($protobuf, $nunit.FullName, $unityCore, $runtimeDll) | Where-Object { $_ }) { [Reflection.Assembly]::LoadFrom($path) | Out-Null }
        $assembly = [Reflection.Assembly]::LoadFrom($testsDll)
        # 仅离线执行纯 C# 测试（含 RoleRenameClientTests 的纯 C# 提示回归）；需要 Unity 引擎宿主对象的用例留由 Unity EditMode Runner 执行。
        $fixtureSpecs = @(
            @{ Type = 'MmorpgClient.Tests.EditMode.Localization.LocalizationTests'; ExcludeMethods = @() },
            @{ Type = 'MmorpgClient.Tests.EditMode.Localization.DiagnosticTextEnglishTests'; ExcludeMethods = @() },
            @{ Type = 'MmorpgClient.Tests.EditMode.Localization.PlayerTextLiteralTests'; ExcludeMethods = @() },
            @{ Type = 'MmorpgClient.Tests.EditMode.Role.RoleRenameClientTests'; ExcludeMethods = @('RequestRoleRenameRejectsWhenNotInGameAndPublishesOutcome') },
            @{ Type = 'MmorpgClient.Tests.EditMode.Role.RewardedAdModelAndComplianceTests'; ExcludeMethods = @() }
        )
        $results = [Collections.Generic.List[object]]::new()
        foreach ($spec in $fixtureSpecs) {
            $fixture = $assembly.GetType($spec.Type, $true)
            $methods = @($fixture.GetMethods([Reflection.BindingFlags]'Public,NonPublic,Instance'))
            $setups = @($methods | Where-Object { $_.IsDefined([NUnit.Framework.SetUpAttribute], $true) } | Sort-Object MetadataToken)
            $teardowns = @($methods | Where-Object { $_.IsDefined([NUnit.Framework.TearDownAttribute], $true) } | Sort-Object MetadataToken -Descending)
            foreach ($method in $methods) {
                if ($spec.ExcludeMethods -contains $method.Name) { continue }
                $name = $fixture.Name + '.' + $method.Name
                if ($Filter -and $name -notmatch $Filter) { continue }
                $cases = @($method.GetCustomAttributes([NUnit.Framework.TestCaseAttribute], $true))
                if (-not $cases.Count) {
                    if (-not $method.IsDefined([NUnit.Framework.TestAttribute], $true)) { continue }
                    $cases = @([pscustomobject]@{ Arguments = [object[]]@() })
                }
                foreach ($case in $cases) {
                    $instance = [Activator]::CreateInstance($fixture)
                    $arguments = [object[]]@($case.Arguments)
                    $caseName = if ($arguments.Count) { "$name($($arguments | ConvertTo-Json -Compress))" } else { $name }
                    $failure = $null
                    try {
                        foreach ($setup in $setups) { $setup.Invoke($instance, @()) | Out-Null }
                        $method.Invoke($instance, $arguments) | Out-Null
                    }
                    catch {
                        $ex = $_.Exception
                        while ($ex.InnerException) { $ex = $ex.InnerException }
                        $failure = $ex.ToString()
                    }
                    finally {
                        foreach ($teardown in $teardowns) {
                            try { $teardown.Invoke($instance, @()) | Out-Null }
                            catch {
                                $ex = $_.Exception
                                while ($ex.InnerException) { $ex = $ex.InnerException }
                                $failure = "$failure TearDown failed: $ex".Trim()
                            }
                        }
                    }
                    $status = if ($null -eq $failure) { 'PASS' } else { 'FAIL' }
                    Write-Host "[$status] $caseName"
                    $results.Add([pscustomobject]@{ Name = $caseName; Passed = ($null -eq $failure); Error = $failure })
                }
            }
        }
        $passed = @($results | Where-Object Passed).Count
        Write-Host "Localization & RoleRename EditMode tests: $passed/$($results.Count) passed."
        foreach ($f in ($results | Where-Object { -not $_.Passed })) {
            Write-Host "FAILURE: $($f.Name)`n$($f.Error)"
        }
        if ($results.Count -eq 0 -or $passed -ne $results.Count) { exit 1 }
    }
    finally {
        Pop-Location
        [Environment]::CurrentDirectory = $prevDotNetCwd
    }
}
finally {
    Remove-Item -Recurse -Force $workDir -ErrorAction SilentlyContinue
}
