using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PoeRedux.Models;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using PoeRedux.Views;
using System.Reflection;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>What a screen reader is told, and moving with the keyboard, in the real window without a screen. The SP rules are in docs/product/parts.</summary>
[Collection(Window)]
public sealed class SpokenTests(SpokenTests.Session session)
{
    /// <summary>The collection of all tests that open the real window. A second session in the same process overflows the stack.</summary>
    public const string Window = "window";

    [CollectionDefinition(Window)]
    public sealed class WindowTests : ICollectionFixture<Session>;

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    /// <summary>One for all of these tests: it starts the whole of Avalonia.</summary>
    public sealed class Session : IAsyncDisposable
    {
        // The texts of the windows listen for the language until the memory is cleaned. A later test changes it on another
        // thread, which they would not survive, so what these tests added is taken away with it.
        private static readonly FieldInfo Listeners = typeof(Phrase).GetField(nameof(Phrase.LanguageChanged), BindingFlags.Static | BindingFlags.NonPublic)!;
        private readonly object? _listenedBefore = Listeners.GetValue(null);
        private readonly HeadlessUnitTestSession _session = HeadlessUnitTestSession.StartNew(typeof(SpokenTests));

        /// <param name="path">The saved game file: without one, the setup is open.</param>
        public Task Run(Action<MainWindow, MainWindowViewModel> test, UiMode mode = UiMode.Advanced, string? path = "/no/Content.ggpk") => _session.Dispatch(() =>
        {
            var folder = Directory.CreateTempSubdirectory("poeredux-spoken-").FullName;
            AppSettings.FilePath = Path.Combine(folder, "settings.json");
            RunLog.LogDirectory = Path.Combine(folder, "Logs");
            BackupStore.BackupDirectory = Path.Combine(folder, "Backups");
            MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
            var settings = new AppSettings { Mode = mode };
            foreach (var game in Enum.GetValues<PoeGame>())
                settings.For(game).Path = path ?? "";
            settings.Save();
            var vm = new MainWindowViewModel(checkForUpdate: false, checkOodle: () => null);
            var window = new MainWindow { DataContext = vm };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                test(window, vm);
            }
            finally
            {
                window.Close();
                Directory.Delete(folder, true);
            }
            return true;
        }, TestContext.Current.CancellationToken);

        public async ValueTask DisposeAsync()
        {
            await _session.DisposeAsync();
            Listeners.SetValue(null, _listenedBefore);
        }
    }

    private static IEnumerable<Control> Controls(Visual root) => root.GetSelfAndVisualDescendants().OfType<Control>()
        .Where(c => c is { Focusable: true, IsEffectivelyVisible: true } and not TopLevel);

    private static string NameOf(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName();

    // A control without a name of its own can be called by its type or that of its content.
    private static void AssertNamed(Visual root, string place)
    {
        Dispatcher.UIThread.RunJobs();
        var controls = Controls(root).ToList();
        Assert.NotEmpty(controls);
        Assert.Empty(controls.Select(c => (Control: c, Name: NameOf(c)))
            .Where(x => string.IsNullOrWhiteSpace(x.Name) || x.Name.Contains("Avalonia.") || x.Name.Contains("PoeRedux."))
            .Select(x => $"{place}: {x.Control.GetType().Name} {x.Control.Name} '{x.Name}' ({ToolTip.GetTip(x.Control)})").Distinct());
    }

    [Theory]
    [InlineData(PoeGame.PoE1)]
    [InlineData(PoeGame.PoE2)]
    public Task Every_control_that_can_have_the_focus_has_a_name(PoeGame game) => session.Run((window, vm) => // SP-1, SP-5
    {
        (vm.IsPoe1, vm.IsPoe2) = (game == PoeGame.PoE1, game == PoeGame.PoE2);
        Assert.Equal(game, vm.Game);
        foreach (var item in vm.Groups.SelectMany(g => g.Items))
        {
            vm.Current = item;
            if (item.Settings is ColorModsViewModel mods)
                mods.ShowLines([new ModLine("a", "Monsters are fast", "A"), new ModLine("b", "Monsters are slow", "B")]);
            AssertNamed(window, item.Name);
            // What opens from the panel, each kind once. The list of installs has its own test: it is filled later.
            foreach (var button in window.GetVisualDescendants().OfType<Button>().Where(b => b is { Flyout: Flyout, IsEffectivelyVisible: true, Name: not "InstallsButton" }).DistinctBy(b => b.Classes.ToString()).ToList())
            {
                button.Flyout!.ShowAt(button);
                Dispatcher.UIThread.RunJobs();
                AssertNamed((Control)((Flyout)button.Flyout).Content!, $"{item.Name}, {NameOf(button)}");
                button.Flyout.Hide();
            }
        }
    });

    [Fact]
    public Task The_setup_can_be_used_without_seeing_it() => session.Run((window, vm) => // SP-1, SP-4
    {
        Assert.True(vm.ShowsSetup);
        AssertNamed(window, "setup");
        Assert.StartsWith("SetupArea", Press(window), StringComparison.Ordinal);
    }, path: null);

    [Fact]
    public Task The_basic_view_can_be_used_without_seeing_it() => session.Run((window, vm) => // SP-1, SP-4
    {
        Assert.True(vm.IsBasic);
        AssertNamed(window, "basic");
        Assert.StartsWith("BasicArea", Press(window), StringComparison.Ordinal);
    }, mode: UiMode.Basic);

    // Presses F6 and says in which part the focus is then, and on what.
    private static string Press(MainWindow window, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(Key.F6, modifiers, PhysicalKey.F6, null);
        Dispatcher.UIThread.RunJobs();
        var focused = (Visual)window.FocusManager!.GetFocusedElement()!;
        var area = focused.GetVisualAncestors().OfType<Control>().First(c => c.Name?.EndsWith("Area", StringComparison.Ordinal) == true || c.Name == "StatusBar");
        return $"{area.Name}: {NameOf((Control)focused)}";
    }

    [Fact]
    public Task Each_install_in_the_list_has_a_name() => session.Run((window, vm) => // SP-1, SP-5
    {
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "InstallsButton");
        button.Flyout!.ShowAt(button);
        // The list is made on another thread and must not replace the one below.
        Assert.True(SpinWait.SpinUntil(() =>
        {
            Dispatcher.UIThread.RunJobs();
            return vm.InstallsNote.English.StartsWith("No install", StringComparison.Ordinal);
        }, TimeSpan.FromSeconds(30)));
        var (first, second) = (Path.Combine("games", "one"), Path.Combine("games", "two"));
        vm.KnownInstalls = [.. new[] { first, second }.Select(f => new KnownInstall(Path.Combine(f, "Content.ggpk"), false, true, false, true, false))];
        var content = (Control)((Flyout)button.Flyout).Content!;
        AssertNamed(content, "installs");
        var names = Controls(content).Select(NameOf).ToList();
        Assert.All((string[])[first, second, $"Take {first} off this list", $"Take {second} off this list"], name => Assert.Single(names, name));
        button.Flyout.Hide();
    });

    [Fact]
    public Task The_window_and_the_game_file_have_names() => session.Run((window, vm) => // SP-1
    {
        var names = Controls(window).Select(NameOf).ToList();
        Assert.All((string[])["Change the game file", "Minimize", "Maximize", "Close"], name => Assert.Single(names, name));
        Assert.All((string[])["All on: Info", "All on: Scene", "All on: Effects"], name => Assert.Single(names, name));

        window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Restore", Controls(window).Select(NameOf));
    });

    [Fact]
    public Task Dialogs_and_the_search_have_names() => session.Run((window, vm) => // SP-5
    {
        foreach (var dialog in (Window[])[new ConfirmDialog("Title", "Message", "Yes", "No"), new ReportDialog("Report", () => { }), new AboutDialog(), ProfilesTests.Dialog(), QuickApplyTests.Dialog()])
        {
            dialog.Show();
            AssertNamed(dialog, dialog.GetType().Name);
            dialog.Close();
        }
        vm.ShowSearch(PatchSearch.Start("game/_.index.bin", ["camera", "corpse"]));
        AssertNamed(window, "search");
        vm.ShowSearch(null);
    });

    [Fact]
    public Task The_result_is_announced_and_the_stages_are_not() => session.Run((window, vm) => // SP-2, SP-3
    {
        var line = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "SpokenLine");
        var peer = ControlAutomationPeer.CreatePeerForElement(line);
        Assert.Equal(AutomationLiveSetting.Polite, peer.GetLiveSetting());
        var told = new List<string>();
        peer.PropertyChanged += (_, e) =>
        {
            if (e.Property == AutomationElementIdentifiers.NameProperty)
                told.Add((string)e.NewValue!);
        };

        void RunWith(Notice notice)
        {
            vm.IsBusy = true;
            foreach (var stage in (string[])["Reading index…", "Checking 1/3", "Checking 2/3", "Writing 1/1"])
            {
                vm.Stage = Phrase.Raw(stage);
                Dispatcher.UIThread.RunJobs();
            }
            vm.Notice = notice;
            vm.IsBusy = false;
            Dispatcher.UIThread.RunJobs();
        }
        RunWith(new Notice(NoticeKind.Success, Phrase.Raw("Applied 1 patch")));
        RunWith(new Notice(NoticeKind.Success, Phrase.Raw("Applied 1 patch"))); // the same result again is told again
        RunWith(new Notice(NoticeKind.Warning, Phrase.Raw("Nothing found")));
        RunWith(new Notice(NoticeKind.Error, Phrase.Raw("No room")));

        Assert.Equal(["Working", "Applied 1 patch", "Working", "Applied 1 patch", "Working", "Warning: Nothing found", "Working", "Error: No room"], told);
    });

    [Fact]
    public Task F6_moves_between_the_parts_of_the_window() => session.Run((window, vm) => // SP-4
    {
        string Press(RawInputModifiers modifiers = RawInputModifiers.None) => SpokenTests.Press(window, modifiers);
        // Something in the status bar that can have the focus, without a game.
        vm.Notice = new Notice(NoticeKind.Error, Phrase.Raw("No room"));
        vm.Current = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == "corpse");
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("PatchArea: Corpses", Press());
        Assert.Equal("PanelArea: Use Corpses", Press());
        Assert.Equal("StatusBar: Copy report", Press());
        Assert.Equal("PatchArea: Corpses", Press());
        Assert.Equal("StatusBar: Copy report", Press(RawInputModifiers.Shift));
        Assert.Equal("PanelArea: Use Corpses", Press(RawInputModifiers.Shift));

        // Each part remembers where the focus was.
        Controls(window).Single(c => NameOf(c) == "Show the game files this patch changes").Focus();
        Press();
        Assert.Equal("PanelArea: Show the game files this patch changes", Press(RawInputModifiers.Shift));

        // The patches are off during a search, and its bar is there.
        vm.ShowSearch(PatchSearch.Start("game/_.index.bin", ["corpse"]));
        Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("SearchArea", Press(), StringComparison.Ordinal);
        vm.ShowSearch(null);
    });
}
