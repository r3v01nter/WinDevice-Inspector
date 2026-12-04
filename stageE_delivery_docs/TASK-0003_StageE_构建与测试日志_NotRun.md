# TASK-0003｜Stage E 扩展版构建与测试日志（Windows 11 x64 本机实测通过回填）

- **开发基线**：`delivery/TASK-0002-StageD-R1` @ `4e341f92cd37e97eb36aa794ce8618da38187434`
- **交付分支**：`delivery/TASK-0003-StageE-Expanded`
- **执行环境**：`DESKTOP-H8FIMHM`，Windows 11 专业版 (`10.0.26300` / Build `26300` / `win-x64`)，`.NET SDK 10.0.404`（Commit `2ab2854867`），MSBuild `18.9.15`，Host `.NET 10.0.15`。

---

## 一、实测验证台账（E-T01 至 E-T05 + Stage D-R1 延续未测项）

| 编号 | 验证项目 | 命令 / 方法 | 真实执行状态与结果 |
| :--- | :--- | :--- | :--- |
| E-T01 | 环境与基线核对 | `git rev-parse HEAD` & `dotnet --info` | **Passed**（Exit Code `0`，基线 `4e341f92cd37e97eb36aa794ce8618da38187434`，`.NET SDK 10.0.404` / `Windows 10.0.26300`） |
| E-T02 | Release 全量编译 | `dotnet build .\WinDeviceInspector.sln -c Release` | **Passed**（Exit Code `0`，**`0` Warnings / `0` Errors**，全部 9 个项目生成成功） |
| E-T03 | 全部单元测试（实际 29 项） | `dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"` | **Passed**（Exit Code `0`，共 **`29` Passed / `0` Failed / `0` Skipped**：`Core.Tests 3/3`、`ReportingAndPersistence.Tests 11/11`、`Collectors.Tests 15/15`） |
| E-T04 | 单文件便携发布 | `dotnet publish src\WinDeviceInspector.App\WinDeviceInspector.App.csproj -p:PublishProfile=PortableWinX64` | **Passed**（Exit Code `0`，产出 `src\WinDeviceInspector.App\bin\Release\net10.0-windows\publish\win-x64-portable\WinDeviceInspector.exe`，精确体积 **`65,094,992` Bytes** / `62.08 MiB` / `65.09 MB`，SHA-256 `2f58b34e1e6e31509c59557fb54f047dd014d200d3ea2aa114c600513f695e05`，未入库） |
| E-T05 | 单文件 EXE 启动与 E01–E06 本机真实扫描 | 单文件 EXE `--no-auto-elevate` 启动渲染退出；管线对 `DESKTOP-H8FIMHM` 执行 `Full` 扫描并导出中/英双语报告 | **Passed（本机实测与管线冒烟通过）**：EXE 启动渲染（`PID 28728`，标题 `WinDevice-Inspector (Stage E Portable)`）并优雅退出；`FullScan` 总耗时 `4849 ms`，`Ch01` + `E01–E06`（`Ch03/06/08/11` 共 7 个采集器）全部 **`Status=Success, Errors=0`**，无未捕获异常；在 `Reports\` 输出 `WDI_全面扫描_DESKTOP-H8FIMHM_20261204_232215_606_57dfe1de.txt`（`194,863` Bytes）与 `WDI_FullScan_DESKTOP-H8FIMHM_20261204_232215_606_57dfe1de.txt`（`192,403` Bytes），均通过 `UTF-8 BOM + Pure CRLF` 校验；Stage F–G 章节如实标 `NotExecuted` |
| D-R1-GAP-01 | UAC 用户拒绝后降级实机验收（`ERROR_CANCELLED 1223`） | 物理 U 盘人工交互式 UAC 弹窗点击“否” | **`Not run`**（承接 Stage D-R1 缺口，待物理 U 盘人工验收） |
| D-R1-GAP-02 | 英文模式（`en-US`）U 盘人工交互导出 | 物理 U 盘界面切换英文并点击扫描保存 | **`Not run`**（承接 Stage D-R1 物理交互缺口；本轮已通过自动化管线验证真机英文报告生成） |
| D-R1-GAP-03 | 物理只读介质另存为弹窗实测（`D-T09`） | 只读物理介质触发 `SaveFileDialog` | **`Not run`**（承接 Stage D-R1 缺口，待物理只读介质验收） |
| D-R1-GAP-04 | Process Monitor 进程级捕获（`D-T14`） | `WinDeviceInspector.exe` 零注册表/零系统盘写入捕获 | **`Not run`**（承接 Stage D-R1 缺口，待 ProcMon 人工捕获） |

---

## 二、`DESKTOP-H8FIMHM` E01–E06 真实采集实测摘录

- **E01 GPU（`Ch03` / `gpu_info`，`2046 ms`）**：识别 `3` 个显示适配器（物理/硬件支持 `1`，虚拟适配器 `2`，含 `GameViewer Virtual Display Adapter` 等），正确分离物理与虚拟适配器。
- **E02 PnP 设备与驱动（`Ch06` / `pnp_devices_drivers`，`1170 ms`）**：共枚举 `218` 个 PnP 设备（`当前在线=218`, `未连接/历史=0`, `已禁用=0`, `存在问题代码=0`；分类统计：`ACPI=15, Audio=12, Bluetooth=4, Display=5, Network=14, Other=55, PCI=1, Storage=7, System=78, USB=27`）。
- **E05 USB 拓扑（`Ch06` / `usb_topology`）**：`Status=Success, Errors=0`，正常解析 USB 拓扑角色与设备关系。
- **E03 显示器（`Ch08` / `display_info`，`278 ms`）**：检出 `2` 台物理已连接显示器（`\\.\DISPLAY1` `3840x2160 @ 144 Hz` Landscape `MONITOR\JZD2700`；`\\.\DISPLAY2` `1080x1920 @ 240 Hz` Portrait `MONITOR\VSCBC3B`），EDID 不可得如实标为 `NotAvailable` 而不报错。
- **E04 音频端点（`Ch08` / `audio_info`）**：`Status=Success, Errors=0`。
- **E06 电源与电池（`Ch11` / `power_battery`，`10 ms`）**：读取当前电源计划 `高性能`（`8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C` / `Active`）、`ACOnline`，台式机无电池如实标为 `无电池（不存在）` 且结果保持 `Success`。
