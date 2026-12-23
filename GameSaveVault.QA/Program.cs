using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using GameSaveVault.Core;

var root = Path.Combine(Path.GetTempPath(), "gsv-qa-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var save = Directory.CreateDirectory(Path.Combine(root, "save")).FullName;
var live = Path.Combine(save, "slot.dat");
var snapshot = Path.Combine(root, "snapshot.zip");
var failures = 0;
try
{
    File.WriteAllText(live, "first");
    Run("Capture and verify", () =>
    {
        SnapshotArchive.Capture(save, snapshot);
        SnapshotArchive.Verify(snapshot);
    });
    Run("Locked save leaves no published or partial snapshot", () =>
    {
        using var locked = new FileStream(live, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var path = Path.Combine(root, "locked.zip");
        Reject<IOException>(() => SnapshotArchive.Capture(save, path));
        Check(!File.Exists(path) && !Directory.EnumerateFiles(root, "*.partial").Any());
    });
    Run("Cancelled capture leaves no published or partial snapshot", () =>
    {
        var path = Path.Combine(root, "cancelled.zip");
        Reject<OperationCanceledException>(() => SnapshotArchive.Capture(save, path, new CancellationToken(true)));
        Check(!File.Exists(path) && !Directory.EnumerateFiles(root, "*.partial").Any());
    });
    Run("Corrupted payload leaves live save intact", () =>
    {
        var path = MakeArchive("slot.dat", "wrong hash");
        Reject<InvalidDataException>(() => SnapshotArchive.Restore(path, save, Path.Combine(root, "bad-safety.zip")));
        Check(File.ReadAllText(live) == "first");
    });
    Run("Malicious archive paths are refused", () =>
    {
        foreach (var name in new[] { "../escape.dat", "/root", "C:/absolute", "slot.dat:Stream", "folder\\escape", "CON.txt", "x./slot" })
        {
            var path = MakeArchive(name, Convert.ToHexString(SHA256.HashData(new byte[] { 42 })));
            Reject<InvalidDataException>(() => SnapshotArchive.Verify(path));
        }
    });
    Run("Unavailable safety destination leaves live save intact", () =>
    {
        Reject<IOException>(() => SnapshotArchive.Restore(snapshot, save, Path.Combine(root, "missing", "safety.zip")));
        Check(File.ReadAllText(live) == "first");
        Check(!Directory.EnumerateDirectories(root, ".gsv-stage-*").Any());
    });
    Run("Restore preserves original and publishes verified safety archive", () =>
    {
        File.WriteAllText(live, "second");
        var safety = Path.Combine(root, "safety.zip");
        var original = SnapshotArchive.Restore(snapshot, save, safety);
        SnapshotArchive.Verify(safety);
        Check(File.ReadAllText(live) == "first");
        Check(File.ReadAllText(Path.Combine(original, "slot.dat")) == "second");
    });
}
finally
{
    Directory.Delete(root, recursive: true);
}
return failures == 0 ? 0 : 1;

string MakeArchive(string name, string hash)
{
    var path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".zip");
    using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
    using (var data = zip.CreateEntry("data/" + name).Open())
        data.WriteByte(42);
    using (var manifest = zip.CreateEntry("manifest.json").Open())
        JsonSerializer.Serialize(manifest, new[] { new SnapshotArchive.Entry(name, hash, 1) });
    return path;
}

void Run(string name, Action action)
{
    try
    {
        action();
        Console.WriteLine("PASS " + name);
    }
    catch (Exception error)
    {
        failures++;
        Console.WriteLine("FAIL " + name + " | " + error);
    }
}

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}

static void Check(bool condition)
{
    if (!condition)
        throw new Exception("Assertion failed.");
}
