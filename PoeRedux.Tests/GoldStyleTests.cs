using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PoeRedux.Models;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using PoeRedux.Views;
using System.Text.RegularExpressions;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>The look of FunGaming VN. The GS and SY rules are in docs/product/parts and docs/design/ui-ux-design.md.</summary>
[Collection(SpokenTests.Window)]
public sealed partial class GoldStyleTests(SpokenTests.Session session)
{
    private const double Readable = 4.5; // SY-2

    private static double Light(Color c)
    {
        static double Part(byte b) => b / 255.0 is var v && v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        var (x, y) = (Light(a), Light(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    // Every color a brush shows: text on a gradient has to be readable over its whole width.
    private static Color[] ColorsOf(IBrush? brush) => brush switch
    {
        ISolidColorBrush { Color.A: > 0 } solid => [solid.Color],
        IGradientBrush gradient => [.. gradient.GradientStops.Select(s => s.Color)],
        _ => [],
    };

    [Theory]
    [InlineData("TextBrush", "StageBrush DeepBrush PanelBrush FloatingBrush RaisedBrush HairlineBrush AccentDeepBrush")]
    [InlineData("SecondaryTextBrush", "StageBrush DeepBrush PanelBrush FloatingBrush RaisedBrush AccentDeepBrush")]
    [InlineData("MutedTextBrush", "StageBrush DeepBrush PanelBrush FloatingBrush RaisedBrush AccentDeepBrush")]
    [InlineData("AccentBrush", "StageBrush DeepBrush PanelBrush FloatingBrush RaisedBrush AccentDeepBrush AccentMutedBrush")]
    [InlineData("WarningBrush", "StageBrush PanelBrush FloatingBrush RaisedBrush AccentDeepBrush WarningDeepBrush")]
    [InlineData("DangerBrush", "StageBrush PanelBrush FloatingBrush RaisedBrush")]
    [InlineData("SuccessBrush", "StageBrush PanelBrush FloatingBrush RaisedBrush")]
    [InlineData("AccentInkBrush", "PrimaryBrush PrimaryHoverBrush AccentBrush AccentHoverColor AccentPressedColor")]
    [InlineData("DeepBrush", "DangerBrush")] // Close under the pointer
    public Task Text_can_be_read_on_every_ground_it_is_used_on(string text, string grounds) => session.Run((window, _) => // GS-2, SY-2
    {
        Color[] Of(string key) => window.FindResource(key) switch { Color c => [c], IBrush b => ColorsOf(b), _ => [] };
        var ink = Assert.Single(Of(text));
        foreach (var ground in grounds.Split(' '))
        {
            var colors = Of(ground);
            Assert.NotEmpty(colors);
            Assert.All(colors, c => Assert.True(Contrast(ink, c) >= Readable, $"{text} on {ground} {c}: {Contrast(ink, c):0.00}"));
        }
    });

    // What is really behind a text: the nearest parent that paints.
    private static Color[] GroundOf(Visual text) => text.GetVisualAncestors().Select(v => ColorsOf(v switch
    {
        Border b => b.Background,
        ContentPresenter p => p.Background,
        Panel p => p.Background,
        TopLevel t => t.Background,
        _ => null,
    })).FirstOrDefault(c => c.Length > 0) ?? [];

    // What is off is dimmed on purpose, and the lines of the game have the player's own colors.
    private static bool IsForReading(TextBlock text) => text is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true }
        && !string.IsNullOrWhiteSpace(text.Text ?? text.Inlines?.Text)
        && text.GetSelfAndVisualAncestors().All(v => v.Opacity == 1)
        && text.DataContext is not ModLineViewModel && !text.Classes.Contains("tooltipline") && !text.Classes.Contains("example");

    private static int CheckTexts(Visual root, string place)
    {
        Dispatcher.UIThread.RunJobs();
        var texts = root.GetVisualDescendants().OfType<TextBlock>().Where(IsForReading).ToList();
        foreach (var text in texts)
        {
            var ground = GroundOf(text);
            Assert.NotEmpty(ground);
            IBrush?[] inks = [text.Foreground, .. (text.Inlines ?? []).OfType<Run>().Select(r => r.Foreground)];
            foreach (var ink in inks.SelectMany(ColorsOf))
                Assert.All(ground, g => Assert.True(Contrast(ink, g) >= Readable, $"{place}: '{text.Text ?? text.Inlines?.Text}' {ink} on {g}: {Contrast(ink, g):0.00}"));
        }
        return texts.Count;
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public Task Every_text_of_Advanced_can_be_read(PoeGame game) => session.Run((window, vm) => // GS-2
    {
        (vm.IsPoe1, vm.IsPoe2) = (game == PoeGame.PoE1, game == PoeGame.PoE2);
        foreach (var item in vm.Groups.SelectMany(g => g.Items))
        {
            item.IsSelected = true;
            vm.Current = item;
            Assert.True(CheckTexts(window, item.Name) > 20);
        }
        foreach (var kind in Enum.GetValues<NoticeKind>())
        {
            vm.Notice = new Notice(kind, Phrase.Raw("A result"));
            CheckTexts(window, kind.ToString());
        }
    });

    [Fact]
    public Task Every_text_of_Basic_can_be_read() => session.Run((window, _) => Assert.True(CheckTexts(window, "basic") > 20), mode: UiMode.Basic); // GS-2

    [Fact]
    public Task Every_text_of_the_setup_and_the_dialogs_can_be_read() => session.Run((window, vm) => // GS-2
    {
        Assert.True(CheckTexts(window, "step 1") > 5);
        vm.ChooseGameCommand.Execute(vm.Game);
        Assert.True(CheckTexts(window, "step 2") > 5);
        // The theme would draw the hint of an empty field at half strength, and the check above passes over what is dimmed.
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Name == "PART_Placeholder" && IsForReading(t));
        Directory.CreateDirectory(RunLog.LogDirectory);
        foreach (var (name, end) in new[] { ("2026-12-24_14-05-01 apply PoE1", "Done"), ("2026-12-23_21-00-00 restore PoE2", "Failed") })
            File.WriteAllLines(Path.Combine(RunLog.LogDirectory, name + ".log"), ["14:05:01.001 The last line says how this ended.", "14:05:09.000 ended: " + end]);
        var runs = RunLog.Recent();
        Assert.Equal(2, runs.Count());
        foreach (var dialog in (Window[])[new LogsDialog(new LogsViewModel(runs, [], vm.MakeReport, null), _ => { }), new ConfirmDialog("Title", "Message", "Yes", "No"), new ReportDialog("Report", () => { }), new AboutDialog(), ProfilesTests.Dialog(), QuickApplyTests.Dialog()])
        {
            dialog.Show();
            Assert.True(CheckTexts(dialog, dialog.GetType().Name) > 2);
            dialog.Close();
        }
    }, path: null);

    [Fact]
    public Task An_update_in_a_narrow_window_leaves_room_for_the_path() => session.Run((window, vm) => // HD-2
    {
        Control Named(string name) => window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
        window.Width = 1000;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named("BrandName").IsVisible);
        vm.OfferUpdate(new(true, "v1.2.5", "v1.2.4", null));
        Dispatcher.UIThread.RunJobs();
        Assert.False(Named("BrandName").IsVisible);
        window.Width = 1200;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named("BrandName").IsVisible);
    });

    [Fact]
    public Task The_credit_and_the_license_are_in_the_app() => session.Run((_, _) => // GS-4
    {
        var about = new AboutDialog();
        about.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(about.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Based on PoeRedux by Gineticus");
        var license = about.GetVisualDescendants().OfType<TextBox>().Single().Text!;
        Assert.Equal(File.ReadAllText(Path.Combine(Root(), "LICENSE")), license);
        Assert.Contains("Copyright (c) 2026 Gineticus", license);
        about.Close();
    });

    [Fact]
    public void The_exe_and_the_folders_keep_their_name() // GS-5
    {
        var project = File.ReadAllText(Path.Combine(Root(), "PoeRedux.Shell", "PoeRedux.Shell.csproj"));
        Assert.Contains("<AssemblyName>PoeRedux</AssemblyName>", project);
    }

    [Fact]
    public void All_colors_are_in_one_file() // GS-1
    {
        var shell = Path.Combine(Root(), "PoeRedux.Shell");
        var found = Directory.EnumerateFiles(Path.Combine(shell, "Views")).Append(Path.Combine(shell, "Styles", "Theme.axaml"))
            .SelectMany(f => (f.EndsWith(".cs", StringComparison.Ordinal) ? ColorInCode() : ColorInView()).Matches(File.ReadAllText(f))
                .Select(m => $"{Path.GetFileName(f)}: {m.Value}"));
        Assert.Empty(found);
    }

    [GeneratedRegex("""="#[0-9A-Fa-f]{3,8}"|(?:Background|Foreground|Fill|Stroke|BorderBrush)="(?!Transparent")[A-Z]\w*"|Property="(?:Background|Foreground|Fill|Stroke|BorderBrush)" Value="(?!Transparent")[A-Z]\w*"|\bColor="[A-Z]\w*" """)]
    private static partial Regex ColorInView();

    // White is what a color field holds before it gets the player's color, and FromRgb makes that color.
    [GeneratedRegex(@"Color\.Parse\(|Brushes\.(?!Transparent)\w+|\bColors\.(?!White\b)\w+")]
    private static partial Regex ColorInCode();

    [GeneratedRegex("""(Accent|RegionColor|ChromeMediumLow|ChromeMedium|BaseHigh|BaseMedium|ErrorText)="(#\w{6})" """)]
    private static partial Regex ThemeColor();

    [Fact]
    public void The_theme_repeats_the_palette() // GS-1: it cannot read the resources, so a change could miss it
    {
        var app = File.ReadAllText(Path.Combine(Root(), "PoeRedux.Shell", "App.axaml"));
        var theme = ThemeColor().Matches(app.Replace("\r", "", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal) + " ").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        Assert.Equal(7, theme.Count);
        foreach (var (name, key) in new[] { ("Accent", "Accent"), ("RegionColor", "Stage"), ("ChromeMediumLow", "Panel"), ("ChromeMedium", "Raised"),
            ("BaseHigh", "Text"), ("BaseMedium", "SecondaryText"), ("ErrorText", "Danger") })
            Assert.Contains($"<Color x:Key=\"{key}Color\">{theme[name]}</Color>", app);
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "PoeRedux.slnx")))
            folder = folder.Parent!;
        return folder.FullName;
    }
}
