using System.Diagnostics;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>A second start of the app. The OW rules are in docs/product/requirements.md; the window itself was tried by hand.</summary>
public sealed class OneWindowTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("poeredux-tests-");
    private readonly string _path = OneWindow.LockPath;

    public OneWindowTests() => OneWindow.LockPath = Path.Combine(_folder.FullName, "new", "running.lock");

    public void Dispose()
    {
        OneWindow.LockPath = _path;
        _folder.Delete(true);
    }

    private static OneWindow First()
    {
        Assert.Equal(OneWindow.Start.First, OneWindow.Open(TimeSpan.FromSeconds(3), out var window));
        return window!;
    }

    [Fact]
    public void A_second_start_shows_the_first_window_each_time() // OW-1
    {
        using var first = First();
        var shown = 0;
        first.Listen(() => { shown++; return Task.CompletedTask; });

        for (var i = 1; i <= 3; i++)
        {
            Assert.Equal(OneWindow.Start.Shown, OneWindow.Open(TimeSpan.FromSeconds(3), out var second));
            Assert.Null(second);
            Assert.Equal(i, shown);
        }
    }

    [Theory]
    [InlineData(false)] // it never got to listen
    [InlineData(true)] // its window hangs
    public void A_first_copy_that_does_not_answer_is_given_up(bool listens) // OW-3
    {
        using var first = First();
        if (listens)
            first.Listen(() => new TaskCompletionSource().Task);
        var time = Stopwatch.StartNew();

        Assert.Equal(OneWindow.Start.NoAnswer, OneWindow.Open(TimeSpan.FromSeconds(1), out var second));

        Assert.Null(second);
        Assert.InRange(time.Elapsed.TotalSeconds, 0.9, 3);
    }

    [Fact]
    public void A_window_that_hung_once_answers_the_next_start() // OW-1, OW-3
    {
        using var first = First();
        var calls = 0;
        // The first time the window does not come to the front; after that it does.
        first.Listen(() => Interlocked.Increment(ref calls) == 1 ? new TaskCompletionSource().Task : Task.CompletedTask);

        Assert.Equal(OneWindow.Start.NoAnswer, OneWindow.Open(TimeSpan.FromSeconds(1), out _));
        // The listener gives up on the hung window after its 5 seconds and listens again.
        Assert.Equal(OneWindow.Start.Shown, OneWindow.Open(TimeSpan.FromSeconds(10), out var second));
        Assert.Null(second);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void A_start_while_the_first_one_is_still_opening_waits_for_it() // OW-1
    {
        using var first = First();
        _ = Task.Delay(500, TestContext.Current.CancellationToken).ContinueWith(_ => first.Listen(() => Task.CompletedTask), TestContext.Current.CancellationToken);
        Assert.Equal(OneWindow.Start.Shown, OneWindow.Open(TimeSpan.FromSeconds(5), out _));
    }

    [Fact]
    public void A_start_while_the_first_one_is_closing_opens_a_window()
    {
        var first = First();
        _ = Task.Delay(300, TestContext.Current.CancellationToken).ContinueWith(_ => first.Dispose(), TestContext.Current.CancellationToken);
        First().Dispose();
    }

    [Fact]
    public void After_a_shortcut_has_ended_its_window_does_not_answer_any_more() // QA-6
    {
        using var small = First();
        var shown = 0;
        small.Listen(() => { shown++; return Task.CompletedTask; });
        small.Dispose(); // as App does with the result; the end of the process does it again
        First().Dispose();
        Assert.Equal(0, shown);
    }

    [Fact]
    public async Task A_start_after_an_update_waits_for_the_old_window_to_close() // SU-8
    {
        var old = First();
        var shown = 0;
        old.Listen(() => { shown++; return Task.CompletedTask; });
        var closing = Task.Run(async () => { await Task.Delay(500, CancellationToken.None); old.Dispose(); }, CancellationToken.None);

        Assert.Equal(OneWindow.Start.First, OneWindow.Open(TimeSpan.FromSeconds(20), out var updated, takesOver: true));

        updated!.Dispose();
        await closing;
        Assert.Equal(0, shown);
    }

    [Fact]
    public void A_lock_file_left_behind_does_not_matter() // OW-4
    {
        First().Dispose();
        Assert.True(File.Exists(OneWindow.LockPath));
        First().Dispose();
    }

    [Fact]
    public void A_folder_that_cannot_be_written_does_not_stop_the_app()
    {
        File.WriteAllText(Path.Combine(_folder.FullName, "new"), "a file where the folder should be");
        First().Dispose();
    }

    [Fact]
    public void Another_user_has_a_window_of_their_own() // OW-2: the lock is in the user's folder
    {
        using var first = First();
        OneWindow.LockPath = Path.Combine(_folder.FullName, "other", "running.lock");
        First().Dispose();
    }
}
