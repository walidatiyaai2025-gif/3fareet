# Run the 3Fareet Unity EditMode test suite headlessly (Windows).
# Usage:  powershell -File tools\release\run_editmode_tests.ps1 [-Filter <regex>] [-List]
# Unity discovery: $env:UNITY_PATH, else Unity Hub installs under
# C:\Program Files\Unity\Hub\Editor\<pinned>\Editor\Unity.exe.
# Exit code mirrors the test result; 2 = no editor found.
param([string]$Filter = "", [switch]$List)

$Root = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$Project = Join-Path $Root "unity_game"
$Out = Join-Path $Root "artifacts\editmode"

if ($List) {
    python (Join-Path $Root "tools\release\list_editmode_tests.py") --full
    exit 0
}

function Find-Unity {
    if ($env:UNITY_PATH -and (Test-Path $env:UNITY_PATH)) {
        return $env:UNITY_PATH
    }
    $versionFile = Join-Path $Project "ProjectSettings\ProjectVersion.txt"
    $pinned = (Select-String -Path $versionFile `
        -Pattern '^m_EditorVersion: (.+)$').Matches[0].Groups[1].Value
    $candidates = @(
        "C:\Program Files\Unity\Hub\Editor\$pinned\Editor\Unity.exe"
    ) + (Get-ChildItem "C:\Program Files\Unity\Hub\Editor" `
        -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName "Editor\Unity.exe" })
    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) { return $candidate }
    }
    return $null
}

$Unity = Find-Unity
if (-not $Unity) {
    Write-Error "No Unity editor found. Set UNITY_PATH (pinned version in unity_game\ProjectSettings\ProjectVersion.txt)."
    exit 2
}
Write-Host "Unity: $Unity"
python (Join-Path $Root "tools\release\list_editmode_tests.py")

New-Item -ItemType Directory -Force $Out | Out-Null
$Results = Join-Path $Out "editmode-results.xml"
$Log = Join-Path $Out "editmode.log"
Remove-Item $Results -ErrorAction SilentlyContinue

$Args = @("-batchmode", "-nographics", "-projectPath", $Project,
          "-runTests", "-testPlatform", "EditMode",
          "-testResults", $Results, "-logFile", $Log)
if ($Filter) { $Args += @("-testFilter", $Filter) }

Write-Host "Running EditMode tests (log: $Log) ..."
$proc = Start-Process -FilePath $Unity -ArgumentList $Args `
    -Wait -PassThru -NoNewWindow
Write-Host "Unity exit code: $($proc.ExitCode)"

if (Test-Path $Results) {
    python (Join-Path $Root "tools\release\parse_test_results.py") $Results
    exit $LASTEXITCODE
}
Write-Error "No results XML - likely a compile error. See $Log"
exit $proc.ExitCode
