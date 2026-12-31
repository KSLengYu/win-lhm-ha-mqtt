[English](README.md)

给 Windows 10/11 桌面电脑和无头服务器接入 Home Assistant 的单文件 C# 工具（MQTT 自动发现）。直接用系统自带的 .NET Framework `csc.exe` 编译，不需要装 Python、Node 或 NuGet。

## 实测占用

- 桌面有头模式（Legion 5 Pro，Ultra 7 255HX + RTX 5070，Windows 11，40 个 HA 实体含硬件、系统、实时网速、SMTC `media_player`、10 个远程按钮）：单文件 `107,008` 字节，内存 `64.2 MB`（替换原 `HASS.Agent` 约 283 MB 内存加 4 个 3 秒 PowerShell 传感器）。
- v0.1 极简命令行模式（i5-2450M，8 GB 内存，Windows 11 Hyper-V 宿主机，替换 3 个 15 秒 PowerShell 轮询）：`28 KB` 可执行文件，内存约 16 MB，Defender `MsMpEng` 从 `15.1%` 降到 `0.6%` 单核，CPU 温度从 `65 °C` 降到 `51 °C`。

## 功能清单

- 桌面端 4 个中文标签页（`总览与开关`、`远程控制`、`传感器管理`、`连接与日志`），关窗口自动缩到右下角托盘，双击快捷方式通过 `%LOCALAPPDATA%\WinHaBridge.show` 跨 UAC 唤醒已有窗口。
- `--headless` 无头模式，不加载 WinForms 和托盘，适合服务器 `SYSTEM` 开机自启。
- `--test-once` 自检模式，输出一次本机硬件、系统状态、网卡和联想 WMI 探测 JSON。
- 自动扫描 LHM（`http://127.0.0.1:8085/data.json`）里的 Intel/AMD CPU、NVIDIA/AMD/Intel 显卡、NVMe/SATA 硬盘、内存温度、电池功率和主板风扇。
- 自动选活跃物理网卡（跳过 VMware、Hyper-V vEthernet、Radmin、VPN、蓝牙、回环网卡）并上报实时下载/上传速率（`kB/s`）。
- 按盘符直接读取 `disk_drives`（默认 `["C"]`），不调用 `DriveInfo.GetDrives()`，避免挂起的虚拟盘或云盘卡死进程。
- 启动时探测联想拯救者 `root\WMI`，检测到就开双风扇转速和 EC 性能档位（`select.<slug>_ec_mode`），其他主板自动隐藏禁用。
- 原生 Win32/CoreAudio 采集 CPU 负载、内存、前台窗口、启动时间、主频、电量和音量；WinRT SMTC 同步 `media_player` 播放状态、封面缩略图和播放/音量控制，兼容 `hass_agent` 的 MQTT 媒体主题。
- 内置远程按钮（锁屏、静音、关屏、亮屏、睡眠、休眠、重启、关机、自定义 `sendkeys` / `run_app`），支持一键从旧 `HASS.Agent` 的 `appsettings.json`、`sensors.json`、`commands.json` 导入并沿用原 `unique_id`，避免 HA 里产生 `_2` 重复实体。
- 局域网 MQTT 优先，断线自动切公网 Cloud TLS 备用，每 60 秒探测局域网恢复并自动切回。

## 安装与使用

### 1. 只编译不安装

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

会在仓库根目录生成 `WinHaBridge.exe`。加 `-OutExe C:\路径\WinHaBridge.exe` 可以指定输出路径。

### 2. 安装为自启任务

管理员 PowerShell 运行：

```powershell
# 桌面电脑：图形界面 + 托盘（登录后 --minimized）
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Mode Desktop

# 7×24 服务器：纯后台无窗口（开机 SYSTEM --headless）
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Mode Server
```

安装后在 `C:\ProgramData\WinHaBridge\config.json` 填写 MQTT 地址和账号密码（桌面模式也可以直接在界面里改）。如果只要 v0.1 极简命令行版，仓库里仍保留了 `src\WinLhmHaMqtt.cs`。

### 3. 卸载

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
# 如需连带删除 C:\ProgramData\WinHaBridge，加 -RemoveData
```

## 已知局限

- 编译 WinRT SMTC 媒体同步需要本机装有 Windows 10/11 SDK 的 `Windows.winmd`（`build.ps1` 会自动查找 `C:\Program Files (x86)\Windows Kits\10\UnionMetadata\<版本号>\Windows.winmd`；没有时自动退回为纯媒体键控制）。
- 联想 WMI 双风扇和 EC 性能档位只对支持 `LENOVO_OTHER_METHOD` / `LENOVO_GAMEZONE_DATA` 的拯救者机型生效。
- 基于 .NET Framework 4.x `csc.exe`（C# 5.0 语法）。
- 界面目前只有中文。
- TLS 连接默认走系统受信任证书链，自签证书需要先导入 Windows 受信任根证书。

## 更新日志

- **v0.2.1**（2026-12-31）：新增与 Mac 版共用的极简「单线心跳」`brand/app.ico`（含 16/24/32/48/64/256 六个 PNG 帧），`build.ps1` 自动附加 `/win32icon`，`src/WinHaBridge.cs` 中的 `CreateAppIcon()` 优先提取内嵌图标并更新同风格回退图形；补充 Mac 姊妹仓库链接。
- **v0.2**（2026-12-31）：新增通用单文件版 `WinHaBridge`（`src/WinHaBridge.cs`、`src/HardwareAutoDetect.cs`、`src/SystemHostBridge.cs`、`src/CommandManager.cs`、`build.ps1`），补齐 4 标签页中文 GUI、托盘、`--headless` 服务器模式、`--test-once`、LHM 硬件与物理网卡自动识别、按盘符直读磁盘、联想 WMI 自动探测、CoreAudio + WinRT SMTC `media_player`、远程按钮管理与 `HASS.Agent` 一键导入。
- **v0.1**（2026-12-29）：首版 `src/WinLhmHaMqtt.cs` 命令行守护进程，用来替换 Windows 11 上的 `HASS.Agent` PowerShell 传感器。

## 相关仓库

- Apple Silicon macOS 姊妹仓库（共用图标与 MQTT 约定）：[KSLengYu/apple-silicon-ha-mqtt](https://github.com/KSLengYu/apple-silicon-ha-mqtt)
