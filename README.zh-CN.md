[English](README.md)

给 Windows 10/11 接入 Home Assistant MQTT 自动发现的单文件 C# 硬件监控守护进程，直接用系统自带的 .NET Framework `csc.exe` 编译。

## 解决什么问题

在 `HASS.Agent` 里用 `PowershellSensor` 轮询 `LibreHardwareMonitor`（`data.json`），每隔几秒就会拉起 `powershell.exe` 并触发 Windows Defender 扫描。换成单个编译常驻程序后不再启动任何 PowerShell 子进程。

在一台华硕老笔记本（i5-2450M、8 GB、Windows 11、Hyper-V 跑 HAOS）上替换掉 3 个 15 秒 PowerShell 传感器并精简 `LibreHardwareMonitor` 后的实测数据：

- Windows Defender（`MsMpEng`）：单核占用 15.1% 降到 0.6%。
- CPU 温度：65 °C 降到 51 °C。
- 程序体积 28 KB，常驻内存约 16 MB，CPU 占用低于 0.5%。

## 功能

- 零第三方依赖：使用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 直接编译（不用装 Python、.NET SDK 或 NuGet）。
- 原生读系统指标：CPU 负载（`PerformanceCounter`）、内存（`GlobalMemoryStatusEx`）、磁盘（`DriveInfo`）、运行时间（`GetTickCount64`）和网卡上下行网速（`NetworkInterface` 字节差，不受中文网卡名编码影响）。
- 可选读取本机 `LibreHardwareMonitor` HTTP 接口（`http://127.0.0.1:8085/data.json`）：CPU 温度（支持 `CPU Package`、Ryzen `Tctl/Tdie`、`Core Average`、`Core Max`）、CPU 功耗、GPU 温度和 GPU 负载。
- 内置精简 MQTT 3.1.1 客户端，支持可选 TLS、遗嘱 `offline`、可选的 `sleep`/`restart`/`shutdown` 命令订阅（含回显去重）以及 Home Assistant 2026.x 的 `default_entity_id` 自动发现。
- 可独立运行，也可作为 `HASS.Agent` 辅助进程复用其 `appsettings.json` 账号和设备 ID。
- 每轮只往 `<base_topic>/state` 发 1 条保留 JSON 消息，支持 `en` / `zh` 实体名。

## 配置步骤

### 1. 可选：开启 LibreHardwareMonitor 网页服务

如果只需要 CPU 负载、内存、磁盘、运行时间和网速，可跳过这一步（把 `lhm.enabled` 设为 `false`）。

如果要读温度或 CPU 功耗，在 LibreHardwareMonitor 里打开 Remote Web Server（默认端口 `8085`）。想降低 LHM 内存和避免唤醒独显，可参考 `examples/LibreHardwareMonitor.minimal.config`（只留 CPU 传感器和 `8085` 端口）。

### 2. 安装

用管理员权限打开 PowerShell：

```powershell
git clone https://github.com/KSLengYu/win-lhm-ha-mqtt.git
cd win-lhm-ha-mqtt
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

运行 `install.ps1` 会把 `src\WinLhmHaMqtt.cs` 编译到 `C:\ProgramData\win-lhm-ha-mqtt\win-lhm-ha-mqtt.exe`，复制 `config.example.json` 为 `C:\ProgramData\win-lhm-ha-mqtt\config.json`（权限仅限 `SYSTEM` 和 `Administrators`），并注册 `SYSTEM` 开机计划任务 `\WinLhmHaMqtt`。

### 3. 修改配置

编辑 `C:\ProgramData\win-lhm-ha-mqtt\config.json`：

**独立模式**（默认模板）：填入 `mqtt.host`、`mqtt.username`、`mqtt.password`；`device_name`、`device_id`、`base_topic` 留空则自动按主机名生成。

**搭配 `HASS.Agent` 模式**（参考 `examples/config.hass-agent-sidecar.json`）：

1. 删掉 `HASS.Agent` `sensors.json` 里原本的 `PowershellSensor`。
2. 把 `hass_agent_appsettings` 指向你的 `HASS.Agent\Client\config\appsettings.json`（运行时自动读取账号密码和设备名）。
3. 关掉重复的原生项（`cpu_load`、`memory_usage`、`disk_usage`、`uptime` 设为 `false`），只开 `cpu_temp`、`download`、`upload`。

启动任务：

```powershell
Start-ScheduledTask -TaskName WinLhmHaMqtt
```

日志在 `C:\ProgramData\win-lhm-ha-mqtt\win-lhm-ha-mqtt.log`。

## 调试单次采样（不连 MQTT）

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /optimize+ /target:exe /out:test.exe /r:System.Web.Extensions.dll src\WinLhmHaMqtt.cs
.\test.exe --config C:\ProgramData\win-lhm-ha-mqtt\config.json --once
```

## 配置字段

| 字段 | 默认值 | 说明 |
| --- | --- | --- |
| `device_name` | 主机名 | Home Assistant 显示名称。 |
| `device_id` | `win_lhm_<host>` | MQTT 自动发现设备 ID。 |
| `base_topic` | `<host>` | 主题前缀（`<base_topic>/state`、`<base_topic>/availability`）。 |
| `device_identifiers` | `[device_id]` | 复用现有 `HASS.Agent` 设备时填写其标识符。 |
| `language` | `en` | `en` 或 `zh` 实体名称。 |
| `interval_seconds` | `20` | 采样与上报间隔（最小 5 秒）。 |
| `drive_letter` | `C` | `disk_usage` 监控的盘符。 |
| `nic_name` | `auto` | 网卡名模糊匹配，或 `auto` 自动选流量最大的在线网卡。 |
| `lhm` | 开启（`:8085`） | 设为 `enabled: false` 可不依赖 LibreHardwareMonitor。 |
| `hass_agent_appsettings` | `""` | 可选，复用 `HASS.Agent` 的 MQTT 配置。 |
| `sensors` | 见示例 | 逐项开关传感器。 |
| `controls` | 全部 `false` | 可选 `sleep`、`restart`、`shutdown` 电源按钮（自带 10 秒防回显去重）。 |
| `mqtt` | 独立模式必填 | `host`、`port`、`username`、`password`、`tls`。 |

## 开关机控制与网络唤醒（Wake-on-LAN）

在 `config.json` 中把需要的 `controls.sleep`、`controls.restart`、`controls.shutdown` 改为 `true` 即可。计划任务以 `SYSTEM` 运行，不需要额外配置权限。

主板 BIOS 和网卡开启 Wake-on-LAN 后，可在 Home Assistant `configuration.yaml` 里把开机和关机合为一个开关：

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

## 卸载

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
# 连同 config.json 一起删除：
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1 -Purge
```

## 局限

- 仅支持 Windows（依赖 .NET Framework 4.x `csc.exe`、`PerformanceCounter` 与 `kernel32.dll`）。
- 不自带内核驱动；温度和功耗依赖 LibreHardwareMonitor 开启 HTTP 服务。
- 控制功能目前只含 `sleep`、`restart`、`shutdown`（不含亮度/音量/锁屏，需要更多桌面控制可搭配 `HASS.Agent`）。
- 遥测发布为 QoS 0；接收命令时对 QoS 1 消息自动回 `PUBACK`。
- 目前在 Windows 11 + Intel i5-2450M 上实测；AMD Ryzen `Tctl/Tdie` 与独立显卡分支按 LHM 常规节点名编写，未在对应硬件上实测。

## 许可

MIT
