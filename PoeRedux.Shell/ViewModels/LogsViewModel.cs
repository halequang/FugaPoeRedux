using CommunityToolkit.Mvvm.ComponentModel;
using PoeRedux.Services;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.ViewModels;

/// <summary>One line of the list of what ran (LW-2).</summary>
public sealed class LogRowViewModel(LoggedRun run)
{
    public LoggedRun Run => run;

    public string What => run.Action switch
    {
        "apply" => T("Apply"),
        "restore" => T("Restore original"),
        "try" => T("Try"),
        "repair" => T("Repair the game"),
        "check" => T("Check the backup"),
        "remove" => T("Removing PoeRedux's files"),
        "update" => T($"Update to {run.About}"),
        _ => T("Closed by an error"),
    };

    /// <summary>When it ran, and for which game.</summary>
    public string When => Day(run.When) + $" {run.When:HH:mm}" + (run.About switch { "PoE1" => ", PoE 1", "PoE2" => ", PoE 2", _ => "" });

    /// <summary>How it ended, in words, or null when the log does not say (LW-3).</summary>
    public string? Result => run.End switch
    {
        RunEnd.Done => T("Done"),
        RunEnd.Warnings => T("Warnings"),
        RunEnd.Failed => T("Failed"),
        RunEnd.Stopped => T("Stopped"),
        RunEnd.NotFinished => T("Not finished"),
        _ => null,
    };

    public bool IsGood => run.End == RunEnd.Done;
    public bool IsWarning => run.End is RunEnd.Warnings or RunEnd.NotFinished;
    public bool IsBad => run.End == RunEnd.Failed;

    /// <summary>What a screen reader says for the row.</summary>
    public string Name => string.Join(", ", new[] { What, When, Result }.OfType<string>());
}

/// <summary>What ran, and the log of the chosen run. The LW rules are in docs/product/logs-and-crashes.md.</summary>
public sealed partial class LogsViewModel : ObservableObject
{
    private readonly IReadOnlyList<string> _gamePaths;
    private readonly Func<string?, string> _makeReport;

    /// <param name="gamePaths">The game files whose place is left out of the text.</param>
    /// <param name="makeReport">Makes a report with the log of this name.</param>
    /// <param name="action">Which kind of log is open at first: the newest of it, or null for the newest of all.</param>
    public LogsViewModel(IReadOnlyList<LoggedRun> runs, IReadOnlyList<string> gamePaths, Func<string?, string> makeReport, string? action = null)
    {
        (_gamePaths, _makeReport) = (gamePaths, makeReport);
        Rows = [.. runs.Select(r => new LogRowViewModel(r))];
        Chosen = Rows.FirstOrDefault(r => r.Run.Action == action) ?? Rows.FirstOrDefault();
    }

    public IReadOnlyList<LogRowViewModel> Rows { get; }

    public bool HasRows => Rows.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text))]
    public partial LogRowViewModel? Chosen { get; set; }

    /// <summary>The log of the chosen run without names (LW-4). It stays English (LW-7).</summary>
    public string Text => Chosen is not { } row ? ""
        : RunLog.Read(row.Run.Name) is { } lines ? ProblemReport.Shown(lines, _gamePaths) : T("This log cannot be read any more.");

    /// <summary>A report with the chosen log in place of the newest (LW-5).</summary>
    public string MakeReport() => _makeReport(Chosen?.Run.Name);
}
