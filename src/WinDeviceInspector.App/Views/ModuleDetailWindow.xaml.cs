using System.Collections;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using WinDeviceInspector.App.ViewModels;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.App.Views;

public partial class ModuleDetailWindow : Window
{
    private readonly string _copyPayload;

    public ModuleDetailWindow(ModuleStatusRow row, DiagnosticScanSnapshot? snapshot, bool isEnglish)
    {
        InitializeComponent();

        Title = $"{row.ChapterLabel} · {row.ModuleName}";
        SummaryGroup.Header = isEnglish ? "Execution Summary & Errors" : "执行摘要与错误详情";
        DetailsGroup.Header = isEnglish ? "Structured Hardware / Runtime / Event View (AIDA64 Inspector)" : "结构化硬件 / 运行库 / 事件明细视图";
        CopyBtn.Content = isEnglish ? "Copy Full Details" : "复制全部详情";
        CloseBtn.Content = isEnglish ? "Close" : "关闭";

        SummaryTextBox.Text = row.FullDetailsText;
        var items = BuildStructuredItems(row.ChapterLabel, snapshot, isEnglish);

        if (items is not null && items.Count > 0)
        {
            DetailsGrid.ItemsSource = items;
            ItemCountText.Text = isEnglish ? $"{items.Count} item(s)" : $"共 {items.Count} 条记录";
        }
        else
        {
            DetailsGroup.Visibility = Visibility.Collapsed;
            ItemCountText.Text = string.Empty;
        }

        var sb = new StringBuilder(row.FullDetailsText);
        if (items is not null && items.Count > 0)
        {
            sb.AppendLine().AppendLine("---");
            foreach (var it in items) sb.AppendLine(it?.ToString());
        }
        _copyPayload = sb.ToString();
    }

    private static IList? BuildStructuredItems(string chapterLabel, DiagnosticScanSnapshot? snap, bool isEn)
    {
        if (snap is null) return null;

        if (chapterLabel == "Ch01")
        {
            var basic = snap.ModuleResults.Select(r => r.ParsedData).OfType<BasicSystemSnapshotDto>().FirstOrDefault();
            return basic?.MemoryModules.Select(m => new
            {
                Slot = m.DeviceLocator ?? "-",
                Bank = m.BankLabel ?? "-",
                Manufacturer = m.Manufacturer ?? "-",
                PartNumber = m.PartNumber ?? "-",
                CapacityGB = m.CapacityBytes is ulong b ? $"{b / (1024.0 * 1024 * 1024):F1} GB" : "-",
                SpeedMHz = (m.ConfiguredClockSpeedMhz ?? m.SpeedMhz)?.ToString() ?? "-",
                Type = m.MemoryTypeLabel ?? "-"
            }).ToList();
        }

        if (chapterLabel == "Ch03")
        {
            var gpu = snap.ModuleResults.Select(r => r.ParsedData).OfType<GpuSnapshotDto>().FirstOrDefault();
            return gpu?.Adapters.Select(a => new
            {
                Name = a.Name ?? "-",
                Kind = a.IsVirtualAdapter ? (isEn ? "Virtual" : "虚拟") : (isEn ? "Physical" : "物理显卡"),
                VendorId = a.PciVendorId ?? "-",
                DeviceId = a.PciDeviceId ?? "-",
                DriverProvider = a.DriverProvider ?? "-",
                DriverVersion = a.DriverVersion ?? "-",
                DriverDate = a.DriverDateRaw ?? "-",
                InfName = a.InfName ?? "-"
            }).ToList();
        }

        if (chapterLabel == "Ch08")
        {
            var st = snap.ModuleResults.Select(r => r.ParsedData).OfType<StorageSnapshotDto>().FirstOrDefault();
            return st?.PhysicalDisks.Select(d => new
            {
                Disk = d.DiskNumber?.ToString() ?? "-",
                Model = d.Model ?? d.FriendlyName ?? "-",
                Bus = d.BusType ?? "-",
                Media = d.MediaType ?? "-",
                SizeGB = d.SizeBytes is ulong b ? $"{b / (1024.0 * 1024 * 1024):F1} GB" : "-",
                Health = d.Smart.DeviceReportedHealthStatus ?? d.DeviceReportedHealth ?? "-",
                TempC = d.Smart.TemperatureCelsiusDeviceReported?.ToString() ?? "-",
                WearPct = d.Smart.WearPercentDeviceReported?.ToString() ?? "-",
                PowerOnHours = d.Smart.PowerOnHours?.ToString() ?? "-"
            }).ToList();
        }

        if (chapterLabel == "Ch10")
        {
            var net = snap.ModuleResults.Select(r => r.ParsedData).OfType<NetworkSnapshotDto>().FirstOrDefault();
            return net?.Adapters.Select(a => new
            {
                Name = a.Name ?? "-",
                Status = a.OperationalStatus ?? "-",
                Type = a.InterfaceType ?? "-",
                Mac = a.MacAddress ?? "-",
                IPv4 = string.Join(", ", a.Ipv4Addresses),
                Gateway = string.Join(", ", a.Gateways),
                DNS = string.Join(", ", a.DnsServers)
            }).ToList();
        }

        if (chapterLabel == "Ch11")
        {
            var ws = snap.ModuleResults.Select(r => r.ParsedData).OfType<WindowsSystemSnapshotDto>().FirstOrDefault();
            return ws?.RuntimesAndEnvironments.Select(r => new
            {
                Category = r.Category,
                Name = r.Name,
                Version = r.Version ?? "-",
                Arch = r.Architecture ?? "-",
                InstallOrUpdateDate = r.InstallOrUpdateDate ?? "-",
                DateSource = r.DateSource ?? "-",
                InstallLocation = r.InstallLocation ?? "-",
                Source = r.DataSource
            }).ToList();
        }

        if (chapterLabel == "Ch14")
        {
            var ev = snap.ModuleResults.Select(r => r.ParsedData).OfType<TargetedEventsSnapshotDto>().FirstOrDefault();
            if (ev is null) return null;
            return ev.Topics.SelectMany(t => t.Events.Select(e => new
            {
                Topic = isEn ? t.TopicNameEn : t.TopicNameZh,
                TimeUtc = e.TimeCreatedUtc?.ToString("yyyy-MM-dd HH:mm:ss") ?? "-",
                Level = e.LevelName ?? "-",
                Provider = e.ProviderName ?? "-",
                EventId = e.EventId?.ToString() ?? "-",
                Message = e.MessageRaw ?? "-"
            })).ToList();
        }

        return null;
    }

    private void OnAutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (e.Column is DataGridTextColumn col)
        {
            col.ElementStyle = (Style)FindResource("DataGridTextCellLeftStyle");
            if (e.PropertyName is "Name" or "Message" or "Model" or "InstallLocation")
                col.Width = new DataGridLength(260);
        }
    }

    private void OnCopyAllClick(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(_copyPayload); } catch { }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
