using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Search;

namespace WinDeviceInspector.App.Views;

public partial class GlobalSearchWindow : Window
{
    private sealed record DisplayHit(string Category, string Title, string Detail, GlobalSearchHit Hit);

    private readonly DiagnosticScanSnapshot? _snapshot;
    private readonly bool _isEnglish;

    public GlobalSearchHit? SelectedHit { get; private set; }

    public GlobalSearchWindow(DiagnosticScanSnapshot? snapshot, bool isEnglish)
    {
        InitializeComponent();
        _snapshot = snapshot;
        _isEnglish = isEnglish;

        Title = isEnglish
            ? "Global Search (Ctrl+K) — Read-Only In-Memory"
            : "全局搜索 (Ctrl+K) — 纯内存只读";
        ColCategory.Header = isEnglish ? "Category" : "类别";
        ColTitle.Header = isEnglish ? "Item" : "名称 / 对象";
        ColDetail.Header = isEnglish ? "Details" : "详情摘要";
        JumpBtn.Content = isEnglish ? "Jump" : "跳转";
        CancelBtn.Content = isEnglish ? "Close" : "关闭";

        if (_snapshot is null)
        {
            HintText.Text = isEnglish
                ? "No scan snapshot loaded yet. Run a scan or import a report first."
                : "当前尚未加载扫描快照，请先执行一次扫描或导入报告。";
            CountText.Text = isEnglish ? "0 matches" : "0 项";
        }
        else
        {
            HintText.Text = isEnglish
                ? "Type to search across all modules · Double-click or press Enter to jump"
                : "输入关键词跨页检索 · 双击或按回车跳转对应页面";
            CountText.Text = isEnglish ? "Type keyword" : "请输入关键词";
        }

        Loaded += (_, _) => QueryBox.Focus();
    }

    private void OnQueryTextChanged(object sender, TextChangedEventArgs e)
    {
        var hits = GlobalSnapshotSearcher.Search(_snapshot, QueryBox.Text, GlobalSnapshotSearcher.DefaultMaxResults);
        var items = hits.Select(h => new DisplayHit(h.GetCategory(_isEnglish), h.Title, h.Detail, h)).ToList();
        ResultsList.ItemsSource = items;

        if (_snapshot is null)
        {
            CountText.Text = _isEnglish ? "No snapshot" : "无快照";
        }
        else if (string.IsNullOrWhiteSpace(QueryBox.Text))
        {
            CountText.Text = _isEnglish ? "Type keyword" : "请输入关键词";
        }
        else if (hits.Length >= GlobalSnapshotSearcher.DefaultMaxResults)
        {
            CountText.Text = _isEnglish
                ? $"{hits.Length}+ matches (capped)"
                : $"{hits.Length}+ 项（已达上限）";
        }
        else
        {
            CountText.Text = _isEnglish ? $"{hits.Length} matches" : $"{hits.Length} 项";
        }

        if (items.Count > 0)
            ResultsList.SelectedIndex = 0;
        JumpBtn.IsEnabled = ResultsList.SelectedItem is DisplayHit;
    }

    private void OnResultsSelectionChanged(object sender, SelectionChangedEventArgs e)
        => JumpBtn.IsEnabled = ResultsList.SelectedItem is DisplayHit;

    private void OnQueryPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && ResultsList.Items.Count > 0)
        {
            ResultsList.Focus();
            if (ResultsList.SelectedIndex < 0) ResultsList.SelectedIndex = 0;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && ResultsList.SelectedItem is DisplayHit dh)
        {
            Confirm(dh.Hit);
            e.Handled = true;
        }
    }

    private void OnResultsPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ResultsList.SelectedItem is DisplayHit dh)
        {
            Confirm(dh.Hit);
            e.Handled = true;
        }
    }

    private void OnResultsDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ResultsList.SelectedItem is DisplayHit dh)
            Confirm(dh.Hit);
    }

    private void OnJumpClick(object sender, RoutedEventArgs e)
    {
        if (ResultsList.SelectedItem is DisplayHit dh)
            Confirm(dh.Hit);
    }

    private void OnResultsListSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double remaining = e.NewSize.Width - ColCategory.Width - ColTitle.Width - 28;
        if (remaining > 180)
            ColDetail.Width = remaining;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        SelectedHit = null;
        DialogResult = false;
    }

    private void Confirm(GlobalSearchHit hit)
    {
        SelectedHit = hit;
        DialogResult = true;
    }
}
