using System.Windows;

namespace WinDeviceInspector.App.Views;

public partial class TextDetailWindow : Window
{
    private readonly string _bodyText;
    private readonly bool _isEnglish;

    public TextDetailWindow(string title, string bodyText, bool isEnglish)
    {
        InitializeComponent();
        _bodyText = bodyText;
        _isEnglish = isEnglish;

        Title = title;
        BodyBox.Text = bodyText;
        CopyBtn.Content = isEnglish ? "Copy All" : "复制全部";
        CloseBtn.Content = isEnglish ? "Close" : "关闭";
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_bodyText);
            CopyBtn.Content = _isEnglish ? "Copied!" : "已复制";
        }
        catch
        {
            // Ignore locked clipboard
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
