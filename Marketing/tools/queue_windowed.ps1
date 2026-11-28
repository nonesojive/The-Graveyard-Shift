# Waits until the lock is absent and this project's Unity has been gone for 30 s, then runs run_capture_windowed.ps1,
# with a guard that kills the run if its Unity passes -MaxGB of private memory (the MCP bridge freeze, 2026-11-22).
# Started detached. Progress: Marketing/captures/logs/queue_windowed_<filter>.txt, last line DONE <exit>, KILLED or GAVEUP.
param([Parameter(Mandatory)][string]$Filter, [int]$WaitMin = 90, [int]$TimeoutMin = 30, [double]$MaxGB = 14)
$lock = (Join-Path $env:USERPROFILE 'AppData\Local\Claude-Data\claude_pzs8sxrjxfjjc\side-session-notes\local_d441a38b-9347-4f43-abcb-add270c35342\unity.lock')
$logs = Join-Path (Resolve-Path "$PSScriptRoot\..").Path 'captures\logs'; New-Item -ItemType Directory -Force $logs | Out-Null
$out = Join-Path $logs ("queue_windowed_" + ($Filter -replace '[^\w\.]', '_') + ".txt")
"queued $(Get-Date -Format HH:mm:ss)" | Set-Content $out
function Get-OurUnity { @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.CommandLine -match 'GameOff2026Jam-Shift' }) }
$free = 0; $t0 = Get-Date
while ($true) {
    if ((Test-Path $lock) -or (Get-OurUnity).Count -gt 0) { $free = 0 } else { $free++ }
    if ($free -ge 3) { break }
    if (((Get-Date) - $t0).TotalMinutes -gt $WaitMin) { "GAVEUP $(Get-Date -Format HH:mm:ss)" | Add-Content $out; exit }
    Start-Sleep 10
}
$job = Start-Job -ScriptBlock { param($s, $f, $t) & powershell -ExecutionPolicy Bypass -File $s -Filter $f -TimeoutMin $t } -ArgumentList (Join-Path $PSScriptRoot 'run_capture_windowed.ps1'), $Filter, $TimeoutMin
"started $(Get-Date -Format HH:mm:ss)" | Add-Content $out
$peak = 0
while ($job.State -eq 'Running') {
    foreach ($u in Get-OurUnity) {
        $p = Get-Process -Id $u.ProcessId -ErrorAction SilentlyContinue
        if ($p) {
            $gb = $p.PrivateMemorySize64 / 1GB; if ($gb -gt $peak) { $peak = $gb }
            if ($gb -gt $MaxGB) { Stop-Process -Id $p.Id -Force; "KILLED at $([math]::Round($gb,1)) GB $(Get-Date -Format HH:mm:ss)" | Add-Content $out }
        }
    }
    Start-Sleep 1
}
Receive-Job $job | Add-Content $out
"peak $([math]::Round($peak,1)) GB" | Add-Content $out
"DONE $(Get-Date -Format HH:mm:ss)" | Add-Content $out
