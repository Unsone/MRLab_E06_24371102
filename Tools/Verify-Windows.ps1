# Run the two instrumented player paths with a real graphics device.
[CmdletBinding()]
param(
    [string]$Player = (Join-Path $PSScriptRoot '../Builds/Release/PC/ElephantToothpaste.exe'),
    [int]$TimeoutSeconds = 300
)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Player).Path
$dir = Join-Path ([IO.Path]::GetDirectoryName($exe)) ('VerificationLogs/' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $dir -Force | Out-Null
$checks = [ordered]@{ interaction='FREE_INTERACTION_RUNTIME_PASSED'; demo='PC_DEMO_PLAYER_VERIFICATION_PASSED' }
foreach ($mode in $checks.Keys) {
    $log = Join-Path $dir "$mode.log"
    $argsList = "--$mode-verify -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile `"$log`""
    $playerProcess = Start-Process -FilePath $exe -ArgumentList $argsList -PassThru -WindowStyle Hidden
    if (!$playerProcess.WaitForExit($TimeoutSeconds * 1000)) {
        if (!$playerProcess.HasExited) { $playerProcess.Kill() }
        throw "Timeout during $mode. Inspect $log"
    }
    $report = Get-Content -Raw -LiteralPath $log
    if ($playerProcess.ExitCode -ne 0 -or !$report.Contains($checks[$mode]) -or
        $report -match '(?m)^(INTERACTION_CHECK_FAILED|PC_DEMO_VERIFICATION_FAILED|\w*Exception:)') {
        throw "Verification failed during $mode. Inspect $log"
    }
    Write-Output "PASS $mode ($log)"
}
