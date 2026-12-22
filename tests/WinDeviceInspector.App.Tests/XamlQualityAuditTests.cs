using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace WinDeviceInspector.App.Tests;

public sealed class XamlQualityAuditTests
{
    private static string ResolveMainWindowXamlPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "WinDeviceInspector.App", "Views", "MainWindow.xaml");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("Could not locate MainWindow.xaml from test base directory.");
    }

    [Fact]
    public void MainWindowXaml_HasZeroHardcodedHexColors()
    {
        var xaml = File.ReadAllText(ResolveMainWindowXamlPath());
        var stripped = Regex.Replace(xaml, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
        var matches = Regex.Matches(stripped, @"#[0-9A-Fa-f]{6,8}\b");
        Assert.True(matches.Count == 0,
            $"Found hardcoded hex color(s) in MainWindow.xaml (use DynamicResource brushes for SoftDark compatibility): {string.Join(", ", matches.Select(m => m.Value))}");
    }

    [Fact]
    public void MainWindowXaml_HasZeroHardcodedCjkOutsideComments()
    {
        var xaml = File.ReadAllText(ResolveMainWindowXamlPath());
        var stripped = Regex.Replace(xaml, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
        var linesWithCjk = stripped.Split('\n')
            .Select((line, idx) => (Line: idx + 1, Text: line.Trim()))
            .Where(x => Regex.IsMatch(x.Text, @"[\u4e00-\u9fff]"))
            .ToList();
        Assert.True(linesWithCjk.Count == 0,
            $"Found hardcoded CJK text in MainWindow.xaml (move to UiLocalizer):{Environment.NewLine}{string.Join(Environment.NewLine, linesWithCjk.Select(x => $"  L{x.Line}: {x.Text}"))}");
    }
}
