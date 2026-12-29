[中文](README.zh-CN.md)

Single-file C# hardware telemetry daemon for Windows 10/11 and Home Assistant MQTT discovery, compiled with the built-in .NET Framework `csc.exe`.

## Why It Exists

Polling `LibreHardwareMonitor` (`data.json`) from `HASS.Agent` `PowershellSensor` entries spawns `powershell.exe` every tick and triggers Windows Defender AMSI scans. Running one compiled daemon instead removes all per-tick PowerShell launches.

Measured on an older laptop (i5-2450M, 8 GB RAM, Windows 11, running Home Assistant OS in Hyper-V) after replacing 3 15 s PowerShell sensors and trimming `LibreHardwareMonitor`:

- Windows Defender (`MsMpEng`): 15.1% single core down to 0.6%.
- CPU temperature: 65 °C down to 51 °C.
- `win-lhm-ha-mqtt` process: 28 KB `.exe`, ~16 MB RAM, < 0.5% CPU.

## Features

- Zero external dependencies: compiles with `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` (no Python, no .NET SDK, no NuGet).
- Native Windows sensors: CPU load (`PerformanceCounter`), RAM (`GlobalMemoryStatusEx`), disk usage (`DriveInfo`), uptime (`GetTickCount64`), and network upload/download (`NetworkInterface` byte deltas, avoiding localized adapter name encoding issues).
- Optional `LibreHardwareMonitor` HTTP JSON reader (`http://127.0.0.1:8085/data.json`) for CPU temp (`CPU Package`, Ryzen `Tctl/Tdie`, `Core Average`, `Core Max`), CPU power, GPU temp, and GPU load.
- Built-in MQTT 3.1.1 client with optional TLS, LWT `offline`, optional `sleep`/`restart`/`shutdown` command subscription (with echo dedup), and Home Assistant 2026.x `default_entity_id` discovery.
- Runs either standalone or as a `HASS.Agent` sidecar (reusing `appsettings.json` credentials and device identifiers).
- One retained JSON payload per tick to `<base_topic>/state`, with `en` and `zh` entity labels.

## Setup

### 1. Optional: Enable LibreHardwareMonitor Web Server

Skip this step if you only need CPU load, RAM, disk, uptime, and network speed (set `"lhm": { "enabled": false }`).

For CPU/GPU temperatures or CPU power, run LibreHardwareMonitor with Remote Web Server enabled on port `8085`. To reduce RAM and avoid waking a discrete GPU, see `examples/LibreHardwareMonitor.minimal.config` (keeps only CPU sensors + port `8085`).

### 2. Install

Open PowerShell as Administrator:

```powershell
git clone https://github.com/KSLengYu/win-lhm-ha-mqtt.git
cd win-lhm-ha-mqtt
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

`install.ps1` compiles `src\WinLhmHaMqtt.cs` to `C:\ProgramData\win-lhm-ha-mqtt\win-lhm-ha-mqtt.exe`, copies `config.example.json` to `C:\ProgramData\win-lhm-ha-mqtt\config.json` (ACL restricted to `SYSTEM` and `Administrators`), and registers a `SYSTEM` startup task named `\WinLhmHaMqtt`.

### 3. Configure

Edit `C:\ProgramData\win-lhm-ha-mqtt\config.json`:

**Standalone mode** (default `config.example.json`): fill in `mqtt.host`, `mqtt.username`, and `mqtt.password`. Leave `device_name`, `device_id`, and `base_topic` blank to derive them from the Windows hostname.

**HASS.Agent sidecar mode** (see `examples/config.hass-agent-sidecar.json`):

1. Remove the `PowershellSensor` entries from `HASS.Agent` `sensors.json`.
2. Point `hass_agent_appsettings` at your `HASS.Agent\Client\config\appsettings.json` (credentials and device name are read at runtime).
3. Disable duplicate native sensors (`cpu_load`, `memory_usage`, `disk_usage`, `uptime`: `false`) and keep `cpu_temp`, `download`, and `upload` enabled.

Start the task:

```powershell
Start-ScheduledTask -TaskName WinLhmHaMqtt
```

Logs go to `C:\ProgramData\win-lhm-ha-mqtt\win-lhm-ha-mqtt.log`.

## Test Sensors Without MQTT

Compile a console build temporarily and run `--once`:

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /optimize+ /target:exe /out:test.exe /r:System.Web.Extensions.dll src\WinLhmHaMqtt.cs
.\test.exe --config C:\ProgramData\win-lhm-ha-mqtt\config.json --once
```

## Configuration Keys

| Key | Default | Notes |
| --- | --- | --- |
| `device_name` | hostname | Display name in Home Assistant. |
| `device_id` | `win_lhm_<host>` | MQTT discovery device ID. |
| `base_topic` | `<host>` | Topic prefix (`<base_topic>/state`, `<base_topic>/availability`). |
| `device_identifiers` | `[device_id]` | Override to attach sensors to an existing `HASS.Agent` device. |
| `language` | `en` | `en` or `zh` sensor names. |
| `interval_seconds` | `20` | Sampling and MQTT publish interval (minimum 5 s). |
| `drive_letter` | `C` | Drive letter for `disk_usage`. |
| `nic_name` | `auto` | Substring match for a specific adapter, or `auto` for the busiest active adapter. |
| `lhm` | enabled (`:8085`) | Set `enabled: false` to run without LibreHardwareMonitor. |
| `hass_agent_appsettings` | `""` | Optional path to reuse MQTT settings from `HASS.Agent`. |
| `sensors` | see example | Toggle individual sensors. |
| `controls` | all `false` | Optional `sleep`, `restart`, `shutdown` MQTT buttons (10 s echo dedup). |
| `mqtt` | required unless sidecar | `host`, `port`, `username`, `password`, `tls`. |

## Power Controls and Wake-on-LAN

Enable any combination of `controls.sleep`, `controls.restart`, and `controls.shutdown` in `config.json`. Because the scheduled task runs as `SYSTEM`, no extra permissions are needed.

To cold-boot over LAN and shut down from one Home Assistant switch (enable Wake-on-LAN in BIOS and your NIC driver):

```yaml
wake_on_lan:

switch:
  - platform: wake_on_lan
    name: "Windows PC Power"
    mac: "AA-BB-CC-DD-EE-FF"
    host: "win-pc.local"
    turn_off:
      service: button.press
      target:
        entity_id: button.win_pc_shutdown
```

## Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
# Also remove config.json:
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1 -Purge
```

## Limitations

- Windows only (relies on .NET Framework 4.x `csc.exe`, `PerformanceCounter`, and `kernel32.dll`).
- Hardware temperatures and CPU power require LibreHardwareMonitor running with its HTTP server enabled; `win-lhm-ha-mqtt` does not include a kernel driver.
- Controls cover `sleep`, `restart`, and `shutdown` only (no display/audio/lock controls; pair with `HASS.Agent` if you need those).
- Telemetry publishes at QoS 0; subscribed command handling sends `PUBACK` for QoS 1 messages.
- Tested on Windows 11 with Intel Core i5-2450M; AMD Ryzen `Tctl/Tdie` and GPU node matching are implemented from standard LHM naming but not hardware-tested here.

## License

MIT
