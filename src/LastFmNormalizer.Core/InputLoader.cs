using System.IO.Compression;
using System.Text.Json;

namespace LastFmNormalizer.Core;

public static class InputLoader
{
    // Strict entry point retained for callers that require an entirely valid import.
    public static IEnumerable<SourceEvent> Load(string inputPath)
    {
        var result = ImportAsync(inputPath).GetAwaiter().GetResult();
        if (result.Diagnostics.FirstOrDefault() is { } problem)
            throw new InvalidDataException($"{problem.Source} (row {problem.RowNumber}): {problem.Message}");

        foreach (var item in result.Events)
            yield return item;
    }

    public static async Task<ImportResult> ImportAsync(string inputPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var events = new List<SourceEvent>();
        var sources = new List<ImportSource>();
        var diagnostics = new List<ImportDiagnostic>();
        var inputName = Path.GetFileName(Path.TrimEndingDirectorySeparator(inputPath));

        try
        {
            if (Directory.Exists(inputPath))
            {
                var files = Directory.EnumerateFiles(inputPath).Where(IsJson).Order(StringComparer.Ordinal);
                foreach (var path in files)
                    await ReadSourceAsync(Path.GetFileName(path), () => File.OpenRead(path)).ConfigureAwait(false);
            }
            else if (Path.GetExtension(inputPath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(inputPath);
                var names = archive.Entries.Where(e => IsJson(e.Name)).GroupBy(e => e.FullName, StringComparer.Ordinal);
                foreach (var group in names.OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    int occurrence = 0;
                    foreach (var entry in group)
                    {
                        var source = group.Count() == 1 ? $"{inputName}!/{group.Key}"
                            : FormattableString.Invariant($"{inputName}!{++occurrence}/{group.Key}");
                        await ReadSourceAsync(source, entry.Open).ConfigureAwait(false);
                    }
                }
            }
            else
            {
                await ReadSourceAsync(inputName, () => File.OpenRead(inputPath)).ConfigureAwait(false);
            }

            if (sources.Count == 0)
                diagnostics.Add(new(inputName, null, "No JSON exports found."));
        }
        catch (Exception ex) when (IsReadError(ex))
        {
            diagnostics.Add(new(inputName, null, "Cannot read the input directory or archive."));
        }

        return new(events, sources, diagnostics);

        async Task ReadSourceAsync(string source, Func<Stream> open)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int row = 0, invalidRows = 0;
            try
            {
                using var stream = open();
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                {
                    diagnostics.Add(new(source, null, "Expected a JSON array."));
                }
                else
                {
                    foreach (var element in document.RootElement.EnumerateArray())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        row++;
                        if (ScrobbleReader.TryRead(element, out var play, out var error))
                            events.Add(new(source, row, play));
                        else
                        {
                            invalidRows++;
                            diagnostics.Add(new(source, row, error));
                        }
                    }
                }
            }
            catch (JsonException)
            {
                diagnostics.Add(new(source, null, "Malformed JSON."));
            }
            catch (Exception ex) when (IsReadError(ex))
            {
                diagnostics.Add(new(source, null, "Cannot read the JSON export."));
            }
            sources.Add(new(source, row - invalidRows, invalidRows));
        }
    }

    private static bool IsJson(string name) =>
        Path.GetExtension(name).Equals(".json", StringComparison.OrdinalIgnoreCase);

    private static bool IsReadError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException;
}
