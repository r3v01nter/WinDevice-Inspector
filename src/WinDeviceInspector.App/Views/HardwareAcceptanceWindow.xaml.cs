using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Security;

namespace WinDeviceInspector.App.Views;

/// <summary>
/// T9 硬件验收清单窗口（消费当前扫描快照与会话内 USB 插拔记录，未测项绝不冒充通过）。
/// </summary>
public partial class HardwareAcceptanceWindow : Window
{
    private readonly DiagnosticScanSnapshot? _snapshot;
    private readonly IUsbHubClient _hubClient;
    private readonly string _softwareVersion;
    private readonly bool _isEnglish;
    private readonly ObservableCollection<RowView> _rows = new();
    private HardwareAcceptanceSheet? _currentSheet;

    public UsbHotPlugTestSession? HotPlugSession { get; private set; }

    private sealed record RowView(string Verdict, string Kind, string Label, string EvidenceSummary);

    public HardwareAcceptanceWindow(
        DiagnosticScanSnapshot? snapshot,
        UsbHotPlugTestSession? hotPlugSession,
        IUsbHubClient hubClient,
        string softwareVersion,
        bool isEnglish)
    {
        InitializeComponent();
        _snapshot = snapshot;
        HotPlugSession = hotPlugSession;
        _hubClient = hubClient;
        _softwareVersion = softwareVersion;
        _isEnglish = isEnglish;
        ItemsGrid.ItemsSource = _rows;
        ApplyLocalization();
        RefreshSheet();
    }

    private void ApplyLocalization()
    {
        Title = _isEnglish ? "Hardware Acceptance Checklist (T9)" : "硬件验收清单（T9）";
        HeaderTitleText.Text = Title;
        ManualHeaderText.Text = _isEnglish
            ? "Manual Visual Inspection Items (default NotTested; click to cycle):"
            : "人工目检项（默认 NotTested 未测，点击切换状态）：";
        ManualLegendText.Text = _isEnglish
            ? "States: Indeterminate = NotTested  |  Checked = Pass  |  Unchecked = Fail. NotTested never counts as Pass."
            : "状态说明：实心方块 = 未测 (NotTested)  |  勾选 = 通过 (Pass)  |  留空 = 不通过 (Fail)。未测项绝不计入通过。";
        RunHotPlugBtn.Content = _isEnglish ? "Run USB Hot-Plug (T2)..." : "运行 USB 插拔会话 (T2)...";
        ExportSheetBtn.Content = _isEnglish ? "Export 1-Page Sealed TXT" : "导出封签一页纸 TXT";
        CloseBtn.Content = _isEnglish ? "Close" : "关闭";

        ColVerdict.Header = _isEnglish ? "Verdict" : "结论";
        ColKind.Header = _isEnglish ? "Kind" : "类型";
        ColLabel.Header = _isEnglish ? "Check Item" : "验收项";
        ColEvidence.Header = _isEnglish ? "Evidence Summary" : "证据摘要";
        UpdateManualLabels();
    }

    private static AcceptanceVerdict ToVerdict(bool? state) => state switch
    {
        true => AcceptanceVerdict.Pass,
        false => AcceptanceVerdict.Fail,
        null => AcceptanceVerdict.NotTested
    };

    private void UpdateManualLabels()
    {
        ChkCpuPins.Content = _isEnglish
            ? $"CPU Socket Pins [{ToVerdict(ChkCpuPins.IsChecked)}]"
            : $"CPU 针脚/触点目检 [{ToVerdict(ChkCpuPins.IsChecked)}]";
        ChkPcbVisual.Content = _isEnglish
            ? $"PCB Burn / Corrosion [{ToVerdict(ChkPcbVisual.IsChecked)}]"
            : $"PCB 烧灼/进水/掉件 [{ToVerdict(ChkPcbVisual.IsChecked)}]";
        ChkPortWobble.Content = _isEnglish
            ? $"Port Wobble / Noise [{ToVerdict(ChkPortWobble.IsChecked)}]"
            : $"物理接口松动/异响 [{ToVerdict(ChkPortWobble.IsChecked)}]";
    }

    private void RefreshSheet()
    {
        _rows.Clear();
        UpdateManualLabels();

        if (_snapshot is null)
        {
            _currentSheet = null;
            ExportSheetBtn.IsEnabled = false;
            SummaryText.Text = _isEnglish
                ? "No scan snapshot loaded. Run a Full/Fast/Deep scan first to populate automated checks."
                : "当前尚未加载扫描快照，请先执行一次全面/快速/深度扫描后再打开硬件验收清单。";
            return;
        }

        var overrides = new Dictionary<string, AcceptanceVerdict>(StringComparer.Ordinal)
        {
            ["CpuSocketPins"] = ToVerdict(ChkCpuPins.IsChecked),
            ["PcbBurnOrCorrosion"] = ToVerdict(ChkPcbVisual.IsChecked),
            ["PhysicalPortWobble"] = ToVerdict(ChkPortWobble.IsChecked)
        };
        _currentSheet = HardwareAcceptanceChecklist.Evaluate(_snapshot, HotPlugSession, overrides);
        ExportSheetBtn.IsEnabled = true;

        SummaryText.Text = _isEnglish
            ? $"Pass={_currentSheet.PassedCount}  |  Fail={_currentSheet.FailedCount}  |  NotTested={_currentSheet.NotTestedCount}  |  N/A={_currentSheet.NotApplicableCount}  |  Fingerprint={_currentSheet.MachineFingerprint}"
            : $"通过={_currentSheet.PassedCount}  |  失败={_currentSheet.FailedCount}  |  未测={_currentSheet.NotTestedCount}  |  不适用={_currentSheet.NotApplicableCount}  |  机器指纹={_currentSheet.MachineFingerprint}";

        foreach (var item in _currentSheet.Items)
        {
            _rows.Add(new RowView(
                item.Verdict.ToString(),
                item.IsManualInspection ? "MANUAL" : "AUTO",
                _isEnglish ? item.LabelEn : item.LabelZh,
                item.EvidenceSummary));
        }
    }

    private void OnManualCheckChanged(object sender, RoutedEventArgs e) => RefreshSheet();

    private void OnRunHotPlugClick(object sender, RoutedEventArgs e)
    {
        var dlg = new UsbHotPlugTestWindow(_hubClient, _softwareVersion, _isEnglish) { Owner = this };
        dlg.ShowDialog();
        if (dlg.LastSession is not null)
        {
            HotPlugSession = dlg.LastSession;
            RefreshSheet();
            StatusText.Text = _isEnglish
                ? $"Updated with {HotPlugSession.Results.Length} hot-plug sample(s)."
                : $"已同步 {HotPlugSession.Results.Length} 条 USB 插拔采样结果。";
        }
    }

    private void OnExportSheetClick(object sender, RoutedEventArgs e)
    {
        if (_currentSheet is null) return;
        var dlg = new SaveFileDialog
        {
            Filter = "Text report (*.txt)|*.txt",
            FileName = $"WDI_AcceptanceSheet_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
        };
        if (dlg.ShowDialog(this) != true) return;

        string? exeSha = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath) && File.Exists(Environment.ProcessPath))
                exeSha = ReportEvidenceEnvelope.ComputeSha256Hex(File.ReadAllBytes(Environment.ProcessPath));
        }
        catch { exeSha = null; }

        var content = HardwareAcceptanceChecklist.ExportOnePageChecklist(_currentSheet, exeSha);
        File.WriteAllText(dlg.FileName, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        StatusText.Text = _isEnglish ? $"Exported: {dlg.FileName}" : $"已导出：{dlg.FileName}";
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
