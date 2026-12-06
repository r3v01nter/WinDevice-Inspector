using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;

namespace WinDeviceInspector.App.ViewModels;

public sealed class SelectableModuleItem : INotifyPropertyChanged
{
    private bool _isSelected = true;

    public SelectableModuleItem(string moduleId, int chapterNumber, string displayNameZh, string displayNameEn)
    {
        ModuleId = moduleId;
        ChapterNumber = chapterNumber;
        DisplayNameZh = displayNameZh;
        DisplayNameEn = displayNameEn;
    }

    public string ModuleId { get; }
    public int ChapterNumber { get; }
    public string DisplayNameZh { get; }
    public string DisplayNameEn { get; }
    public string DisplayLabel => $"[Ch{ChapterNumber:D2}] {DisplayNameZh} | {DisplayNameEn}";

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected == value) return; _isSelected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IScanEngine _engine;
    private readonly ITxtReportGenerator _generator;
    private readonly IReportRedactionService _redactor;
    private readonly IPortableReportStore _store;
    private readonly ILocalScanHistoryStore _historyStore;
    private readonly PortablePathInfo _paths;
    private readonly ExecutionPrivilegeLevel _privilege;
    private readonly ElevationAttemptResult _elevationResult;
    private readonly Func<string, string, Task<string?>> _fallbackPrompt;
    private readonly Func<string, string, Task<bool>> _confirmDialog;

    private CancellationTokenSource? _cts;
    private bool _isBusy;
    private int _progressPercent;
    private string _statusMessage = "就绪 | Ready";
    private string _lastSavedPath = string.Empty;
    private string _historyFilter = string.Empty;
    private string _historyStatusNote = string.Empty;
    private ReportLanguage _language = ReportLanguage.BilingualZhEn;
    private DiagnosticScanSnapshot? _lastSnapshot;
    private byte[]? _lastRawBytes;
    private ScanHistoryEntry? _selectedHistoryEntry;

    public MainViewModel(
        IScanEngine engine,
        ITxtReportGenerator generator,
        IReportRedactionService redactor,
        IPortableReportStore store,
        ILocalScanHistoryStore historyStore,
        PortablePathInfo paths,
        ExecutionPrivilegeLevel privilege,
        ElevationAttemptResult elevationResult,
        IEnumerable<IDiagnosticCollectorModule> collectors,
        Func<string, string, Task<string?>> fallbackPrompt,
        Func<string, string, Task<bool>> confirmDialog)
    {
        _engine = engine;
        _generator = generator;
        _redactor = redactor;
        _store = store;
        _historyStore = historyStore;
        _paths = paths;
        _privilege = privilege;
        _elevationResult = elevationResult;
        _fallbackPrompt = fallbackPrompt;
        _confirmDialog = confirmDialog;

        Modules = new ObservableCollection<SelectableModuleItem>(
            collectors.OrderBy(c => c.ChapterNumber).ThenBy(c => c.ModuleId, StringComparer.Ordinal)
                .Select(c => new SelectableModuleItem(c.ModuleId, c.ChapterNumber, c.DisplayNameZh, c.DisplayNameEn)));
        HistoryEntries = new ObservableCollection<ScanHistoryEntry>();
    }

    public ObservableCollection<SelectableModuleItem> Modules { get; }
    public ObservableCollection<ScanHistoryEntry> HistoryEntries { get; }

    public string PortableRootDisplay => _paths.PortableRoot;
    public string ReportsDirDisplay => _paths.ReportsDirectory;
    public string SoftwareVersionDisplay => "1.0.0-task0004-base";
    public string Ipv6GateNotice => "IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)";

    public string ElevationBanner => _elevationResult.Status switch
    {
        ElevationStatus.AlreadyElevated => $"管理员权限 | Administrator | Portable: {_paths.PortableRoot}",
        ElevationStatus.UserDeclinedUac => $"普通用户（已拒绝 UAC，降级模式）| StandardUser (UAC Declined - Degraded Mode) | Reports: {_paths.ReportsDirectory}",
        ElevationStatus.LaunchFailed or ElevationStatus.ProcessPathUnavailable => $"普通用户（提权启动失败：{_elevationResult.ErrorMessage}）| StandardUser (Elevation Failed)",
        _ => $"权限：{_privilege} ({_elevationResult.Status}) | Reports: {_paths.ReportsDirectory}"
    };

    public bool IsBusy { get => _isBusy; private set { if (_isBusy != value) { _isBusy = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanStart)); OnPropertyChanged(nameof(CanExportShareable)); } } }
    public bool CanStart => !IsBusy;
    public bool CanExportShareable => !IsBusy && _lastSnapshot is not null && _lastRawBytes is not null;
    public int ProgressPercent { get => _progressPercent; private set { if (_progressPercent != value) { _progressPercent = value; OnPropertyChanged(); } } }
    public string StatusMessage { get => _statusMessage; private set { if (_statusMessage != value) { _statusMessage = value; OnPropertyChanged(); } } }
    public string LastSavedPath { get => _lastSavedPath; private set { if (_lastSavedPath != value) { _lastSavedPath = value; OnPropertyChanged(); } } }
    public string HistoryStatusNote { get => _historyStatusNote; private set { if (_historyStatusNote != value) { _historyStatusNote = value; OnPropertyChanged(); } } }
    public string HistoryFilter { get => _historyFilter; set { if (_historyFilter != value) { _historyFilter = value; OnPropertyChanged(); } } }
    public ScanHistoryEntry? SelectedHistoryEntry { get => _selectedHistoryEntry; set { if (_selectedHistoryEntry != value) { _selectedHistoryEntry = value; OnPropertyChanged(); } } }

    public ReportLanguage Language
    {
        get => _language;
        set { if (_language != value) { _language = value; OnPropertyChanged(); } }
    }

    public ElevationAttemptSummary BuildElevationSummary() => new()
    {
        StatusName = _elevationResult.Status.ToString(),
        IsElevated = _privilege == ExecutionPrivilegeLevel.Administrator,
        UacDeclined = _elevationResult.Status == ElevationStatus.UserDeclinedUac,
        NativeErrorCode = _elevationResult.NativeErrorCode,
        HResult = _elevationResult.HResult,
        ErrorMessage = _elevationResult.ErrorMessage
    };

    public async Task RunScanAsync(ScanMode mode)
    {
        if (IsBusy) return;
        IReadOnlySet<string>? selected = null;
        if (mode == ScanMode.Targeted)
        {
            selected = Modules.Where(m => m.IsSelected).Select(m => m.ModuleId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (selected.Count == 0)
            {
                StatusMessage = "请至少选择一个专项模块 | Please select at least one module.";
                return;
            }
        }

        IsBusy = true;
        ProgressPercent = 0;
        StatusMessage = "等待确认并开始只读扫描... | Waiting for confirmation...";
        _cts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<ScanProgressUpdate>(u =>
            {
                ProgressPercent = u.TotalCount > 0 ? Math.Min(99, (int)Math.Round(100.0 * u.CompletedCount / u.TotalCount)) : 0;
                StatusMessage = $"[{u.CompletedCount}/{u.TotalCount}] {u.DisplayName} ({u.StatusText})";
            });

            var outcome = await _engine.ExecuteAsync(
                mode, selected, _privilege, _paths.PortableRoot, SoftwareVersionDisplay,
                progress, _cts.Token, BuildElevationSummary());

            if (outcome.CancelledByUser || outcome.Snapshot is null)
            {
                StatusMessage = "扫描已取消 | Scan cancelled.";
                return;
            }

            _lastSnapshot = outcome.Snapshot;
            var fileName = _generator.BuildFileName(outcome.Snapshot, _language);
            _lastRawBytes = _generator.GenerateUtf8BomCrlfBytes(outcome.Snapshot, _language);

            var save = await _store.SaveReportAsync(_paths, fileName, _lastRawBytes, _fallbackPrompt, _cts.Token);
            ProgressPercent = 100;
            if (save.Succeeded && !string.IsNullOrWhiteSpace(save.SavedFilePath))
            {
                LastSavedPath = save.SavedFilePath;
                StatusMessage = $"原始报告已保存 | Raw report saved: {save.SavedFilePath}";
                var sha = Convert.ToHexString(SHA256.HashData(_lastRawBytes)).ToLowerInvariant();
                var rel = Path.GetRelativePath(_paths.PortableRoot, save.SavedFilePath);
                await _historyStore.RecordSavedReportAsync(_paths, new ScanHistoryEntry
                {
                    ScanId = outcome.Snapshot.ScanId.ToString("D"),
                    RelativeReportPath = rel,
                    FileName = Path.GetFileName(save.SavedFilePath),
                    CreatedAtUtc = outcome.Snapshot.EndedAtUtc,
                    ScanModeText = outcome.Snapshot.ScanMode.ToString(),
                    PrivilegeText = outcome.Snapshot.Privilege.ToString(),
                    Sha256Hex = sha,
                    ByteLength = _lastRawBytes.Length,
                    IsShareableCopy = false
                }, CancellationToken.None);
                await RefreshHistoryAsync();
            }
            else
            {
                StatusMessage = $"保存失败 | Save failed: {save.FailureReason}";
            }
        }
        catch (ScanOperationCanceledException ex)
        {
            StatusMessage = $"扫描已取消 ({ex.ActualExecutionState}) | {ex.Message}";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "扫描已取消 | Scan cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"扫描异常 | Scan error: {ex.Message}";
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            IsBusy = false;
        }
    }

    public async Task ExportShareableCopyAsync()
    {
        if (!CanExportShareable || _lastSnapshot is null || _lastRawBytes is null) return;

        var ok = await _confirmDialog(
            "导出脱敏分享副本确认 | Confirm Shareable Export",
            "原始报告将保持原样不被覆盖。\n注意：受 TASK-0003-AUDIT-R7 安全门禁限制，自动 IPv6 脱敏当前处于关闭状态（NOT VERIFIED），分享前请人工复核 IPv6 信息。\n\n是否继续生成独立分享副本？");
        if (!ok) return;

        var res = _redactor.CreateShareableRedactedCopy(_lastRawBytes, _lastSnapshot, new RedactionPolicy());
        var shareName = "SHAREABLE_" + _generator.BuildFileName(_lastSnapshot, _language);
        var sharePaths = _paths with { ReportsDirectory = Path.Combine(_paths.ReportsDirectory, "Shareable") };
        var save = await _store.SaveReportAsync(sharePaths, shareName, res.RedactedUtf8BomCrlfBytes, _fallbackPrompt, CancellationToken.None);
        if (save.Succeeded && !string.IsNullOrWhiteSpace(save.SavedFilePath))
        {
            LastSavedPath = save.SavedFilePath;
            StatusMessage = $"分享副本已生成（原始报告未改动）| Shareable copy saved: {save.SavedFilePath}";
            await RefreshHistoryAsync();
        }
        else
        {
            StatusMessage = $"分享副本保存失败 | Shareable save failed: {save.FailureReason}";
        }
    }

    public async Task RefreshHistoryAsync()
    {
        var loaded = await _historyStore.LoadHistoryAsync(_paths, CancellationToken.None);
        HistoryEntries.Clear();
        var filter = _historyFilter?.Trim() ?? string.Empty;
        foreach (var entry in loaded.Entries)
        {
            if (string.IsNullOrEmpty(filter) ||
                entry.FileName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                entry.ScanModeText.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                HistoryEntries.Add(entry);
            }
        }
        HistoryStatusNote = loaded.CorruptIndexQuarantined
            ? $"检测到损坏历史索引并已自动隔离重建（{loaded.Entries.Length} 条）| Corrupt index quarantined & rebuilt."
            : $"共 {loaded.Entries.Length} 条本地历史（只读浏览，绝不触发新扫描）| {loaded.Entries.Length} entries (read-only).";
    }

    public void OpenSelectedHistoryTxt()
    {
        if (SelectedHistoryEntry is null) return;
        var full = LocalScanHistoryStore.ResolveSafePathInsideRoot(_paths.PortableRoot, SelectedHistoryEntry.RelativeReportPath);
        if (full is not null && File.Exists(full))
            Process.Start(new ProcessStartInfo { FileName = full, UseShellExecute = true });
    }

    public async Task DeleteSelectedHistoryAsync()
    {
        if (SelectedHistoryEntry is null) return;
        var ok = await _confirmDialog("删除历史记录 | Delete History", $"确认删除历史条目及对应 TXT 文件？\n{SelectedHistoryEntry.FileName}");
        if (!ok) return;
        await _historyStore.DeleteHistoryEntryAsync(_paths, SelectedHistoryEntry.RelativeReportPath, deleteTxtFile: true, CancellationToken.None);
        await RefreshHistoryAsync();
    }

    public void CancelScan() => _cts?.Cancel();

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
