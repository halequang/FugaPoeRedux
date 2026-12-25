#:project ../PoeRedux.Core/PoeRedux.Core.csproj
#:property PublishAot=false

// Core benchmark: dotnet run -c Release scripts/benchmark.cs [--save-baseline]
// Times core code on generated input, so it needs no game install. It does not measure Apply on a real
// index: that is dominated by Oodle and disk. Results depend on the machine, so the baseline is local.
// Exit code 1 when a case is more than 25% slower than the baseline.

using PoeRedux.Data;
using PoeRedux.Models;
using PoeRedux.Patches;
using PoeRedux.Services;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

#if DEBUG
Console.Error.WriteLine("Run with -c Release: Debug timings mean nothing.");
return 2;
#else
const double Tolerance = 1.25;
const int Warmup = 10;
const int Runs = 21;

var output = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(SourcePath())!, "../artifacts/benchmarks"));
Directory.CreateDirectory(output);
var baselinePath = Path.Combine(output, "baseline.json");

var descriptions = Descriptions(20_000);
var table = Table(50_000);
var environment = Environments(20_000);
var layers = new EnvironmentLayers().Switches;
var originals = Enumerable.Range(0, 500).Select(i => Bytes(i, 16 * 1024)).ToArray();
var temp = Directory.CreateTempSubdirectory("poeredux-bench-");

var results = new JsonObject();
try
{
    AppFolder.StayOut(temp.FullName);
    BackupStore.BackupDirectory = temp.FullName;
    Measure("stat-descriptions-parse", () => StatDescriptionFile.Parse(descriptions).Descriptions.Count);
    Measure("dat64-read-strings", () =>
    {
        var dat = new Dat64(table);
        var length = 0;
        for (var row = 0; row < dat.RowCount; row++)
            length += dat.String(row, 0).Length;
        return length;
    });
    Measure("environment-switches", () => layers.Aggregate(environment, (text, s) => s.Edit(text)).Length);
    Measure("backup-write-and-read", BackupRoundTrip);
}
finally { temp.Delete(true); }

var options = new JsonSerializerOptions { WriteIndented = true };
File.WriteAllText(Path.Combine(output, "latest.json"), results.ToJsonString(options));

var baseline = File.Exists(baselinePath) ? JsonNode.Parse(File.ReadAllText(baselinePath))!.AsObject() : null;
var slower = 0;
Console.WriteLine($"{"case",-26}{"median ms",12}{"baseline",12}{"ratio",9}");
foreach (var (name, value) in results)
{
    var ms = (double)value!;
    var before = (double?)baseline?[name];
    var ratio = ms / before;
    if (ratio > Tolerance) slower++;
    Console.WriteLine($"{name,-26}{ms,12:F2}{(before is { } b ? b.ToString("F2") : "-"),12}{(ratio is { } r ? r.ToString("F2") : "-"),9}{(ratio > Tolerance ? "  SLOWER" : "")}");
}

if (args.Contains("--save-baseline"))
{
    File.WriteAllText(baselinePath, results.ToJsonString(options));
    Console.WriteLine("Saved the baseline: " + baselinePath);
    return 0;
}
if (baseline is null)
    Console.WriteLine("No baseline yet. Run with --save-baseline before a change, and again without it after.");
return slower == 0 ? 0 : 1;

void Measure(string name, Func<int> run)
{
    for (var i = 0; i < Warmup; i++)
        GC.KeepAlive(run());
    var times = new double[Runs];
    for (var i = 0; i < Runs; i++)
    {
        GC.Collect();
        var start = Stopwatch.GetTimestamp();
        GC.KeepAlive(run());
        times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }
    Array.Sort(times);
    results[name] = Math.Round(times[Runs / 2], 3);
}

int BackupRoundTrip()
{
    var store = BackupStore.Open(PoeGame.PoE1, "game/_.index.bin");
    using var session = store.BeginSession();
    for (var i = 0; i < originals.Length; i++)
        session.Add($"metadata/file{i}.ot", originals[i]);
    session.Commit();
    store.AddArchive(session.ArchivePath);
    for (var i = 0; i < originals.Length; i++)
        store.RecordWrite($"metadata/file{i}.ot",
            new BackupEntry { Archive = session.ArchiveName, Original = BackupStore.Hash(originals[i]) }, "written");
    store.Save();
    var total = 0;
    for (var i = 0; i < originals.Length; i++)
        total += store.ReadOriginal($"metadata/file{i}.ot").Length;
    store.CloseArchives();
    store.Delete();
    return total;
}

static string SourcePath([CallerFilePath] string path = "") => path;

static byte[] Bytes(int seed, int length)
{
    // Half random, half zero, so the archive neither stores nor collapses it.
    var bytes = new byte[length];
    new Random(seed).NextBytes(bytes.AsSpan(0, length / 2));
    return bytes;
}

static string Descriptions(int count)
{
    var text = new StringBuilder();
    for (var i = 0; i < count; i++)
        text.Append($"description\r\n\t2 stat_{i} stat_{i}_b\r\n\t2\r\n\t\t1|# # \"Monsters deal {{0}}% more Damage\"\r\n\t\t#|-1 # \"Monsters deal {{0}}% less Damage\" negate 1\r\n\tlang \"German\"\r\n\t1\r\n\t\t# # \"Schaden {{0}}\"\r\n");
    return text.ToString();
}

static string Environments(int count)
{
    var text = new StringBuilder();
    for (var i = 0; i < count; i++)
        text.Append("{ \"fog\": { \"density\": 0.5 }, \"area\": {}, \"rain\": { \"rain_intensity\": 0.8, \"clouds_intensity\": 0.4 }, \"shadows_enabled\": true }\r\n");
    return text.ToString();
}

static byte[] Table(int rows)
{
    // Row count, one 8-byte string offset per row, eight 0xBB bytes, then the strings.
    using var data = new MemoryStream();
    data.Write(Enumerable.Repeat((byte)0xBB, 8).ToArray());
    var bytes = new byte[4 + rows * 8];
    BinaryPrimitives.WriteInt32LittleEndian(bytes, rows);
    for (var row = 0; row < rows; row++)
    {
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(4 + row * 8), data.Position);
        data.Write(Encoding.Unicode.GetBytes($"Metadata/Monsters/Row{row}\0\0"));
    }
    return [.. bytes, .. data.ToArray()];
}
#endif
