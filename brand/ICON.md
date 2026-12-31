# 图标说明

- 母题：单线心跳（#2A，与 [apple-silicon-ha-mqtt](https://github.com/KSLengYu/apple-silicon-ha-mqtt) 共用同一视觉）——浅灰石色圆角底板（`#FAFAFC` -> `#EAEAEF`）+ 炭黑折线（`#1C1C1E`）+ 状态绿点（`#30D158`）。
- 资产文件：
  - `brand/icon-1024.png`：1024×1024 RGBA 母版
  - `brand/app.ico`：包含 `16`、`24`、`32`、`48`、`64`、`256` 六个 PNG 帧的标准 Windows 图标（16/24/32 帧独立加粗笔画保证任务栏清晰度）
- 嵌入方式：`build.ps1` 自动检测 `brand\app.ico` 并附加 `/win32icon:brand\app.ico` 参数传给 `csc.exe`。
- 运行时加载：`src/WinHaBridge.cs` 中的 `CreateAppIcon()` 优先调用 `Icon.ExtractAssociatedIcon(Application.ExecutablePath)`，失败时使用同风格 `#2A` GDI+ 回退图标。
- 版本：v0.2.1
