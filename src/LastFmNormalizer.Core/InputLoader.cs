using System.IO.Compression;
using System.Text.Json;

namespace LastFmNormalizer.Core;

// Initial port of the reusable importer. Add tests and structured diagnostics
// before treating this as a completed milestone.
public static class InputLoader
{
    public static IEnumerable<SourceEvent> Load(string inputPath)
    {
        if (Directory.Exists(inputPath))
        {
            foreach (var path in Directory.EnumerateFiles(inputPath, "lastfm_*.json")
                         .OrderBy(x => x, StringComparer.Ordinal))
            {
                using var stream = File.OpenRead(path);
                foreach (var item in Read(stream, Path.GetFileName(path)))
                    yield return item;
            }
        }
        else if (Path.GetExtension(inputPath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = ZipFile.OpenRead(inputPath);
            foreach (var entry in archive.Entries
                         .Where(x => x.Name.StartsWith("lastfm_", StringComparison.OrdinalIgnoreCase)
                                  && x.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                         .OrderBy(x => x.FullName, StringComparer.Ordinal))
            {
                // Read entries directly; never extract archive paths.
                using var stream = entry.Open();
                foreach (var item in Read(stream, entry.FullName))
                    yield return item;
            }
        }
        else
        {
            using var stream = File.OpenRead(inputPath);
            foreach (var item in Read(stream, Path.GetFileName(inputPath)))
                yield return item;
        }
    }

    private static IEnumerable<SourceEvent> Read(Stream stream, string source)
    {
        List<Scrobble?> rows;
        try
        {
            rows = JsonSerializer.Deserialize<List<Scrobble?>>(stream)
                ?? throw new InvalidDataException($"Expected an array in {source}.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Invalid JSON in {source}.", ex);
        }

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row is null || row.Timestamp <= 0 || row.Timestamp > 253402300799L
                || string.IsNullOrWhiteSpace(row.Artist) || string.IsNullOrWhiteSpace(row.Track))
                throw new InvalidDataException($"Invalid scrobble in {source}, row {index + 1}.");

            yield return new SourceEvent(source, index + 1, row);
        }
    }
}
