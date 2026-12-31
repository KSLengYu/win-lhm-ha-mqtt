[中文](README.zh-CN.md)

Single-file C# companion for connecting Windows 10/11 desktops and headless servers to Home Assistant via MQTT discovery. Compiles with the built-in .NET Framework `csc.exe`, with no Python, Node, or NuGet runtime required.

## Measured Footprint

- Desktop GUI mode (Legion 5 Pro, Ultra 7 255HX + RTX 5070, Windows 11, 40 HA entities including hardware, system, network speed, SMTC `media_player`, and 10 buttons): `107,008` bytes `.exe`, `64.2 MB` RAM (replacing `HASS.Agent` at ~283 MB RAM plus four 3-second PowerShell sensors).
- Legacy v0.1 minimal daemon (i5-2450M, 8 GB RAM, Windows 11 Hyper-V host, replacing three 15 s PowerShell polls): `28 KB` `.exe`, ~16 MB RAM, Defender `MsMpEng` dropped from `15.1%` to `0.6%` single core, CPU temp dropped from `65 °C` to `51 °C`.

## What It Includes

- Desktop 4-tab Chinese GUI (`总览与开关`, `远程控制`, `传感器管理`, `连接与日志`) with a system tray icon and cross-UAC single-instance wakeup via `%LOCALAPPDATA%\WinHaBridge.show`.
- `--headless` mode with no WinForms window or tray icon, suited for `SYSTEM` startup tasks on 24/7 servers.
- `--test-once` mode that prints detected hardware, system readings, NIC status, and Lenovo WMI probe status as JSON.
- Automatic LHM (`http://127.0.0.1:8085/data.json`) hardware detection for Intel/AMD CPUs, NVIDIA/AMD/Intel GPUs, NVMe/SATA drives, DIMM temps, battery power, and motherboard fans.
- Automatic physical NIC selection (skips VMware, Hyper-V vEthernet, Radmin, VPN, Bluetooth, and Loopback adapters) with live download/upload rate (`kB/s`).
- Direct drive-letter disk monitoring (`disk_drives`, default `["C"]`) without calling `DriveInfo.GetDrives()` so disconnected or virtual cloud drives cannot hang startup.
- Automatic Lenovo Legion `root\WMI` detection for dual-fan RPM and EC performance mode (`select.<slug>_ec_mode`); disabled automatically on other motherboards.
- Native Win32/CoreAudio system sensors (CPU load, RAM, foreground window, boot timestamp, clock, battery, volume) and WinRT SMTC `media_player` state, cover thumbnail, and playback/volume control compatible with `hass_agent` MQTT media topics.
- Built-in remote buttons (lock, mute, monitor off/wake, sleep, hibernate, restart, shutdown, custom `sendkeys` / `run_app`) plus one-click import from existing `HASS.Agent` `appsettings.json`, `sensors.json`, and `commands.json` to preserve original `unique_id`s without `_2` duplicates.
- LAN MQTT primary with Cloud TLS MQTT fallback and automatic 60 s LAN recovery probing.

## Quick Start

### 1. Build only

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Outputs `WinHaBridge.exe` in the repo root. Pass `-OutExe C:\path\WinHaBridge.exe` to build elsewhere.

### 2. Install

Run PowerShell as Administrator:

```powershell
# Desktop PC with GUI and tray (--minimized at logon)
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Mode Desktop

# 24/7 server without GUI (--headless at boot under SYSTEM)
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Mode Server
```

Edit `C:\ProgramData\WinHaBridge\config.json` (or use the GUI in Desktop mode) with your MQTT broker details. For v0.1 ultra-minimal server builds without GUI/SMTC, `src\WinLhmHaMqtt.cs` is still included.

### 3. Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
# Add -RemoveData to delete C:\ProgramData\WinHaBridge as well
```

## Limitations

- WinRT SMTC media sync requires Windows 10/11 SDK `Windows.winmd` at compile time (`build.ps1` auto-detects `C:\Program Files (x86)\Windows Kits\10\UnionMetadata\<version>\Windows.winmd` and falls back to media-key controls without it).
- Lenovo WMI fan RPM and EC mode only appear on Lenovo Legion ACPI/WMI laptops.
- Targets .NET Framework 4.x `csc.exe` (C# 5.0 syntax).
- GUI labels are currently Chinese only.
- Existing `config.example.json` omits `lan_mqtt`/`cloud_mqtt` TLS certificate bypass; brokers with TLS need a trusted certificate chain.

## Changelog

- **v0.2.1** (2026-12-31): Added shared minimal single-line ECG `brand/app.ico` (16/24/32/48/64/256 PNG frames), wired `/win32icon` in `build.ps1`, and updated `CreateAppIcon()` in `src/WinHaBridge.cs` to extract the embedded icon with a matching GDI+ fallback; linked companion Mac repo.
- **v0.2** (2026-12-31): Added `WinHaBridge` universal single-file app (`src/WinHaBridge.cs`, `src/HardwareAutoDetect.cs`, `src/SystemHostBridge.cs`, `src/CommandManager.cs`, `build.ps1`) with 4-tab GUI, tray, `--headless` server mode, `--test-once`, auto LHM hardware and physical NIC detection, direct-letter disk monitoring, optional Lenovo WMI fans/EC mode, CoreAudio + WinRT SMTC `media_player`, remote button manager, and one-click `HASS.Agent` migration.
- **v0.1** (2026-12-29): Initial `src/WinLhmHaMqtt.cs` CLI daemon replacing `HASS.Agent` PowerShell sensors on Windows 11.

## Related

- Apple Silicon macOS companion (shared icon and MQTT conventions): [KSLengYu/apple-silicon-ha-mqtt](https://github.com/KSLengYu/apple-silicon-ha-mqtt)
