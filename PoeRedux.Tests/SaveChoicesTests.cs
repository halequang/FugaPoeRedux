using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using Xunit;

namespace PoeRedux.Tests;

/// <summary>Choices are saved as they are made. The SC rules are in docs/product/requirements.md.</summary>
public sealed class SaveChoicesTests : IAsyncDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "poeredux-save-" + Guid.NewGuid().ToString("N"));
    private readonly TimeSpan _delay = MainWindowViewModel.SaveDelay;
    private MainWindowViewModel? _window;

    public SaveChoicesTests()
    {
        Directory.CreateDirectory(_folder);
        AppSettings.FilePath = Path.Combine(_folder, "settings.json");
        RunLog.LogDirectory = Path.Combine(_folder, "Logs");
        BackupStore.BackupDirectory = Path.Combine(_folder, "Backups");
        // The timer stays out of the way unless a test shortens it.
        MainWindowViewModel.SaveDelay = TimeSpan.FromHours(1);
    }

    public async ValueTask DisposeAsync()
    {
        MainWindowViewModel.SaveDelay = _delay;
        if (_window is not null)
        {
            await _window.InstallSearch;
            await _window.InstallCheck;
        }
        Directory.Delete(_folder, true);
    }

    private static string File_ => AppSettings.FilePath;

    private MainWindowViewModel Open() => _window = new MainWindowViewModel(checkForUpdate: false, finder: null, checkOodle: () => null);

    private static CameraViewModel Camera(MainWindowViewModel vm) =>
        vm.Groups.SelectMany(g => g.Items).Select(i => i.Settings).OfType<CameraViewModel>().Single();

    private static double SavedZoom()
    {
        var camera = PatchCatalog.Create(PoeGame.PoE1).OfType<Camera>().Single();
        AppSettings.Load().For(PoeGame.PoE1).ApplyTo([camera]);
        return camera.ZoomLevel;
    }

    private static void SaveStart()
    {
        var settings = new AppSettings();
        settings.For(PoeGame.PoE1).Selected = ["camera"];
        settings.Save();
    }

    [Fact]
    public void A_change_waits_for_the_last_one_then_is_saved() // SC-1
    {
        SaveStart();
        var vm = Open();
        var before = File.ReadAllText(File_);

        Camera(vm).Zoom = 1.5;
        Camera(vm).Zoom = 1.8;
        Assert.True(vm.SavePending);
        Assert.Equal(before, File.ReadAllText(File_));

        vm.SavePendingNow();
        Assert.False(vm.SavePending);
        Assert.Equal(1.8, SavedZoom());
    }

    [Fact]
    public async Task The_timer_saves_without_a_close() // SC-1: an app ended 3 seconds later keeps the zoom
    {
        SaveStart();
        var old = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(File_, old);
        MainWindowViewModel.SaveDelay = TimeSpan.FromMilliseconds(100);
        var vm = Open();

        Camera(vm).Zoom = 2.1;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // SavePending ends before the file is written, so wait for the file. Its time is read without opening it,
        // which could stop the save from replacing it.
        while (File.GetLastWriteTimeUtc(File_) == old && clock.Elapsed < TimeSpan.FromSeconds(3))
            await Task.Delay(20, TestContext.Current.CancellationToken);

        Assert.False(vm.SavePending);
        Assert.Equal(2.1, SavedZoom());
    }

    [Fact]
    public void Nothing_is_written_without_a_change() // SC-2
    {
        SaveStart();
        var vm = Open();
        vm.SaveSettings();
        var written = File.GetLastWriteTimeUtc(File_);
        File.SetLastWriteTimeUtc(File_, written.AddMinutes(-5));

        vm.SaveSettings();
        vm.SaveSettings();

        Assert.Equal(written.AddMinutes(-5), File.GetLastWriteTimeUtc(File_));
        Assert.False(AppSettings.Load().Save());
    }

    [Fact]
    public void A_failed_save_says_so_once_and_stops_nothing() // SC-3
    {
        SaveStart();
        var vm = Open();
        // A file where the folder should be: neither the folder nor the file can be made.
        AppSettings.FilePath = Path.Combine(_folder, "blocked", "settings.json");
        File.WriteAllText(Path.Combine(_folder, "blocked"), "");

        Camera(vm).Zoom = 1.5;
        vm.SavePendingNow();
        Assert.StartsWith("Your choices cannot be saved: ", vm.StatusText);
        Assert.Equal(NoticeKind.Warning, vm.Notice!.Kind);

        vm.Notice = null;
        Camera(vm).Zoom = 1.8;
        vm.SavePendingNow();
        vm.SaveSettings(); // as on close
        Assert.Null(vm.Notice);
    }

    [Fact]
    public void Settings_held_open_at_the_start_stay_as_they_were() // SC-5
    {
        SaveStart();
        var before = File.ReadAllBytes(File_);
        MainWindowViewModel vm;
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            vm = Open();
            Assert.Equal(PoeGame.PoE1, vm.Game);
        }

        vm.SaveSettings(); // as on close
        vm.SaveSettings();

        Assert.Equal(before, File.ReadAllBytes(File_));
        Assert.False(File.Exists(File_ + ".unreadable"));
    }

    [Fact]
    public void A_change_after_an_unreadable_start_keeps_a_copy_first() // SC-5
    {
        File.WriteAllText(File_, "{ not json");
        var vm = Open();
        File.Delete(File_ + ".unreadable"); // as if the copy at the start had failed

        Camera(vm).Zoom = 1.5;
        vm.SavePendingNow();

        Assert.Equal("{ not json", File.ReadAllText(File_ + ".unreadable"));
        Assert.Equal(1.5, SavedZoom());
    }

    [Fact]
    public void An_unreadable_file_that_cannot_be_copied_is_not_replaced() // SC-5
    {
        File.WriteAllText(File_, "{ not json");
        var settings = AppSettings.Load();
        Assert.True(settings.WasUnreadable);
        File.Delete(File_ + ".unreadable");
        settings.Game = PoeGame.PoE2;

        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => settings.Save());

        Assert.Equal("{ not json", File.ReadAllText(File_));
    }
}
