using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Avalonia.Threading;
using PoeRedux.ViewModels;

namespace PoeRedux;

/// <summary>What the button of the window on the taskbar shows.</summary>
public enum TaskbarState
{
    None,
    /// <summary>Something runs, and nobody knows how long.</summary>
    Unknown,
    Part,
    /// <summary>All of it red.</summary>
    Error,
}

/// <summary>The button of the window on the taskbar. Nothing here may throw: a run must not end because of it (TK-3).</summary>
public interface ITaskbarButton
{
    /// <param name="part">From 0 to 1, for <see cref="TaskbarState.Part"/>.</param>
    void Show(TaskbarState state, double part);

    /// <summary>Starts flashing without a sound, until <see cref="StopFlashing"/> or the window is in front.</summary>
    void Flash();

    void StopFlashing();

    /// <summary>
    /// Whether this program is the one in front. Avalonia also calls a window active that opened behind another program,
    /// as a question does during a run.
    /// </summary>
    bool IsForeground();
}

/// <summary>
/// Shows the progress of the status bar on the taskbar as well, and how a run ended while the player was elsewhere. The TK
/// rules are in docs/product/window-additions.md.
/// </summary>
public sealed class TaskbarProgress
{
    private readonly MainWindowViewModel _vm;
    private readonly Func<bool> _inFront;
    private readonly bool _toldTheEnd;
    private (TaskbarState State, double Part) _shown;
    private bool _ran, _waits, _flashes;

    /// <param name="inFront">Whether the player has the window, or a question of it, in front.</param>
    /// <param name="toldTheEnd">The window calls <see cref="End"/> itself, because the view model does not know how it ended.</param>
    public TaskbarProgress(MainWindowViewModel vm, ITaskbarButton button, Func<bool> inFront, bool toldTheEnd = false)
    {
        (_vm, Button, _inFront, _toldTheEnd) = (vm, button, inFront, toldTheEnd);
        vm.PropertyChanged += OnChanged;
    }

    /// <summary>A test puts its own here.</summary>
    public ITaskbarButton Button { get; set; }

    // One step of a run changes several properties, and a run can be followed by the next at once: what holds after all of
    // that is shown, not what is true in between.
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(MainWindowViewModel.IsBusy) or nameof(MainWindowViewModel.Progress)
            or nameof(MainWindowViewModel.ProgressMax) or nameof(MainWindowViewModel.ProgressIsIndeterminate)))
            return;
        _ran |= _vm.IsBusy;
        if (!_ran || _waits)
            return;
        _waits = true;
        Dispatcher.UIThread.Post(Refresh);
    }

    private void Refresh()
    {
        _waits = false;
        if (_vm.IsBusy)
        {
            // Whole percents are enough for so small a bar, and Windows is not asked for each file.
            var part = _vm.ProgressMax > 0 ? Math.Floor(Math.Clamp(_vm.Progress / _vm.ProgressMax, 0, 1) * 100) / 100 : 0;
            Show(_vm.ProgressIsIndeterminate ? (TaskbarState.Unknown, 0) : (TaskbarState.Part, part));
            return;
        }
        if (!_ran)
            return;
        _ran = false;
        if (!_toldTheEnd)
            End(_vm.Notice?.Kind);
    }

    /// <summary>It is over: a player who is elsewhere is called, and sees an error in red (TK-2).</summary>
    public void End(NoticeKind? kind)
    {
        var seen = IsWatched();
        Show((!seen && kind == NoticeKind.Error ? TaskbarState.Error : TaskbarState.None, 0));
        if (seen)
            return;
        _flashes = true;
        Button.Flash();
    }

    /// <summary>A question is about to open. A run waits for its answer, so a player who is elsewhere is called (TK-2).</summary>
    public void Asking()
    {
        // Also when it flashes: Windows may have ended that by itself.
        if (!_vm.IsBusy || IsWatched())
            return;
        _flashes = true;
        Button.Flash();
    }

    private bool IsWatched() => _inFront() && Button.IsForeground();

    /// <summary>The player has the window in front: a question or how the last run ended is no longer news (TK-2).</summary>
    public void Seen()
    {
        if (!Button.IsForeground())
            return; // active, but behind another program; Windows says it again when the player comes
        if (_flashes)
            Button.StopFlashing();
        _flashes = false;
        if (_shown.State == TaskbarState.Error)
            Show((TaskbarState.None, 0));
    }

    private void Show((TaskbarState State, double Part) now)
    {
        if (now == _shown)
            return;
        _shown = now;
        Button.Show(now.State, now.Part);
    }
}

/// <summary>The real button. Does nothing outside Windows, and nothing when Windows refuses.</summary>
/// <param name="window">Its handle, or 0 while there is none.</param>
public sealed partial class WindowsTaskbarButton(Func<nint> window) : ITaskbarButton
{
    private ITaskbarList3? _list;
    private bool _asked;

    public void Show(TaskbarState state, double part) => Try(hwnd =>
    {
        if (!_asked)
        {
            _asked = true;
            _list = Connect();
        }
        if (_list is not { } list)
            return;
        list.SetProgressState(hwnd, state switch
        {
            TaskbarState.Unknown => 1,
            TaskbarState.Part => 2,
            TaskbarState.Error => 4,
            _ => 0,
        });
        // An error has a color only where the bar is filled.
        if (state is TaskbarState.Part or TaskbarState.Error)
            list.SetProgressValue(hwnd, state == TaskbarState.Error ? 100 : (ulong)Math.Round(part * 100), 100);
    });

    // FLASHW_TRAY and FLASHW_TIMERNOFG: only the button, until the window is in front.
    public void Flash() => Try(hwnd => Flash(hwnd, 0x2 | 0xC));

    public void StopFlashing() => Try(hwnd => Flash(hwnd, 0));

    public bool IsForeground()
    {
        if (!OperatingSystem.IsWindows())
            return true;
        _ = GetWindowThreadProcessId(GetForegroundWindow(), out var process);
        return process == (uint)System.Environment.ProcessId;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    private static void Flash(nint hwnd, uint flags)
    {
        var info = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = hwnd, Flags = flags };
        FlashWindowEx(ref info);
    }

    // Only on Windows, so what is called in here needs no check of its own.
    private void Try(Action<nint> show)
    {
        if (!OperatingSystem.IsWindows())
            return;
        try
        {
            if (window() is not 0 and var hwnd)
                show(hwnd);
        }
        catch (Exception)
        {
            // The status bar shows the same (TK-3).
        }
    }

    /// <summary>Whether the taskbar of Windows can be reached from here.</summary>
    public static bool Answers() => OperatingSystem.IsWindows() && Connect() is not null;

    private static ITaskbarList3? Connect()
    {
        var (type, wanted) = (new Guid("56FDF344-FD6D-11D0-958A-006097C9A090"), typeof(ITaskbarList3).GUID);
        if (CoCreateInstance(in type, 0, 1, in wanted, out var pointer) < 0 || pointer == 0) // 1: in this process
            return null;
        try
        {
            // Not the COM of .NET itself: a trimmed build has none.
            var list = (ITaskbarList3)new StrategyBasedComWrappers().GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None);
            return list.HrInit() < 0 ? null : list;
        }
        finally { Marshal.Release(pointer); }
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(in Guid type, nint outer, uint context, in Guid wanted, out nint made);

    [DllImport("user32.dll")]
    private static extern int FlashWindowEx(ref FlashInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public nint Window;
        public uint Flags;
        public uint Count;
        public uint Milliseconds;
    }
}

/// <summary>ITaskbarList3 of Windows up to what is used. The order of the methods is that of Windows and must stay.</summary>
[GeneratedComInterface, Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF")]
internal partial interface ITaskbarList3
{
    [PreserveSig] int HrInit();
    [PreserveSig] int AddTab(nint hwnd);
    [PreserveSig] int DeleteTab(nint hwnd);
    [PreserveSig] int ActivateTab(nint hwnd);
    [PreserveSig] int SetActiveAlt(nint hwnd);
    [PreserveSig] int MarkFullscreenWindow(nint hwnd, int fullscreen);
    [PreserveSig] int SetProgressValue(nint hwnd, ulong done, ulong total);
    [PreserveSig] int SetProgressState(nint hwnd, int state);
}
