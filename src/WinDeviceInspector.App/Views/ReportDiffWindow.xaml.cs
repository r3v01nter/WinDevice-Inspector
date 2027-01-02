using System.IO;
using System.Windows;
using WinDeviceInspector.Persistence;

namespace WinDeviceInspector.App.Views;

public sealed record ReportDiffLine(string Marker, string Kind, string LineText);

public partial class ReportDiffWindow : Window
{
    private readonly List<ReportDiffLine> _allRows = [];
    private readonly bool _isEnglish;

    public ReportDiffWindow(string olderPath, string newerPath, bool isEnglish, string? allowedRoot = null)
    {
        InitializeComponent();
        _isEnglish = isEnglish;

        Title = isEnglish ? "Report Comparison (Diff)" : "历史报告对比 (Diff)";
        OnlyDiffCheckBox.Content = isEnglish ? "Show Differences Only" : "仅显示差异行";
        CopyBtn.Content = isEnglish ? "Copy Diff" : "复制差异内容";
        CloseBtn.Content = isEnglish ? "Close" : "关闭";
        SemanticHeaderText.Text = isEnglish
            ? "Hardware / Evidence Semantic Verdicts (board swap, fingerprint, RAM, disk, SMART, USB)"
            : "硬件与证据语义对比结论（主板替换 / 机器指纹 / 内存 / 磁盘 / SMART / USB）";
        ColSemField.Header = isEnglish ? "Field" : "关键字段";
        ColSemVerdict.Header = isEnglish ? "Verdict" : "结论";
        ColSemOld.Header = isEnglish ? "Old Value" : "旧值";
        ColSemNew.Header = isEnglish ? "New Value" : "新值";

        var oldName = Path.GetFileName(olderPath);
        var newName = Path.GetFileName(newerPath);
        FilesHeaderText.Text = $"{oldName}  →  {newName}";

        var (oldLines, oldErr) = ReportDiffEngine.SafeLoadLines(olderPath, allowedRoot, isEnglish);
        var (newLines, newErr) = ReportDiffEngine.SafeLoadLines(newerPath, allowedRoot, isEnglish);

        if (oldErr is not null || newErr is not null)
        {
            DiffSummaryText.Text = oldErr ?? newErr!;
            ApplyFilter();
            return;
        }

        var diff = ReportDiffEngine.ComputeLineDiff(oldLines, newLines);
        foreach (var r in diff.Rows)
            _allRows.Add(new ReportDiffLine(r.Marker, r.Kind, r.LineText));

        var verdicts = diff.SemanticVerdicts ?? Array.Empty<SemanticDiffItem>();
        SemanticGrid.ItemsSource = verdicts;
        int changedSem = verdicts.Count(static v => v.Verdict is "Changed" or "Added" or "Removed");

        DiffSummaryText.Text = isEnglish
            ? $"Semantic changes: {changedSem}/{verdicts.Count}  |  Added: +{diff.AddedCount} lines  |  Removed: -{diff.RemovedCount} lines  |  Unchanged: {diff.UnchangedCount}"
            : $"语义变动：{changedSem}/{verdicts.Count}  |  新增：+{diff.AddedCount} 行  |  移除：-{diff.RemovedCount} 行  |  未变：{diff.UnchangedCount} 行";

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (DiffGrid is null || OnlyDiffCheckBox is null) return;
        bool onlyDiff = OnlyDiffCheckBox.IsChecked == true;
        DiffGrid.ItemsSource = onlyDiff
            ? _allRows.Where(r => r.Kind != "Same").ToList()
            : _allRows;
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e) => ApplyFilter();

    private void OnCopyDiffClick(object sender, RoutedEventArgs e)
    {
        var text = string.Join(Environment.NewLine,
            _allRows.Where(r => r.Kind != "Same").Select(r => $"{r.Marker} {r.LineText}"));
        try { Clipboard.SetText(string.IsNullOrEmpty(text) ? (_isEnglish ? "No differences." : "两份报告无差异。") : text); } catch { }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
