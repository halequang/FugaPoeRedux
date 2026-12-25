using PoeRedux.Services;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>The tests must stay out of the PoeRedux folder of the person who runs them.</summary>
public sealed class AppFolderTests
{
    private static readonly (string Name, Func<string> Get, Action<string> Set)[] Places =
    [
        ("settings", () => AppSettings.FilePath, p => AppSettings.FilePath = p),
        ("logs", () => RunLog.LogDirectory, p => RunLog.LogDirectory = p),
        ("backups", () => BackupStore.BackupDirectory, p => BackupStore.BackupDirectory = p),
        ("lock", () => OneWindow.LockPath, p => OneWindow.LockPath = p),
    ];

    [Fact]
    public void No_place_can_be_set_to_the_real_folder()
    {
        string[] real = [AppFolder.Real, AppFolder.Real + Path.DirectorySeparatorChar, AppFolder.Real.ToUpperInvariant(),
            Path.Combine(AppFolder.Real, "Backups", "poe1-2"), Path.Combine(AppFolder.Real, "..", "PoeRedux", "settings.json")];
        foreach (var (name, get, set) in Places)
        {
            var before = get();
            Assert.False(before.StartsWith(AppFolder.Real, StringComparison.OrdinalIgnoreCase), name);
            foreach (var path in real)
                Assert.Throws<InvalidOperationException>(() => set(path));
            Assert.Equal(before, get());
        }
    }

    [Fact]
    public void A_folder_beside_it_is_allowed() =>
        Assert.Equal(AppFolder.Real + " copy", AppFolder.Check(AppFolder.Real + " copy"));

    // Many tests put their settings and logs beside the backups, so that place must be safe before any test sets it.
    [Fact]
    public void The_folder_that_holds_the_backups_is_never_the_real_one()
    {
        var folder = Path.GetDirectoryName(BackupStore.BackupDirectory)!;
        Assert.Equal(folder, AppFolder.Check(folder));
    }
}
