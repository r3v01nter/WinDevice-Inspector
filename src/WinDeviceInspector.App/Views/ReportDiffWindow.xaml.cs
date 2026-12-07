using System.IO;
using System.Text;
using System.Windows;

namespace WinDeviceInspector.App.Views;

public sealed record ReportDiffLine(string Marker, string Kind, string LineText);

public partial class ReportDiffWindow : Window
{
    private readonly List<ReportDiffLine> _allRows = [];
    private readonly bool _isEnglish;

    public ReportDiffWindow(string olderPath, string newerPath, bool isEnglish)
    {
        InitializeComponent();
        _isEnglish = isEnglish;

        Title = isEnglish ? "Report Comparison (Diff)" : "历史报告对比 (Diff)";
        OnlyDiffCheckBox.Content = isEnglish ? "Show Differences Only" : "仅显示差异行";
        CopyBtn.Content = isEnglish ? "Copy Diff" : "复制差异内容";
        CloseBtn.Content = isEnglish ? "Close" : "关闭";

        var oldName = Path.GetFileName(olderPath);
        var newName = Path.GetFileName(newerPath);
        FilesHeaderText.Text = $"{oldName}  →  {newName}";

        var oldLines = File.ReadAllLines(olderPath, Encoding.UTF8);
        var newLines = File.ReadAllLines(newerPath, Encoding.UTF8);

        var oldSet = new HashSet<string>(oldLines, StringComparer.Ordinal);
        var newSet = new HashSet<string>(newLines, StringComparer.Ordinal);

        int removedCount = 0, addedCount = 0;
        foreach (var line in oldLines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (!newSet.Contains(line))
            {
                _allRows.Add(new ReportDiffLine("-", "Removed", line));
                removedCount++;
            }
        }
        foreach (var line in newLines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (!oldSet.Contains(line))
            {
                _allRows.Add(new ReportDiffLine("+", "Added", line));
                addedCount++;
            }
            else
            {
                _allRows.Add(new ReportDiffLine("=", "Same", line));
            }
        }

        DiffSummaryText.Text = isEnglish
            ? $"Added: +{addedCount} lines  |  Removed: -{removedCount} lines  |  Unchanged: {newLines.Length - addedCount}"
            : $"新增：+{addedCount} 行  |  移除：-{removedCount} 行";

        ApplyFilter();
    }

    private void ApplyFilter()
    {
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
