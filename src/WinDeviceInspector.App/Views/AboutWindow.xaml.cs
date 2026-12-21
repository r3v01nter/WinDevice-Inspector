using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;

namespace WinDeviceInspector.App.Views;

public partial class AboutWindow : Window
{
    private const string ReleaseUrl = "https://github.com/r3v01nter/WinDevice-Inspector/releases/latest";
    private readonly bool _isEnglish;
    private string? _cachedSha256;

    public AboutWindow(
        string version,
        string bodyText,
        string dialogTitle,
        bool isEnglish)
    {
        InitializeComponent();
        _isEnglish = isEnglish;

        Title = dialogTitle;
        TitleText.Text = $"WinDevice-Inspector {version}";
        SubtitleText.Text = isEnglish
            ? "Offline Portable Read-Only Windows Device Diagnostic Tool · MIT License"
            : "离线便携只读 Windows 设备诊断工具 · MIT 开源协议";
        BodyText.Text = bodyText;
        HashLabel.Text = isEnglish
            ? "Current executable SHA-256 (computed locally on demand, zero network):"
            : "当前 EXE 本地 SHA-256（点击下方按钮按需计算，零联网）：";
        HashBox.Text = isEnglish ? "(Click \"Copy EXE SHA-256\" to compute)" : "（点击「复制当前 EXE SHA-256」即可本地计算并复制）";

        OpenReleaseBtn.Content = isEnglish ? "Open GitHub Releases" : "打开 GitHub 发布页";
        CopyHashBtn.Content = isEnglish ? "Copy EXE SHA-256" : "复制当前 EXE SHA-256";
        CloseBtn.Content = isEnglish ? "Close" : "关闭";
    }

    private void OnOpenReleaseClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(ReleaseUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void OnCopySha256Click(object sender, RoutedEventArgs e)
    {
        CopyHashBtn.IsEnabled = false;
        try
        {
            if (_cachedSha256 is null)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                {
                    HashBox.Text = _isEnglish ? "Executable path unavailable." : "无法定位当前 EXE 文件路径。";
                    return;
                }
                HashBox.Text = _isEnglish ? "Computing SHA-256..." : "正在本地计算 SHA-256...";
                _cachedSha256 = await Task.Run(() =>
                {
                    using var fs = File.OpenRead(exePath);
                    return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
                });
            }

            HashBox.Text = _cachedSha256;
            try { Clipboard.SetText(_cachedSha256); } catch { /* clipboard busy */ }
            CopyHashBtn.Content = _isEnglish ? "SHA-256 Copied" : "已复制 SHA-256";
        }
        catch (Exception ex)
        {
            HashBox.Text = ex.Message;
        }
        finally
        {
            CopyHashBtn.IsEnabled = true;
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
