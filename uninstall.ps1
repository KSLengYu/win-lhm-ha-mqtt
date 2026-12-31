param(
  [string]$InstallDir = "C:\ProgramData\WinHaBridge",
  [switch]$RemoveData
)
$ErrorActionPreference = "Continue"

Get-Process -Name "WinHaBridge" -EA 0 | Stop-Process -Force -EA 0
Unregister-ScheduledTask -TaskName "WinHaBridge" -Confirm:$false -EA 0
Unregister-ScheduledTask -TaskName "WinLhmHaMqtt" -Confirm:$false -EA 0

$lnkPath = Join-Path ([Environment]::GetFolderPath("Desktop")) "WinHaBridge HA Config.lnk"
if (Test-Path -LiteralPath $lnkPath) { Remove-Item -LiteralPath $lnkPath -Force -EA 0 }

if ($RemoveData -and (Test-Path -LiteralPath $InstallDir)) {
  Remove-Item -LiteralPath $InstallDir -Recurse -Force -EA 0
  Write-Output "Removed $InstallDir"
} else {
  Write-Output "Stopped WinHaBridge and removed scheduled tasks. Config kept in $InstallDir (pass -RemoveData to delete)."
}
