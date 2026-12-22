using System.Diagnostics;
using System.Windows;

namespace WinDeviceInspector.App.Views;

public partial class ShareableSavedWindow : Window
{
    private readonly string _savedPath;
    private readonly bool _isEnglish;

    public ShareableSavedWindow(string savedPath, int redactedCount, bool isEnglish)
    {
        InitializeComponent();
        _savedPath = savedPath;
        _isEnglish = isEnglish;

        Title = isEnglish ? "Shareable Copy Ready" : "分享副本已生成";
        HeaderText.Text = isEnglish
            ? "Independent redacted shareable copy saved (raw report untouched)."
            : "脱敏分享副本已生成（原始报告未改动）。";
        CountText.Text = isEnglish
            ? $"Redacted items replaced: {redactedCount}"
            : $"已脱敏替换项数：{redactedCount}";
        PathBox.Text = savedPath;
        Ipv6WarnText.Text = isEnglish
            ? "⚠ IPv6 auto-redaction is DISABLED per TASK-0003-AUDIT-R7. Please review IPv6 addresses before sharing."
            : "⚠ 注意：IPv6 自动脱敏当前仍锁定关闭（TASK-0003-AUDIT-R7），外发前请人工复核 IPv6 地址。";
        OpenFileBtn.Content = isEnglish ? "Open File" : "打开文件";
        CopyPathBtn.Content = isEnglish ? "Copy Path" : "复制路径";
        CloseBtn.Content = isEnglish ? "Close" : "关闭";
    }

    private void OnOpenFileClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(_savedPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_savedPath);
            CopyPathBtn.Content = _isEnglish ? "Copied!" : "已复制";
        }
        catch
        {
            // Ignore locked clipboard
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
