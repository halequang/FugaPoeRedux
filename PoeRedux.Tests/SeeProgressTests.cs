using Avalonia.Controls;
using Avalonia.Threading;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using PoeRedux.Views;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Progress on the taskbar. The TK rules are in docs/product/window-additions.md.</summary>
[Collection(SpokenTests.Window)]
public sealed class SeeProgressTests(SpokenTests.Session session)
{
    /// <summary>Writes down what the button is told.</summary>
    private sealed class Button : ITaskbarButton
    {
        private readonly List<string> _told = [];

        public void Show(TaskbarState state, double part) => _told.Add(state == TaskbarState.Part ? $"{part * 100:0}%" : state.ToString());
        public void Flash() => _told.Add("flash");
        public void StopFlashing() => _told.Add("still");
        public bool IsForeground() => Foreground;

        /// <summary>False while another program is in front, whatever Avalonia says.</summary>
        public bool Foreground { get; set; } = true;

        /// <summary>What it was told since the last time.</summary>
        public string Told()
        {
            Dispatcher.UIThread.RunJobs();
            var told = string.Join(", ", _told);
            _told.Clear();
            return told;
        }
    }

    private Task Run(Action<MainWindowViewModel, Button, TaskbarProgress> test, bool inFront = false) => session.Run((_, vm) =>
    {
        var button = new Button();
        test(vm, button, new TaskbarProgress(vm, button, () => inFront));
    });

    private static void Step(MainWindowViewModel vm, int done, int total) =>
        (vm.ProgressIsIndeterminate, vm.ProgressMax, vm.Progress) = (total == 0, Math.Max(total, 1), done);

    private static void End(MainWindowViewModel vm, NoticeKind kind)
    {
        vm.IsBusy = false;
        vm.Notice = new Notice(kind, Phrase.T("The end")); // a check of the backup says it only now
    }

    [Fact]
    public Task The_button_shows_what_the_bar_shows() => Run((vm, button, _) => // TK-1
    {
        vm.IsBusy = true;
        Step(vm, 0, 0);
        Assert.Equal("Unknown", button.Told());
        Step(vm, 0, 200);
        Assert.Equal("0%", button.Told());
        Step(vm, 90, 200);
        Assert.Equal("45%", button.Told());
        Step(vm, 91, 200); // still 45
        Assert.Equal("", button.Told());
        Step(vm, 200, 200);
        Assert.Equal("100%", button.Told());
        Step(vm, 0, 400); // the next stage, never 200 of 400
        Assert.Equal("0%", button.Told());
        Step(vm, 0, 0); // saving
        Assert.Equal("Unknown", button.Told());
        End(vm, NoticeKind.Success);
        Assert.Equal("None, flash", button.Told());
    });

    [Fact]
    public Task Nothing_happens_without_a_run() => Run((vm, button, taskbar) => // TK-2
    {
        Step(vm, 5, 10);
        vm.Notice = new Notice(NoticeKind.Error, Phrase.T("The end"));
        taskbar.Seen();
        Assert.Equal("", button.Told());
    });

    [Theory]
    [InlineData(NoticeKind.Success, "None, flash", "still")]
    [InlineData(NoticeKind.Warning, "None, flash", "still")]
    [InlineData(NoticeKind.Error, "Error, flash", "still, None")]
    public Task The_end_is_shown_until_the_window_is_opened(NoticeKind kind, string end, string seen) => Run((vm, button, taskbar) => // TK-2
    {
        vm.IsBusy = true;
        Step(vm, 1, 2);
        Assert.Equal("50%", button.Told());
        End(vm, kind);
        Assert.Equal(end, button.Told());
        taskbar.Seen();
        Assert.Equal(seen, button.Told());
        taskbar.Seen();
        Assert.Equal("", button.Told());
    });

    [Theory]
    [InlineData(NoticeKind.Success)]
    [InlineData(NoticeKind.Error)]
    public Task A_player_who_watches_is_not_called(NoticeKind kind) => Run((vm, button, _) => // TK-2
    {
        vm.IsBusy = true;
        Step(vm, 1, 2);
        Assert.Equal("50%", button.Told());
        End(vm, kind);
        Assert.Equal("None", button.Told());
    }, inFront: true);

    [Fact]
    public Task A_look_into_the_window_keeps_the_progress() => Run((vm, button, taskbar) => // TK-1
    {
        vm.IsBusy = true;
        Step(vm, 1, 2);
        Assert.Equal("50%", button.Told());
        taskbar.Seen();
        Assert.Equal("", button.Told());
    });

    [Fact]
    public Task Two_runs_in_a_row_end_once() => Run((vm, button, _) => // TK-2: the search looks at the game, then applies
    {
        vm.IsBusy = true;
        Step(vm, 0, 0);
        Assert.Equal("Unknown", button.Told());
        vm.IsBusy = false;
        vm.IsBusy = true;
        Step(vm, 1, 2);
        Assert.Equal("50%", button.Told());
        End(vm, NoticeKind.Success);
        Assert.Equal("None, flash", button.Told());
    });

    [Fact]
    public Task A_question_in_a_run_calls_the_player() => Run((vm, button, taskbar) => // TK-2: the run waits for the answer
    {
        vm.IsBusy = true;
        Step(vm, 1, 2);
        Assert.Equal("50%", button.Told());
        taskbar.Asking();
        taskbar.Asking(); // Windows may have ended the first by itself
        Assert.Equal("flash, flash", button.Told());
        taskbar.Seen();
        Assert.Equal("still", button.Told()); // and the progress stays
        End(vm, NoticeKind.Success);
        Assert.Equal("None, flash", button.Told());
    });

    [Fact]
    public Task A_question_behind_another_program_keeps_calling() => Run((vm, button, taskbar) => // TK-2: seen on Windows
    {
        vm.IsBusy = true;
        Step(vm, 1, 2);
        Assert.Equal("50%", button.Told());
        button.Foreground = false;
        taskbar.Asking();
        taskbar.Seen(); // it opened, and Avalonia calls it active
        Assert.Equal("flash", button.Told());
        button.Foreground = true;
        taskbar.Seen();
        Assert.Equal("still", button.Told());
        button.Foreground = false;
        End(vm, NoticeKind.Error);
        Assert.Equal("Error, flash", button.Told());
    }, inFront: true);

    [Fact]
    public Task A_question_calls_nobody_who_watches() => Run((vm, button, taskbar) => // TK-2
    {
        vm.IsBusy = true;
        Step(vm, 1, 2);
        Assert.Equal("50%", button.Told());
        taskbar.Asking();
        Assert.Equal("", button.Told());
    }, inFront: true);

    [Fact]
    public Task A_question_without_a_run_calls_nobody() => Run((_, button, taskbar) => // TK-2
    {
        taskbar.Asking();
        Assert.Equal("", button.Told());
    });

    [Fact]
    public Task The_window_calls_for_its_question() => session.Run((window, vm) => // TK-2
    {
        var button = new Button();
        window.Taskbar!.Button = button;
        window.WindowState = WindowState.Minimized;
        vm.IsBusy = true;
        Step(vm, 1, 4);
        Assert.Equal("25%", button.Told());
        var answer = window.ConfirmAsync("Question", "Text", "Yes", "No");
        Assert.Equal("flash, still", button.Told()); // the question is in front
        window.OwnedWindows.OfType<ConfirmDialog>().Single().Close(true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(answer.IsCompletedSuccessfully && answer.Result);
        button.Told();

        button.Foreground = false;
        _ = window.ConfirmAsync("Question", "Text", "Yes", "No");
        Assert.Equal("flash", button.Told()); // it opened behind another program
        window.OwnedWindows.OfType<ConfirmDialog>().Single().Close(false);
        End(vm, NoticeKind.Success);
        button.Told();
    });

    [Fact]
    public Task A_dialog_in_front_counts_as_the_window() => session.Run((window, vm) => // TK-2
    {
        var button = new Button { Foreground = false };
        window.Taskbar!.Button = button;
        vm.IsBusy = true;
        Step(vm, 1, 4);
        End(vm, NoticeKind.Error);
        Assert.EndsWith("Error, flash", button.Told());
        button.Foreground = true;
        _ = window.ShowAboutAsync();
        Assert.Equal("still, None", button.Told());
        window.OwnedWindows.OfType<AboutDialog>().Single().Close();
    });

    [Fact]
    public Task The_small_window_of_a_shortcut_calls_too() => session.Run((_, _) => // TK-1, TK-2, QA-3
    {
        var quick = new QuickApplyViewModel(PoeRedux.Models.PoeGame.PoE1, () => null);
        var button = new Button { Foreground = false };
        var window = new QuickApplyWindow { DataContext = quick };
        window.Taskbar!.Button = button;
        quick.Model.IsBusy = true;
        Step(quick.Model, 1, 4);
        Assert.Equal("25%", button.Told());
        quick.Model.IsBusy = false;
        Assert.Equal("", button.Told()); // the window says how it ended

        window.Show(); // there is no game file, so no run starts
        Assert.True(SpinWait.SpinUntil(() =>
        {
            Dispatcher.UIThread.RunJobs();
            return !quick.IsRunning;
        }, TimeSpan.FromSeconds(10)));
        Assert.Equal("error", quick.Kind);
        Assert.Equal("Error, flash", button.Told());
        window.WindowState = WindowState.Minimized;
        button.Foreground = true;
        window.Taskbar.Seen();
        Assert.Equal("still, None", button.Told());
        window.Close();
    });

    [Fact]
    public void Windows_says_who_is_in_front() // TK-2: these tests have no window of their own on the desktop
    {
        Assert.Equal(!OperatingSystem.IsWindows(), new WindowsTaskbarButton(() => 0).IsForeground());
    }

    [Fact]
    public Task The_window_tells_its_own_button() => session.Run((window, vm) => // TK-1, TK-2
    {
        var button = new Button();
        window.Taskbar!.Button = button;
        window.WindowState = WindowState.Minimized;
        vm.IsBusy = true;
        Step(vm, 1, 4);
        Assert.Equal("25%", button.Told());
        End(vm, NoticeKind.Error);
        Assert.Equal("Error, flash", button.Told());
        window.BringToFront();
        Assert.Equal("still, None", button.Told());
    });

    [Fact]
    public void A_window_that_is_gone_causes_no_error() // TK-3
    {
        foreach (var handle in (nint[])[0, 1])
        {
            var button = new WindowsTaskbarButton(() => handle);
            foreach (var state in Enum.GetValues<TaskbarState>())
                button.Show(state, 0.5);
            button.Flash();
            button.StopFlashing();
        }
        new WindowsTaskbarButton(() => throw new InvalidOperationException()).Show(TaskbarState.Part, 0.5);
    }

    [Fact]
    public void The_taskbar_of_Windows_answers() // TK-1: the numbers of Windows for it are right
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");
        Assert.True(WindowsTaskbarButton.Answers());
    }
}
