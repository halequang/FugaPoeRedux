namespace PoeRedux.Tests;

/// <summary>Runs what is posted to it one after another, as the window's thread does. Tests have no such thread.</summary>
internal sealed class OneAtATime : SynchronizationContext
{
    private readonly Lock _lock = new();
    private Task _last = Task.CompletedTask;

    /// <summary>Does what a player does in the window: what it starts in the background reports back only after it.</summary>
    public static Task Do(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        new OneAtATime().Post(_ =>
        {
            try
            {
                action();
                done.SetResult();
            }
            catch (Exception e) { done.SetException(e); }
        }, null);
        return done.Task;
    }

    public override void Post(SendOrPostCallback d, object? state)
    {
        lock (_lock)
            _last = _last.ContinueWith(_ => Run(d, state), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private void Run(SendOrPostCallback d, object? state)
    {
        var before = Current;
        SetSynchronizationContext(this);
        try { d(state); }
        finally { SetSynchronizationContext(before); }
    }
}
