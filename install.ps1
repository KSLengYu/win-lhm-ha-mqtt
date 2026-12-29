$ErrorActionPreference = "Stop"

# Requires Administrator privileges
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Error "Run install.ps1 from an elevated (Administrator) PowerShell."
    exit 1
}

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    Write-Error ".NET Framework 4.x csc.exe not found at $csc"
    exit 1
}

$repoDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$installDir = "C:\ProgramData\win-lhm-ha-mqtt"
$srcFile = Join-Path $repoDir "src\WinLhmHaMqtt.cs"
$exeFile = Join-Path $installDir "win-lhm-ha-mqtt.exe"
$cfgFile = Join-Path $installDir "config.json"
$exampleCfg = Join-Path $repoDir "config.example.json"
$taskName = "WinLhmHaMqtt"

New-Item -ItemType Directory -Force -Path $installDir | Out-Null

# Stop existing task/process before replacing exe
Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
Stop-Process -Name "win-lhm-ha-mqtt" -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

Write-Host "Compiling win-lhm-ha-mqtt.exe..."
& $csc /nologo /optimize+ /target:winexe /out:$exeFile /r:System.Web.Extensions.dll $srcFile
if (-not (Test-Path $exeFile)) {
    Write-Error "Compilation failed."
    exit 1
}

$needsEdit = $false
if (-not (Test-Path $cfgFile)) {
    Copy-Item $exampleCfg $cfgFile -Force
    # Restrict config.json permissions to SYSTEM and Administrators
    icacls $cfgFile /inheritance:r /grant:r "SYSTEM:(F)" "Administrators:(F)" | Out-Null
    $needsEdit = $true
}

$action = New-ScheduledTaskAction -Execute $exeFile -Argument "--config `"$cfgFile`"" -WorkingDirectory $installDir
$trigger = New-ScheduledTaskTrigger -AtStartup
$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit (New-TimeSpan -Seconds 0) `
    -RestartCount 3 `
    -RestartInterval (New-TimeSpan -Minutes 1) `
    -StartWhenAvailable
$taskPrincipal = New-ScheduledTaskPrincipal -UserId "SYSTEM" -LogonType ServiceAccount -RunLevel Highest
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -Principal $taskPrincipal -Force | Out-Null

Write-Host "Installed: $exeFile ($((Get-Item $exeFile).Length) bytes)"
Write-Host "Scheduled task registered: \$taskName"

$cfgText = Get-Content $cfgFile -Raw
if ($needsEdit -or ($cfgText -match "YOUR_MQTT_PASSWORD")) {
    Write-Host ""
    Write-Host "Next step: edit $cfgFile with your MQTT settings, then run:"
    Write-Host "  Start-ScheduledTask -TaskName $taskName"
} else {
    Start-ScheduledTask -TaskName $taskName
    Write-Host "Service started. Logs: $installDir\win-lhm-ha-mqtt.log"
}
