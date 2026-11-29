param(
    [Parameter(Mandatory = $true)][string]$OutputRoot,
    [switch]$Baseline,
    [string]$BaselineRef = 'HEAD',
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\6000.0.60f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$outputPath = [IO.Path]::GetFullPath($OutputRoot).TrimEnd('\', '/')
if (($outputPath + '\').StartsWith($sourceRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Use an isolated directory outside the source project.' }
if (Test-Path -LiteralPath $outputPath) { throw 'Use a fresh output directory.' }
$null = New-Item -ItemType Directory -Path "$outputPath/Assets/Runtime", "$outputPath/Assets/Tests", "$outputPath/Packages", "$outputPath/ProjectSettings"

$lock = Get-Content -LiteralPath "$sourceRoot/Packages/packages-lock.json" -Raw | ConvertFrom-Json
$dependencies = [ordered]@{}
$pending = [Collections.Generic.Queue[string]]::new()
@('com.unity.test-framework', 'com.unity.ugui', 'com.unity.modules.physics') | ForEach-Object { $pending.Enqueue($_) }
while ($pending.Count -gt 0) {
    $name = $pending.Dequeue()
    if ($dependencies.Contains($name)) { continue }
    $info = $lock.dependencies.$name
    if ($null -eq $info) { throw "Package missing: $name" }
    $cached = @(Get-ChildItem -LiteralPath "$sourceRoot/Library/PackageCache" -Directory -Filter "$name@*")
    if ($cached.Count -eq 1) { $dependencies[$name] = 'file:' + $cached[0].FullName.Replace('\', '/') }
    elseif ($info.source -eq 'builtin') { $dependencies[$name] = $info.version }
    else { throw "Missing package cache: $name" }
    $info.dependencies.PSObject.Properties.Name | Where-Object { $_ } | ForEach-Object { $pending.Enqueue($_) }
}
@{ dependencies = $dependencies } | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath "$outputPath/Packages/manifest.json" -Encoding utf8
Copy-Item -LiteralPath "$sourceRoot/ProjectSettings/ProjectVersion.txt" -Destination "$outputPath/ProjectSettings"

@('Assets/MemberFolder/KHS/KHS_Scripts/KHS_Script_ScoreManager.cs',
  'Assets/MemberFolder/KHS/KHS_Scripts/UI/KHS_Script_UIToFinal.cs') | ForEach-Object {
    $name = Split-Path $_ -Leaf
    if ($Baseline) {
        $source = & git -C $sourceRoot show "${BaselineRef}:$_"
        if ($LASTEXITCODE -ne 0) { throw "Could not read $_ at $BaselineRef" }
        $source | Set-Content -LiteralPath "$outputPath/Assets/Runtime/$name" -Encoding utf8
    } else { Copy-Item -LiteralPath "$sourceRoot/$_" -Destination "$outputPath/Assets/Runtime" }
}
@('Assets/Public/Platform/BallARetroPlatform.cs',
  'Assets/Public/Roguelike/BallARetroDemoRun.cs',
  'Assets/Public/Roguelike/BallARetroRunBuild.cs') | ForEach-Object {
    Copy-Item -LiteralPath "$sourceRoot/$_" -Destination "$outputPath/Assets/Runtime"
}
Copy-Item -LiteralPath "$PSScriptRoot/RunTimingFixture.cs" -Destination "$outputPath/Assets/Runtime"
Copy-Item -LiteralPath "$PSScriptRoot/RunTimingTests.cs" -Destination "$outputPath/Assets/Tests"
Copy-Item -LiteralPath "$sourceRoot/Assets/TextMesh Pro" -Destination "$outputPath/Assets/TextMesh Pro" -Recurse
@{ name = 'BallARetro.TimingUnderTest'; references = @('UnityEngine.UI', 'Unity.TextMeshPro') } | ConvertTo-Json | Set-Content -LiteralPath "$outputPath/Assets/Runtime/TimingUnderTest.asmdef" -Encoding utf8
@{ name = 'BallARetro.RunTimingTests'; references = @('BallARetro.TimingUnderTest', 'UnityEngine.UI', 'Unity.TextMeshPro'); optionalUnityReferences = @('TestAssemblies'); autoReferenced = $false } |
    ConvertTo-Json | Set-Content -LiteralPath "$outputPath/Assets/Tests/RunTimingTests.asmdef" -Encoding utf8

$arguments = @('-batchmode', '-nographics', '-projectPath', "`"$outputPath`"", '-runTests', '-testPlatform', 'PlayMode', '-testFilter', 'RunTimingTests', '-testResults', "`"$outputPath/results.xml`"", '-logFile', "`"$outputPath/unity.log`"")
$process = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
Write-Output "Run timing tests: $outputPath; Unity process: $($process.Id)"
$process.WaitForExit()
$process.Refresh()
if (!(Test-Path -LiteralPath "$outputPath/results.xml")) { throw "No test results. See $outputPath/unity.log" }
[xml]$result = Get-Content -LiteralPath "$outputPath/results.xml"
$result.'test-run' | Select-Object result, total, passed, failed, skipped
if ($process.ExitCode -ne 0 -or $result.'test-run'.result -ne 'Passed') { throw "Run timing tests failed. See $outputPath/results.xml" }
