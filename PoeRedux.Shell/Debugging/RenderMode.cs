#if DEBUG
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PoeRedux.Patches;
using PoeRedux.Patches.ModColors;
using PoeRedux.Services;
using PoeRedux.ViewModels;
using PoeRedux.Views;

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
        Program.BuildAvaloniaApp().With(new Win32PlatformOptions { OverlayPopups = true }).AfterSetup(_ =>
        {
            Dispatcher.UIThread.Post(async () =>
            {
                var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
                var window = lifetime.MainWindow!;
                window.Width = width;
                window.Height = height;
                var vm = (MainWindowViewModel)window.DataContext!;
                await Task.Delay(800);
                foreach (var id in ids.Count > 0 ? ids : ["first"])
                {
                    // "@" ids set a window state instead of choosing a patch.
                    switch (id)
                    {
                        case "@success":
                            vm.PatchedFiles = 50732;
                            vm.Notice = new Notice(NoticeKind.Success, $"Applied {vm.SelectedCount} patches, 50,732 files changed");
                            break;
                        case "@warning":
                            vm.PatchedFiles = 50732;
                            vm.Notice = new Notice(NoticeKind.Warning, $"Applied {vm.SelectedCount - 1} of {vm.SelectedCount} patches, 50,732 files changed. Nothing found for Color Mods: wrong game or outdated PoE Redux");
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
                        case "@runtime":
                            vm.OodleProblem = new OodleProblem("The Visual C++ runtime that PoeRedux needs is missing.", true, new DllNotFoundException());
                            break;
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
                        case "@newlines":
                            // Lines that a league added to Color Mods, in the whole list and with the filter.
                            vm.Current = vm.Groups.SelectMany(g => g.Items).Single(i => i.Id == "color-mods");
                            var added = (ColorModsViewModel)vm.Current.Settings;
                            ModLine Mod(string key, string text, string category) => new(key, text, category);
                            List<ModLine> old = [Mod("a", "#% increased Monster Damage", "Monsters"), Mod("b", "Players are Cursed with Vulnerability", "Players")];
                            added.ShowLines(old);
                            added.ShowLines([.. old, Mod("c", "Monsters gain #% of their Physical Damage as Extra Fire Damage and steal Power, Frenzy and Endurance Charges on Hit", "Monsters"),
                                Mod("d", "Players cannot Regenerate Life", "Players")]);
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-newlines-{width}x{height}.png"));
                            added.Filter = LineFilter.New;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-newlines-filter-{width}x{height}.png"));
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
                            vm.Stage = "Checking 21,504/65,145";
                            vm.ProgressMax = 65145;
                            vm.Progress = 21504;
                            break;
                        case "@checking":
                            (vm.PatchedFiles, vm.IsBusy, vm.IsChecking) = (50732, true, true);
                            (vm.Stage, vm.ProgressMax, vm.Progress) = ("Backup 21,504/50,732", 50732, 21504);
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-checking-{width}x{height}.png"));
                            (vm.IsChecking, vm.IsBusy) = (false, false);
                            vm.MissingFiles = 4210;
                            await Task.Delay(500);
                            Save(window, Path.Combine(outDir, $"{game}-missing-{width}x{height}.png"));
                            vm.MissingFiles = 0;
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
                        case "@recent":
                            // The list of installs beside the path box: in use, missing, and one that was only found. Empty first.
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
                        case "@confirm":
                            vm.IsBusy = false;
                            var dialog = new ConfirmDialog("Delete the backup?", MainWindowViewModel.DeleteBackupWarning(50732, 1_288_490_189, @"C:\Backups"), "Delete backup", "Keep backup");
                            dialog.Show(window);
                            await Task.Delay(700);
                            Save(dialog, Path.Combine(outDir, $"{game}-confirm.png"));
                            dialog.Close();
                            continue;
                        case "@copy":
                            // The menu, the question before a copy to the other game, and the status bar and menu after it.
                            vm.IsBusy = false;
                            var ask = new ConfirmDialog("Copy your choices?", MainWindowViewModel.CopyQuestion(vm.Game, 7), "Copy", "Cancel");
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
                                ("restore", new ConfirmDialog("Remove PoeRedux's files?", MainWindowViewModel.RemoveQuestion(patched), "Restore the originals", "Cancel")),
                                ("delete", new ConfirmDialog("Delete PoeRedux's files?",
                                    MainWindowViewModel.DeleteFilesQuestion(@"C:\Users\Ann\AppData\Local\PoeRedux", @"C:\Users\Ann\Downloads\PoeRedux.exe"), "Delete them", "Keep them")),
                            })
                            {
                                question.Show(window);
                                await Task.Delay(700);
                                Save(question, Path.Combine(outDir, $"{game}-remove-{part}.png"));
                                question.Close();
                            }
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
                                vm.Current = item;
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
