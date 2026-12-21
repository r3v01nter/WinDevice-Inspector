using System.Windows;
using WinDeviceInspector.App.ViewModels;

namespace WinDeviceInspector.App.Views;

public partial class EventDetailWindow : Window
{
    private readonly string _fullCopyText;

    public EventDetailWindow(EventLogRow row, bool isEnglish)
    {
        InitializeComponent();
        Title = isEnglish ? $"Event Details - {row.Topic}" : $"事件详情 - {row.Topic}";
        TitleHeaderText.Text = $"[{row.Topic}]  {row.Provider}  (Event ID: {row.EventId})";
        MetaHeaderText.Text = isEnglish
            ? $"Time (UTC): {row.TimeUtc}  |  Level: {row.Level}"
            : $"时间 (UTC): {row.TimeUtc}  |  级别: {row.Level}";
        MessageBoxText.Text = row.Message;
        CopyBtn.Content = isEnglish ? "Copy Full Event" : "复制完整事件";
        CloseBtn.Content = isEnglish ? "Close" : "关闭";

        _fullCopyText = $"{TitleHeaderText.Text}\r\n{MetaHeaderText.Text}\r\n\r\n{row.Message}";
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(_fullCopyText); } catch { }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
