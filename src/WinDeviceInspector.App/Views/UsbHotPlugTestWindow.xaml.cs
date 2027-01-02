using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.App.Views;

/// <summary>
/// T2 USB 插拔会话窗口（仅在窗口打开期间按需采样，绝不启动后台常驻监控）。
/// </summary>
public partial class UsbHotPlugTestWindow : Window
{
    private readonly IUsbHubClient _hubClient;
    private readonly string _softwareVersion;
    private readonly bool _isEnglish;
    private readonly DateTimeOffset _sessionStartUtc = DateTimeOffset.UtcNow;
    private ImmutableArray<UsbHubPortInfo> _baseline = ImmutableArray<UsbHubPortInfo>.Empty;
    private readonly ObservableCollection<RowView> _rows = new();
    private readonly List<UsbHotPlugResultItem> _results = new();

    private sealed record RowView(
        string PhysicalPortLabel,
        string Status,
        string PortIndex,
        string VidPid,
        string NegotiatedSpeedTier,
        string Note);

    public UsbHotPlugTestWindow(IUsbHubClient hubClient, string softwareVersion, bool isEnglish)
    {
        InitializeComponent();
        _hubClient = hubClient;
        _softwareVersion = softwareVersion;
        _isEnglish = isEnglish;
        ResultsGrid.ItemsSource = _rows;
        ApplyLocalization();
        CaptureBaseline();
    }

    private void ApplyLocalization()
    {
        Title = _isEnglish ? "USB Hot-Plug Test Session (Session-Only)" : "USB 插拔测试会话（仅会话内）";
        HeaderTitleText.Text = Title;
        HeaderNoteText.Text = _isEnglish
            ? "Session-only diff polling (zero background monitor). NotTested != Pass; NotEnumerated != HardwareFault."
            : "仅在当前窗口会话内对比基线（零后台常驻）。未测不冒充通过；未枚举不直接判定硬件损坏。";
        PortLabelCaption.Text = _isEnglish ? "Physical Label:" : "物理口标签：";
        PortLabelBox.Text = _isEnglish ? "Rear USB-A #1" : "后置 USB-A #1";
        CaptureBaselineBtn.Content = _isEnglish ? "Recapture Baseline" : "重采基线";
        SampleNowBtn.Content = _isEnglish ? "Plugged — Sample Diff" : "已插入并采样对比";
        ExportSessionBtn.Content = _isEnglish ? "Export Session TXT" : "导出会话记录";
        CloseBtn.Content = _isEnglish ? "Close" : "关闭";

        ColLabel.Header = _isEnglish ? "Label" : "物理口标签";
        ColStatus.Header = _isEnglish ? "Status" : "状态";
        ColPort.Header = _isEnglish ? "Port" : "端口";
        ColVidPid.Header = "VID:PID";
        ColSpeed.Header = _isEnglish ? "Negotiated Tier" : "协商档位";
        ColNote.Header = _isEnglish ? "Note" : "说明";
    }

    private void CaptureBaseline()
    {
        var outcome = _hubClient.EnumerateHubPorts(CancellationToken.None);
        _baseline = outcome.Ports;
        StatusText.Text = _isEnglish
            ? $"Baseline captured: {_baseline.Length} logical ports ({outcome.Warnings.Length} warnings)."
            : $"已采集基线：{_baseline.Length} 个逻辑端口（告警 {outcome.Warnings.Length} 条）。";
    }

    private void OnCaptureBaselineClick(object sender, RoutedEventArgs e) => CaptureBaseline();

    private void OnSampleNowClick(object sender, RoutedEventArgs e)
    {
        var outcome = _hubClient.EnumerateHubPorts(CancellationToken.None);
        var item = UsbHotPlugDiffEngine.CompareAgainstBaseline(PortLabelBox.Text, _baseline, outcome.Ports);
        _results.Add(item);
        _rows.Add(new RowView(
            item.PhysicalPortLabel,
            item.Status.ToString(),
            item.PortIndex?.ToString() ?? "-",
            item.VendorId is not null || item.ProductId is not null ? $"{item.VendorId ?? "?"}:{item.ProductId ?? "?"}" : "-",
            item.NegotiatedSpeedTier ?? "-",
            item.Note));
        StatusText.Text = _isEnglish
            ? $"Recorded '{item.PhysicalPortLabel}': {item.Status}."
            : $"已记录「{item.PhysicalPortLabel}」：{item.Status}。";
    }

    private void OnExportSessionClick(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Text report (*.txt)|*.txt",
            FileName = $"WDI_USB_HotPlug_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
        };
        if (dlg.ShowDialog(this) != true) return;

        var session = new UsbHotPlugTestSession(_baseline, _results.ToImmutableArray(), _sessionStartUtc);
        var text = UsbHotPlugDiffEngine.ExportSessionReport(session, _softwareVersion);
        File.WriteAllText(dlg.FileName, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        StatusText.Text = _isEnglish ? $"Exported: {dlg.FileName}" : $"已导出：{dlg.FileName}";
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
