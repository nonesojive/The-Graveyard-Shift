# Waits (up to -WaitMin) until the Unity lock is absent and no Unity.exe has run for 30 s, then runs run_capture.ps1.
# Started detached (Start-Process), so a tool timeout can never kill it while it holds the lock.
# Writes progress to Marketing/captures/logs/queue_<filter>.txt; the last line is DONE <exit> or GAVEUP.
param([Parameter(Mandatory)][string]$Filter, [int]$WaitMin = 120, [int]$TimeoutMin = 40)
$lock = (Join-Path $env:USERPROFILE 'AppData\Local\Claude-Data\claude_pzs8sxrjxfjjc\side-session-notes\local_d441a38b-9347-4f43-abcb-add270c35342\unity.lock')
$logs = Join-Path (Resolve-Path "$PSScriptRoot\..").Path 'captures\logs'; New-Item -ItemType Directory -Force $logs | Out-Null
$out = Join-Path $logs ("queue_" + ($Filter -replace '[^\w\.]', '_') + ".txt")
"queued $(Get-Date -Format HH:mm:ss)" | Set-Content $out
$free = 0; $t0 = Get-Date
while ($true) {
    $ours = @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.CommandLine -match 'GameOff2026Jam-Shift' }).Count -gt 0
    if ((Test-Path $lock) -or $ours) { $free = 0 } else { $free++ }
    if ($free -ge 3) {
        $r = & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'run_capture.ps1') -Filter $Filter -TimeoutMin $TimeoutMin
        $code = $LASTEXITCODE
        $r | Add-Content $out
        if ($code -eq 2) { $free = 0; "raced, waiting again" | Add-Content $out; continue }
        "DONE $code $(Get-Date -Format HH:mm:ss)" | Add-Content $out
        break
    }
    if (((Get-Date) - $t0).TotalMinutes -gt $WaitMin) { "GAVEUP $(Get-Date -Format HH:mm:ss)" | Add-Content $out; break }
    Start-Sleep 10
}
