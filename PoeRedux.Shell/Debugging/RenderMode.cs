#if DEBUG
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using PoeRedux.Views;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Debugging;

/// <summary>
/// Renders the main window to PNG files to check the layout:
/// --render out-dir width height game path patch-id [patch-id ...]
/// Each listed patch is selected and rendered as the current one. Nothing outside out-dir is written.
/// </summary>
internal static class RenderMode
{
    public static void Start(string[] args)
    {
        var outDir = args[1];
        var width = int.Parse(args[2]);
        var height = int.Parse(args[3]);
        var game = args[4];
        var path = args[5];
        var ids = args.Skip(6).ToList();

        Directory.CreateDirectory(outDir);
        AppSettings.FilePath = Path.Combine(outDir, "settings.json");
        BackupStore.BackupDirectory = System.Environment.GetEnvironmentVariable("POEREDUX_RENDER_BACKUPS") ?? Path.Combine(outDir, "backups");
        RunLog.LogDirectory = Path.Combine(outDir, "logs");
        GameFinder.Current = null; // the picture must not depend on this PC's games
        var settings = new System.Text.Json.Nodes.JsonObject
        {
            ["game"] = game,
            ["uiMode"] = ids.Any(i => i.StartsWith("@basic", StringComparison.Ordinal)) ? "basic" : "advanced",
            ["language"] = System.Environment.GetEnvironmentVariable("POEREDUX_RENDER_LANGUAGE"),
            ["games"] = new System.Text.Json.Nodes.JsonObject
            {
                [game] = new System.Text.Json.Nodes.JsonObject
                {
                    ["path"] = path,
                    ["selected"] = new System.Text.Json.Nodes.JsonArray(ids.Select(i => (System.Text.Json.Nodes.JsonNode?)i).ToArray()),
                },
            },
        };
        File.WriteAllText(AppSettings.FilePath, settings.ToJsonString());

        // Popups drawn inside the window, so a window capture includes an open flyout.
        Program.BuildAvaloniaApp().With(new Win32PlatformOptions { OverlayPopups = true }).With(new AvaloniaNativePlatformOptions { OverlayPopups = true }).AfterSetup(_ =>
        {
            Dispatcher.UIThread.Post(async () =>
            {
                var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
                var window = lifetime.MainWindow!;
                window.Width = width;
                window.Height = height;
                var vm = (MainWindowViewModel)window.DataContext!;
                await Task.Delay(800);
                // Without a path the setup would cover what the other pictures are of.
                if (vm.ShowsSetup && !ids.Contains("@setup") && !ids.Contains("@windows"))
                    vm.LookAroundCommand.Execute(null);
                foreach (var id in ids.Count > 0 ? ids : ["first"])
                {
                    // "@" ids set a window state instead of choosing a patch.
                    switch (id)
                    {
                        case "@basic":
                            // Basic from its top and from its end, for what a small window scrolls away.
                            await Task.Delay(300);
                            Save(window, Path.Combine(outDir, $"{game}-basic-{width}x{height}.png"));
                            var cards = window.GetVisualDescendants().OfType<BasicView>().Single();
                            var scroll = cards.GetVisualDescendants().OfType<ScrollViewer>().First();
                            Console.WriteLine($"{width}x{height}: Basic is {scroll.Extent.Height:0} high, {scroll.Viewport.Height:0} show");
                            scroll.ScrollToEnd();
                            await Task.Delay(300);
                            Save(window, Path.Combine(outDir, $"{game}-basic-end-{width}x{height}.png"));
                            scroll.ScrollToHome();
                            continue;
                        case "@zoom":
                            // The sketch at three zooms in both modes. The slider of Basic must leave the 5.0 alone until a key moves it (ZP-4).
                            var zooming = (CameraViewModel)vm.CameraRow!.Settings;
                            vm.Current = vm.CameraRow;
                            foreach (var zoom in new[] { 1.2, 2.4, 5.0 })
                            {
                                zooming.Zoom = zoom;
                                foreach (var mode in new[] { "advanced", "basic", "advanced", "basic" })
                                {
                                    (vm.IsBasic, vm.IsAdvanced) = (mode == "basic", mode == "advanced");
                                    await Task.Delay(300);
                                    Save(window, Path.Combine(outDir, $"{game}-zoom-{zoom.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}-{mode}-{width}x{height}.png"));
                                }
                                Console.WriteLine(FormattableString.Invariant($"zoom {zoom:0.0} after Basic and Advanced: {zooming.Zoom:0.0}"));
                            }
                            var slider = window.GetVisualDescendants().OfType<BasicView>().Single().GetVisualDescendants().OfType<Slider>().Single();
                            foreach (var key in new[] { Avalonia.Input.Key.Left, Avalonia.Input.Key.Left, Avalonia.Input.Key.Right })
                            {
                                slider.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = key, Source = slider });
                                await Task.Delay(100);
                                Console.WriteLine(FormattableString.Invariant($"key {key}: {zooming.Zoom:0.0}"));
                            }
                            continue;
                        case "@basic-level":
                            vm.IsShowAll = true;
                            break;
                        case "@success":
                            vm.PatchedFiles = 50732;
                            vm.Notice = new Notice(NoticeKind.Success, T($"{T($"Applied {T($"{vm.SelectedCount} patches")}")}, {T($"{50732:N0} files")} changed"));
                            break;
                        case "@warning":
                            vm.PatchedFiles = 50732;
                            vm.Notice = new Notice(NoticeKind.Warning, T($"{T($"Applied {vm.SelectedCount - 1} of {T($"{vm.SelectedCount} patches")}")}, {T($"{50732:N0} files")} changed")
                                + ". " + T($"Nothing found for {Known("Color Mods")}: wrong game or outdated PoE Redux"));
                            break;
                        case "@error":
                            vm.PatchedFiles = 0;
                            vm.Notice = new Notice(NoticeKind.Error, ErrorAdvice.NoRight);
                            break;
                        case "@elsewhere":
                            vm.Notice = null;
                            vm.State = InstallState.PatchedElsewhere;
                            break;
                        case "@details":
                            // A result with four things to look at, closed and open.
                            var all = vm.Groups.SelectMany(g => g.Items).Select(i => i.Patch).ToList();
                            var environment = all.OfType<EnvironmentLayers>().Single();
                            environment.Parts.Begin([("fog", "Fog"), ("rain", "Rain")]);
                            var ran = all.Where(p => p is not UniqueItems).Append(new UniqueItems(vm.Game)).ToList();
                            vm.PatchedFiles = 50732;
                            vm.Notice = MainWindowViewModel.AppliedNotice(ran, new PatchResult(0, 50732, 0, 0, 0, [all.Single(p => p.Id == "corpse")],
                                Failed: [new FailedPatch(all.Single(p => p.Id == "monster-icons"), new InvalidDataException("Unsupported stats layout."))]));
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-details-closed-{width}x{height}.png"));
                            var details = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DetailsButton");
                            details.Flyout!.ShowAt(details);
                            await Task.Delay(700);
                            Save(window, Path.Combine(outDir, $"{game}-details-{width}x{height}.png"));
                            details.Flyout.Hide();
                            environment.Parts.Clear();
                            continue;
                        case "@report":
                            // An error that names a file of this user, and its report.
                            vm.Notice = MainWindowViewModel.ErrorNotice(new InvalidDataException(
                                $@"Unexpected data in {Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)}\PoeRedux\poe2.backup.json."), vm.GamePath);
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-report-offer-{width}x{height}.png"));
                            var report = new ReportDialog(vm.MakeReport(), () => { });
                            report.Show(window);
                            await Task.Delay(500);
                            Save(report, Path.Combine(outDir, $"{game}-report-{width}x{height}.png"));
                            report.Close();
                            vm.Notice = null;
                            continue;
                        case "@logs":
                            // The notice about a crash with its link, then the window with each kind of result, and without any log.
                            Directory.CreateDirectory(RunLog.LogDirectory);
                            foreach (var old in Directory.GetFiles(RunLog.LogDirectory, "*.log"))
                                File.Delete(old);
                            string[] Lines(string action, string? end) =>
                            [
                                $"14:05:01.000 PoE Redux v1.2.5, Microsoft Windows NT 10.0.26100.0, {action}, PoE1", "14:05:01.001 The last line says how this ended.",
                                @"14:05:01.002 file: C:\Users\Ann\Games\Path of Exile\Content.ggpk", "14:05:01.003 patches: camera, minimap, color-mods",
                                "14:05:01.100 stage: opening the game file", "14:05:03.000 stage: checking 21504 files", .. end is null ? [] : new[] { "14:05:09.000 ended: " + end },
                            ];
                            foreach (var (when, what, end) in new[] { ("2026-12-24_14-05-01", "apply PoE1", "Done"), ("2026-12-24_13-40-12", "restore PoE2", "Warnings"),
                                ("2026-12-23_22-10-45", "try PoE1", "Stopped"), ("2026-12-23_21-00-00", "apply PoE1", "Failed"), ("2026-12-22_09-15-30", "apply PoE2", null),
                                ("2026-12-21_08-00-00", "check PoE1", "Done"), ("2026-12-20_08-00-00", "update 1.2.5", "Done"), ("2026-12-19_08-00-00", "remove all", "Done") })
                                File.WriteAllLines(Path.Combine(RunLog.LogDirectory, $"{when} {what}.log"), Lines(what.Split(' ')[0], end));
                            File.WriteAllLines(Path.Combine(RunLog.LogDirectory, "2026-12-18_08-00-00 restore PoE1.log"), Lines("restore", null).Where((_, i) => i != 1));
                            RunLog.Crash(new InvalidOperationException("Made up for the picture."));
                            await vm.ShowCrashAsync();
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-logs-offer-{width}x{height}.png"));
                            foreach (var (name, runs, action) in new[] { ("logs", RunLog.Recent(), (string?)null), ("logs-crash", RunLog.Recent(), "crash"), ("logs-none", [], null) })
                            {
                                var logs = new LogsDialog(new LogsViewModel(runs, [], vm.MakeReport, action), _ => { });
                                logs.Show(window);
                                await Task.Delay(500);
                                Save(logs, Path.Combine(outDir, $"{game}-{name}-{width}x{height}.png"));
                                logs.Close();
                            }
                            vm.Notice = null;
                            continue;
                        case "@runtime":
                            vm.OodleProblem = new OodleProblem(T("The Visual C++ runtime that PoeRedux needs is missing."), true, new DllNotFoundException());
                            break;
                        case "@update":
                            vm.Notice = null;
                            vm.OfferUpdate(new GitHubUpdateChecker.UpdateInfo(true, "v1.2.5", "v1.2.4", null));
                            vm.IsBusy = true;
                            vm.Stage = T($"Downloading {vm.UpdateText!.Split(' ')[^1]}…");
                            vm.ProgressMax = 23;
                            vm.Progress = 9;
                            break;
                        case "@notes":
                            // The question before an update, with the unreleased changes when it is run from the repository, then without a text.
                            string[] changes = Directory.Exists("docs/changes") ? Directory.GetFiles("docs/changes", "*.md") : [];
                            var unreleased = changes.Where(f => Path.GetFileName(f) != "README.md").Order(StringComparer.Ordinal).Select(File.ReadAllText).ToList();
                            var sample = unreleased.Count > 0 ? string.Concat(unreleased) : "- **Camera**: The text of a release.";
                            foreach (var (name, text) in new[] { ("notes", ReleaseNotes.Of("### Changelog\n" + sample)), ("notes-none", null) })
                            {
                                var update = new UpdateDialog(new UpdateQuestion(T($"Update to {"1.2.6"}?"), text,
                                    T($"PoeRedux downloads {23} MB from GitHub, closes and starts again. Your choices and backups stay, and the game is not touched.") + " " + T("You do not have to restore first.")));
                                update.Show(window);
                                await Task.Delay(500);
                                Save(update, Path.Combine(outDir, $"{game}-{name}-{width}x{height}.png"));
                                update.Close();
                            }
                            continue;
                        case "@safe":
                            // The Effects panel on Safe while Particles is still on Clean, then with both on Safe.
                            var sweeps = vm.Groups.SelectMany(g => g.Items).Where(i => i.Id is "effects" or "particles").ToList();
                            sweeps.ForEach(i => i.IsSelected = true);
                            vm.Current = sweeps.Find(i => i.Id == "effects");
                            var effects = (FoldersViewModel)vm.Current!.Settings;
                            effects.IsSafe = true;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-safe-{width}x{height}.png"));
                            effects.SafeInOtherCommand.Execute(null);
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-safe-both-{width}x{height}.png"));
                            continue;
                        case "@search":
                            // The folder search in Effects, with one folder kept. With a real game file it also says how long the read took.
                            vm.Current = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == "effects");
                            var search = (FoldersViewModel)vm.Current.Settings;
                            var watch = System.Diagnostics.Stopwatch.StartNew();
                            search.NewFolder = "ritual";
                            await Task.Delay(100);
                            Save(window, Path.Combine(outDir, $"{game}-search-reading-{width}x{height}.png"));
                            await search.Reading;
                            Console.WriteLine($"{game}: folders read in {watch.ElapsedMilliseconds} ms, {search.ListCount} found");
                            watch.Restart();
                            search.NewFolder = "e";
                            Console.WriteLine($"{game}: searched in {watch.ElapsedMilliseconds} ms, {search.ListCount} found");
                            search.NewFolder = "ritual";
                            search.Found.FirstOrDefault(f => f.CanKeep)?.KeepCommand.Execute(null);
                            foreach (var row in search.Found.Take(12))
                                Console.WriteLine($"{row.Folder} | {row.Count} | {row.More} | {row.KeptText}");
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-search-{width}x{height}.png"));
                            search.ClearSearchCommand.Execute(null);
                            continue;
                        case "@colors":
                            // The color sets of Color Mods: the clear one, then own colors of which two are close.
                            vm.Current = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == "color-mods");
                            var colors = (ColorModsViewModel)vm.Current.Settings;
                            for (var waited = 0; vm.PathProblem is null && colors.Lines.Count == 0 && waited < 60; waited++)
                                await Task.Delay(500);
                            colors.Filter = LineFilter.Colored;
                            colors.IsClear = true;
                            await Task.Delay(300);
                            Console.WriteLine($"{width}x{height}: room for mod lines {window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "LineList").Bounds.Height:0}");
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-colors-clear-{width}x{height}.png"));
                            colors.Groups[1].Color = Avalonia.Media.Color.Parse("#C8F0A0");
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-colors-close-{width}x{height}.png"));
                            var sets = window.GetVisualDescendants().OfType<Button>().Single(b => b.Flyout is not null && b.DataContext == colors && b.Classes.Contains("modchip"));
                            sets.Flyout!.ShowAt(sets);
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-colors-sets-{width}x{height}.png"));
                            sets.Flyout.Hide();
                            colors.IsStandard = true;
                            colors.Filter = LineFilter.All;
                            continue;
                        case "@dangerous":
                            // The count of dangerous lines on the tile of Color Mods, alone and while the change is not applied, in both languages.
                            var counted = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == "color-mods");
                            counted.IsSelected = true;
                            foreach (var language in new[] { "en", "vi" })
                            {
                                (vm.IsEnglish, vm.IsVietnamese) = (language == "en", language == "vi");
                                foreach (var waits in new[] { false, true })
                                {
                                    counted.Waits = waits;
                                    await Task.Delay(400);
                                    Console.WriteLine($"{language}, waits {waits}: {counted.Summary}");
                                    Save(window, Path.Combine(outDir, $"{game}-dangerous-{language}{(waits ? "-waits" : "")}-{width}x{height}.png"));
                                }
                            }
                            vm.IsEnglish = true;
                            continue;
                        case "@newlines":
                            // Lines that a league added to Color Mods, in the whole list and with the filter.
                            vm.Current = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == "color-mods");
                            vm.Current.IsSelected = true;
                            var added = (ColorModsViewModel)vm.Current.Settings;
                            ModLine Mod(string key, string text, string category) => new(key, text, category);
                            List<ModLine> listed = [Mod("a", "#% increased Monster Damage", "Monsters"), Mod("b", "Players are Cursed with Vulnerability", "Players")];
                            added.ShowLines(listed);
                            added.ShowLines([.. listed, Mod("c", "Monsters gain #% of their Physical Damage as Extra Fire Damage and steal Power, Frenzy and Endurance Charges on Hit", "Monsters"),
                                Mod("d", "Players cannot Regenerate Life", "Players")]);
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-newlines-{width}x{height}.png"));
                            vm.IsVietnamese = true;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-newlines-vi-{width}x{height}.png"));
                            vm.IsEnglish = true;
                            added.Filter = LineFilter.New;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-newlines-filter-{width}x{height}.png"));
                            vm.IsVietnamese = true;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-newlines-vi-{width}x{height}.png"));
                            vm.IsEnglish = true;
                            added.Filter = LineFilter.All;
                            continue;
                        case "@kept":
                            // The notes of the Effects panel: a folder that only Effects keeps, one just removed, and a typed folder of Particles.
                            var panels = vm.Groups.SelectMany(g => g.Items).Where(i => i.Id is "effects" or "particles").ToList();
                            panels.ForEach(i => i.IsSelected = true);
                            vm.Current = panels.Find(i => i.Id == "effects");
                            var kept = (FoldersViewModel)vm.Current!.Settings;
                            kept.AddToBoth = false;
                            kept.NewFolder = "metadata/a_boss";
                            kept.AddCommand.Execute(null);
                            kept.AddToBoth = true;
                            kept.NewFolder = "metadata/another_boss";
                            kept.AddCommand.Execute(null);
                            kept.Kept.First(k => k.Folder == "metadata/another_boss").RemoveCommand.Execute(null);
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-kept-{width}x{height}.png"));
                            kept.NewFolder = "metadata/particles/a_boss";
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-kept-wrong-list-{width}x{height}.png"));
                            continue;
                        case "@groups":
                            // Effects and Particles with their bosses open: names, and folders with only a path.
                            foreach (var listId in new[] { "effects", "particles" })
                            {
                                vm.Current = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == listId);
                                ((FoldersViewModel)vm.Current.Settings).FolderGroups[0].IsOpen = true;
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-groups-{listId}-{width}x{height}.png"));
                            }
                            continue;
                        case "@fit":
                            // Effects before and after the game was asked which folders it has. Needs a real game file, which is only read.
                            vm.Current = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == "effects");
                            vm.Current.IsSelected = true;
                            var fit = (FoldersViewModel)vm.Current.Settings;
                            fit.FolderGroups[^1].IsOpen = false;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-fit-before-{width}x{height}.png"));
                            fit.CheckCommand.Execute(null);
                            await fit.Reading;
                            fit.Missing.IsOpen = true;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-fit-{width}x{height}.png"));
                            foreach (var panel in vm.Groups.SelectMany(g => g.Items).Select(i => i.Settings).OfType<FoldersViewModel>())
                                Console.WriteLine($"{game} {panel.Name}: {panel.KeptCount} shown, {panel.Missing.Count} not in this game");
                            continue;
                        case "@gone":
                            // Choices that an update removed, in the panels of Effects and Color Mods.
                            foreach (var (patchId, gone) in new[] { ("effects", "metadata/effects/environment/act8"), ("color-mods", "") })
                            {
                                vm.Current = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == patchId);
                                var choices = (IGameChoices)vm.Current.Patch;
                                var names = choices is ColorMods mods ? mods.Choices.Keys.Take(2).ToArray() : [gone];
                                choices.Memory.Load(new System.Text.Json.Nodes.JsonObject
                                {
                                    ["gone"] = new System.Text.Json.Nodes.JsonArray([.. names.Select(n => (System.Text.Json.Nodes.JsonNode?)n)]),
                                });
                                vm.Current.Settings.ShowGone();
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-gone-{patchId}-{width}x{height}.png"));
                            }
                            continue;
                        case "@hideonly":
                            // Effects hides one folder, first with Particles on Clean and then on the same list. With a game file also a search.
                            var pair = vm.Groups.SelectMany(g => g.Items).Where(i => i.Id is "effects" or "particles").ToList();
                            pair.ForEach(i => i.IsSelected = true);
                            vm.Current = pair.Find(i => i.Id == "effects");
                            var only = (FoldersViewModel)vm.Current!.Settings;
                            only.IsOnly = true;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-hideonly-empty-{width}x{height}.png"));
                            only.OnlyInOtherCommand.Execute(null);
                            only.AddToBoth = false;
                            only.Keep("metadata/effects/spells/shock_nova");
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-hideonly-{width}x{height}.png"));
                            if (path.Length > 0)
                            {
                                only.NewFolder = "nova";
                                await only.Reading;
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-hideonly-search-{width}x{height}.png"));
                                only.NewFolder = "";
                            }
                            continue;
                        case "@bulk":
                            // Actions for all shown rows, after one was used. They need a real game file, which is only read.
                            foreach (var patchId in new[] { "color-mods", "unique-items" })
                            {
                                var bulkItem = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == patchId);
                                bulkItem.IsSelected = true;
                                vm.Current = bulkItem;
                                for (var i = 0; i < 100 && !((BulkViewModel)bulkItem.Settings).HasShown; i++)
                                    await Task.Delay(200);
                                if (bulkItem.Settings is ColorModsViewModel lines)
                                {
                                    await Task.Delay(500);
                                    Save(window, Path.Combine(outDir, $"{game}-bulk-all-{width}x{height}.png"));
                                    lines.Search = "damage";
                                    lines.MoveShownCommand.Execute(lines.Groups[0]);
                                }
                                else if (bulkItem.Settings is UniqueItemsViewModel uniques)
                                {
                                    uniques.ItemSearch = "the";
                                    uniques.TurnOnShownCommand.Execute(null);
                                }
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-bulk-{patchId}-{width}x{height}.png"));
                            }
                            continue;
                        case "@pastelist":
                            // A pasted list, with made-up rows: no game file and no clipboard is used.
                            var uniquesItem = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == "unique-items");
                            vm.Current = uniquesItem;
                            await Task.Delay(700);
                            Save(window, Path.Combine(outDir, $"{game}-pastelist-off-{width}x{height}.png"));
                            var pasted = (UniqueItemsViewModel)uniquesItem.Settings;
                            pasted.ShowItems(["Atziri's Disfavour", "Headhunter", "Kaom's Heart", "Mageblood", "Shavronne's Wrappings", "The Squire", "Voltaxic Rift"]);
                            pasted.Paste("Mageblood");
                            pasted.Paste("mageblood\nHeadhunter, Kaom\u2019s Heart\nThe Squire\nHeadhuntr\nSome Name That Nobody Knows");
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-pastelist-{width}x{height}.png"));
                            continue;
                        case "@language":
                            // The other language in the open window, after the memory was cleaned: the texts follow it only weakly.
                            for (var i = 0; i < 2; i++)
                            {
                                GC.Collect();
                                GC.WaitForPendingFinalizers();
                                if (vm.IsEnglish) vm.IsVietnamese = true;
                                else vm.IsEnglish = true;
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-language-{(vm.IsEnglish ? "en" : "vi")}-{width}x{height}.png"));
                            }
                            continue;
                        case "@uniqueicon":
                            // The icon for all uniques, two with their own, and the picker of one of those. It needs a real game file, which is only read.
                            var uniqueItem = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == "unique-items");
                            uniqueItem.IsSelected = true;
                            vm.Current = uniqueItem;
                            var icons = (UniqueItemsViewModel)uniqueItem.Settings;
                            for (var i = 0; i < 100 && !icons.HasShown; i++)
                                await Task.Delay(200);
                            icons.SharedIcon.PickCommand.Execute(new IconViewModel("NPC", null, false));
                            foreach (var row in icons.Choices.Take(3).Where((_, i) => i != 1))
                                row.Icon.PickCommand.Execute(new IconViewModel("QuestObject", null, false));
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-uniqueicon-{width}x{height}.png"));
                            var ownPicker = window.GetVisualDescendants().OfType<Button>().First(b => b.DataContext is IconPickerViewModel { CanFollow: true } && b.Flyout is not null);
                            ownPicker.Flyout!.ShowAt(ownPicker);
                            await Task.Delay(700);
                            Save(window, Path.Combine(outDir, $"{game}-uniqueicon-picker-{width}x{height}.png"));
                            ownPicker.Flyout.Hide();
                            icons.UseForAllCommand.Execute(null);
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-uniqueicon-all-{width}x{height}.png"));
                            continue;
                        case "@parts":
                            // Parts that found nothing in the last Apply, in the panels that can say so.
                            foreach (var (patchId, missing) in new[] { ("environment", new[] { "fog", "clouds_intensity" }), ("monster-icons", ["magic"]),
                                ("minimap", [Minimap.RevealPart, Minimap.FloorPart]) })
                            {
                                vm.Current = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == patchId);
                                ((IPatchParts)vm.Current.Patch).Parts.Begin(missing.Select(m => (m, m)));
                                PartReport.Show([vm.Current.Patch], new PatchResult(0, 0, 0, 0, 0, []));
                                vm.Current.Settings.ShowParts();
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-parts-{patchId}-{width}x{height}.png"));
                            }
                            continue;
                        case "@blocked":
                            vm.OodleProblem = new OodleProblem(ErrorAdvice.MayBeBlocked("oo2core.dll"), false, new DllNotFoundException(), Denied: true);
                            break;
                        case "@replaced":
                            // An update replaced most of the patched files.
                            vm.PatchedFiles = 50732;
                            vm.ShowReplaced(48210, 2522, ReplacedBy.Update);
                            break;
                        case "@settings":
                            vm.Notice = new Notice(NoticeKind.Warning, MainWindowViewModel.SettingsLostText);
                            break;
                        case "@putback":
                            vm.PatchedFiles = 50732;
                            vm.ShowReplaced(50732, 0, ReplacedBy.Launcher);
                            break;
                        case "@loop":
                            vm.PatchedFiles = 50732;
                            vm.ShowReplaced(50732, 0, ReplacedBy.LauncherAgain);
                            break;
                        case "@stopped":
                            vm.PatchedFiles = 50732;
                            vm.State = InstallState.Unfinished;
                            vm.Notice = MainWindowViewModel.ErrorNotice(new IOException("The device is not ready."), "");
                            break;
                        case "@outdated":
                        {
                            var patches = vm.Groups.SelectMany(g => g.Items).Select(i => i.Patch).Where(p => p is not UniqueItems).ToList();
                            vm.PatchedFiles = 50732;
                            await vm.LookForUpdateAsync(() => Task.FromResult<GitHubUpdateChecker.UpdateInfo?>(new(true, "v9.9.9", "v1.2.5", "https://example.com")));
                            vm.Notice = MainWindowViewModel.AppliedNotice(patches, new PatchResult(0, 50732, 0, 0, 0, [patches.Single(p => p.Id == "delirium")]),
                                new(true, "v9.9.9", "v1.2.5", "https://example.com"));
                            break;
                        }
                        case "@unfinished":
                            vm.PatchedFiles = 50732;
                            vm.Notice = null;
                            vm.State = InstallState.Unfinished;
                            break;
                        case "@busy":
                            vm.Notice = null;
                            vm.IsBusy = true;
                            (vm.OffersCancel, vm.CanCancel) = (true, true);
                            vm.Stage = T($"Checking {21504:N0}/{65145:N0}");
                            vm.ProgressMax = 65145;
                            vm.Progress = 21504;
                            break;
                        case "@checking":
                            (vm.PatchedFiles, vm.IsBusy, vm.IsChecking) = (50732, true, true);
                            (vm.Stage, vm.ProgressMax, vm.Progress) = (T($"Backup {21504:N0}/{50732:N0}"), 50732, 21504);
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-checking-{width}x{height}.png"));
                            (vm.IsChecking, vm.IsBusy) = (false, false);
                            vm.MissingFiles = 4210;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-missing-{width}x{height}.png"));
                            vm.MissingFiles = 0;
                            continue;
                        case "@start":
                            // Starting the game after an Apply and a Restore, with a result that needs attention, and in the search.
                            foreach (var on in vm.Groups.SelectMany(g => g.Items))
                                on.IsSelected = true;
                            var chosen = vm.Groups.SelectMany(g => g.Items).Select(i => i.Id).ToList();
                            var round = PatchSearch.Start(path.Length > 0 ? path : "Content.ggpk", chosen);
                            round.Applied(chosen, null);
                            var done = T($"{T($"Applied {T($"{vm.SelectedCount} patches")}")}, {T($"{50732:N0} files")} changed");
                            vm.StartLink = "steam://";
                            foreach (var (name, show) in new (string, Action)[]
                            {
                                ("applied", () => { vm.PatchedFiles = 50732; vm.Notice = new Notice(NoticeKind.Success, done) { GameIsReady = true }; }),
                                ("warning", () => vm.Notice = new Notice(NoticeKind.Warning, done + ". " + T($"Nothing found for {Known("Color Mods")}: wrong game or outdated PoE Redux")) { GameIsReady = true }),
                                ("search", () => { vm.Notice = null; vm.ShowSearch(round); }),
                                ("restored", () => { vm.ShowSearch(null); vm.PatchedFiles = 0; vm.Notice = new Notice(NoticeKind.Success, T($"Restored {T($"{50732:N0} files")}")) { GameIsReady = true }; }),
                            })
                            {
                                show();
                                foreach (var language in new[] { "en", "vi" })
                                {
                                    vm.IsVietnamese = language == "vi";
                                    vm.IsEnglish = language == "en";
                                    await Task.Delay(500);
                                    Save(window, Path.Combine(outDir, $"{game}-start-{name}-{language}-{width}x{height}.png"));
                                }
                            }
                            vm.IsEnglish = true;
                            vm.StartLink = null;
                            vm.Notice = null;
                            continue;
                        case "@find":
                            async Task Draw(string name)
                            {
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-find-{name}-{width}x{height}.png"));
                            }
                            foreach (var row in vm.Groups.SelectMany(g => g.Items))
                                row.IsSelected = true;
                            vm.PatchedFiles = 50732;
                            await Draw("offer");
                            var everyId = vm.Groups.SelectMany(g => g.Items).Select(i => i.Id).ToList();
                            var hunt = PatchSearch.Start(path.Length > 0 ? path : "Content.ggpk", everyId);
                            vm.ShowSearch(hunt);
                            await Draw("first");
                            while (hunt.Step != SearchStep.Found)
                            {
                                hunt.Applied(everyId, null);
                                if (hunt.Step is SearchStep.Half or SearchStep.Others)
                                {
                                    vm.ShowSearch(hunt);
                                    await Draw(hunt.Step.ToString().ToLowerInvariant());
                                }
                                hunt.Answer(hunt.Step == SearchStep.Again || hunt.Testing.Contains("camera"));
                            }
                            vm.ShowSearch(hunt);
                            await Draw("found");
                            vm.ShowSearch(null);
                            vm.PatchedFiles = 0;
                            continue;
                        case "@gameerror":
                            // The game's error, before and after it was read. Without a game nothing is patched, so the answer is given.
                            foreach (var row in vm.Groups.SelectMany(g => g.Items))
                                row.IsSelected = true;
                            vm.PatchedFiles = 50732;
                            vm.AsksForError = true;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-gameerror-ask-{width}x{height}.png"));
                            vm.ErrorText = "\"Metadata/Effects/Environment/League_Affliction/fogAttachment.ao\": Error: Wrong version number";
                            foreach (var (name, ids) in new (string, string[])[] { ("one", ["delirium"]), ("two", ["effects", "particles"]) })
                            {
                                vm.ShowError(new GameError("metadata/effects/environment/league_affliction/fogattachment.ao", true, ids));
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-gameerror-{name}-{width}x{height}.png"));
                            }
                            vm.IsVietnamese = true;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-gameerror-vi-{width}x{height}.png"));
                            vm.IsEnglish = true;
                            vm.CloseErrorCommand.Execute(null);
                            vm.ErrorText = "";
                            vm.PatchedFiles = 0;
                            continue;
                        case "@recent":
                            // The list of installs beside the path: in use, missing, and one that was only found. Empty first.
                            vm.IsBusy = false;
                            var choose = window.FindControl<Button>("InstallsButton")!;
                            foreach (var part in new[] { "empty", "list" })
                            {
                                choose.Flyout!.ShowAt(choose);
                                await Task.Delay(1500);
                                vm.KnownInstalls = part == "empty" ? [] :
                                [
                                    new(@"D:\SteamLibrary\steamapps\common\Path of Exile\Bundles2\_.index.bin", true, true, true, false, false),
                                    new(@"C:\Program Files (x86)\Grinding Gear Games\Path of Exile\Content.ggpk", false, true, false, true, false),
                                    new(@"G:\Games\A folder with a long name to see how it ends\Grinding Gear Games\Path of Exile\Content.ggpk", true, false, false, true, false),
                                    new(@"E:\Epic Games\PathOfExile\Bundles2\_.index.bin", false, true, false, false, true),
                                ];
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-recent-{part}-{width}x{height}.png"));
                                choose.Flyout.Hide();
                            }
                            continue;
                        case "@installs":
                            vm.Installs =
                            [
                                new FoundInstall(vm.Game, "Steam", Path.Combine("D:", "SteamLibrary", "steamapps", "common", "Path of Exile", "Bundles2", "_.index.bin")),
                                new FoundInstall(vm.Game, "Standalone", Path.Combine("C:", "Program Files (x86)", "Grinding Gear Games", "Path of Exile", "Content.ggpk")),
                            ];
                            break;
                        case "@setup":
                            // Both steps in both languages, what step 2 can say, and "Change" with a long path. Needs an empty path.
                            FoundInstall[] installs =
                            [
                                new FoundInstall(vm.Game, "Steam", Path.Combine("D:", "SteamLibrary", "steamapps", "common", "Path of Exile", "Bundles2", "_.index.bin")),
                                new FoundInstall(vm.Game, "Standalone", Path.Combine("C:", "Program Files (x86)", "Grinding Gear Games", "Path of Exile", "Content.ggpk")),
                            ];
                            var gameFile = Path.Combine(outDir, "a folder with a long name, so that the header has to cut the path of the game file", "Path of Exile", "Content.ggpk");
                            Directory.CreateDirectory(Path.GetDirectoryName(gameFile)!);
                            File.WriteAllText(gameFile, "");
                            foreach (var (name, show) in new (string, Action)[]
                            {
                                ("game", () => { }),
                                ("none", () => vm.ChooseGameCommand.Execute(vm.Game)),
                                ("several", () => vm.SetupInstalls = [.. installs.Select(i => new SetupInstall(i, _ => { }) { IsPatched = i.Launcher == "Steam" })]),
                                ("missing", () => vm.SetupPath = installs[0].Path),
                                ("othergame", () => { vm.SetupPath = gameFile; vm.SetupFileGame = vm.Game == PoeGame.PoE1 ? PoeGame.PoE2 : PoeGame.PoE1; }),
                                ("one", () => { vm.SetupInstalls = [new SetupInstall(new FoundInstall(vm.Game, "Steam", gameFile), _ => { }) { IsChosen = true }]; vm.SetupFileGame = null; }),
                                ("done", () => vm.ContinueSetupCommand.Execute(null)),
                                ("change", () => vm.ChangeFileCommand.Execute(null)),
                                ("runtime", () => vm.OodleProblem = new OodleProblem(T("The Visual C++ runtime that PoeRedux needs is missing."), true, new DllNotFoundException())),
                            })
                            {
                                show();
                                foreach (var language in new[] { "en", "vi" })
                                {
                                    vm.IsVietnamese = language == "vi";
                                    vm.IsEnglish = language == "en";
                                    await Task.Delay(300);
                                    Save(window, Path.Combine(outDir, $"{game}-setup-{name}-{language}-{width}x{height}.png"));
                                }
                                vm.IsEnglish = true;
                                var focus = window.FocusManager?.GetFocusedElement() as Control;
                                Console.WriteLine($"{name}: {vm.SetupStep}, focus on {focus?.Name ?? focus?.GetType().Name ?? "nothing"}");
                                if (name != "change")
                                    continue;
                                // Escape is Back (SW-4).
                                var before = vm.GamePath;
                                focus?.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Escape, Source = focus });
                                Console.WriteLine($"after Escape: {vm.SetupStep}, same file {before == vm.GamePath}");
                                vm.ChangeFileCommand.Execute(null);
                            }
                            vm.OodleProblem = null;
                            continue;
                        case "@quick":
                            // The small window of a shortcut in both languages: during the run, and with a long result.
                            foreach (var language in Enum.GetValues<Language>())
                            {
                                Phrase.SystemLanguage = language; // the model takes it from here
                                var quick = new QuickApplyViewModel(vm.Game, () => null);
                                quick.Model.Stage = T($"Checking {1200:N0}/{4800:N0}");
                                (quick.Model.ProgressMax, quick.Model.Progress) = (4800, 1200);
                                var small = new QuickApplyWindow();
                                small.Show(); // without its model it does not start a run
                                small.DataContext = quick;
                                foreach (var (name, result) in new (string, Notice?)[]
                                {
                                    ("run", null),
                                    ("done", new Notice(NoticeKind.Success, T($"{T($"Applied {T($"{3} patches")}")}, {T($"{50732:N0} files")} changed"))),
                                    ("refused", new Notice(NoticeKind.Error, T($"Nothing was applied. PoeRedux has a question first: {MainWindowViewModel.LargeBackupTitle(3L << 30)} Open PoeRedux and click Apply."))),
                                })
                                {
                                    quick.Result = result;
                                    await Task.Delay(300);
                                    Save(small, Path.Combine(outDir, $"{game}-quick-{name}-{language}.png"));
                                }
                                small.Close();
                            }
                            continue;
                        case "@windows":
                            // What every player sees, in both languages and at the smallest and the usual size, for init.sh. Needs an empty path.
                            foreach (var (name, show) in new (string, Action)[]
                            {
                                ("setup-game", () => { }),
                                ("setup-file", () => vm.ChooseGameCommand.Execute(vm.Game)),
                                ("basic", () => { vm.LookAroundCommand.Execute(null); vm.IsBasic = true; }),
                                ("advanced", () => vm.IsAdvanced = true),
                            })
                            {
                                show();
                                foreach (var (w, h) in new[] { (1000, 540), (1120, 740) })
                                {
                                    window.Width = w;
                                    window.Height = h;
                                    foreach (var language in new[] { "en", "vi" })
                                    {
                                        vm.IsVietnamese = language == "vi";
                                        vm.IsEnglish = language == "en";
                                        await Task.Delay(300);
                                        Save(window, Path.Combine(outDir, $"{game}-{name}-{language}-{w}x{h}.png"));
                                    }
                                }
                            }
                            vm.IsEnglish = true;
                            window.Width = width;
                            window.Height = height;
                            await Task.Delay(300);
                            continue;
                        case "@confirm":
                            vm.IsBusy = false;
                            var dialog = new ConfirmDialog(T("Delete the backup?"), MainWindowViewModel.DeleteBackupWarning(50732, 1_288_490_189, @"C:\Backups"), T("Delete backup"), T("Keep backup"));
                            dialog.Show(window);
                            await Task.Delay(700);
                            Save(dialog, Path.Combine(outDir, $"{game}-confirm.png"));
                            dialog.Close();
                            continue;
                        case "@largebackup":
                            vm.IsBusy = false;
                            var spokenBefore = Phrase.Language;
                            foreach (var language in Enum.GetValues<Services.Language>())
                            {
                                Phrase.Language = language;
                                var large = new ConfirmDialog(MainWindowViewModel.LargeBackupTitle(1_288_490_189), MainWindowViewModel.LargeBackupText(1_288_490_189, @"C:\Backups"),
                                    T("Back up and apply"), T("Cancel"));
                                large.Show(window);
                                await Task.Delay(700);
                                Save(large, Path.Combine(outDir, $"{game}-largebackup-{language}.png"));
                                large.Close();
                            }
                            Phrase.Language = spokenBefore;
                            continue;
                        case "@about":
                            var languageBefore = Phrase.Language;
                            foreach (var language in Enum.GetValues<Services.Language>())
                            {
                                Phrase.Language = language;
                                var about = new AboutDialog();
                                about.Show(window);
                                await Task.Delay(700);
                                Save(about, Path.Combine(outDir, $"{game}-about-{language}.png"));
                                about.Close();
                            }
                            Phrase.Language = languageBefore;
                            continue;
                        case "@profiles":
                            // The list with none and with some, then the question before an import, in both languages.
                            var profilesBefore = Phrase.Language;
                            foreach (var language in Enum.GetValues<Services.Language>())
                            {
                                Phrase.Language = language;
                                var choices = new GameSettings { Selected = ["camera", "minimap"] };
                                async Task DrawProfiles(string part, Action<ProfilesViewModel>? change = null)
                                {
                                    var profiles = new ProfilesViewModel(vm.Game, choices, Patches.PatchCatalog.Create, () => { }, _ => { });
                                    var list = new ProfilesDialog(profiles);
                                    list.Show(window);
                                    change?.Invoke(profiles);
                                    await Task.Delay(500);
                                    Save(list, Path.Combine(outDir, $"{game}-profiles-{part}-{language}.png"));
                                    list.Close();
                                }
                                await DrawProfiles("none");
                                choices.Profiles.Add(Profile.Of(new GameSettings { Selected = ["camera", "effects", "particles"] }, "", isBefore: true));
                                choices.Profiles.Add(Profile.Of(choices, "Maps"));
                                choices.Profiles.Add(Profile.Of(new GameSettings { Selected = ["camera"] }, "Bosses that hit hard, for the group"));
                                await DrawProfiles("some", p => { p.NewName = "Maps"; p.SaveCommand.Execute(null); });
                                for (var i = 0; i < 6; i++)
                                    choices.Profiles.Add(Profile.Of(new GameSettings(), "Profile " + i));
                                await DrawProfiles("many", p => p.NewName = "maps");
                                var file = """{"poeRedux":"profile","game":"GAME","name":"Maps","path":"C:/x","selected":["camera","black-screen","new-one"],"patches":{"camera":{"zoom":2.7},"minimap":{"edgeColor":"no"}}}""".Replace("GAME", vm.Game.ToString(), StringComparison.Ordinal);
                                var import = ProfileFile.Read(System.Text.Encoding.UTF8.GetBytes(file), vm.Game, Patches.PatchCatalog.Create(vm.Game));
                                var add = new ConfirmDialog(T("Add this profile?"), ProfilesViewModel.ImportQuestion(import, vm.Game, "Maps (2)"), T("Add"), T("Cancel"));
                                add.Show(window);
                                await Task.Delay(500);
                                Save(add, Path.Combine(outDir, $"{game}-profiles-import-{language}.png"));
                                add.Close();
                            }
                            Phrase.Language = profilesBefore;
                            continue;
                        case "@copy":
                            // The menu, the question before a copy to the other game, and the status bar and menu after it.
                            vm.IsBusy = false;
                            var ask = new ConfirmDialog(T($"Copy your choices to {"PoE 2"}?"), MainWindowViewModel.CopyQuestion(vm.Game, 7), T("Copy"), T("Cancel"));
                            ask.Show(window);
                            await Task.Delay(700);
                            Save(ask, Path.Combine(outDir, $"{game}-copy-question.png"));
                            ask.Close();
                            var services = vm.Window;
                            vm.Window = new Yes();
                            await vm.CopyChoicesCommand.ExecuteAsync(null);
                            var menu = window.FindControl<Button>("MoreButton")!;
                            menu.Flyout!.ShowAt(menu);
                            await Task.Delay(700);
                            Save(window, Path.Combine(outDir, $"{game}-copy-{width}x{height}.png"));
                            menu.Flyout.Hide();
                            vm.Window = services;
                            continue;
                        case "@remove":
                            // The menu beside Minimize, then both questions before PoeRedux's files go.
                            vm.IsBusy = false;
                            var more = window.FindControl<Button>("MoreButton")!;
                            more.Flyout!.ShowAt(more);
                            await Task.Delay(700);
                            Save(window, Path.Combine(outDir, $"{game}-remove-menu-{width}x{height}.png"));
                            more.Flyout.Hide();
                            PatchedInstall[] patched =
                            [
                                new(Models.PoeGame.PoE1, @"C:\Program Files (x86)\Grinding Gear Games\Path of Exile\Content.ggpk", 50732, false),
                                new(Models.PoeGame.PoE2, @"D:\SteamLibrary\steamapps\common\Path of Exile 2\Bundles2\_.index.bin", 38110, false),
                            ];
                            foreach (var (part, question) in new[]
                            {
                                ("restore", new ConfirmDialog(T("Remove PoeRedux's files?"), MainWindowViewModel.RemoveQuestion(patched), T("Restore the originals"), T("Cancel"))),
                                ("delete", new ConfirmDialog(T("Delete PoeRedux's files?"),
                                    MainWindowViewModel.DeleteFilesQuestion(@"C:\Users\Ann\AppData\Local\PoeRedux", @"C:\Users\Ann\Downloads\PoeRedux.exe"), T("Delete them"), T("Keep them"))),
                            })
                            {
                                question.Show(window);
                                await Task.Delay(700);
                                Save(question, Path.Combine(outDir, $"{game}-remove-{part}.png"));
                                question.Close();
                            }
                            continue;
                        case "@menu":
                            // The menu with a backup, opened and closed by keyboard. It prints where the focus is (MN-3, QS-3).
                            (vm.Notice, vm.PatchedFiles, vm.LastGood, vm.LastApplied) = (null, 50732, new DateTime(2026, 12, 23), new DateTime(2026, 12, 24));
                            var dots = window.FindControl<Button>("MoreButton")!;
                            void Press(Avalonia.Input.Key key)
                            {
                                var target = window.FocusManager?.GetFocusedElement() ?? window;
                                foreach (var pressed in new[] { Avalonia.Input.InputElement.KeyDownEvent, Avalonia.Input.InputElement.KeyUpEvent })
                                    target.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = pressed, Key = key, Source = target });
                            }
                            void PrintFocus(string when)
                            {
                                var focused = window.FocusManager?.GetFocusedElement();
                                Console.WriteLine($"{when}: {(focused as MenuItem)?.Header ?? (focused as Control)?.Name ?? focused?.GetType().Name ?? "nothing"} has the focus");
                            }
                            dots.Focus(Avalonia.Input.NavigationMethod.Tab);
                            Press(Avalonia.Input.Key.Enter);
                            await Task.Delay(700);
                            PrintFocus("menu open");
                            Save(window, Path.Combine(outDir, $"{game}-menu-{width}x{height}.png"));
                            Press(Avalonia.Input.Key.Escape);
                            await Task.Delay(300);
                            PrintFocus($"after Escape, open {dots.Flyout!.IsOpen}");
                            continue;
                        case "@readonly":
                            // An Apply that stopped at read-only files, without a game (RO-2).
                            vm.ShowReadOnly();
                            break;
                        case "@filter":
                            // Advanced with each filter, and with one patch switched after the click (FT-3).
                            vm.IsAdvanced = true;
                            var tiles = vm.Groups.SelectMany(g => g.Items).ToList();
                            vm.IsBalanced = true;
                            foreach (var (name, use) in new (string, Action)[] { ("all", () => { }), ("on", () => vm.ShowsOn = true),
                                ("switched", () => tiles.First(i => i.IsSelected).IsSelected = false), ("off", () => vm.ShowsOff = true),
                                ("waiting", () => { tiles[0].Waits = tiles[9].Waits = true; vm.ShowsWaiting = true; }),
                                ("vi", () => vm.IsVietnamese = true) })
                            {
                                use();
                                await Task.Delay(300);
                                Save(window, Path.Combine(outDir, $"{game}-filter-{name}-{width}x{height}.png"));
                                Console.WriteLine($"{name}: {string.Join(", ", tiles.Where(i => i.IsShown).Select(i => i.Id))}");
                            }
                            continue;
                        case "@presets":
                            // Each preset after own patches, then Undo. The window does what a click does.
                            foreach (var (name, use) in new (string, Action)[] { ("own", () => { }), ("balanced", () => vm.IsBalanced = true), ("info", () => vm.IsInfoOnly = true),
                                ("undone", () => vm.UndoPresetCommand.Execute(null)), ("custom", () => vm.IsCustom = true) })
                            {
                                use();
                                await Task.Delay(500);
                                Save(window, Path.Combine(outDir, $"{game}-presets-{name}-{width}x{height}.png"));
                                Console.WriteLine($"{name}: {string.Join(", ", vm.Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).Select(i => i.Id))}; marked: "
                                    + string.Join(", ", window.GetVisualDescendants().OfType<RadioButton>().Where(r => r.GroupName == "preset" && r.IsChecked == true).Select(Avalonia.Automation.AutomationProperties.GetName)));
                            }
                            continue;
                        case "@wronggame":
                            vm.PatchedFiles = 0;
                            vm.FileGame = vm.Game == PoeGame.PoE1 ? PoeGame.PoE2 : PoeGame.PoE1;
                            vm.Notice = new Notice(NoticeKind.Warning, Phrase.Raw(vm.WrongGameText!));
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-wronggame-{width}x{height}.png"));
                            (vm.FileGame, vm.Notice) = (null, null);
                            continue;
                        case "@flyout":
                            // Opens the group picker of the second mod line in Color Mods.
                            var groupButton = window.GetVisualDescendants().OfType<Button>()
                                .Where(b => b.Flyout is Flyout && b.DataContext is ModLineViewModel).Skip(1).FirstOrDefault();
                            groupButton?.Flyout?.ShowAt(groupButton);
                            await Task.Delay(800);
                            Save(window, Path.Combine(outDir, $"{game}-flyout-{width}x{height}.png"));
                            groupButton?.Flyout?.Hide();
                            continue;
                        case "@groupcolor":
                            // Opens the color flyout of the first Color Mods group and captures each tab.
                            var chip = window.GetVisualDescendants().OfType<Button>()
                                .FirstOrDefault(b => b.Flyout is Flyout && b.DataContext is ModGroupViewModel);
                            if (chip?.Flyout is { } chipFlyout)
                                await CaptureColorTabs(window, () => chipFlyout.ShowAt(chip), chipFlyout.Hide, Path.Combine(outDir, $"{game}-groupcolor-{width}x{height}"));
                            continue;
                        case "@colorpicker":
                            // Opens the first ColorPicker of the current settings panel and captures each tab.
                            var picker = window.GetVisualDescendants().OfType<ColorPicker>().FirstOrDefault();
                            var dropDown = picker?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Flyout is not null);
                            if (dropDown?.Flyout is { } pickerFlyout)
                                await CaptureColorTabs(window, () => pickerFlyout.ShowAt(dropDown), pickerFlyout.Hide, Path.Combine(outDir, $"{game}-colorpicker-{width}x{height}"), picker);
                            continue;
                        case "@iconpicker":
                        case "@iconsearch":
                            // Opens the icon picker of the first Monster Icons switch; @iconsearch types "boss" into
                            // its search first. The icons are read from the game file when the panel opens.
                            await Task.Delay(2500);
                            var iconButton = window.GetVisualDescendants().OfType<Button>()
                                .FirstOrDefault(b => b.Flyout is Flyout && b.DataContext is IconPickerViewModel);
                            if (iconButton?.DataContext is IconPickerViewModel choice)
                                choice.Search = id == "@iconsearch" ? "boss" : "";
                            iconButton?.Flyout?.ShowAt(iconButton);
                            if (iconButton is not null)
                                IconPickerView.ScrollToPicked(iconButton);
                            await Task.Delay(1200);
                            Save(window, Path.Combine(outDir, $"{game}-{id.TrimStart('@')}-{width}x{height}.png"));
                            iconButton?.Flyout?.Hide();
                            continue;
                        default:
                            if (vm.Groups.SelectMany(g => g.Items).FirstOrDefault(i => i.Id == id) is { } item)
                            {
                                vm.Current = item;
                                await item.Settings.Reading; // so that its list is drawn, and not the wait for it
                            }
                            break;
                    }
                    await Task.Delay(500);
                    Save(window, Path.Combine(outDir, $"{game}-{id.TrimStart('@')}-{width}x{height}.png"));
                }
                lifetime.Shutdown();
            });
        }).StartWithClassicDesktopLifetime([]);
    }

    // A ColorPicker owns the tabs of its own flyout; a ColorView placed in a flyout is found once it is open.
    private static async Task CaptureColorTabs(Window window, Action show, Action hide, string filePrefix, ColorView? colorView = null)
    {
        show();
        await Task.Delay(800);
        colorView ??= window.GetVisualDescendants().OfType<ColorView>().FirstOrDefault(v => v is not ColorPicker);
        for (var tab = 0; tab < 3; tab++)
        {
            if (colorView is null)
                break;
            if (tab == 1 && !colorView.IsColorPaletteVisible)
                continue;
            colorView.SelectedIndex = tab;
            await Task.Delay(500);
            Save(window, $"{filePrefix}-tab{tab}.png");
        }
        hide();
        await Task.Delay(300);
    }

    /// <summary>Answers every question with yes, without showing it.</summary>
    private sealed class Yes : IWindowServices
    {
        public Task<string?> PickGameFileAsync(string? startFolder) => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message, string confirm, string cancel) => Task.FromResult(true);
        public void Open(string pathOrUrl) { }
    }

    private static void Save(Window window, string file)
    {
        var size = new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height);
        using var bitmap = new RenderTargetBitmap(size);
        bitmap.Render(window);
        bitmap.Save(file, new PngBitmapEncoderOptions());
    }
}
#endif
