using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace WinDeviceInspector.App.Tests;

public sealed class XamlQualityAuditTests
{
    private static string ResolveAppDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "WinDeviceInspector.App");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate src/WinDeviceInspector.App from test base directory.");
    }

    private static string ResolveAppFilePath(params string[] relativeParts)
        => Path.Combine(new[] { ResolveAppDirectory() }.Concat(relativeParts).ToArray());

    private static IEnumerable<string> EnumerateProductionNonThemeXamlFiles()
    {
        var appDir = ResolveAppDirectory();
        return Directory.EnumerateFiles(appDir, "*.xaml", SearchOption.AllDirectories)
            .Where(p =>
            {
                var rel = Path.GetRelativePath(appDir, p);
                return !rel.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                       !rel.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                       !rel.StartsWith("Themes" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            })
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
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
    public void AllProductionXamlFiles_HaveZeroHardcodedHexOrNamedColors()
    {
        var files = EnumerateProductionNonThemeXamlFiles().ToList();
        Assert.True(files.Count >= 8, $"Expected at least 8 production XAML files (MainWindow + dialogs + App), found {files.Count}.");

        var violations = new List<string>();
        var namedColorRx = new Regex(@"(?:Foreground|Background|BorderBrush|Fill|Stroke|Color)=""(?:White|Black|Red|Green|Blue|Gray|LightGray|DarkGray|Yellow|Orange)""");
        foreach (var file in files)
        {
            var xaml = File.ReadAllText(file);
            // Parse with XDocument to verify well-formed XML/XAML
            _ = System.Xml.Linq.XDocument.Parse(xaml);
            var stripped = Regex.Replace(xaml, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
            var matches = Regex.Matches(stripped, @"#[0-9A-Fa-f]{6,8}\b");
            if (matches.Count > 0)
                violations.Add($"{Path.GetFileName(file)} [hex]: {string.Join(", ", matches.Select(m => m.Value))}");
            var namedMatches = namedColorRx.Matches(stripped);
            if (namedMatches.Count > 0)
                violations.Add($"{Path.GetFileName(file)} [named]: {string.Join(", ", namedMatches.Select(m => m.Value))}");
        }
        Assert.True(violations.Count == 0,
            $"Found hardcoded color(s) in production XAML (use DynamicResource brushes for SoftDark compatibility):{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [Fact]
    public void ModernTheme_KeyControlStyles_HaveZeroHardcodedNamedColors()
    {
        var theme = File.ReadAllText(ResolveAppFilePath("Themes", "ModernTheme.xaml"));
        _ = System.Xml.Linq.XDocument.Parse(theme);
        var stripped = Regex.Replace(theme, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
        var namedMatches = Regex.Matches(stripped, @"(?:Foreground|Background|BorderBrush|Value|Color)=""(?:White|Black|Red|Green|Blue|Gray|LightGray|DarkGray|Yellow|Orange)""");
        Assert.True(namedMatches.Count == 0,
            $"Found hardcoded named color(s) in ModernTheme.xaml: {string.Join(", ", namedMatches.Select(m => m.Value))}");

        // Ensure core controls used across MainWindow have explicit styles defined in ModernTheme.xaml
        foreach (var targetType in new[] { "MenuItem", "DataGrid", "DataGridColumnHeader", "DataGridRow", "DataGridCell", "TreeView", "TreeViewItem", "TextBox", "ProgressBar", "Button" })
        {
            Assert.Contains($"TargetType=\"{targetType}\"", theme);
        }
    }

    [Fact]
    public void EndUserLocalization_DoesNotLeakInternalTaskOrAuditIds()
    {
        var appDir = ResolveAppDirectory();
        var csFiles = Directory.EnumerateFiles(appDir, "*.cs", SearchOption.AllDirectories)
            .Where(p =>
            {
                var rel = Path.GetRelativePath(appDir, p);
                return !rel.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                       !rel.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            });
        var violations = new List<string>();
        foreach (var file in csFiles)
        {
            var code = Regex.Replace(File.ReadAllText(file), @"//[^\r\n]*", string.Empty);
            if (Regex.IsMatch(code, @"TASK-\d{4}|AUDIT-R\d|NOT VERIFIED"))
                violations.Add(Path.GetFileName(file));
        }
        Assert.True(violations.Count == 0, $"Internal task/audit IDs leaked into end-user App code: {string.Join(", ", violations)}");
    }

    [Fact]
    public void AppVersion_UsesSingleSourceOfTruthFromAssembly()
    {
        var appCs = File.ReadAllText(ResolveAppFilePath("App.xaml.cs"));
        Assert.Contains("GetApplicationVersion()", appCs);
        Assert.DoesNotMatch(@"""v1\.\d+\.\d+""", appCs);

        var vmText = File.ReadAllText(ResolveAppFilePath("ViewModels", "MainViewModel.cs"));
        Assert.Contains("App.GetApplicationVersion()", vmText);
        Assert.DoesNotMatch(@"""v1\.\d+\.\d+""", vmText);
    }

    [Fact]
    public void AllProductionXamlFiles_HaveZeroHardcodedCjkOutsideComments()
    {
        var files = EnumerateProductionNonThemeXamlFiles().ToList();
        Assert.True(files.Count >= 8);

        var violations = new List<string>();
        foreach (var file in files)
        {
            var xaml = File.ReadAllText(file);
            var stripped = Regex.Replace(xaml, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
            var linesWithCjk = stripped.Split('\n')
                .Select((line, idx) => (Line: idx + 1, Text: line.Trim()))
                .Where(x => Regex.IsMatch(x.Text, @"[\u4e00-\u9fff]"))
                .ToList();
            foreach (var hit in linesWithCjk)
                violations.Add($"{Path.GetFileName(file)}:L{hit.Line}: {hit.Text}");
        }
        Assert.True(violations.Count == 0,
            $"Found hardcoded CJK text in production XAML (move to UiLocalizer):{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [Fact]
    public void ModernTheme_HasZeroHardcodedHexColorsOutsidePaletteBrushDeclarations()
    {
        var theme = File.ReadAllText(ResolveAppFilePath("Themes", "ModernTheme.xaml"));
        var stripped = Regex.Replace(theme, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
        var violations = new List<string>();
        var lines = stripped.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            // Allow only top-level palette brush declarations: <SolidColorBrush x:Key="...Brush" Color="#..."/>
            if (Regex.IsMatch(line, @"^<SolidColorBrush\s+x:Key=""\w+Brush""\s+Color=""#[0-9A-Fa-f]{6,8}""\s*/>$"))
                continue;
            var matches = Regex.Matches(line, @"#[0-9A-Fa-f]{6,8}\b");
            if (matches.Count > 0)
                violations.Add($"ModernTheme.xaml:L{i + 1}: {line}");
        }
        Assert.True(violations.Count == 0,
            $"Found hardcoded hex color(s) inside ModernTheme.xaml styles (use DynamicResource brushes for SoftDark):{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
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

    [Fact]
    public void Docs_XpBinaryVersion_NeverClaimsFlagshipVersionLine()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(ResolveAppDirectory(), "..", ".."));
        foreach (var rel in new[] { "README.md", "README.en.md", Path.Combine("legacy", "WinDeviceInspector-XP", "README.md") })
        {
            var full = Path.Combine(repoRoot, rel);
            Assert.True(File.Exists(full), $"Expected doc file missing: {rel}");
            var text = File.ReadAllText(full);
            Assert.DoesNotMatch(@"WinDeviceInspector-XP\.exe\s*\(v1\.3\.\d+\)", text);
            Assert.Contains("v1.2.0-legacy-rc8", text);
        }
    }
}
