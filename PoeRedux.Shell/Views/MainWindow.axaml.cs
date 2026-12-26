using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using System.ComponentModel;
using System.Diagnostics;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Views;

public partial class MainWindow : Window, IWindowServices
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not MainWindowViewModel vm)
                return;
            vm.Window = this;
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(MainWindowViewModel.StatusText) or nameof(MainWindowViewModel.HasDetails) or "")
                    FitStatus();
                if (e.PropertyName == "") // the language
                    ShowWindowState();
                if (e.PropertyName is nameof(MainWindowViewModel.UpdateText) or nameof(MainWindowViewModel.ShowsSetup) or "")
                    FitBrand();
                if (e.PropertyName == nameof(MainWindowViewModel.IsBusy) && vm.IsBusy)
                    DetailsButton.Flyout?.Hide();
            };
            Taskbar = new TaskbarProgress(vm, new WindowsTaskbarButton(() => TryGetPlatformHandle()?.Handle ?? 0),
                () => (IsActive && WindowState != WindowState.Minimized) || OwnedWindows.Any(w => w.IsActive));
            FitToScreen(vm.WindowSize, vm.WindowPlace);
            FitBrand();
        };
        AddHandler(KeyDownEvent, OnAreaKey, RoutingStrategies.Tunnel);
        StatusArea.SizeChanged += (_, _) => FitStatus();
        SizeChanged += (_, _) =>
        {
            FitBrand();
            KeepPlace();
        };
        Closing += OnClosing;
        Opened += (_, _) => MatchTitleBar();
        Opened += (_, _) => StartTrail();
        Closed += (_, _) => _rest.Stop();
        PositionChanged += (_, _) => KeepPlace();
        Screens.Changed += (_, _) => KeepPlace();
        _rest.Tick += (_, _) =>
        {
            _rest.Stop();
            LookAtPlace();
        };
        Activated += (_, _) =>
        {
            Taskbar?.Seen();
            ViewModel?.LookAgain();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty)
                return;
            if (WindowState == WindowState.Minimized)
                _beforeMinimized = e.GetOldValue<WindowState>();
            KeepPlace();
            ShowWindowState();
        };
    }

    /// <summary>What the button on the taskbar shows.</summary>
    public TaskbarProgress? Taskbar { get; private set; }

    // Escape is Back in the setup (SW-4). An open menu or list takes the key first.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e is { Handled: false, Key: Key.Escape } && ViewModel is { } vm && vm.LeaveSetupCommand.CanExecute(null))
        {
            vm.LeaveSetupCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>From this width on, the name, the path and the button for an update fit side by side.</summary>
    private const double RoomForAll = 1100;

    // In a narrow window with an update, the name beside the mark would leave no room for the path of the game file.
    private void FitBrand() => BrandName.IsVisible = Bounds.Width >= RoomForAll || ViewModel is not { UpdateText: not null, ShowsSetup: false };

    // Measures the whole text against the room without the Details button, so that the button cannot change the answer.
    private void FitStatus()
    {
        const double rounding = 4;
        if (ViewModel is not { } vm || StatusArea.Bounds.Width <= 0)
            return;
        var room = Math.Max(0, StatusArea.Bounds.Width - StatusLine.Bounds.X - rounding);
        using var layout = new TextLayout(vm.StatusText, new Typeface(StatusLine.FontFamily, StatusLine.FontStyle, StatusLine.FontWeight),
            StatusLine.FontSize, null, textWrapping: TextWrapping.Wrap, maxWidth: room);
        vm.StatusFits = layout.TextLines.Count <= StatusLine.MaxLines;
        DetailsButton.Measure(Size.Infinity);
        StatusLine.MaxWidth = Math.Max(0, room - (vm.HasDetails ? DetailsButton.DesiredSize.Width : 0));
    }

    // Where the focus was in each part of the window, for F6.
    private readonly Dictionary<Control, IInputElement> _lastIn = [];

    // F6 goes to the next part of the window and Shift+F6 to the one before (SP-4). A part without anything to focus, as
    // the patches during a run, is passed over.
    private void OnAreaKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F6 || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift))
            return;
        e.Handled = true;
        Control[] areas = [SetupArea, SearchArea, BasicArea, PatchArea, PanelArea, StatusBar];
        var focused = FocusManager?.GetFocusedElement();
        var now = focused is Visual v ? Array.FindIndex(areas, a => a.IsVisualAncestorOf(v)) : -1;
        if (now >= 0)
            _lastIn[areas[now]] = focused!;
        var back = e.KeyModifiers == KeyModifiers.Shift;
        for (var step = 1; step <= areas.Length; step++)
        {
            // From the title bar, forward starts with the first part and back with the last.
            var area = areas[now < 0 ? (back ? areas.Length - step : step - 1) : (now + (back ? areas.Length - step : step)) % areas.Length];
            if (area.IsEffectivelyVisible && FocusIn(area))
                return;
        }
    }

    private bool FocusIn(Control area)
    {
        static bool Can(InputElement c) => c is { Focusable: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true };
        var target = _lastIn.GetValueOrDefault(area) is InputElement last && area.IsVisualAncestorOf(last) && Can(last) ? last
            // In the list of patches, the one that is shown.
            : area.GetVisualDescendants().OfType<RadioButton>().FirstOrDefault(r => area == PatchArea && r.IsChecked == true && Can(r))
            ?? area.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(Can);
        return target?.Focus(NavigationMethod.Tab) ?? false;
    }

    private WindowState _beforeMinimized;

    /// <summary>Shows the window again as it was, in front of the others. The user started PoeRedux a second time.</summary>
    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized)
            WindowState = _beforeMinimized;
        // An open question blocks the window, so that comes to the front with it.
        (OwnedWindows.LastOrDefault(w => w.IsVisible) ?? this).Activate();
    }

    // The size the window opened with, and the one it had before it was maximized.
    private WindowSize _opened = new(0, 0, false);
    private WindowSize _normal = new(0, 0, false);

    // The saved place and its screen that the window opens with, if any.
    private WindowPlace? _openedAt;
    private ScreenArea? _openedOn;

    // Where the window was last while neither maximized nor minimized, and the screen that it is maximized on. Both stay
    // while it is minimized: Windows puts it far outside then.
    private WindowPlace? _normalAt;
    private ScreenArea? _maximizedOn;

    // From the first look at the open window on.
    private WindowTrail? _trail;

    // When a monitor goes, the news of it and the move of the window come in any order. This waits for both.
    private readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromSeconds(1) };

    private static ScreenArea Area(Avalonia.Platform.Screen s) =>
        new(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling, s.IsPrimary);

    // Before the window is shown, so that it is also centered with this size.
    private void FitToScreen(WindowSize? saved, WindowPlace? place)
    {
        _opened = saved ?? new(Width, Height, false);
        // Without a screen that shows the place, the window opens in the middle of the main one (WP-2).
        var found = place?.ScreenIn(Screens.All.Select(Area), _opened.Width);
        if ((found ?? ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is { } main ? Area(main) : null)) is { } screen)
        {
            var (freeWidth, freeHeight) = (screen.Width / screen.Scaling, screen.Height / screen.Scaling);
            _opened = _opened.Fit(MinWidth, MinHeight, freeWidth, freeHeight);
            MinWidth = Math.Min(MinWidth, freeWidth);
            MinHeight = Math.Min(MinHeight, freeHeight);
        }
        _normal = _opened;
        if (found is not null)
        {
            // Before the size, which Windows counts in the units of the screen that the window is on.
            _openedOn = found;
            _openedAt = place!.Within(found, _opened.Width);
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new(_openedAt.X, _openedAt.Y);
        }
        (Width, Height) = (_opened.Width, _opened.Height);
        if (_opened.Maximized)
            WindowState = WindowState.Maximized;
    }

    // The window was hidden while it got its place, and then Windows can still count it to another screen with another
    // scaling: it opens too large there, or maximized on the wrong one (WP-3).
    private void StartTrail()
    {
        if (_openedOn is { } want && Screens.ScreenFromWindow(this) is { } has
            && (!want.IsSameScreen(Area(has)) || Math.Abs(DesktopScaling - want.Scaling) > 0.01))
            MoveTo(want, _openedAt!);
        // After the second step of MoveTo.
        Dispatcher.UIThread.Post(() =>
        {
            _trail = new(ViewModel?.WindowPlace, _openedAt);
            LookAtPlace();
        }, DispatcherPriority.Background);
    }

    // First with the pixels that the window should have, so that most of it is on that screen and Windows changes the
    // scaling. Then with the size in units of the new scaling.
    private void MoveTo(ScreenArea screen, WindowPlace place)
    {
        var (minWidth, minHeight, by) = (MinWidth, MinHeight, screen.Scaling / DesktopScaling);
        WindowState = WindowState.Normal;
        (MinWidth, MinHeight) = (0, 0);
        (Width, Height) = (_opened.Width * by, _opened.Height * by);
        Position = new(place.X, place.Y);
        Dispatcher.UIThread.Post(() =>
        {
            (Width, Height) = (_opened.Width, _opened.Height);
            (MinWidth, MinHeight) = (minWidth, minHeight);
            Position = new(place.X, place.Y);
            if (_opened.Maximized)
                WindowState = WindowState.Maximized;
        }, DispatcherPriority.Normal);
    }

    // Windows moves the window before it says that it is maximized or minimized, so this looks a moment later.
    private void KeepPlace() => Dispatcher.UIThread.Post(() =>
    {
        if (!IsVisible || _trail is null)
            return;
        ReadPlace();
        _rest.Stop();
        _rest.Start();
    }, DispatcherPriority.Background);

    private void ReadPlace()
    {
        if (WindowState == WindowState.Normal)
        {
            _normalAt = new(Position.X, Position.Y);
            _normal = new(ClientSize.Width, ClientSize.Height, false);
            _maximizedOn = null;
        }
        else if (WindowState == WindowState.Maximized && Screens.ScreenFromWindow(this) is { } screen)
            _maximizedOn = Area(screen);
    }

    private void LookAtPlace()
    {
        ReadPlace();
        _trail?.Look(_normalAt, IsMaximized ? _maximizedOn : null, Screens.All.Select(Area), _normal.Width, _normal.Height);
    }

    // Also while it is minimized and would come back maximized.
    private bool IsMaximized => (WindowState == WindowState.Minimized ? _beforeMinimized : WindowState) == WindowState.Maximized;

    // Null while the user has not changed the size: a window that was made to fit a small screen
    // must not stay small on a larger one.
    private WindowSize? SizeToSave(WindowSize? saved)
    {
        var now = _normal with { Maximized = IsMaximized };
        // Scaled sizes are rounded to whole pixels.
        var same = Math.Abs(now.Width - _opened.Width) < 2 && Math.Abs(now.Height - _opened.Height) < 2;
        return !same ? now
            : now.Maximized == _opened.Maximized ? saved
            : (saved ?? now) with { Maximized = now.Maximized };
    }

    // Windows 11 draws the title bar in the stage color with light text; older Windows ignore the request
    // and keep their own dark title bar.
    private void MatchTitleBar()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || TryGetPlatformHandle()?.Handle is not { } hwnd)
            return;
        var caption = ColorRef("StageColor");
        var text = ColorRef("TextColor");
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int)); // DWMWA_CAPTION_COLOR
        DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int)); // DWMWA_TEXT_COLOR
    }

    // Windows wants 0x00BBGGRR.
    private int ColorRef(string key) => this.FindResource(key) is Color c ? c.B << 16 | c.G << 8 | c.R : 0;

    // The window draws its own title bar (WindowDecorations="BorderOnly"): Avalonia's drawn title printed over the
    // window's name and its full screen button over Browse.
    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.ClickCount == 1)
            BeginMoveDrag(e);
    }

    private void OnTitleBarDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (!OnControl(e.Source))
            ToggleMaximized();
    }

    private void OnInstallsOpening(object? sender, EventArgs e) => _ = (DataContext as MainWindowViewModel)?.ListInstallsAsync();

    // Not a command of the button: closing the list takes the button out of the window before a command would run.
    private void OnInstallChosen(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: Services.KnownInstall install })
            (DataContext as MainWindowViewModel)?.UseInstallCommand.Execute(install);
        InstallsButton.Flyout?.Hide();
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => ToggleMaximized();

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void ToggleMaximized()
    {
        if (WindowState == WindowState.Normal)
            _normal = new(ClientSize.Width, ClientSize.Height, false);
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void ShowWindowState()
    {
        var maximized = WindowState == WindowState.Maximized;
        MaximizeIcon.Data = Geometry.Parse(maximized ? "M2.5,0.5 H9.5 V7.5 M0.5,2.5 H7.5 V9.5 H0.5 Z" : "M0.5,0.5 H9.5 V9.5 H0.5 Z");
        var says = (maximized ? T("Restore") : T("Maximize")).ToString();
        ToolTip.SetTip(MaximizeButton, says);
        AutomationProperties.SetName(MaximizeButton, says);
    }

    /// <summary>The pointer is on a button, a text box or another control of the title bar, not on its empty part.</summary>
    private static bool OnControl(object? source) =>
        source is Visual visual && visual.GetSelfAndVisualAncestors().Any(v => v is Button or TextBox or RadioButton);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (ViewModel is not { } vm)
            return;
        if (vm.IsChecking)
            vm.StopCheck(); // it only reads
        // Closing now could stop the game index save half way.
        else if (vm.IsBusy && !vm.IsDownloading)
        {
            e.Cancel = true;
            _ = AskToStopAsync(vm);
            return;
        }
        SaveState();
    }

    public void SaveState()
    {
        if (ViewModel is not { } vm)
            return;
        LookAtPlace();
        vm.WindowSize = SizeToSave(vm.WindowSize);
        if (_trail is not null)
            vm.WindowPlace = _trail.Saved;
        vm.SaveSettings();
    }

    public async Task<string?> PickGameFileAsync(string? startFolder)
    {
        IStorageFolder? start = null;
        if (startFolder is not null && Directory.Exists(startFolder))
            start = await StorageProvider.TryGetFolderFromPathAsync(startFolder);

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("Choose the game file"),
            AllowMultiple = false,
            SuggestedStartLocation = start,
            FileTypeFilter =
            [
                new FilePickerFileType(T("Content.ggpk or _.index.bin")) { Patterns = ["*.ggpk", "*.bin"] },
            ],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }


    private bool _asksToStop;

    // Closing during a run: stop it first, or wait while the game file is saved (CA-4).
    private async Task AskToStopAsync(MainWindowViewModel vm)
    {
        if (_asksToStop)
            return;
        if (!vm.CanCancel)
        {
            vm.SayWait();
            return;
        }
        _asksToStop = true;
        try
        {
            if (!await ConfirmAsync(T("Stop and close?"), MainWindowViewModel.StopQuestion, T("Stop and close"), T("Go on")))
                return;
            await vm.StopRunAsync();
        }
        finally { _asksToStop = false; }
        Close();
    }

    public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel)
    {
        // Before the question opens: it can count as active at once.
        Taskbar?.Asking();
        return Asks(new ConfirmDialog(title, message, confirm, cancel)).ShowDialog<bool>(this);
    }

    public async Task<UpdateAnswer> AskUpdateAsync(UpdateQuestion question) =>
        await Asks(new UpdateDialog(question)).ShowDialog<UpdateAnswer>(this);

    private void OnReportClick(object? sender, RoutedEventArgs e)
    {
        DetailsButton.Flyout?.Hide();
        ViewModel?.ReportCommand.Execute(null);
    }

    public Task ShowReportAsync(string report, string issuePage) =>
        Asks(new ReportDialog(report, () => Open(issuePage))).ShowDialog(this);

    // For every dialog: while it is open, this window does not come to the front itself.
    private Window Asks(Window dialog)
    {
        dialog.Activated += (_, _) => Taskbar?.Seen();
        return dialog;
    }

    public Task ShowAboutAsync() => Asks(new AboutDialog()).ShowDialog(this);

    public Task ShowLogsAsync(LogsViewModel logs) =>
        Asks(new LogsDialog(logs, Open)).ShowDialog(this);

    public Task ShowProfilesAsync(ProfilesViewModel profiles) => Asks(new ProfilesDialog(profiles)).ShowDialog(this);

    public void Open(string pathOrUrl)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = pathOrUrl, UseShellExecute = true });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // Nothing to open it with; the path or link stays visible in the window.
        }
    }
}
