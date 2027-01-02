using System.ComponentModel;

namespace WinDeviceInspector.App.Localization;

/// <summary>
/// Centralized single-language UI text provider (Simplified Chinese / English),
/// toggled instantaneously via a single compact language switch button or Settings selector.
/// </summary>
public sealed class UiLocalizer : INotifyPropertyChanged
{
    private bool _isEnglish;

    public bool IsEnglish => _isEnglish;

    public void SetLanguage(bool isEnglish)
    {
        if (_isEnglish == isEnglish) return;
        _isEnglish = isEnglish;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private string T(string zh, string en) => _isEnglish ? en : zh;

    // Window & Classic Menu Bar
    public string WindowTitle => T("WinDevice-Inspector · 离线便携只读设备诊断工具", "WinDevice-Inspector · Offline Portable Device Diagnostic");
    public string MenuFile => T("文件(_F)", "_File");
    public string MenuFileOpenReports => T("打开报告目录", "Open Reports Folder");
    public string MenuFileImportReport => T("导入/读取报告文件 (.txt)(_I)...", "Import / Read Report (.txt)(_I)...");
    public string MenuFileExit => T("退出(_X)", "E_xit");
    public string MenuScan => T("扫描(_S)", "_Scan");
    public string MenuScanFast => T("快速扫描 (核心硬件)", "Fast Scan (Core Hardware)");
    public string MenuScanFastTooltip => T(
        "快速采集基础硬件、显卡、存储、PnP、USB 等核心模块（跳过事件日志与深度枚举）。",
        "Quickly collects core hardware modules (basic, GPU, storage, PnP, USB); skips event logs and deep probes.");
    public string MenuScanFullTooltip => T(
        "全面扫描包含全部 15 章标准模块（注意：跳过仅在「深度扫描」启用的扩展枚举，如计划任务/劫持检查等）。",
        "Full scan runs all 15 standard chapters (note: skips Deep-tier probes such as extended runtime/scheduled-task checks).");
    public string MenuScanDeep => T("深度扫描 (含扩展探测)", "Deep Scan (Extended Probes)");
    public string MenuScanDeepTooltip => T(
        "深度扫描启用完整采集并发策略与扩展探测项（计划任务、劫持面、运行库、PATH 等），耗时更长。",
        "Deep scan enables extended probes (scheduled tasks, hijack surfaces, runtimes, PATH) and takes longer.");
    public string MenuTools => T("工具(_T)", "_Tools");
    public string MenuToolsGlobalSearch => T("全局搜索 (Ctrl+K)(_F)...", "Global Search (Ctrl+K)(_F)...");
    public string MenuToolsUsbHotPlug => T("USB 逐口插拔测试...", "USB Hot-Plug Test...");
    public string MenuToolsAcceptance => T("硬件验收清单...", "Hardware Acceptance Checklist...");
    public string MenuHelp => T("帮助(_H)", "_Help");
    public string MenuHelpAbout => T("关于 WinDevice-Inspector(_A)", "_About WinDevice-Inspector");

    // Compact Toolbar Buttons
    public string TopFullScanBtn => T("全面扫描", "Full Scan");
    public string DiagTargetedScanBtn => T("专项扫描", "Targeted Scan");
    public string DiagCancelBtn => T("取消扫描", "Cancel");
    public string ToolCancelShort => T("取消", "Cancel");
    public string DiagExportShareBtn => T("导出分享副本", "Export Shareable");
    public string TopOpenReportsBtn => T("打开报告目录", "Reports Folder");
    public string ToolRefreshHistoryBtn => T("刷新历史", "Refresh History");
    public string CopyAiBriefBtn => T("复制 AI 简报", "Copy AI Brief");
    public string GlobalSearchBtn => T("搜索", "Search");
    public string GlobalSearchBtnTooltip => T("跨页搜索当前扫描快照（纯内存只读，快捷键 Ctrl+K）", "Search across all modules in the loaded snapshot (read-only, Ctrl+K)");
    public string EmptyStatePrivilegeTip => T(
        "普通权限可采集大多数硬件与系统信息；外接硬盘 SMART、蓝屏转储等建议右键「以管理员身份运行」。",
        "Standard user mode reads most hardware info; Run as Administrator for USB/SAS SMART and Minidump evidence.");
    public string HistoryCompareTooltip => T(
        "在列表中按 Ctrl/Shift 多选 2 份报告即可一键对比；未选满 2 份时默认对比最新两份。",
        "Ctrl/Shift-select 2 reports to diff them directly; otherwise compares the 2 newest reports.");
    public string LangSwitchBtnText => _isEnglish ? "⇄ 中文" : "⇄ EN";
    public string LangSwitchBtnTooltip => _isEnglish
        ? "当前界面语言：English（点击切换为简体中文）"
        : "当前界面语言：简体中文（点击切换为 English）";

    // Left AIDA64 Tree Sections
    public string TreeComputerGroup => T("计算机", "Computer");
    public string TreeDiagDevicesGroup => T("诊断与设备", "Diagnostics & Devices");
    public string TreeSystemDiagGroup => T("系统诊断", "System Diagnostics");
    public string TreeHardwareDevicesGroup => T("硬件设备", "Hardware Devices");
    public string TreeReportsGroup => T("报告与维护", "Reports & Maintenance");
    public string NavOverview => T("系统概述", "Summary");
    public string NavMemory => T("内存模块", "Memory (DIMM)");
    public string NavRuntimes => T("运行库与工具链", "Runtimes & Toolchains");
    public string NavDiagnostics => T("诊断扫描中心", "Diagnostics");
    public string NavDevices => T("PnP 设备管理器", "Device Manager");
    public string NavStorage => T("存储与 SMART", "Storage & SMART");
    public string NavDisplays => T("显示器与屏幕", "Displays & Monitors");
    public string NavAudioPeripherals => T("音频与外设", "Audio & Peripherals");
    public string NavNetwork => T("网络与连接", "Network & Links");
    public string NavEvents => T("系统错误事件", "Event Logs");
    public string NavSystemHealth => T("启动与系统健康", "Startup & Health");
    public string NavReports => T("报告中心", "Reports");
    public string NavHistory => T("历史记录与对比", "History & Diff");
    public string NavSettings => T("选项设置", "Preferences");

    public string ColOverviewField => T("项目", "Field");
    public string ColOverviewValue => T("描述 / 检测值", "Value");
    public string CardRuntimes => T("运行库与工具链", "Runtimes & Toolchains");
    public string RuntimesSearchPlaceholder => T("搜索运行库名称、版本、分类或日期...", "Search runtime name, version, category, or date...");

    // Tab 1: Device Overview (Compact Classic Layout)
    public string StatSuccessLabel => T("成功:", "Success:");
    public string StatPartialLabel => T("部分:", "Partial:");
    public string StatIssueLabel => T("受限/异常:", "Issues:");
    public string StatNotRunLabel => T("未执行:", "NotRun:");
    public string OverviewEmptyHint => T(
        "尚未执行设备扫描 — 本工具严格只读且不会自动后台扫描，请点击工具栏“全面扫描”或“专项扫描”开始采集。",
        "Not scanned yet — strictly read-only with no startup auto-scan. Click Full Scan or Targeted Scan on the toolbar.");
    public string OverviewGroupTitle => T("系统与硬件信息摘要", "System & Hardware Summary");
    public string CardHostOs => T("主机与操作系统", "Host & OS");
    public string CardCpu => T("处理器 (CPU)", "Processor (CPU)");
    public string CardGpu => T("图形处理器 (GPU)", "Graphics (GPU)");
    public string CardMemory => T("内存 (RAM)", "Memory (RAM)");
    public string CardMotherboard => T("主板与 BIOS", "Motherboard & BIOS");
    public string CardStorage => T("存储设备", "Storage");
    public string CardDisplayAudio => T("显示器 / 音频", "Display / Audio");
    public string CardChipsetBt => T("芯片组 / 蓝牙", "Chipset / Bluetooth");
    public string CardNetwork => T("网络与连接", "Network & Links");
    public string CardPowerSecurity => T("电源 / 安全", "Power / Security");

    // Tab 2: Diagnostics Center
    public string DiagFullScanBtn => T("全面扫描", "Full Scan");
    public string DiagSelectAllBtn => T("全选", "Select All");
    public string DiagClearAllBtn => T("清空", "Clear All");
    public string ModuleScopeTitle => T("模块范围 (15 章)", "Modules (15 Chapters)");
    public string ModuleStatusTableTitle => T("模块执行状态明细 (八态模型)", "Module Execution Details (8-State Model)");
    public string SelectedModuleDetailTitle => T("选中模块执行详情与错误", "Selected Module Details & Errors");
    public string DiagSelectedHint => T(
        "单击表格行可查看该模块详细执行摘要与错误说明，双击可弹窗查看完整日志。",
        "Click a row to view module execution notes and errors, or double-click for the full summary dialog.");
    public string ColChapter => T("章节", "Ch");
    public string ColModuleName => T("模块名称", "Module");
    public string ColStatus => T("状态", "Status");
    public string ColDuration => T("耗时", "Duration");
    public string ColErrors => T("错误数", "Errors");
    public string ColSource => T("数据来源", "Data Source");
    public string CopyRowMenu => T("复制所选行信息", "Copy Row Details");
    public string ViewDetailsMenu => T("查看完整详情", "View Full Details");

    // Tab 3: Device Inventory
    public string DevicesSearchTooltip => T(
        "支持按设备名称、类别、厂商、驱动、硬件 ID 或实例路径实时过滤（按 Esc 清除）",
        "Filter by device name, category, manufacturer, driver, hardware ID, or instance path (Esc to clear)");
    public string DevicesSearchPlaceholder => T("搜索名称、厂商、驱动或硬件 ID...", "Search name, vendor, driver, or HW ID...");
    public string ClearSearchBtn => T("清除", "Clear");
    public string ColDevName => T("设备名称", "Device Name");
    public string ColDevCategory => T("类别", "Category");
    public string ColDevStatus => T("状态", "Status");
    public string ColDevManufacturer => T("制造商", "Manufacturer");
    public string ColDevDriver => T("驱动信息", "Driver");
    public string ColDevErrorCode => T("错误码", "Code");
    public string ColDevSource => T("来源", "Source");
    public string DevPropTitle => T("选中设备属性 (AIDA64 / 设备管理器视图)", "Selected Device Properties");
    public string DevPropEmptyHint => T(
        "单击任意设备行即可在下方查看完整设备实例路径、硬件 ID、INF 文件与服务名称，右键可快速复制。",
        "Select any device row above to inspect full Instance Path, Hardware IDs, INF driver info, and service name.");
    public string DevPropInstanceId => T("设备实例路径", "Instance Path");
    public string DevPropHardwareId => T("硬件 ID", "Hardware ID");
    public string DevPropDriverDetail => T("驱动 / INF", "Driver / INF");
    public string DevPropClassService => T("设备类 / 服务", "Class / Service");
    public string CopyDeviceNameMenu => T("复制设备名称", "Copy Device Name");
    public string CopyDeviceHardwareMenu => T("复制硬件 ID / 实例路径", "Copy Hardware ID / Instance Path");
    public string CopyDeviceRowMenu => T("复制整行设备信息", "Copy Full Device Row");

    // Tab 4: Report Center
    public string RawReportCardTitle => T("原始诊断报告（唯一事实源 · 绝不被覆盖）", "Raw Diagnostic Report (Source of Truth · Never Overwritten)");
    public string LabelFileName => T("文件名：", "File Name:");
    public string LabelSummary => T("报告摘要：", "Summary:");
    public string LabelSha256 => T("SHA-256：", "SHA-256:");
    public string LabelSavedPath => T("保存路径：", "Saved Path:");
    public string OpenRawBtn => T("打开原始报告", "Open Raw TXT");
    public string OpenReportsFolderBtn => T("打开报告目录", "Open Folder");
    public string ShareableCardTitle => T("独立脱敏分享副本", "Independent Shareable Redacted Copy");
    public string ExportShareableBtn => T("生成脱敏分享副本", "Export Shareable Copy");
    public string OpenShareableBtn => T("打开分享副本", "Open Shareable");
    public string AdjustRedactionBtn => T("调整脱敏策略", "Redaction Settings");
    public string ImportReportBtn => T("导入/读取报告 (.txt)", "Import / Read Report (.txt)");
    public string ReportReaderCardTitle => T("内置报告阅读器（支持本机最新报告及他人分享报告）", "In-App Report Reader (Local Latest or External .txt)");
    public string ReportReaderEmptyHint => T("尚未加载报告内容 — 执行扫描、启动自动恢复或点击「导入/读取报告 (.txt)」即可在此浏览全部 15 章详情。", "No report loaded yet — run a scan, auto-restore on startup, or click Import / Read Report (.txt).");

    // Tab 5: History
    public string HistorySearchPlaceholder => T("搜索历史文件名、模式或权限...", "Search report filename, mode, or privilege...");
    public string HistoryRefreshBtn => T("刷新 / 重建索引", "Refresh / Rebuild");
    public string HistoryOpenBtn => T("打开 TXT", "Open TXT");
    public string HistoryViewInAppBtn => T("软件内查看", "View In App");
    public string HistoryCompareBtn => T("对比两份报告", "Compare (Diff)");
    public string HistoryDeleteBtn => T("删除记录", "Delete");
    public string LocateFileMenu => T("在文件管理器中定位", "Locate in Explorer");
    public string ColHistFileName => T("文件名", "File Name");
    public string ColHistMode => T("模式", "Mode");
    public string ColHistPrivilege => T("权限", "Privilege");
    public string ColHistShareable => T("分享副本", "Shareable");
    public string ColHistBytes => T("字节数", "Size (B)");
    public string ColHistCreatedUtc => T("时间 (UTC)", "Time (UTC)");

    // Tab 6: Settings
    public string SettingsAppearanceTitle => T("界面与报告设置", "Appearance & Language");
    public string SettingsUiLangLabel => T("界面语言：", "UI Language:");
    public string SettingsThemeLabel => T("主题风格：", "Theme:");
    public string SettingsReportLangLabel => T("报告输出语言：", "Report Language:");
    public string ChkAutoElevateStartup => T(
        "启动时自动请求管理员权限 (UAC) — 关闭后默认以普通用户模式快速启动",
        "Request Administrator (UAC) on startup — uncheck to launch as StandardUser");
    public string ChkSkipUsbSmartPassThrough => T(
        "跳过外接 USB 硬盘盒 SMART 透传（更稳妥；不勾选时仍自动跳过 NoMedia / 0 字节空盘位）",
        "Skip SMART pass-through on USB enclosures (NoMedia / 0-byte placeholders are always skipped automatically)");
    public string SettingsRedactionTitle => T("脱敏分享副本策略", "Shareable Copy Redaction Policy");
    public string EnableUnredactedAgentModeBtn => T("一键开启全量无脱敏（Agent 完整诊断模式）", "One-Click Unredacted Mode (Full Network & Hardware for AI Agent)");
    public string RestoreDefaultRedactionBtn => T("恢复默认隐私脱敏", "Restore Default Privacy Redaction");
    public string ChkRedactHostname => T("脱敏计算机名", "Redact Hostname");
    public string ChkRedactPaths => T("脱敏本地与 UNC 路径 / 用户名", "Redact Local & UNC Paths / Username");
    public string ChkRedactSerials => T("脱敏硬件序列号", "Redact Hardware Serial Numbers");
    public string ChkRedactMac => T("脱敏 MAC 地址", "Redact MAC Addresses");
    public string ChkRedactIpv4 => T("脱敏 IPv4 地址", "Redact IPv4 Addresses");
    public string ChkRedactPnp => T("脱敏 PnP 唯一实例后缀", "Redact PnP Unique Instance Suffixes");
    public string ChkIpv6Locked => T(
        "自动脱敏 IPv6 地址（当前已禁用：暂保留原值，分享前请人工检查）",
        "IPv6 Auto-Redaction (Disabled: IPv6 addresses preserved; review manually before sharing)");
    public string SaveSettingsBtn => T("保存便携设置", "Save Settings");
    public string SettingsPathsTitle => T("便携路径（只读）", "Portable Paths (Read-Only)");
    public string LabelPortableRoot => T("便携根目录：", "Portable Root:");
    public string LabelReportsDir => T("报告输出目录：", "Reports Directory:");
    public string LabelSettingsFile => T("便携配置文件：", "Settings File:");

    // About Dialog (Help Menu -> About)
    public string AboutTitle => T("关于 WinDevice-Inspector", "About WinDevice-Inspector");
    public string AboutPrinciple1 => T(
        "• 系统采集只读：不修改 Windows 系统设置；软件会根据用户操作写入自身报告、分享副本、历史索引和配置文件。",
        "• Read-Only System Collection: Never modifies Windows system settings; writes only its own reports, shareable copies, history index, and settings per user action.");
    public string AboutPrinciple2 => T(
        "• 离线便携优先：支持任意目录或 U 盘直接运行，零外部依赖，绝不联网上传任何设备数据。",
        "• Offline Portable First: Runs directly from any folder or USB drive with zero external runtime or telemetry.");
    public string AboutPrinciple3 => T(
        "• 八态诚实汇报：严格区分 Success / Partial / PermissionDenied / Unsupported / Unavailable / Failed / NotFound / NotRun。",
        "• Honest 8-State Model: Distinguishes Success, Partial, PermissionDenied, Unsupported, Unavailable, Failed, NotFound, and NotRun.");
    public string AboutPrinciple4 => T(
        "• 隐私隔离保护：原始 TXT 报告永不被覆盖；分享副本独立生成，当前版本暂不自动脱敏 IPv6 地址。",
        "• Privacy Isolation: Raw TXT reports remain unmodified; shareable copies are saved separately and IPv6 addresses are not auto-redacted yet.");

    // Memory DIMM Spec Cards
    public string MemSlotLabel => T("插槽位置 (Slot)：", "Slot:");
    public string MemBankLabel => T("通道 / Bank：", "Bank / Channel:");
    public string MemManufacturerLabel => T("制造商：", "Manufacturer:");
    public string MemPartLabel => T("型号料号 (Part)：", "Part Number:");
    public string MemCapacityLabel => T("单条容量：", "Capacity:");
    public string MemSpeedLabel => T("运行频率：", "Speed:");
    public string MemTypeFormLabel => T("类型 / 形态：", "Type / Form:");
    public string MemVoltageLabel => T("工作电压：", "Voltage:");

    // System Health Columns
    public string ColHealthCategory => T("类别", "Category");
    public string ColHealthName => T("名称", "Name");
    public string ColHealthStatus => T("状态", "Status");
    public string ColHealthSummary => T("摘要（选中行可在下方展开全文）", "Summary (select row to expand below)");
    public string ColHealthSource => T("数据来源", "Data Source");

    // Audio & Peripherals
    public string AudioDefPlayTitle => T("默认播放设备", "Default Playback Device");
    public string AudioDefRecTitle => T("默认录音设备", "Default Recording Device");
    public string AudioActivePlayHeader => T("播放设备 (Active)", "Playback Devices (Active)");
    public string AudioActiveRecHeader => T("录音设备 (Active)", "Recording Devices (Active)");
    public string AudioSelDeviceLabel => T("选中设备：", "Device:");
    public string AudioSelTypeStatusLabel => T("类型 / 状态：", "Type / State:");
    public string AudioSelEndpointIdLabel => T("端点 / 实例 ID：", "Endpoint / ID:");
    public string AudioSelDefaultLabel => T("默认标识：", "Default:");
    public string AudioSelFormatLabel => T("采样率 / 格式：", "Format:");
    public string AudioSelSourceLabel => T("驱动 / 来源：", "Driver / Source:");
    public string AudioSelBusLabel => T("总线 / 形态：", "Bus / Type:");
    public string AudioSelAssocLabel => T("物理关联：", "Association:");
    public string AudioSelIconReasonLabel => T("图标分类依据：", "Icon Basis:");
    public string AudioSearchLabel => T("筛选：", "Filter:");
    public string AudioSearchPlaceholder => T("搜索设备名 / ID / 总线...", "Search name / ID / bus...");
    public string AudioDirAll => T("全部方向", "All Directions");
    public string AudioDirPlay => T("播放 (Render)", "Playback (Render)");
    public string AudioDirRec => T("录音 (Capture)", "Recording (Capture)");
    public string AudioDirCtrl => T("控制器", "Controllers");
    public string AudioStateAll => T("全部状态", "All States");
    public string AudioCatAll => T("全部类别", "All Categories");
    public string AudioClearFilterBtn => T("清除筛选", "Clear Filters");
    public string AudioCopyNameBtn => T("复制名称", "Copy Name");
    public string AudioCopyIdBtn => T("复制 EndpointId / 实例 ID", "Copy Endpoint / ID");
    public string AudioCopyFormatBtn => T("复制音频参数", "Copy Format");
    public string AudioCopyFullBtn => T("复制完整设备诊断", "Copy Full Diagnostic");
    public string ColPeriphKind => T("类型", "Kind");
    public string ColPeriphName => T("设备名称", "Device Name");
    public string ColPeriphStatus => T("状态", "Status");
    public string ColPeriphSpec => T("USB 速率 / 驱动", "USB Speed / Driver");
    public string ColPeriphVendor => T("厂商", "Manufacturer");
    public string ColPeriphIdSummary => T("设备标识摘要", "Device ID Summary");

    // Network Ports & Bindings
    public string NetPortsTabHeader => T("正在使用的端口与连接 (TCP/UDP)", "Active Ports & Connections (TCP/UDP)");
    public string NetFilterBySelectedChk => T("仅看选中网卡 IP 的连接", "Filter by selected adapter IP");
    public string NetBindingsTabHeader => T("适配器绑定与高级设置", "Adapter Bindings & Advanced");
    public string NetBindingsLeftHeader => T("此连接使用下列项目（协议与筛选器绑定）", "Items Used by This Connection (Bindings)");
    public string NetBindingsRightHeader => T("适配器高级属性（驱动参数）", "Adapter Advanced Properties");
    public string ColNetProto => T("协议", "Protocol");
    public string ColNetLocal => T("本地地址:端口", "Local Endpoint");
    public string ColNetRemote => T("远程地址:端口", "Remote Endpoint");
    public string ColNetState => T("状态", "State");
    public string ColNetProcess => T("进程名", "Process");
    public string ColNetProcessPath => T("进程路径", "Process Path");
    public string BrowseDirBtn => T("更改目录...", "Browse...");
    public string ResetDefaultBtn => T("恢复默认", "Reset Default");

    // Storage & SMART Detail Localization
    public string StorageFirmwareLabel => T("固件 (Firmware)", "Firmware");
    public string StorageSerialLabel => T("序列号 (Serial)", "Serial Number");
    public string StorageInterfaceLabel => T("接口 (Interface)", "Interface");
    public string StorageTransferModeLabel => T("传输模式", "Transfer Mode");
    public string StorageDriveLettersLabel => T("驱动器号", "Drive Letters");
    public string StorageStandardLabel => T("标准 (Standard)", "Standard");
    public string StorageFeaturesLabel => T("支持的功能", "Features");
    public string StoragePartitionStyleLabel => T("分区样式", "Partition Style");
    public string StorageHealthLabel => T("健康状态", "Health Status");
    public string StorageTempLabel => T("当前温度", "Temperature");
    public string StorageHostReadsLabel => T("主机总计读取", "Total Host Reads");
    public string StorageHostWritesLabel => T("主机总计写入", "Total Host Writes");
    public string StorageHostTransferTooltip => T(
        "NVMe 读取 Log Page 02h（每单位 512,000 B）；ATA / USB-SAS 按逻辑扇区大小估算（通常 512 B/LBA，少数桥接/厂商可能使用私有单位）。",
        "NVMe uses Log Page 02h (512,000 B units); ATA / USB-SAS estimates using logical sector size (typically 512 B/LBA; some vendor bridges differ).");
    public string StorageRpmLabel => T("转速 (RPM)", "Rotation Rate");
    public string StoragePowerCyclesLabel => T("通电次数", "Power Cycles");
    public string StoragePowerOnHoursLabel => T("通电时间", "Power-On Hours");
    public string StorageSourceLabel => T("数据来源", "Data Source");
    public string StorageLegendText => T(
        "参考标准：正常温度 < 50°C（≥ 60°C 偏高）；05 / C5 / C6 / 0E 坏道与介质错误应为 0；C7 CRC 错误 > 0 多为线材或接口接触不良；通电时间与读写量为累计参考。",
        "Reference: Normal temp < 50°C (≥ 60°C high); 05 / C5 / C6 / 0E media & bad-sector errors should be 0; C7 CRC > 0 suggests cable/port issue.");
    public string StorageDotNormalLabel => T("正常", "Normal");
    public string StorageDotCautionLabel => T("注意/未知", "Caution/Unknown");
    public string StorageDotWarningLabel => T("告警", "Warning");
    public string ColSmartAttrName => T("属性名称 (Attribute)", "Attribute Name");
    public string ColSmartCurrent => T("当前", "Cur");
    public string ColSmartWorst => T("最差", "Worst");
    public string ColSmartThreshold => T("阈值", "Thresh");
    public string ColSmartRaw => T("原始值 (Raw)", "Raw Value");
    public string ColSmartReference => T("参考值 (Reference)", "Reference");
    public string StorageTileLettersPrefix => T("盘符: ", "Letters: ");
    public string StorageTilePohPrefix => T("通电时间: ", "Power-On: ");

    // Global Context Menus & Actions
    public string CopyCellMenu => T("复制单元格", "Copy Cell");
    public string CopyFullRowMenu => T("复制整行", "Copy Row");
    public string OverviewRowDoubleClickTip => T("双击任意摘要行可跳转到对应详情页面", "Double-click any summary row to jump to its detail page");
    public string CopyAllBtn => T("复制全部", "Copy All");
    public string CopySha256Btn => T("复制 SHA-256", "Copy SHA-256");
    public string CopyReportFullBtn => T("复制全文", "Copy Full Text");
    public string RetryIssuesOnlyBtn => T("仅重跑异常/受限项", "Re-run Issues Only");
    public string RestartAsAdminBtn => T("以管理员身份重启 (UAC)", "Restart as Administrator (UAC)");
    public string SettingsUnsavedBadge => T("● 有未保存的设置更改（请点击「保存便携设置」）", "● Unsaved changes (click Save Settings to persist)");
    public string HistoryCompareNeedTwoMsg => T(
        "已选中 1 份报告。请按住 Ctrl/Shift 再选 1 份报告进行对比，或取消选中后点击对比（将自动对比最新两份）。",
        "1 report selected. Ctrl/Shift-select a second report to compare, or clear selection to compare the 2 newest.");
    public string ReportChapterSearchPlaceholder => T("在当前章节中查找 (Ctrl+F)...", "Find in current chapter (Ctrl+F)...");
    public string ReportFindNextBtn => T("查找下一处", "Find Next");
    public string ExpandAllBtn => T("全部展开", "Expand All");
    public string CollapseAllBtn => T("全部折叠", "Collapse All");
    public string BackToTileBtn => T("← 返回平铺总览", "← Tile Overview");

    // Memory Summary
    public string MemorySummaryPrefix => T("内存概览：", "Memory Summary: ");

    // Runtimes Columns & Filters
    public string ColRtCategory => T("分类", "Category");
    public string ColRtName => T("名称", "Name");
    public string ColRtVersion => T("版本", "Version");
    public string ColRtArch => T("架构", "Arch");
    public string ColRtDate => T("日期 (安装/参考)", "Date (Install / Ref)");
    public string ColRtDateSource => T("日期来源", "Date Source");
    public string ColRtLocation => T("安装位置", "Install Location");
    public string ColRtSource => T("数据来源", "Data Source");
    public string RuntimesCatAll => T("全部分类", "All Categories");

    // Network Full Localization
    public string NetShowVirtualChk => T("显示虚拟/筛选器接口", "Show virtual / filter interfaces");
    public string NetWinSettingsBtn => T("Windows 网络设置", "Windows Network Settings");
    public string NetNcpaBtn => T("适配器选项 (ncpa.cpl)", "Adapter Options (ncpa.cpl)");
    public string NetConnectedAdaptersHeader => T("已连接的网络适配器", "Connected Network Adapters");
    public string NetDescLabel => T("描述：", "Description:");
    public string NetVendorDriverLabel => T("制造商 / 驱动：", "Vendor / Driver:");
    public string NetSsidBssidLabel => T("SSID / BSSID：", "SSID / BSSID:");
    public string NetProtocolTypeLabel => T("协议 / 类型：", "Protocol / Type:");
    public string NetSecurityLabel => T("安全类型：", "Security:");
    public string NetBandSignalLabel => T("波段(通道) / 信号：", "Band (Ch) / Signal:");
    public string NetLinkSpeedLabel => T("链接速度：", "Link Speed:");
    public string NetMacTrafficLabel => T("MAC / 数据流量：", "MAC / Traffic:");
    public string NetDhcpLabel => T("IP 分配：", "IP Assignment:");
    public string NetProfileMtuLabel => T("网络配置 / MTU：", "Profile / MTU:");
    public string NetIpv4Label => T("IPv4 地址：", "IPv4 Address:");
    public string NetIpv4GwLabel => T("IPv4 默认网关：", "IPv4 Gateway:");
    public string NetIpv4DnsLabel => T("IPv4 DNS 服务器：", "IPv4 DNS:");
    public string NetIpv6Label => T("IPv6 地址：", "IPv6 Address:");
    public string NetLinkLocalV6Label => T("本地链接 IPv6：", "Link-Local IPv6:");
    public string NetIpv6GwDnsLabel => T("IPv6 网关 / DNS：", "IPv6 GW / DNS:");
    public string NetPortsSearchPlaceholder => T("搜索端口、IP、进程名...", "Search port, IP, or process...");
    public string NetCopyPidMenu => T("复制 PID", "Copy PID");
    public string NetCopyEndpointMenu => T("复制本地/远程地址", "Copy Local / Remote");
    public string NetCopyProcessPathMenu => T("复制进程路径", "Copy Process Path");
    public string ColBindEnabled => T("已启用", "Enabled");
    public string ColBindItem => T("项目", "Item");
    public string ColBindComponentId => T("组件 ID", "Component ID");
    public string ColAdvName => T("属性名称", "Property");
    public string ColAdvValue => T("当前值", "Value");
    public string NetProxyVpnRoutesTab => T("代理 / VPN / 路由表", "Proxy / VPN / Routes");
    public string ColRouteDest => T("目标网络 (Destination/Mask)", "Destination / Mask");
    public string ColRouteNextHop => T("下一跳 (NextHop)", "Next Hop");
    public string ColRouteIfIdx => T("接口索引", "If Index");
    public string ColRouteMetric => T("跃点数 (Metric)", "Metric");
    public string NetSignalPrefix => T("信号 ", "Signal ");

    // Displays & EDID Full Localization
    public string DispModelLabel => T("显示器型号：", "Monitor Model:");
    public string DispGpuLabel => T("已连接到 GPU：", "Connected GPU:");
    public string DispDesktopModeLabel => T("桌面模式：", "Desktop Mode:");
    public string DispActiveModeLabel => T("活动信号模式：", "Active Signal Mode:");
    public string DispRefreshLabel => T("刷新率 / 方向：", "Refresh / Orientation:");
    public string DispSupportedModesLabel => T("支持分辨率：", "Supported Modes:");
    public string DispInterfaceLabel => T("连接接口：", "Output Interface:");
    public string DispColorDepthLabel => T("位深度 / 色彩：", "Color Depth:");
    public string DispPhysicalSizeLabel => T("物理尺寸：", "Physical Size:");
    public string DispPixelClockLabel => T("像素时钟 / 扫描：", "Pixel Clock / Scan:");
    public string DispEdidIdLabel => T("EDID 识别信息：", "EDID Identity:");
    public string DispHdrLabel => T("HDR 色彩空间：", "HDR / Color Space:");
    public string DispEdidTimingHeader => T("EDID 详细时序信息（水平 / 垂直像素与同步参数）", "EDID Detailed Timing (Horizontal / Vertical Sync)");
    public string DispEdidEmptyNotice => T(
        "当前显示器未返回 EDID 详细时序数据（常见于部分笔记本内置屏、虚拟机显示驱动或远程桌面）。",
        "No EDID detailed timing data reported for this display (common on some laptops, VMs, or remote sessions).");
    public string ColEdidAxis => T("时序信息", "Axis");
    public string ColEdidTotal => T("总计 (Total)", "Total");
    public string ColEdidActive => T("有效显示 (Active)", "Active");
    public string ColEdidFrontPorch => T("前沿 (Front Porch)", "Front Porch");
    public string ColEdidSyncWidth => T("同步宽度 (Sync Width)", "Sync Width");
    public string ColEdidPolarity => T("极性 (Polarity)", "Polarity");

    // Events Full Localization
    public string EventViewDetailBtn => T("查看选中事件详情...", "View Event Details...");
    public string EventSearchPlaceholder => T("搜索事件来源、ID、级别或摘要...", "Search provider, ID, level, or message...");
    public string ColEventLevel => T("级别", "Level");
    public string ColEventTimeUtc => T("时间 (UTC)", "Time (UTC)");
    public string ColEventProvider => T("事件来源", "Provider");
    public string ColEventId => T("事件 ID", "Event ID");
    public string ColEventSummary => T("摘要（双击展开全文）", "Summary (double-click for full text)");

    // System Health Search & Filter
    public string HealthSearchPlaceholder => T("搜索名称、类别、状态或路径...", "Search name, category, status, or path...");
    public string HealthIssuesOnlyChk => T("仅看异常/提醒", "Issues only");

    // Audio Remaining Labels
    public string AudioSelFormFactorLabel => T("设备形态：", "Form Factor:");
    public string AudioStateActive => T("已启用 (Active)", "Active");
    public string AudioStateDisabled => T("已禁用 (Disabled)", "Disabled");
    public string AudioStateDisconnected => T("已断开 (Disconnected)", "Disconnected");
    public string AudioStateUnknown => T("未知 (Unknown)", "Unknown");
    public string AudioCatSpeakers => T("扬声器", "Speakers");
    public string AudioCatHeadphones => T("耳机", "Headphones");
    public string AudioCatDisplay => T("显示器音频", "Display Audio");
    public string AudioCatUsb => T("USB 音频", "USB Audio");
    public string AudioCatBluetooth => T("蓝牙音频", "Bluetooth Audio");
    public string AudioCatMic => T("麦克风", "Microphone");
    public string AudioCatLineIn => T("线路输入", "Line In");
}
