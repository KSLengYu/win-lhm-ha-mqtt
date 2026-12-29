param(
    [switch]$Purge
)

$ErrorActionPreference = "Continue"
$taskName = "WinLhmHaMqtt"
$installDir = "C:\ProgramData\win-lhm-ha-mqtt"

Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
Stop-Process -Name "win-lhm-ha-mqtt" -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

if ($Purge) {
    Remove-Item -Path $installDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "Removed $taskName and $installDir."
} else {
    Remove-Item -Path (Join-Path $installDir "win-lhm-ha-mqtt.exe") -Force -ErrorAction SilentlyContinue
    Remove-Item -Path (Join-Path $installDir "win-lhm-ha-mqtt.log") -Force -ErrorAction SilentlyContinue
    Write-Host "Removed $taskName binary and log. Kept config.json in $installDir (pass -Purge to delete)."
}
