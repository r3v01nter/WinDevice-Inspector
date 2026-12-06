using System.ComponentModel;

namespace WinDeviceInspector.App.Localization;

/// <summary>
/// Centralized single-language UI text provider (Simplified Chinese / English),
/// toggled instantaneously via a single top-bar pill button or Settings selector.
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

    // Window & Top Bar
    public string WindowTitle => T("WinDevice-Inspector · 离线便携只读设备诊断", "WinDevice-Inspector · Offline Portable Device Diagnostic");
    public string BrandSubtitle => T("离线只读设备诊断 · v1.0", "Offline Read-Only · v1.0");
    public string TopFullScanBtn => T("全面扫描", "Full Scan");
    public string TopOpenReportsBtn => T("报告目录", "Reports Folder");
    public string LangSwitchBtnText => _isEnglish ? "⇄ 中文" : "⇄ EN";
    public string LangSwitchBtnTooltip => _isEnglish
        ? "当前界面语言：English（点击切换为简体中文）"
        : "当前界面语言：简体中文（点击切换为 English）";
    public string SidebarFooterNote => T("只读采集 · 零系统修改 · 离线便携", "Read-Only · No System Edits · Portable");
    public string BottomFooterNote => T(
        "离线便携优先 · UTF-8 BOM + CRLF · 固定 15 章双语 TXT · 原始证据永不覆盖",
        "Offline Portable First · UTF-8 BOM + CRLF · Fixed 15 Chapters TXT · Raw Evidence Never Overwritten");

    // Left Navigation Pills
    public string NavOverview => T("设备总览", "Overview");
    public string NavDiagnostics => T("诊断中心", "Diagnostics");
    public string NavDevices => T("设备清单", "Devices");
    public string NavReports => T("报告中心", "Reports");
    public string NavHistory => T("历史记录", "History");
    public string NavSettings => T("设置中心", "Settings");
    public string NavAbout => T("关于软件", "About");

    // Page 0: Device Overview
    public string OverviewTitle => T("设备总览", "Device Overview");
    public string HeroGreeting => T("你好，准备开始设备诊断", "Hello, Ready to Inspect Your PC");
    public string HeroSubtitle => T(
        "本工具严格保持只读、离线与便携，绝不在启动时自动扫描，也不会用虚构硬件信息填充界面。",
        "Strictly read-only, offline, and portable — never scans silently on startup and never shows fabricated hardware data.");
    public string EmptyStateTitle => T("尚未执行设备扫描", "No Device Scan Run Yet");
    public string EmptyStateBody => T(
        "一次全面只读体检将覆盖固定 15 章硬件、驱动、存储、网络、电源与安全状态，并生成 UTF-8 BOM + CRLF 中英双语原始报告。",
        "A full read-only inspection covers all 15 fixed chapters across hardware, drivers, storage, network, power, and security, saved as UTF-8 BOM + CRLF TXT.");
    public string StartFullScanBtn => T("立即开始全面扫描", "Start Full Scan");
    public string GoTargetedBtn => T("自选专项模块", "Targeted Modules");
    public string ChipFullTitle => T("全面只读体检（15 章）", "Full Read-Only Scan (15 Ch)");
    public string ChipFullDesc => T("完整采集 CPU、GPU、内存、磁盘、电源与安全状态", "Collect CPU, GPU, RAM, storage, power, and security state");
    public string ChipTargetedTitle => T("专项模块快速排查", "Targeted Quick Check");
    public string ChipTargetedDesc => T("按需勾选网络、存储、电源或事件日志单独扫描", "Select network, storage, power, or event logs individually");
    public string ChipHistoryTitle => T("浏览本地历史报告", "Browse Scan History");
    public string ChipHistoryDesc => T("纯只读打开既有 TXT 报告，不触发任何新扫描", "Open saved TXT reports read-only without triggering new scans");
    public string ChipSettingsTitle => T("自定义脱敏与蓝白/暗色主题", "Privacy & Theme Settings");
    public string ChipSettingsDesc => T("灵活控制 6 项脱敏开关与本地便携配置保存", "Configure 6 redaction toggles and portable settings");
    public string StatSuccessLabel => T("成功模块", "Success");
    public string StatPartialLabel => T("部分采集", "Partial");
    public string StatIssueLabel => T("受限或异常", "Issues");
    public string StatNotRunLabel => T("未执行 / 未找到", "NotRun / NotFound");
    public string CardHostOs => T("主机与操作系统", "Host & Operating System");
    public string CardCpu => T("处理器", "Processor (CPU)");
    public string CardGpu => T("图形处理器", "Graphics (GPU)");
    public string CardMemory => T("内存", "Memory");
    public string CardMotherboard => T("主板与固件", "Motherboard & BIOS");
    public string CardStorage => T("存储设备", "Storage");
    public string CardCrossSummaryTitle => T("跨模块实时摘要（芯片组 · 蓝牙 · 电源 · 安全）", "Cross-Module Summary (Chipset · Bluetooth · Power · Security)");

    // Page 1: Diagnostics Center
    public string DiagnosticsTitle => T("诊断中心", "Diagnostics Center");
    public string DiagFullScanBtn => T("全面扫描", "Full Scan");
    public string DiagTargetedScanBtn => T("专项扫描", "Targeted Scan");
    public string DiagCancelBtn => T("取消扫描", "Cancel");
    public string DiagSelectAllBtn => T("全选", "Select All");
    public string DiagClearAllBtn => T("清空", "Clear All");
    public string DiagExportShareBtn => T("导出分享副本", "Export Shareable");
    public string ModuleScopeTitle => T("专项模块范围（固定 15 章）", "Targeted Scope (Fixed 15 Chapters)");
    public string ModuleStatusTableTitle => T("最近扫描模块状态明细（八态模型）", "Module Execution Status (8-State Model)");
    public string ColChapter => T("章节", "Ch");
    public string ColModuleName => T("模块名称", "Module");
    public string ColStatus => T("状态 (8态)", "Status");
    public string ColDuration => T("耗时", "Duration");
    public string ColErrors => T("错误数", "Errors");
    public string ColSource => T("数据来源", "Data Source");

    // Page 2: Device Inventory
    public string DevicesTitle => T("设备清单", "PnP Device Inventory");
    public string DevicesSearchTooltip => T("按设备名称、类别、制造商或驱动搜索", "Search by device name, category, manufacturer, or driver");
    public string ColDevName => T("设备名称", "Device Name");
    public string ColDevCategory => T("类别", "Category");
    public string ColDevStatus => T("状态", "Status");
    public string ColDevManufacturer => T("制造商", "Manufacturer");
    public string ColDevDriver => T("驱动信息", "Driver");
    public string ColDevErrorCode => T("错误码", "Problem");
    public string ColDevSource => T("来源", "Source");

    // Page 3: Report Center
    public string ReportsTitle => T("报告中心", "Report Center");
    public string RawReportCardTitle => T("原始诊断报告（唯一事实源 · 绝不被脱敏覆盖）", "Raw Diagnostic Report (Source of Truth · Never Overwritten)");
    public string OpenRawBtn => T("打开原始报告", "Open Raw TXT");
    public string OpenReportsFolderBtn => T("打开报告目录", "Open Folder");
    public string ShareableCardTitle => T("独立脱敏分享副本", "Independent Shareable Redacted Copy");
    public string ExportShareableBtn => T("生成脱敏分享副本", "Export Shareable Copy");
    public string OpenShareableBtn => T("打开分享副本", "Open Shareable");
    public string AdjustRedactionBtn => T("调整脱敏策略", "Redaction Settings");

    // Page 4: History
    public string HistoryTitle => T("历史记录", "Local Scan History");
    public string HistoryRefreshBtn => T("刷新 / 重建索引", "Refresh / Rebuild");
    public string HistoryOpenBtn => T("打开 TXT", "Open TXT");
    public string HistoryDeleteBtn => T("删除记录", "Delete");
    public string ColHistFileName => T("文件名", "File Name");
    public string ColHistMode => T("模式", "Mode");
    public string ColHistPrivilege => T("权限", "Privilege");
    public string ColHistShareable => T("分享副本", "Shareable");
    public string ColHistBytes => T("字节数", "Size (B)");
    public string ColHistCreatedUtc => T("时间 (UTC)", "Time (UTC)");

    // Page 5: Settings
    public string SettingsTitle => T("设置中心", "Settings");
    public string SettingsAppearanceTitle => T("界面与报告设置", "Appearance & Language");
    public string SettingsUiLangLabel => T("界面语言", "UI Language");
    public string SettingsThemeLabel => T("主题风格", "Theme");
    public string SettingsReportLangLabel => T("报告输出语言", "Report Language");
    public string SettingsRedactionTitle => T("脱敏分享副本策略", "Shareable Copy Redaction Policy");
    public string ChkRedactHostname => T("脱敏计算机名", "Redact Hostname");
    public string ChkRedactPaths => T("脱敏本地与 UNC 路径 / 用户名", "Redact Local & UNC Paths / Username");
    public string ChkRedactSerials => T("脱敏硬件序列号", "Redact Hardware Serial Numbers");
    public string ChkRedactMac => T("脱敏 MAC 地址", "Redact MAC Addresses");
    public string ChkRedactIpv4 => T("脱敏 IPv4 地址", "Redact IPv4 Addresses");
    public string ChkRedactPnp => T("脱敏 PnP 唯一实例后缀", "Redact PnP Unique Instance Suffixes");
    public string ChkIpv6Locked => T(
        "自动脱敏 IPv6 地址（安全门禁锁定关闭 — 见 TASK-0003-AUDIT-R7）",
        "IPv6 Auto-Redaction (DISABLED — Pending TASK-0003-AUDIT-R7)");
    public string SaveSettingsBtn => T("保存便携设置", "Save Settings");
    public string SettingsPathsTitle => T("便携路径与配置位置", "Portable Paths & Config");
    public string LabelPortableRoot => T("便携根目录：", "Portable Root:");
    public string LabelReportsDir => T("报告输出目录：", "Reports Directory:");
    public string LabelSettingsFile => T("便携配置文件：", "Settings File:");

    // Page 6: About
    public string AboutTitle => T("关于软件", "About WinDevice-Inspector");
    public string AboutPrinciplesHeading => T("核心产品原则：", "Core Product Principles:");
    public string AboutPrinciple1 => T(
        "• 绝对只读：绝不修改系统设置、注册表、驱动或电源计划，绝不自动修复系统。",
        "• Strictly Read-Only: Never modifies system settings, Registry, drivers, or power plans, and performs no auto-repairs.");
    public string AboutPrinciple2 => T(
        "• 离线便携优先：支持 U 盘直接运行，零外部依赖，绝不联网上传任何设备数据。",
        "• Offline Portable First: Runs directly from any folder or USB drive with zero external runtime or telemetry.");
    public string AboutPrinciple3 => T(
        "• 八态诚实汇报：严格区分 Success / Partial / PermissionDenied / Unsupported / Unavailable / Failed / NotFound / NotRun，绝不伪造数据。",
        "• Honest 8-State Model: Distinguishes Success, Partial, PermissionDenied, Unsupported, Unavailable, Failed, NotFound, and NotRun without guessing.");
    public string AboutPrinciple4 => T(
        "• 隐私隔离保护：原始 TXT 报告永不被覆盖；分享副本独立生成，IPv6 自动脱敏严格遵守 TASK-0003-AUDIT-R7 安全门禁。",
        "• Privacy Isolation: Raw TXT reports remain unmodified; shareable copies are saved separately and IPv6 auto-redaction remains hard-disabled.");
}
