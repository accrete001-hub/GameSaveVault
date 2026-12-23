using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameSaveVault.Core;

public static class SnapshotArchive
{
    private const string Manifest = "manifest.json";
    private const long MaxBytes = 32L * 1024 * 1024 * 1024;
    private const int MaxFiles = 100_000;

    public sealed record Entry(string Path, string Hash, long Length);

    public static void Capture(string source, string destination, CancellationToken cancellation = default)
    {
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        destination = Path.GetFullPath(destination);
        if (Path.GetRelativePath(source, destination) is var relative &&
            !Path.IsPathRooted(relative) && !relative.StartsWith("..\\", StringComparison.Ordinal))
            throw new IOException("Snapshot destination overlaps the save folder.");

        CheckAncestors(source);
        CheckAncestors(Path.GetDirectoryName(destination)!);
        var pending = destination + "." + Guid.NewGuid().ToString("N") + ".partial";
        using var output = new FileStream(pending, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                var index = new List<Entry>();
                long bytes = 0;
                foreach (var path in EnumerateFiles(source))
                {
                    cancellation.ThrowIfCancellationRequested();
                    var name = Path.GetRelativePath(source, path).Replace('\\', '/');
                    CheckName(name);
                    using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    var length = input.Length;
                    bytes = checked(bytes + length);
                    if (bytes > MaxBytes || index.Count >= MaxFiles)
                        throw new IOException("Save exceeds snapshot limits.");
                    using var payload = zip.CreateEntry("data/" + name).Open();
                    index.Add(new Entry(name, CopyHash(input, payload, length, cancellation), length));
                }

                using var manifest = zip.CreateEntry(Manifest).Open();
                JsonSerializer.Serialize(manifest, index);
            }

            output.Flush(flushToDisk: true);
            output.Position = 0;
            Read(output, null, cancellation);
            cancellation.ThrowIfCancellationRequested();
            output.Dispose();
            File.Move(pending, destination);
        }
        finally
        {
            output.Dispose();
            File.Delete(pending);
        }
    }

    public static void Verify(string path, CancellationToken cancellation = default)
    {
        CheckAncestors(Path.GetFullPath(path));
        using var stream = File.OpenRead(path);
        Read(stream, null, cancellation);
    }

    public static string Restore(string archive, string target, string safetyArchive, CancellationToken cancellation = default)
    {
        target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        var parent = Path.GetDirectoryName(target) ?? throw new IOException("Choose a dedicated save folder.");
        CheckAncestors(target);
        CheckAncestors(Path.GetFullPath(archive));

        var transaction = Guid.NewGuid().ToString("N");
        var stage = Path.Combine(parent, ".gsv-stage-" + transaction);
        var original = Path.Combine(parent, ".gsv-original-" + transaction);
        Directory.CreateDirectory(stage);
        try
        {
            using (var input = File.OpenRead(archive))
                Read(input, stage, cancellation);

            Capture(target, safetyArchive, cancellation);
            cancellation.ThrowIfCancellationRequested();
            Directory.Move(target, original);
            try
            {
                Directory.Move(stage, target);
            }
            catch
            {
                Directory.Move(original, target);
                throw;
            }

            // Keep the original directory available for recovery and inspection.
            return original;
        }
        finally
        {
            if (Directory.Exists(stage))
                Directory.Delete(stage, recursive: true);
        }
    }

    private static void Read(Stream stream, string? stage, CancellationToken cancellation)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > MaxFiles + 1)
            throw new InvalidDataException("Too many archive entries.");
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in zip.Entries)
            if (!entries.TryAdd(item.FullName, item))
                throw new InvalidDataException("Duplicate archive entry.");

        if (!entries.Remove(Manifest, out var metadata) || metadata.Length > 16 * 1024 * 1024)
            throw new InvalidDataException("Missing or oversized manifest.");

        using var manifest = metadata.Open();
        var index = JsonSerializer.Deserialize<List<Entry>>(manifest)
            ?? throw new InvalidDataException("Invalid manifest.");
        if (index.Count != entries.Count)
            throw new InvalidDataException("Archive and manifest disagree.");

        long bytes = 0;
        foreach (var entry in index)
        {
            cancellation.ThrowIfCancellationRequested();
            if (entry is null || entry.Path is null || entry.Hash is null || entry.Hash.Length != 64)
                throw new InvalidDataException("Invalid manifest entry.");
            CheckName(entry.Path);
            if (!entries.Remove("data/" + entry.Path, out var item) ||
                item.Length != entry.Length || entry.Length < 0 || entry.Length > MaxBytes - bytes)
                throw new InvalidDataException("Invalid payload length or path.");
            bytes += entry.Length;
            using var payload = item.Open();
            using var output = stage is null ? null : CreateOutput(stage, entry.Path);
            if (!CopyHash(payload, output, entry.Length, cancellation).Equals(entry.Hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA-256 verification failed for " + entry.Path);
            output?.Flush(flushToDisk: true);
        }
    }

    private static FileStream CreateOutput(string stage, string path)
    {
        var destination = Path.Combine(stage, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        CheckAncestors(Path.GetDirectoryName(destination)!);
        return new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }

    private static void CheckName(string path)
    {
        foreach (var segment in path.Split('/'))
            if (segment.Length is 0 or > 255 || segment.EndsWith('.') || segment.EndsWith(' ') ||
                segment.Any(c => c < 32 || "<>:\\\"|?*".Contains(c)) ||
                Regex.IsMatch(segment.Split('.')[0].TrimEnd(), @"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                throw new InvalidDataException("Unsafe archive path.");
    }

    private static IEnumerable<string> EnumerateFiles(string directory)
    {
        var pending = new Stack<string>();
        pending.Push(directory);
        while (pending.TryPop(out var folder))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(folder))
            {
                var attributes = File.GetAttributes(path);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("Linked save paths are unsupported.");
                if (attributes.HasFlag(FileAttributes.Directory))
                    pending.Push(path);
                else
                    yield return path;
            }
        }
    }

    private static void CheckAncestors(string path)
    {
        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
            if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Linked directories are unsupported.");
    }

    private static string CopyHash(Stream input, Stream? output, long length, CancellationToken cancellation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        long total = 0;
        int read;
        while ((read = input.Read(buffer)) != 0)
        {
            cancellation.ThrowIfCancellationRequested();
            total += read;
            if (total > length)
                throw new InvalidDataException("Payload exceeds declared length.");
            hash.AppendData(buffer, 0, read);
            output?.Write(buffer, 0, read);
        }
        if (total != length)
            throw new InvalidDataException("Payload ended early.");
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
