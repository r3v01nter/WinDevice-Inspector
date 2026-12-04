using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.App.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IScanEngine _engine;
    private readonly ITxtReportGenerator _reportGenerator;
    private readonly IPortableReportStore _reportStore;
    private readonly PortablePathInfo _paths;
    private readonly ExecutionPrivilegeLevel _privilege;
    private CancellationTokenSource? _cts;
    private ReportLanguage _language;
    private string _statusText;
    private bool _isScanning;

    public MainViewModel(
        IScanEngine engine,
        ITxtReportGenerator reportGenerator,
        IPortableReportStore reportStore,
        PortablePathInfo paths,
        ExecutionPrivilegeLevel privilege,
        ElevationAttemptResult elevationResult)
    {
        _engine = engine;
        _reportGenerator = reportGenerator;
        _reportStore = reportStore;
        _paths = paths;
        _privilege = privilege;
        _language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
            ? ReportLanguage.ZhCn
            : ReportLanguage.EnUs;

        ElevationBanner = elevationResult.Status switch
        {
            ElevationStatus.AlreadyElevated => $"Administrator | Portable Root: {paths.PortableRoot}",
            ElevationStatus.UserDeclinedUac => $"StandardUser (UAC Declined / 普通权限降级模式) | Reports: {paths.ReportsDirectory}",
            ElevationStatus.LaunchFailed or ElevationStatus.ProcessPathUnavailable =>
                $"StandardUser (Elevation Launch Failed: {elevationResult.ErrorMessage}) | Reports: {paths.ReportsDirectory}",
            _ => $"{privilege} | Reports: {paths.ReportsDirectory}"
        };
        _statusText = _language == ReportLanguage.ZhCn
            ? "就绪（启动未执行任何扫描）。请选择全面扫描或专项扫描。"
            : "Ready (no scan executed on startup). Select Full Scan or Targeted Scan.";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<ModuleExecutionResult> ModuleResults { get; } = new();
    public string ElevationBanner { get; }

    public ReportLanguage SelectedLanguage
    {
        get => _language;
        set
        {
            if (_language == value) return;
            _language = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FullScanButtonText));
            OnPropertyChanged(nameof(TargetedScanButtonText));
            OnPropertyChanged(nameof(CancelButtonText));
        }
    }

    public string FullScanButtonText => _language == ReportLanguage.ZhCn ? "全面扫描 (Full Scan)" : "Full Scan (全面扫描)";
    public string TargetedScanButtonText => _language == ReportLanguage.ZhCn ? "专项基础扫描 (Targeted)" : "Targeted Basic Scan (专项)";
    public string CancelButtonText => _language == ReportLanguage.ZhCn ? "取消扫描 (Cancel)" : "Cancel Scan (取消)";

    public string StatusText
    {
        get => _statusText;
        private set { _statusText = value; OnPropertyChanged(); }
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set { _isScanning = value; OnPropertyChanged(); }
    }

    public async Task RunScanAsync(ScanMode mode, Func<string, string, Task<string?>> fallbackSavePrompt)
    {
        if (IsScanning) return;
        IsScanning = true;
        _cts = new CancellationTokenSource();
        var progress = new Progress<ScanProgressUpdate>(u =>
            StatusText = $"[{u.CompletedCount}/{u.TotalCount}] {u.DisplayName} ({u.StatusText})");

        try
        {
            IReadOnlySet<string>? selected = mode == ScanMode.Targeted
                ? new HashSet<string> { "basic_system_hardware" }
                : null;

            var outcome = await _engine.ExecuteAsync(
                mode, selected, _privilege, _paths.PortableRoot, "0.1.1-stageD-r1", progress, _cts.Token);

            if (outcome.CancelledByUser || outcome.Snapshot is null)
            {
                StatusText = _language == ReportLanguage.ZhCn ? "已取消扫描。" : "Scan cancelled by user.";
                return;
            }

            ModuleResults.Clear();
            foreach (var r in outcome.Snapshot.ModuleResults.OrderBy(x => x.ChapterNumber))
                ModuleResults.Add(r);

            var fileName = _reportGenerator.BuildFileName(outcome.Snapshot, _language);
            var bytes = _reportGenerator.GenerateUtf8BomCrlfBytes(outcome.Snapshot, _language);
            var save = await _reportStore.SaveReportAsync(_paths, fileName, bytes, fallbackSavePrompt, CancellationToken.None);

            if (save.Succeeded)
            {
                var renameNote = save.RenamedDueToCollision
                    ? (_language == ReportLanguage.ZhCn ? "（检测到同名文件，已自动采用新文件名避免覆盖）" : " (renamed to avoid overwriting existing report)")
                    : string.Empty;
                StatusText = _language == ReportLanguage.ZhCn
                    ? $"扫描完成，报告已保存至：{save.SavedFilePath}{renameNote}"
                    : $"Scan complete. Report saved to: {save.SavedFilePath}{renameNote}";
            }
            else
            {
                StatusText = _language == ReportLanguage.ZhCn
                    ? $"扫描完成但保存失败（未丢弃结果）：{save.FailureReason}"
                    : $"Scan complete but save failed (results preserved): {save.FailureReason}";
            }
        }
        catch (ScanOperationCanceledException ex) when (ex.UnderlyingWorkerStillRunning)
        {
            StatusText = _language == ReportLanguage.ZhCn
                ? $"已请求停止扫描，但底层查询 ({ex.ModuleId}) 尚未退出（已在后台隔离运行，未伪装为已中止）。"
                : $"Cancellation requested, but isolated background query ({ex.ModuleId}) is still running (not falsely marked as stopped).";
        }
        catch (OperationCanceledException)
        {
            StatusText = _language == ReportLanguage.ZhCn ? "扫描已中止。" : "Scan cancelled.";
        }
        finally
        {
            IsScanning = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    public void CancelScan() => _cts?.Cancel();

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
