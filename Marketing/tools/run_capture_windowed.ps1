# One WINDOWED marketing capture run (no -batchmode: the IMGUI HUD only draws in a game view), under the shared lock (main session's protocol, 2026-11-22):
# the lock file must be absent and no Unity.exe running; write "marketing <time>", run, delete it in finally.
#   powershell -File Marketing/tools/run_capture_windowed.ps1 -Filter MarketingHudCapture
param([Parameter(Mandatory)][string]$Filter, [int]$TimeoutMin = 60)
$ErrorActionPreference = 'Stop'
$lock = (Join-Path $env:USERPROFILE 'AppData\Local\Claude-Data\claude_pzs8sxrjxfjjc\side-session-notes\local_d441a38b-9347-4f43-abcb-add270c35342\unity.lock')
$game = (Resolve-Path "$PSScriptRoot\..\..").Path
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.8f1\Editor\Unity.exe'
if (Test-Path $lock) { Write-Output "BUSY lock: $(Get-Content $lock -Raw)"; exit 2 }
# Only this project's Unity counts (other projects' editors and import workers are not ours to wait on or touch).
function Test-OurUnity { @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.CommandLine -match 'GameOff2026Jam-Shift' }).Count -gt 0 }
if (Test-OurUnity) { Write-Output "BUSY: this project's Unity.exe is running"; exit 2 }
Set-Content $lock "marketing $(Get-Date -Format HH:mm:ss)" -Encoding utf8
try {
    $logs = Join-Path $game 'Marketing\captures\logs'; New-Item -ItemType Directory -Force $logs | Out-Null
    $stamp = Get-Date -Format 'MMdd_HHmmss'
    $safe = $Filter -replace '[^\w\.]', '_'
    $env:UNITY_MCP_DISABLE_BATCH = '1'
    $args = @('-projectPath', "`"$game`"", '-runTests', '-testPlatform', 'PlayMode', '-testFilter', "`"$Filter`"",
              '-testResults', "`"$logs\$safe`_$stamp.xml`"", '-logFile', "`"$logs\$safe`_$stamp.log`"")
    $p = Start-Process -FilePath $unity -ArgumentList $args -PassThru -WindowStyle Normal
    if (-not $p.WaitForExit($TimeoutMin * 60 * 1000)) { $p.Kill(); Write-Output "TIMEOUT after $TimeoutMin min"; exit 3 }
    Write-Output "exit $($p.ExitCode); results $logs\$safe`_$stamp.xml"
    $xml = "$logs\$safe`_$stamp.xml"
    if (Test-Path $xml) { ([xml](Get-Content $xml -Raw)).'test-run' | Select-Object result, total, passed, failed | Format-List | Out-String | Write-Output }
}
finally { Remove-Item $lock -ErrorAction SilentlyContinue }
