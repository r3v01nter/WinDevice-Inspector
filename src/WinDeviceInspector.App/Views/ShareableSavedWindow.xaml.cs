using System.Diagnostics;
using System.Windows;
using WinDeviceInspector.Persistence;

namespace WinDeviceInspector.App.Views;

public partial class ShareableSavedWindow : Window
{
    private readonly string _savedPath;
    private readonly bool _isEnglish;

    public ShareableSavedWindow(string savedPath, int redactedCount, bool isEnglish, bool isUnredactedCopy = false, int disabledToggleCount = 0)
    {
        InitializeComponent();
        _savedPath = savedPath;
        _isEnglish = isEnglish;

        if (isUnredactedCopy || disabledToggleCount == 6)
        {
            Title = isEnglish ? "Unredacted Copy Ready" : "未脱敏副本已生成";
            HeaderText.Text = isEnglish
                ? "⚠ UNREDACTED diagnostic copy saved (NOT a redacted shareable copy; raw report untouched)."
                : "⚠ 已生成未脱敏诊断副本（非脱敏分享件；原始报告未改动）。";
            CountText.Text = isEnglish
                ? $"Credentials/secrets scrubbed: {redactedCount} (hostname/paths/IPs/MACs/serials/PnP IDs NOT redacted)"
                : $"凭据/密钥/SSID 强制脱敏项数：{redactedCount}（计算机名/路径/IP/MAC/序列号/PnP 实例未脱敏）";
        }
        else if (disabledToggleCount > 0)
        {
            Title = isEnglish ? "Partially Redacted Copy Ready" : "部分脱敏副本已生成";
            HeaderText.Text = isEnglish
                ? $"⚠ Partially redacted copy saved ({disabledToggleCount}/6 privacy toggles disabled; raw report untouched)."
                : $"⚠ 已生成部分脱敏副本（{disabledToggleCount}/6 项脱敏开关已关闭；原始报告未改动）。";
            CountText.Text = isEnglish
                ? $"Redacted items replaced: {redactedCount}"
                : $"已脱敏替换项数：{redactedCount}";
        }
        else
        {
            Title = isEnglish ? "Shareable Copy Ready" : "分享副本已生成";
            HeaderText.Text = isEnglish
                ? "Independent redacted shareable copy saved (raw report untouched)."
                : "脱敏分享副本已生成（原始报告未改动）。";
            CountText.Text = isEnglish
                ? $"Redacted items replaced: {redactedCount}"
                : $"已脱敏替换项数：{redactedCount}";
        }
        PathBox.Text = savedPath;
        Ipv6WarnText.Text = isEnglish
            ? "⚠ IPv6 auto-redaction is currently disabled. Check the residual summary banner at the top of the file before sharing."
            : "⚠ 注意：当前版本暂不自动脱敏 IPv6 地址，外发前请查看文件顶部残留声明并人工复核。";
        OpenFileBtn.Content = isEnglish ? "Open File" : "打开文件";
        CopyPathBtn.Content = isEnglish ? "Copy Path" : "复制路径";
        CloseBtn.Content = isEnglish ? "Close" : "关闭";
    }

    private void OnOpenFileClick(object sender, RoutedEventArgs e)
    {
        if (!LocalScanHistoryStore.IsSafeTextFileToOpen(_savedPath, out var reason))
        {
            MessageBox.Show(this, reason ?? "File cannot be opened safely.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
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
