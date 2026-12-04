using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.App.ViewModels;

public sealed class SelectableModuleItem : INotifyPropertyChanged
{
    private bool _isSelected = true;

    public required string ModuleId { get; init; }
    public required string DisplayNameZh { get; init; }
    public required string DisplayNameEn { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public string GetDisplayLabel(ReportLanguage lang) => lang == ReportLanguage.ZhCn ? DisplayNameZh : DisplayNameEn;

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IScanEngine _engine;
    private readonly ITxtReportGenerator _reportGenerator;
    private readonly IPortableReportStore _reportStore;
    private readonly PortablePathInfo _paths;
    private readonly ExecutionPrivilegeLevel _privilege;
    private readonly ElevationAttemptResult _elevationResult;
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
        ElevationAttemptResult elevationResult,
        IEnumerable<IDiagnosticCollectorModule> modules)
    {
        _engine = engine;
        _reportGenerator = reportGenerator;
        _reportStore = reportStore;
        _paths = paths;
        _privilege = privilege;
        _elevationResult = elevationResult;
        _language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
            ? ReportLanguage.ZhCn
            : ReportLanguage.EnUs;

        foreach (var m in modules)
        {
            SelectableModules.Add(new SelectableModuleItem
            {
                ModuleId = m.ModuleId,
                DisplayNameZh = m.DisplayNameZh,
                DisplayNameEn = m.DisplayNameEn,
                IsSelected = true
            });
        }

        _statusText = _language == ReportLanguage.ZhCn
            ? "就绪（启动未执行任何扫描）。请选择全面扫描或勾选专项模块后开始。"
            : "Ready (no scan executed on startup). Select Full Scan or choose modules for Targeted Scan.";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<ModuleExecutionResult> ModuleResults { get; } = new();
    public ObservableCollection<SelectableModuleItem> SelectableModules { get; } = new();

    public string ElevationBanner => _elevationResult.Status switch
    {
        ElevationStatus.AlreadyElevated => _language == ReportLanguage.ZhCn
            ? $"管理员权限 | 便携根目录: {_paths.PortableRoot}"
            : $"Administrator | Portable Root: {_paths.PortableRoot}",
        ElevationStatus.UserDeclinedUac => _language == ReportLanguage.ZhCn
            ? $"普通权限（已拒绝 UAC 降级运行） | 报告目录: {_paths.ReportsDirectory}"
            : $"StandardUser (UAC Declined - Degraded Mode) | Reports: {_paths.ReportsDirectory}",
        ElevationStatus.LaunchFailed or ElevationStatus.ProcessPathUnavailable => _language == ReportLanguage.ZhCn
            ? $"普通权限（提权启动失败: {_elevationResult.ErrorMessage}） | 报告目录: {_paths.ReportsDirectory}"
            : $"StandardUser (Elevation Launch Failed: {_elevationResult.ErrorMessage}) | Reports: {_paths.ReportsDirectory}",
        _ => $"{_privilege} | Reports: {_paths.ReportsDirectory}"
    };

    public ReportLanguage SelectedLanguage
    {
        get => _language;
        set
        {
            if (_language == value) return;
            _language = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ElevationBanner));
            OnPropertyChanged(nameof(FullScanButtonText));
            OnPropertyChanged(nameof(TargetedScanButtonText));
            OnPropertyChanged(nameof(CancelButtonText));
            OnPropertyChanged(nameof(TargetedHeaderText));
        }
    }

    public string FullScanButtonText => _language == ReportLanguage.ZhCn ? "全面扫描" : "Full Scan";
    public string TargetedScanButtonText => _language == ReportLanguage.ZhCn ? "专项扫描（已勾选模块）" : "Targeted Scan (Selected)";
    public string CancelButtonText => _language == ReportLanguage.ZhCn ? "取消扫描" : "Cancel Scan";
    public string TargetedHeaderText => _language == ReportLanguage.ZhCn ? "专项扫描模块选择：" : "Targeted Scan Modules:";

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

        IReadOnlySet<string>? selected = null;
        if (mode == ScanMode.Targeted)
        {
            var picked = SelectableModules.Where(x => x.IsSelected).Select(x => x.ModuleId).ToHashSet(StringComparer.Ordinal);
            if (picked.Count == 0)
            {
                StatusText = _language == ReportLanguage.ZhCn
                    ? "请至少勾选一个诊断模块后再执行专项扫描。"
                    : "Please select at least one diagnostic module for Targeted Scan.";
                return;
            }
            selected = picked;
        }

        IsScanning = true;
        _cts = new CancellationTokenSource();
        var progress = new Progress<ScanProgressUpdate>(u =>
            StatusText = $"[{u.CompletedCount}/{u.TotalCount}] {u.DisplayName} ({u.StatusText})");

        try
        {
            var outcome = await _engine.ExecuteAsync(
                mode, selected, _privilege, _paths.PortableRoot, "0.2.0-stageE-expanded", progress, _cts.Token);

            if (outcome.CancelledByUser || outcome.Snapshot is null)
            {
                StatusText = _language == ReportLanguage.ZhCn ? "已取消扫描。" : "Scan cancelled by user.";
                return;
            }

            ModuleResults.Clear();
            foreach (var r in outcome.Snapshot.ModuleResults.OrderBy(x => x.ChapterNumber).ThenBy(x => x.ModuleId, StringComparer.Ordinal))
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
