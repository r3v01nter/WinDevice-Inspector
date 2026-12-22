using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace WinDeviceInspector.App.Tests;

public sealed class XamlQualityAuditTests
{
    private static string ResolveAppFilePath(params string[] relativeParts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(new[] { dir.FullName, "src", "WinDeviceInspector.App" }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Could not locate {Path.Combine(relativeParts)} from test base directory.");
    }

    private static string ExtractStyleBlock(string xaml, string styleKey)
    {
        var marker = $"x:Key=\"{styleKey}\"";
        var markerIdx = xaml.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(markerIdx >= 0, $"Style '{styleKey}' not found.");
        var start = xaml.LastIndexOf("<Style", markerIdx, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Opening <Style> for '{styleKey}' not found.");

        int depth = 0;
        var tagMatches = Regex.Matches(xaml[start..], @"<Style\b|</Style>");
        foreach (Match m in tagMatches)
        {
            if (m.Value == "</Style>")
            {
                depth--;
                if (depth == 0)
                    return xaml[start..(start + m.Index + m.Length)];
            }
            else
            {
                depth++;
            }
        }
        throw new InvalidOperationException($"Balanced closing </Style> for '{styleKey}' not found.");
    }

    [Fact]
    public void MainWindowXaml_HasZeroHardcodedHexColors()
    {
        var xaml = File.ReadAllText(ResolveAppFilePath("Views", "MainWindow.xaml"));
        var stripped = Regex.Replace(xaml, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
        var matches = Regex.Matches(stripped, @"#[0-9A-Fa-f]{6,8}\b");
        Assert.True(matches.Count == 0,
            $"Found hardcoded hex color(s) in MainWindow.xaml (use DynamicResource brushes for SoftDark compatibility): {string.Join(", ", matches.Select(m => m.Value))}");
    }

    [Fact]
    public void MainWindowXaml_HasZeroHardcodedCjkOutsideComments()
    {
        var xaml = File.ReadAllText(ResolveAppFilePath("Views", "MainWindow.xaml"));
        var stripped = Regex.Replace(xaml, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
        var linesWithCjk = stripped.Split('\n')
            .Select((line, idx) => (Line: idx + 1, Text: line.Trim()))
            .Where(x => Regex.IsMatch(x.Text, @"[\u4e00-\u9fff]"))
            .ToList();
        Assert.True(linesWithCjk.Count == 0,
            $"Found hardcoded CJK text in MainWindow.xaml (move to UiLocalizer):{Environment.NewLine}{string.Join(Environment.NewLine, linesWithCjk.Select(x => $"  L{x.Line}: {x.Text}"))}");
    }

    [Theory]
    [InlineData("ClassicToolbarButtonStyle")]
    [InlineData("ClassicActionButtonStyle")]
    [InlineData("ClassicCardButtonStyle")]
    public void ModernTheme_ButtonTemplates_HonorContentAlignmentTemplateBindings(string styleKey)
    {
        var theme = File.ReadAllText(ResolveAppFilePath("Themes", "ModernTheme.xaml"));
        var block = ExtractStyleBlock(theme, styleKey);
        Assert.Contains("HorizontalAlignment=\"{TemplateBinding HorizontalContentAlignment}\"", block);
        Assert.Contains("VerticalAlignment=\"{TemplateBinding VerticalContentAlignment}\"", block);
        Assert.DoesNotContain("ContentPresenter HorizontalAlignment=\"Center\"", block);
    }

    [Theory]
    [InlineData("ClassicToolbarButtonStyle")]
    [InlineData("ClassicActionButtonStyle")]
    [InlineData("ClassicCardButtonStyle")]
    [InlineData("ClassicPrimaryActionButtonStyle")]
    [InlineData("ClassicTextBoxStyle")]
    public void ModernTheme_ButtonAndInputStyles_UseDynamicResourceInsteadOfHardcodedLightHex(string styleKey)
    {
        var theme = File.ReadAllText(ResolveAppFilePath("Themes", "ModernTheme.xaml"));
        var block = ExtractStyleBlock(theme, styleKey);
        var matches = Regex.Matches(block, @"#[0-9A-Fa-f]{6,8}\b");
        Assert.True(matches.Count == 0,
            $"Found hardcoded hex color(s) in {styleKey}: {string.Join(", ", matches.Select(m => m.Value))}");
    }

    [Fact]
    public void MainWindowXaml_AudioCardGridUsesCardButtonStyleAndCancelsTrailingMargin()
    {
        var xaml = File.ReadAllText(ResolveAppFilePath("Views", "MainWindow.xaml"));
        Assert.Contains("x:Key=\"AudioCardItemTemplate\"", xaml);
        Assert.Contains("Style=\"{StaticResource ClassicCardButtonStyle}\"", xaml);
        Assert.Contains("ItemsSource=\"{Binding ActivePlaybackCards}\" ItemTemplate=\"{StaticResource AudioCardItemTemplate}\" Margin=\"0,0,-8,8\"", xaml);
        Assert.Contains("ItemsSource=\"{Binding ActiveRecordingCards}\" ItemTemplate=\"{StaticResource AudioCardItemTemplate}\" Margin=\"0,0,-8,8\"", xaml);
        Assert.Contains("Text=\"{Binding DefaultBadgeDisplay, Mode=OneWay}\"", xaml);
    }
}
