param(
  [ValidateSet("Desktop", "Server")]
  [string]$Mode = "Desktop",
  [string]$InstallDir = "C:\ProgramData\WinHaBridge"
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null

$exe = Join-Path $InstallDir "WinHaBridge.exe"
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "build.ps1") -OutExe $exe
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$cfgPath = Join-Path $InstallDir "config.json"
if (-not (Test-Path -LiteralPath $cfgPath)) {
  Copy-Item -LiteralPath (Join-Path $root "config.example.json") -Destination $cfgPath
  Write-Output "Created default config: $cfgPath"
}

Get-Process -Name "WinHaBridge" -EA 0 | Stop-Process -Force -EA 0
Start-Sleep -Seconds 1

if ($Mode -eq "Server") {
  $act = New-ScheduledTaskAction -Execute $exe -Argument "--headless" -WorkingDirectory $InstallDir
  $trg = New-ScheduledTaskTrigger -AtStartup
  $prn = New-ScheduledTaskPrincipal -UserId "SYSTEM" -LogonType ServiceAccount -RunLevel Highest
  $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
  Register-ScheduledTask -TaskName "WinHaBridge" -Action $act -Trigger $trg -Settings $set -Principal $prn -Force | Out-Null
  Start-ScheduledTask -TaskName "WinHaBridge"
  Write-Output "Installed WinHaBridge in Server (--headless) mode as SYSTEM startup task."
} else {
  $curUser = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
  $act = New-ScheduledTaskAction -Execute $exe -Argument "--minimized" -WorkingDirectory $InstallDir
  $trg = New-ScheduledTaskTrigger -AtLogOn -User $curUser
  $prn = New-ScheduledTaskPrincipal -UserId $curUser -LogonType Interactive -RunLevel Highest
  $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
  Register-ScheduledTask -TaskName "WinHaBridge" -Action $act -Trigger $trg -Settings $set -Principal $prn -Force | Out-Null

  $ws = New-Object -ComObject WScript.Shell
  $lnkPath = Join-Path ([Environment]::GetFolderPath("Desktop")) "WinHaBridge HA Config.lnk"
  $lnk = $ws.CreateShortcut($lnkPath)
  $lnk.TargetPath = $exe
  $lnk.WorkingDirectory = $InstallDir
  $lnk.Description = "WinHaBridge - Home Assistant MQTT Telemetry and Control"
  $lnk.Save()

  Start-ScheduledTask -TaskName "WinHaBridge"
  Write-Output "Installed WinHaBridge in Desktop (--minimized) mode with shortcut: $lnkPath"
}
