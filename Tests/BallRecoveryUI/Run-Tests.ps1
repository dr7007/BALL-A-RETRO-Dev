param(
    [Parameter(Mandatory = $true)][string]$ProjectRoot,
    [Parameter(Mandatory = $true)][string]$EvidenceRoot,
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\6000.0.60f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path.TrimEnd('\', '/')
$project = (Resolve-Path -LiteralPath $ProjectRoot).Path.TrimEnd('\', '/')
$evidence = [IO.Path]::GetFullPath($EvidenceRoot)
if (($project + '\').StartsWith($source + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Use a disposable extracted UI test project outside the repository.' }
if (Test-Path -LiteralPath $evidence) { throw 'Use a fresh evidence directory.' }
if (!(Test-Path -LiteralPath "$project/Assets/Runtime/UIRuntime.asmdef") -or !(Test-Path -LiteralPath "$project/Assets/Public/Main_Game/UI_Game/Prefabs/Canvas_GameScene.prefab")) {
    throw 'Prepare the localized UI fixture with Tests/TutorialProgression/Run-CanvasTests.ps1 -IncludeLocalization -IncludeMenuInteractions first.'
}
if (@(Get-CimInstance Win32_Process -Filter "Name = 'Unity.exe'" | Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($project, [StringComparison]::OrdinalIgnoreCase) -ge 0 }).Count -gt 0) {
    throw 'The disposable UI test editor is already running.'
}
$null = New-Item -ItemType Directory -Path $evidence
$sources = @(
    'Assets/MemberFolder/PSH/UI_Sourse/Scripts/PSH_Script_SettingController.cs',
    'Assets/Public/UI_Public/Scripts/PSH_Script_BallRescuePanel.cs',
    'Assets/Public/UI_Public/Scripts/PSH_Script_GameplayInput.cs',
    'Assets/Public/UI_Public/Scripts/PSH_Script_BaseButtonHover.cs',
    'Assets/Public/UI_Public/Scripts/PSH_Script_CursorManager.cs',
    'Assets/Public/UI_Public/Scripts/PSH_Script_ModalCanvas.cs',
    'Assets/Public/UI_Public/Scripts/PSH_Script_Localization.cs',
    'Assets/Public/UI_Public/Scripts/PSH_Script_LocalizedText.cs',
    'Tests/DialogueInput/GameEventStubs.cs',
    'Tests/UISettings/StartupNoticeFixture.cs',
    'Tests/BallRecoveryUI/RecoveryControllerStub.cs'
)
foreach ($relative in $sources) { Copy-Item -LiteralPath "$source/$relative" -Destination "$project/Assets/Runtime" -Force }
Copy-Item -LiteralPath "$PSScriptRoot/BallRecoveryUITests.cs", "$source/Tests/UISettings/SettingsInteractionTests.cs" -Destination "$project/Assets/Tests" -Force
Copy-Item -LiteralPath "$source/Assets/Resources/LocalizationData" -Destination "$project/Assets/Resources" -Recurse -Force
Copy-Item -Path "$source/Assets/Public/Font/*" -Destination "$project/Assets/Fonts" -Recurse -Force
'-define:BALL_RECOVERY_UI_TESTS' | Set-Content -LiteralPath "$project/Assets/csc.rsp" -Encoding utf8
$arguments = @('-batchmode', '-screen-width', '1920', '-screen-height', '1080', '-projectPath', "`"$project`"",
    '-runTests', '-testPlatform', 'PlayMode', '-testFilter', 'BallRecoveryUITests;SettingsInteractionTests',
    '-testResults', "`"$evidence/results.xml`"", '-logFile', "`"$evidence/unity.log`"")
$process = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
Write-Output "Recovery UI test process: $($process.Id)"
if (!$process.WaitForExit(600000)) { Stop-Process -Id $process.Id; throw 'Recovery UI tests timed out.' }
if (!(Test-Path -LiteralPath "$evidence/results.xml")) { throw 'No UI test results; inspect unity.log.' }
[xml]$report = Get-Content -LiteralPath "$evidence/results.xml"
$report.'test-run' | Select-Object result,total,passed,failed
if ($process.ExitCode -ne 0 -or $report.'test-run'.result -ne 'Passed') { throw 'Recovery UI tests failed; inspect results.xml.' }
