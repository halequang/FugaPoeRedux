using LibBundle3.Nodes;
using PoeRedux.Data;
using PoeRedux.Helpers;
using PoeRedux.Models;
using PoeRedux.Services;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PoeRedux.Patches;

public sealed record UniqueChoice(string Name, int[] Rows, bool Partial);

/// <param name="Items">The uniques that can be marked.</param>
/// <param name="AlternateNames">Uniques with alternate art, which is not marked.</param>
/// <param name="WithoutModel">Uniques left out because the game has no file for the model that its table names.</param>
public sealed record UniqueCatalog(IReadOnlyList<UniqueChoice> Items, IReadOnlySet<string> AlternateNames, IReadOnlyList<string> WithoutModel)
{
    /// <summary>
    /// The names in <paramref name="selected"/> that cannot be marked: the game has no such unique, or none with a look
    /// of its own. Older settings can include a name whose only distinct look was alternate art; it is not reported.
    /// </summary>
    public string[] Missing(IEnumerable<string> selected) => selected.Except(Items.Select(i => i.Name), StringComparer.Ordinal)
        .Where(name => !AlternateNames.Contains(name)).Order(StringComparer.OrdinalIgnoreCase).ToArray();
}

public sealed class UniqueItems(PoeGame game) : IPatch, IPatchSettings
{
    internal const string World = "metadata/miscellaneousobjects/worlditem.ot";
    private const string DefaultIcon = "QuestObject";
    private sealed record Slot(string Tag, string Model, string Name);

    private string Table(string name) => (Game == PoeGame.PoE2 ? "data/balance/" : "data/") + name + ".datc64";
    public PoeGame Game => game;
    public string Name => "Unique Items";
    public string Id => "unique-items";
    public string Description => "Highlight selected unique drops";
    public HashSet<string> Selected { get; } = new(StringComparer.Ordinal);
    public bool NothingChosen => Selected.Count == 0;

    /// <summary>Selected uniques the last apply left out, because this game version does not have them.</summary>
    public IReadOnlyList<string> Missing { get; private set; } = [];

    private readonly Dictionary<string, string> _itemIcons = new(StringComparer.Ordinal);

    /// <summary>The icon of every unique without one of its own.</summary>
    public string Icon
    {
        get;
        set
        {
            if (MonsterIcons.IsIconName(value))
                field = value;
        }
    } = DefaultIcon;

    public string IconOf(string name) => _itemIcons.GetValueOrDefault(name, Icon);

    /// <summary>The uniques with an icon of their own, and that icon.</summary>
    public IReadOnlyDictionary<string, string> OwnIcons => _itemIcons;

    /// <summary>Gives a unique its own icon. It is kept even if it is <see cref="Icon"/> now, which can change later (OI-3).</summary>
    public void SetIcon(string name, string icon)
    {
        if (MonsterIcons.IsIconName(icon))
            _itemIcons[name] = icon;
    }

    /// <summary>Lets a unique follow <see cref="Icon"/> again.</summary>
    public void RemoveOwnIcon(string name) => _itemIcons.Remove(name);

    /// <summary>Lets every unique follow <see cref="Icon"/> again.</summary>
    public void RemoveOwnIcons() => _itemIcons.Clear();

    public void ResetSettings()
    {
        Selected.Clear();
        _itemIcons.Clear();
        Icon = DefaultIcon;
    }

    public JsonObject? SaveSettings()
    {
        JsonObject? settings = null;
        if (Icon != DefaultIcon)
            (settings ??= [])["icon"] = Icon;
        if (_itemIcons.Count > 0)
        {
            var icons = new JsonObject();
            foreach (var (name, icon) in _itemIcons.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                icons[name] = icon;
            (settings ??= [])["itemIcons"] = icons;
        }
        if (Selected.Count > 0)
            (settings ??= [])["items"] = new JsonArray(Selected.Order(StringComparer.Ordinal).Select(s => (JsonNode?)s).ToArray());
        return settings;
    }

    public void LoadSettings(JsonObject settings, Action<string>? ignored = null)
    {
        ResetSettings();
        if (SavedValue.Read<string>(settings["icon"], "icon", ignored, out var name, MonsterIcons.IsIconName))
            Icon = name;
        if (SavedValue.Object(settings["itemIcons"], "itemIcons", ignored) is { } icons)
            foreach (var (itemName, value) in icons)
                if (SavedValue.Read<string>(value, "itemIcons." + itemName, ignored, out var iconName, i => !string.IsNullOrWhiteSpace(itemName) && MonsterIcons.IsIconName(i)))
                    SetIcon(itemName, iconName);
        Selected.UnionWith(SavedValue.Strings(settings["items"], "items", ignored, item => !string.IsNullOrWhiteSpace(item)));
    }

    public UniqueCatalog ReadCatalog(string path) => GameIndex.ReadOnly(path, ReadCatalog);

    /// <summary>The same for the panel, which shares the open file with the other lists.</summary>
    public Task<UniqueCatalog> ReadCatalogAsync(string path) => GameLists.ReadAsync(path, ReadCatalog);

    private UniqueCatalog ReadCatalog(LibBundle3.Index index) =>
        Catalog(index.ReadRequired(Table("words")), index.ReadRequired(Table("uniquestashlayout")),
            new Dat64(index.ReadRequired(Table("itemvisualidentity"))), model => index.TryGetFile(model.ToLowerInvariant(), out _));

    // PoE 1 names the model of Hide of the Vendigo with a double slash; the file has a single one (checked on 23 Dec 2026).
    private static string Model(Dat64 visuals, int row) => Regex.Replace(visuals.String(row, 16), "/+", "/");

    private UniqueCatalog Catalog(byte[] words, byte[] layout, Dat64 visuals, Func<string, bool> hasFile)
    {
        if (visuals.RowWidth != (Game == PoeGame.PoE2 ? 1033 : 620))
            throw new InvalidDataException("Unsupported ItemVisualIdentity layout.");
        var names = new Dat64(words);
        var stash = new Dat64(layout);
        if (names.RowWidth != 64 || stash.RowWidth != 83)
            throw new InvalidDataException("Unsupported unique item table layout.");
        var owners = new Dictionary<int, HashSet<string>>();
        var alternateNames = new HashSet<string>(StringComparer.Ordinal);
        const int alternateArtFlag = 82;
        for (var i = 0; i < stash.RowCount; i++)
        {
            if (stash.ForeignRow(i, 0) is not int word || word >= names.RowCount || stash.ForeignRow(i, 16) is not int row)
                throw new InvalidDataException("Invalid unique item reference.");
            var name = names.String(word, 4).Trim();
            if (name.Length == 0)
                throw new InvalidDataException("Empty unique item name.");
            if (stash.Row(i)[alternateArtFlag] != 0)
            {
                alternateNames.Add(name);
                continue;
            }
            if (!owners.TryGetValue(row, out var set))
                owners[row] = set = new(StringComparer.Ordinal);
            set.Add(name);
        }
        // PoE 2 has uniques whose model is not in the game, three on 23 Dec 2026. They cannot be marked.
        var withoutModel = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        // Keep distinguishable regular variants, including those with different ground models.
        var items = owners.SelectMany(p => p.Value.Select(name => (name, row: p.Key)))
            .GroupBy(x => x.name, StringComparer.Ordinal)
            .Select(g =>
            {
                var rows = g.Where(x => owners[x.row].Count == 1).Select(x => x.row).ToArray();
                if (rows.Any(row => row < 0 || row >= visuals.RowCount))
                    throw new InvalidDataException("Invalid unique visual row.");
                var usable = Array.FindAll(rows, row => hasFile(Model(visuals, row)));
                if (usable.Length == 0 && rows.Length > 0)
                    withoutModel.Add(g.Key);
                return new UniqueChoice(g.Key, usable, usable.Length != g.Count());
            })
            .Where(item => item.Rows.Length > 0)
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        return new UniqueCatalog(items, alternateNames, [.. withoutModel]);
    }

    public void Collect(DirectoryNode root, PatchPlan plan)
    {
        Missing = [];
        if (NothingChosen)
            return;
        FileNode Require(string path) => GameTree.FindFile(root, path.ToLowerInvariant())
            ?? throw new InvalidDataException("The game has no " + path + ": verify the game files in your launcher.");
        var world = Require(World);
        var script = Encoding.Unicode.GetString(plan.ReadOriginal(world.Record));
        if (script.Contains("ekDropMarker"))
            throw new InvalidDataException("Restore the EyesKiller unique patch before applying Unique Items.");
        if (!script.Contains("WorldItem { }") || !script.Contains("label_position") ||
            script.Contains("on_construction_complete") || script.Contains("on_delete") || script.Contains("WorldDescription"))
            throw new InvalidDataException("Unsupported WorldItem script. Restore other loot patches first.");

        var file = Require(Table("itemvisualidentity"));
        var source = plan.ReadOriginal(file.Record);
        var table = new Dat64(source);
        var catalog = Catalog(Require(Table("words")).Record.Read().ToArray(),
            Require(Table("uniquestashlayout")).Record.Read().ToArray(), table,
            model => GameTree.FindFile(root, model.ToLowerInvariant()) is not null);
        var chosen = catalog.Items.Where(c => Selected.Contains(c.Name)).ToArray();
        // One removed or renamed item must not cost the user every patch.
        Missing = catalog.Missing(Selected);
        if (chosen.Length == 0)
            return;
        var available = plan.IdRows(root, MinimapIconPictures.TablePath(Game))
            ?? throw new InvalidDataException("Cannot read the minimap icons.");
        foreach (var item in chosen)
            if (!available.ContainsKey(IconOf(item.Name)))
                throw new InvalidDataException($"Choose an available minimap icon for {item.Name}.");
        var (bytes, slots) = Bind(source, table, chosen);
        // Share the source bytes, but give each unique its own animated object path.
        var models = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var slot in slots)
        {
            if (!models.TryGetValue(slot.Model, out var model))
                models[slot.Model] = model = plan.ReadOriginal(Require(slot.Model).Record);
            plan.AddResource(slot.Tag, model);
        }
        var names = slots.Select(s => s.Name).ToArray();
        if (!UsesNpcCaptions || names.Any(name => IconOf(name) != "NPC"))
            MinimapMarker.Register(plan);
        if (UsesNpcCaptions)
            plan.AddObject(CaptionType, Utf16.WithBom(CaptionTemplate + "\r\n"));
        AddMapNames(root, plan, names);
        var block = Script(slots);
        plan.Add(file, input => input.AsSpan().SequenceEqual(source) ? bytes
            : throw new InvalidDataException("Conflicting ItemVisualIdentity edit."));
        plan.Add(world, Utf16.Edit(text => text == script ? script.TrimEnd() + "\r\n" + block + "\r\n"
            : throw new InvalidDataException("Conflicting WorldItem edit.")));
    }

    // In PoE 1 the NPC icon alone on a regular marker did not display text.
    private bool UsesNpcCaptions => Game == PoeGame.PoE1;

    // Each drop spawns its own instance and sets the name on that instance.
    private const string CaptionType = "Metadata/PoeRedux/UniqueMarker";
    private const string CaptionTemplate = """
        version 3
        extends "nothing"

        BaseEvents
        {
            client_only = true
            no_serialise = true
        }

        Positioned
        {
            object_size = 0
            blocking = false
        }

        NPC {}

        MinimapIcon
        {
            icon = "NPC"
            view_distance = "9999"
        }
        """;

    private static (byte[] Bytes, Slot[] Slots) Bind(byte[] source, Dat64 table, IReadOnlyList<UniqueChoice> chosen)
    {
        var rows = chosen.SelectMany(c => c.Rows.Select(row => (Row: row, c.Name))).OrderBy(x => x.Row).ToArray();
        // Different uniques can share one ground model. Preserve the name in the dispatch key.
        var groups = rows.GroupBy(x => (Model: Model(table, x.Row), x.Name), x => x.Row).ToArray();
        // Use the first visual row as a stable id even when other items are deselected.
        var slots = groups.Select(g => new Slot(
            FormattableString.Invariant($"{PatchPlan.UniqueSlotPrefix}{g.First()}.ao"), g.Key.Model, g.Key.Name)).ToArray();

        // Refuse stale references even for unselected items before reusing a slot.
        ReadOnlySpan<byte> data = source.AsSpan(table.DataOffset);
        for (var row = 0; row < table.RowCount; row++)
        {
            var ptr = table.UInt64(row, 16);
            if (ptr < 8 || ptr >= (ulong)data.Length)
                continue;
            if (MemoryMarshal.Cast<byte, char>(data[(int)ptr..]).StartsWith(PatchPlan.UniqueSlotPrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("A unique marker is already in use. Restore the original item visuals first.");
        }
        var output = new byte[checked(source.Length + slots.Sum(s => Encoding.Unicode.GetByteCount(s.Tag) + 4))];
        source.CopyTo(output, 0);
        int cursor = source.Length;
        for (var i = 0; i < groups.Length; i++)
        {
            var model = slots[i].Model;
            if (!Regex.IsMatch(model, @"\AMetadata/[a-zA-Z0-9_ /.-]+\.ao\z") || model.Contains("..") ||
                model.StartsWith("Metadata/Effects/Misc/Item_Filter/", StringComparison.OrdinalIgnoreCase) || model.Contains("EKUniqueSlot", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsupported or already modified item model. Restore the original first.");
            var offset = cursor - table.DataOffset;
            cursor += Encoding.Unicode.GetBytes(slots[i].Tag, output.AsSpan(cursor)) + 4;
            foreach (var row in groups[i])
                BinaryPrimitives.WriteInt64LittleEndian(output.AsSpan(4 + row * table.RowWidth + 16), offset);
        }
        return (output, slots);
    }

    private string Script(Slot[] slots)
    {
        var lines = new List<string> { "client", "{", "\t// PoE Redux: unique items", "\tBaseEvents", "\t{",
            "\t\ton_construction_complete = {" };
        const string drop = "poeredux_drop";
        const string caption = "poeredux_caption";
        for (var i = 0; i < slots.Length; i++)
        {
            var icon = IconOf(slots[i].Name);
            var separateIcon = !UsesNpcCaptions || icon != "NPC";
            lines.AddRange([
                $"\t\t\tIfAnimatedObject( '{slots[i].Tag}', (){{",
                $"\t\t\t\tSetAnimatedObjectType( '{slots[i].Model}' );"]);
            if (separateIcon)
                Spawn(drop, MinimapMarker.Type, icon, UsesNpcCaptions ? null : NameKey(i));
            if (UsesNpcCaptions)
                Spawn(caption, CaptionType, text: NameKey(i), shrinkCross: separateIcon);
            lines.Add("\t\t\t} );");
        }
        lines.AddRange(["\t\t}", "\t\ton_delete = {"]);
        RemoveMarker(drop);
        if (UsesNpcCaptions)
            RemoveMarker(caption);
        lines.AddRange(["\t\t}", "\t}", "}"]);

        void Spawn(string field, string type, string? icon = null, string? text = null, bool shrinkCross = false)
        {
            var obj = "this." + field;
            lines.Add($"\t\t\t\t{obj} = SpawnObject( '{type}' );");
            lines.Add($"\t\t\t\tIf( {obj}, {{");
            void Call(string command) => lines.Add($"\t\t\t\t\t{obj}.{command};");
            Call("SetLocation( this.GetLocation(), 1 )");
            Call(icon == null ? "ShowNPCMarker()" : $"SetMinimapIcon( {icon} )");
            Call("ShowMinimapIcon()");
            if (text != null)
                Call($"SetMinimapIconText( {text} )");
            if (shrinkCross)
                Call("SetMinimapIconScale( 0.01 )");
            lines.Add("\t\t\t\t} );");
        }

        void RemoveMarker(string field) => lines.AddRange([
            $"\t\t\tIfExists( this.{field}, () {{",
            $"\t\t\t\tIf( this.{field}, () {{",
            $"\t\t\t\t\tthis.{field}.HideMinimapIcon();",
            $"\t\t\t\t\tthis.{field}.Delete();",
            $"\t\t\t\t\tthis.{field} = null;",
            "\t\t\t\t} );",
            "\t\t\t} );"]);
        return string.Join("\r\n", lines);
    }

    private static string NameKey(int slot) => FormattableString.Invariant($"PoeReduxUnique{slot:D2}");

    private void AddMapNames(DirectoryNode root, PatchPlan plan, string[] names)
    {
        var path = Table("clientstrings");
        var folder = GameTree.FindDirectory(root, path[..path.LastIndexOf('/')])
            ?? throw new InvalidDataException("Missing game data directory.");
        if (GameTree.FindFile(root, path) == null || GameTree.FindFile(root, Table("clientstrings2")) == null)
            throw new InvalidDataException("Missing client string tables.");
        foreach (var dir in folder.Children.OfType<DirectoryNode>().Prepend(folder))
        foreach (var table in dir.Children.OfType<FileNode>())
        {
            if (table.Name is not ("clientstrings.datc64" or "clientstrings.datcl64" or "clientstrings2.datc64" or "clientstrings2.datcl64"))
                continue;
            var encoding = table.Name.EndsWith(".datcl64", StringComparison.Ordinal) ? Encoding.UTF32 : Encoding.Unicode;
            plan.Add(table, bytes => AppendNames(bytes, encoding, names));
        }
    }

    private static byte[] AppendNames(byte[] source, Encoding encoding, string[] names)
    {
        var table = new Dat64(source);
        const int width = 52;
        if (table.RowWidth != width)
            throw new InvalidDataException("Unsupported client string table layout.");
        var hashes = new HashSet<uint>();
        for (var i = 0; i < table.RowCount; i++)
            hashes.Add(unchecked((uint)table.Int32(i, 32)));

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, encoding, leaveOpen: true);
        writer.Write(checked(table.RowCount + names.Length));
        writer.Write(source, 4, table.DataOffset - 4);
        var pool = checked(table.DataOffset + names.Length * width);
        stream.Position = pool;
        writer.Write(source, table.DataOffset, source.Length - table.DataOffset);
        long AddString(string value)
        {
            var offset = stream.Position - pool;
            writer.Write(encoding.GetBytes(value));
            writer.Write(0);
            return offset;
        }

        var row = new byte[width];
        var empty = AddString("");
        foreach (var offset in new[] { 16, 24, 36, 44 })
            BinaryPrimitives.WriteInt64LittleEndian(row.AsSpan(offset), empty);
        for (var i = 0; i < names.Length; i++)
        {
            var key = NameKey(i);
            var hash = IdHash(key);
            if (!hashes.Add(hash))
                throw new InvalidDataException("Minimap text key already in use: " + key);
            BinaryPrimitives.WriteInt64LittleEndian(row, AddString(key));
            BinaryPrimitives.WriteInt64LittleEndian(row.AsSpan(8), AddString(names[i]));
            BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(32), hash);
            stream.Position = table.DataOffset + i * width;
            writer.Write(row);
            stream.Position = stream.Length;
        }
        return stream.ToArray();
    }

    // ClientStrings uses MurmurHash2 over the UTF-8 identifier.
    private static uint IdHash(string key)
    {
        unchecked
        {
            const uint m = 0x5bd1e995;
            ReadOnlySpan<byte> bytes = Encoding.UTF8.GetBytes(key);
            var h = 0xc58f1a7bU ^ (uint)bytes.Length;
            while (bytes.Length >= 4)
            {
                var k = BinaryPrimitives.ReadUInt32LittleEndian(bytes) * m;
                h = h * m ^ (k ^ (k >> 24)) * m;
                bytes = bytes[4..];
            }
            for (var i = 0; i < bytes.Length; i++)
                h ^= (uint)bytes[i] << (8 * i);
            if (!bytes.IsEmpty)
                h *= m;
            h = (h ^ (h >> 13)) * m;
            return h ^ (h >> 15);
        }
    }
}
