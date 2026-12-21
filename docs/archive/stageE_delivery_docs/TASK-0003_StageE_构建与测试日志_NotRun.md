# TASK-0003｜Stage E 扩展版构建与测试日志（Windows 11 x64 本机实测通过回填）

- **开发基线**：`delivery/TASK-0002-StageD-R1` @ `4e341f92cd37e97eb36aa794ce8618da38187434`
- **交付分支**：`delivery/TASK-0003-StageE-Expanded`
- **执行环境**：`<REDACTED_HOST>`，Windows 11 专业版 (`10.0.26300` / Build `26300` / `win-x64`)，`.NET SDK 10.0.404`（Commit `2ab2854867`），MSBuild `18.9.15`，Host `.NET 10.0.15`（均在本机 Windows 11 环境执行，非 GitHub CI）。

---

## 一、实测验证台账（E-T01 至 E-T05 + Stage D-R1 延续未测项）

| 编号 | 验证项目 | 命令 / 方法 | 真实执行状态与结果 |
| :--- | :--- | :--- | :--- |
| E-T01 | 环境与基线核对 | `git rev-parse HEAD` & `dotnet --info` | **Passed**（Exit Code `0`，`.NET SDK 10.0.404` / `Windows 10.0.26300`） |
| E-T02 | Release 全量编译 | `dotnet build .\WinDeviceInspector.sln -c Release` | **Passed**（Exit Code `0`，**`0` Warnings / `0` Errors**，全部 9 个项目生成成功） |
| E-T03 | 全部单元测试（AUDIT-R1 v2 共 39 项） | `dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"` | **Passed**（Exit Code `0`，共 **`39` Passed / `0` Failed / `0` Skipped**：`Core.Tests 3/3`、`ReportingAndPersistence.Tests 11/11`、`Collectors.Tests 25/25`） |
| E-T04 | 单文件便携发布 | `dotnet publish src\WinDeviceInspector.App\WinDeviceInspector.App.csproj -p:PublishProfile=PortableWinX64` | **Passed**（Exit Code `0`，产出 `src\WinDeviceInspector.App\bin\Release\net10.0-windows\publish\win-x64-portable\WinDeviceInspector.exe`，精确体积 **`65,099,727` Bytes** / `62.08 MiB` / `65.10 MB`，SHA-256 `d7b22c229a712fc716f811422c5104211b2bf8f8a63ba0459f788306dadf020a`，未入库） |
| E-T05 | 单文件 EXE 启动与 E01–E06 本机真实扫描 | 单文件 EXE `--no-auto-elevate` 孤立启动；管线执行 `Full` 扫描并导出脱敏中/英双语报告 | **Passed（本机实测与管线冒烟通过）**：EXE 启动渲染（`PID 4436`，标题 `WinDevice-Inspector (Stage E Portable)`）并优雅退出；`FullScan` 总耗时 `3547 ms`，7 个核心与 Stage E 采集器全部 **`Status=Success, Errors=0`**；脱敏副本已归档至 `stageE_delivery_docs/live_evidence_sanitized/`（`190,917` B / `188,457` B），通过 9 项校验（`UTF-8 BOM + Pure CRLF`，0 敏感残留） |
| D-R1-GAP-01 | UAC 用户拒绝后降级实机验收（`ERROR_CANCELLED 1223`） | 物理 U 盘人工交互式 UAC 弹窗点击“否” | **`NOT RUN`**（承接 Stage D-R1 缺口，待物理 U 盘人工验收） |
| D-R1-GAP-02 | 英文模式（`en-US`）U 盘人工交互导出 | 物理 U 盘界面切换英文并点击扫描保存 | **`NOT RUN`**（承接 Stage D-R1 物理交互缺口；自动化管线已校验真机英文脱敏导出） |
| D-R1-GAP-03 | 物理只读介质另存为弹窗实测（`D-T09`） | 只读物理介质触发 `SaveFileDialog` | **`NOT RUN`**（承接 Stage D-R1 缺口，待物理只读介质验收） |
| D-R1-GAP-04 | Process Monitor 进程级捕获（`D-T14`） | `WinDeviceInspector.exe` 零注册表/零系统盘写入捕获 | **`NOT RUN`**（承接 Stage D-R1 缺口，待 ProcMon 人工捕获） |

---

## 二、`<REDACTED_HOST>` E01–E06 真实采集实测摘录（对应公开脱敏副本）

- **E01 GPU（`Ch03` / `gpu_info`，`1168 ms`）**：识别 `3` 个显示适配器（物理/硬件支持 `1`：`AMD Radeon RX 6750 XT`，虚拟适配器 `2`：`GameViewer Virtual Display Adapter`、`OrayIddDriver Device`）。
- **E02 PnP 设备与驱动（`Ch06.1` / `pnp_devices_drivers`，`1085 ms`）**：共枚举 `218` 个 PnP 设备（`当前在线=218`, `未连接=0`, `已禁用=0`, `存在问题代码=0`, `未知状态=0`）。
- **E05 USB 拓扑（`Ch06.2` / `usb_topology`，`205 ms`）**：`Status=Success, Errors=0`，`主控制器=4, 集线器/RootHub=14, USB 设备=13, 已知父节点=31, 未知父节点=0`。
- **E03 显示器（`Ch08.1` / `display_info`，`22 ms`）**：检出 `2` 台物理已连接显示器（`\\.\DISPLAY1` `3840x2160 @ 144 Hz` Landscape；`\\.\DISPLAY2` `1080x1920 @ 240 Hz` Portrait），桌面有效分辨率置空 `?x?`，EDID 标 `NotAvailable`。
- **E04 音频端点（`Ch08.2` / `audio_info`，`934 ms`）**：`5` 台物理声卡 + `37` 个逻辑音频端点（Render `25` + Capture `12`），默认播放 `扬声器 (HECATE G1500 BAR)`、默认录音 `麦克风 (HECATE G1500 BAR)`。
- **E06 电源与电池（`Ch11` / `power_battery`，`11 ms`）**：读取当前电源计划 `高性能`（`8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C` / `Active`）、`ACOnline`，台式机无电池如实标为 `无电池（不存在）` 且结果保持 `Success`。
