using LibBundle3.Nodes;
using PoeRedux.Helpers;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;
using static PoeRedux.Tests.TestGame;
using static PoeRedux.Tests.TextPatch;

namespace PoeRedux.Tests;

/// <summary>A patch that fails while it plans. The OB rules are in docs/product/requirements.md.</summary>
public class OneBadPatchTests
{
    private const string A = "metadata/a.ot", B = "metadata/b.ot", C = "metadata/c.ot";
    private const string Marker = "Metadata/PoeRedux/Test";
    private static readonly string MarkerPath = Marker.ToLowerInvariant() + ".ot";

    private static Dictionary<string, byte[]> Files() => new() { [A] = Text("a"), [B] = Text("b"), [C] = Text("c") };

    /// <summary>Plans its files and an object, and then fails if told to.</summary>
    private sealed class Bad(Exception? error, params string[] paths) : IPatch
    {
        public string Id => "bad";
        public string Name => "Bad";
        public string Description => Id;

        public void Collect(DirectoryNode root, PatchPlan plan)
        {
            foreach (var path in paths)
                plan.Add(GameTree.FindFile(root, path)!, bytes => [.. bytes, (byte)'!']);
            plan.AddObject(Marker, Text("marker"));
            if (error is not null)
                throw error;
        }
    }

    private static InvalidDataException Unsupported => new("Unsupported layout.");

    [Fact]
    public void The_others_are_applied_as_if_it_were_off() // OB-1
    {
        using var game = new TestGame(Files());
        using var without = Beside(game, Files());
        without.Apply(Append("1", A), Append("3", A, C));

        // It shares A with the others and has B for itself.
        var bad = new Bad(Unsupported, A, B);
        var result = game.Apply(Append("1", A), bad, Append("3", A, C));

        Assert.Equal(("a13", "b", "c3"), (game.ReadText(A), game.ReadText(B), game.ReadText(C)));
        Assert.All([A, B, C], p => Assert.Equal(without.Read(p), game.Read(p)));
        Assert.Null(game.Read(MarkerPath));
        Assert.Equal(bad, Assert.Single(result.Failed!).Patch);
        Assert.Empty(result.PatchesThatFoundNothing);
        Assert.Equal(2, result.FilesBackedUp);
    }

    [Fact]
    public void An_object_that_another_patch_adds_too_stays() // OB-1
    {
        using var game = new TestGame(Files());
        game.Apply(new ObjectPatch(Marker, "marker"), new Bad(Unsupported, B));
        Assert.Equal("marker", game.ReadText(MarkerPath));
    }

    [Theory]
    [InlineData(typeof(IndexOutOfRangeException))]
    [InlineData(typeof(NullReferenceException))]
    [InlineData(typeof(KeyNotFoundException))]
    [InlineData(typeof(InvalidOperationException))]
    public void Any_fault_of_a_patch_counts(Type type) // OB-1
    {
        using var game = new TestGame(Files());
        var error = (Exception)Activator.CreateInstance(type)!;

        var patches = new IPatch[] { new Bad(error, B), Append("1", A) };
        var notice = MainWindowViewModel.AppliedNotice(patches, game.Apply(patches));

        Assert.Equal("a1", game.ReadText(A));
        Assert.Equal("Applied 1 of 2 patches, 1 file changed. Bad failed: the log has the details. Its changes are not in the game", notice.Text);
    }

    [Fact]
    public void The_result_names_it_and_says_why() // OB-2
    {
        using var game = new TestGame(Files());
        IPatch[] patches = [Append("1", A), new Bad(Unsupported, B), Append("3", "metadata/none.ot")];

        var notice = MainWindowViewModel.AppliedNotice(patches, game.Apply(patches));

        Assert.Equal(new Notice(NoticeKind.Warning, Phrase.Raw("Applied 1 of 3 patches, 1 file changed. Bad failed: Unsupported layout. Its changes are not in the game")
            + ". Nothing found for append3: wrong game or outdated PoE Redux"), notice);
    }

    [Fact]
    public void Many_failures_stay_readable() // OB-2
    {
        using var game = new TestGame(Files());
        IPatch[] patches = [new Bad(Unsupported, A), new Bad(Unsupported, B), new Bad(Unsupported, C)];

        var notice = MainWindowViewModel.AppliedNotice(patches, game.Apply(patches));

        Assert.Equal("Applied 0 of 3 patches, 0 files changed. Bad failed: Unsupported layout. Bad failed: Unsupported layout"
            + ". 1 patch more failed: the log has the details. Their changes are not in the game", notice.Text);
        Assert.Equal(("a", "b", "c"), (game.ReadText(A), game.ReadText(B), game.ReadText(C)));
    }

    [Fact]
    public void What_it_changed_earlier_is_restored() // OB-3
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A), new Bad(null, A, B));
        Assert.Equal(("a1!", "b!", "marker"), (game.ReadText(A), game.ReadText(B), game.ReadText(MarkerPath)));

        IPatch[] patches = [Append("1", A), new Bad(Unsupported, A, B)];
        var result = game.Apply(patches);

        Assert.Equal(("a1", "b"), (game.ReadText(A), game.ReadText(B)));
        Assert.Null(game.Read(MarkerPath));
        Assert.Equal(2, result.FilesRestored); // B and the object
        Assert.EndsWith("Its changes are not in the game", MainWindowViewModel.AppliedNotice(patches, result).Text);

        // The same again changes nothing, and once it works it is back.
        Assert.Equal(0, game.Apply(patches).FilesWritten);
        game.Apply(Append("1", A), new Bad(null, A, B));
        Assert.Equal(("a1!", "b!"), (game.ReadText(A), game.ReadText(B)));
        game.Restore();
        Assert.Equal(("a", "b"), (game.ReadText(A), game.ReadText(B)));
    }

    [Fact]
    public void Alone_it_leaves_the_originals() // OB-3
    {
        using var game = new TestGame(Files());
        game.Apply(new Bad(null, B));
        game.Apply(new Bad(Unsupported, B));
        Assert.Equal("b", game.ReadText(B));
    }

    /// <summary>Hides files in a folder, and fails at the first one if told to.</summary>
    private sealed class Sweep : FolderSweepPatch
    {
        public bool Fails;
        public override string Id => "sweep";
        public override string Name => "Sweep";
        public override string Description => Id;
        public override string Root => "metadata/fx";
        public override IReadOnlyList<string> Extensions => [".ot"];
        public override IReadOnlyList<string> DefaultKept => ["metadata/fx/z"];
        protected override FileTransform TransformFor(FileNode file) => Fails ? throw Unsupported : bytes => [.. bytes, (byte)'-'];
    }

    [Fact]
    public void Its_kept_folders_do_not_count_as_gone() // OB-4: it failed before it had looked for them all
    {
        using var game = new TestGame(new Dictionary<string, byte[]> { ["metadata/fx/a/x.ot"] = Text("x"), ["metadata/fx/z/y.ot"] = Text("y") });
        var sweep = new Sweep();
        ChoiceMemory.Remember([sweep], game.Apply(sweep));

        sweep.Fails = true;
        var result = game.Apply(sweep);
        Assert.False(sweep.Search!.Found("metadata/fx/z"));
        ChoiceMemory.Remember([sweep], result);

        Assert.False(sweep.Memory.IsGone("metadata/fx/z"));
        Assert.DoesNotContain("no longer in the game", MainWindowViewModel.AppliedNotice([sweep], result).Text);

        // It still remembers that the folder was there.
        game.Install(new Dictionary<string, byte[]> { ["metadata/fx/a/x.ot"] = Text("x") });
        sweep.Fails = false;
        ChoiceMemory.Remember([sweep], game.Apply(sweep));
        Assert.True(sweep.Memory.IsGone("metadata/fx/z"));
    }

    public static TheoryData<Exception> StopsTheRun =>
    [
        new IOException("disk"), new FileNotFoundException("bundle"), new EndOfStreamException(), new UnauthorizedAccessException(),
        new OutOfMemoryException(), new Exception("Failed to decompress last chunk with index: 0"),
    ];

    [Theory]
    [MemberData(nameof(StopsTheRun), DisableDiscoveryEnumeration = true)]
    public void Trouble_with_the_game_or_the_drive_stops_the_run(Exception error) // OB-5
    {
        using var game = new TestGame(Files());
        game.Apply(Append("1", A));
        var before = game.Snapshot();

        Assert.Same(error, Record.Exception(() => { game.Apply(Append("2", A), new Bad(error, B)); }));

        Assert.Equal(before, game.Snapshot());
    }

    [Theory]
    [InlineData(PatchStage.Patching)]
    [InlineData(PatchStage.Writing)]
    [InlineData(PatchStage.Saving)]
    public void A_crash_in_such_a_run_can_be_undone(object stage) // OB-5
    {
        using var game = new TestGame(Files());
        game.Apply(new Bad(null, A, B));

        Assert.Throws<CrashException>(() => game.Apply(new CrashAt((PatchStage)stage), new Bad(Unsupported, A, B), Append("2", C)));
        Assert.Equal(("a!", "b!", "c"), (game.ReadText(A), game.ReadText(B), game.ReadText(C)));

        game.Restore();
        Assert.Equal(("a", "b", "c"), (game.ReadText(A), game.ReadText(B), game.ReadText(C)));
    }

    [Fact]
    public async Task In_the_window_it_stays_chosen_and_the_log_has_the_error() // OB-2, OB-4, OB-6
    {
        using var game = new TestGame(Files());
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        AppSettings.FilePath = Path.Combine(folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(folder, "Logs");
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Path = game.IndexPath;
        settings.For(PoeGame.PoE1).Selected = ["camera", "unique-items"];
        settings.Save();
        var window = new MainWindowViewModel(checkForUpdate: false);
        await window.InstallCheck;
        var row = window.Groups.SelectMany(g => g.Items).Single(i => i.Id == "unique-items");
        ((UniqueItems)row.Patch).Selected.Add("Headhunter");

        await window.ApplyCommand.ExecuteAsync(null);

        Assert.Equal("warning", window.StatusKind);
        Assert.Contains("Unique Items failed: The game has no ", window.StatusText);
        Assert.Contains("verify the game files in your launcher", window.StatusText);
        Assert.DoesNotContain("lose the game", window.StatusText);
        Assert.True(row.IsSelected);
        Assert.Equal(["Headhunter"], ((UniqueItems)row.Patch).Selected);
        Assert.Contains("failed: unique-items: System.IO.InvalidDataException", File.ReadAllText(Directory.GetFiles(RunLog.LogDirectory, "* apply *").Single()));
    }
}
