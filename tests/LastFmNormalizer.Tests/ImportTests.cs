using System.IO.Compression;
using System.Text;
using LastFmNormalizer.Core;
using NUnit.Framework;

namespace LastFmNormalizer.Tests;

public sealed class ImportTests
{
    private const string Play = """{"timestamp":0,"artist":" Duo ","album":"","track":"Echo","artistMbid":null,"trackMbid":"bad-id","albumMbid":""}""";
    private string folder = null!;

    [SetUp]
    public void CreateFolder() => folder = Directory.CreateTempSubdirectory("inventory-test-").FullName;

    [TearDown]
    public void RemoveFolder() => Directory.Delete(folder, recursive: true);

    [TestCase("null")]
    [TestCase("{}")]
    [TestCase("""{"timestamp":"123","artist":"Duo","album":"","track":"Echo"}""")]
    [TestCase("""{"timestamp":253402300800,"artist":"Duo","album":"","track":"Echo"}""")]
    [TestCase("""{"timestamp":1,"artist":"  ","album":"","track":"Echo"}""")]
    [TestCase("""{"timestamp":1,"artist":"Duo","album":"","track":null}""")]
    [TestCase("""{"timestamp":1,"artist":"Duo","track":"Echo"}""")]
    [TestCase("""{"timestamp":1,"artist":"Duo","album":123,"track":"Echo"}""")]
    [TestCase("""{"timestamp":1,"artist":"Duo","album":"","track":"Echo","albumMbid":123}""")]
    [TestCase("""{"timestamp":1,"artist":"\uD800","album":"","track":"Echo"}""")]
    [TestCase("""{"timestamp":1,"artist":"Duo","album":"","track":"Echo","track":"Second Echo"}""")]
    public async Task Bad_row_is_diagnosed_without_losing_neighboring_plays(string badRow)
    {
        var path = Path.Combine(folder, "sample.json");
        await File.WriteAllTextAsync(path, $"[{Play},{badRow},{Play}]");

        var result = await InputLoader.ImportAsync(path);

        Assert.That(result.Events.Select(e => e.RowNumber), Is.EqualTo(new[] { 1, 3 }));
        Assert.That(result.Events[0].Raw, Is.EqualTo(new Scrobble(0, " Duo ", "Echo", "", null, "bad-id", "")));
        var diagnostic = result.Diagnostics.Single();
        Assert.That((diagnostic.Source, diagnostic.RowNumber), Is.EqualTo(("sample.json", 2)));
        Assert.That(result.Sources.Single().InvalidRows, Is.EqualTo(1));
    }

    [Test]
    public async Task Invalid_utf8_in_an_extension_field_is_reported_at_the_original_row()
    {
        var path = Path.Combine(folder, "sample.json");
        var extended = Play[..^1] + ""","extra":[{"note":"~"}]}""";
        var bytes = Encoding.UTF8.GetBytes($"[{Play},{extended},{Play}]");
        bytes[Array.IndexOf(bytes, (byte)'~')] = 0xff;
        await File.WriteAllBytesAsync(path, bytes);

        var result = await InputLoader.ImportAsync(path);

        Assert.That(result.Diagnostics.Select(d => d.RowNumber), Is.EqualTo(new[] { 2 }));
        Assert.That(result.Events.Select(e => e.RowNumber), Is.EqualTo(new[] { 1, 3 }));
    }

    [Test]
    public async Task Directory_reads_all_json_exports_in_ordinal_order_and_reports_bad_sources()
    {
        await File.WriteAllTextAsync(Path.Combine(folder, "z.JSON"), $"[{Play}]");
        await File.WriteAllTextAsync(Path.Combine(folder, "a.json"), $"[{Play}]");
        await File.WriteAllTextAsync(Path.Combine(folder, "broken.json"), "[{");
        await File.WriteAllTextAsync(Path.Combine(folder, "wrong.json"), "{}");
        await File.WriteAllTextAsync(Path.Combine(folder, "empty.json"), "[]");
        await File.WriteAllTextAsync(Path.Combine(folder, "notes.txt"), "skip");

        var result = await InputLoader.ImportAsync(folder);

        Assert.That(result.Events.Select(e => e.Source), Is.EqualTo(new[] { "a.json", "z.JSON" }));
        Assert.That(result.Sources.Select(s => s.Source), Is.EqualTo(new[] { "a.json", "broken.json", "empty.json", "wrong.json", "z.JSON" }));
        Assert.That(result.Diagnostics.Select(d => (d.Source, d.RowNumber)), Is.EqualTo(new[] { ("broken.json", (int?)null), ("wrong.json", (int?)null) }));
    }

    [Test]
    public async Task Zip_reads_nested_entries_in_order_and_never_extracts_them()
    {
        var archiveFolder = Directory.CreateDirectory(Path.Combine(folder, "archives"));
        var path = Path.Combine(archiveFolder.FullName, "exports.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var name in new[] { "z/same.JSON", "../same.json", "notes.txt" })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write($"[{Play}]");
            }
        }

        var result = await InputLoader.ImportAsync(path);

        Assert.That(result.Events.Select(e => (e.Source, e.RowNumber)), Is.EqualTo(new[] {
            ("exports.zip!/../same.json", 1), ("exports.zip!/z/same.JSON", 1) }));
        Assert.That(Directory.GetFiles(folder, "*", SearchOption.AllDirectories), Is.EqualTo(new[] { path }));
    }

    [Test]
    public async Task Repeated_zip_entry_names_have_distinct_source_references()
    {
        var path = Path.Combine(folder, "exports.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            for (var i = 0; i < 2; i++)
            {
                using var writer = new StreamWriter(zip.CreateEntry("plays.json").Open());
                writer.Write($"[{Play}]");
            }
        }
        var result = await InputLoader.ImportAsync(path);
        Assert.That(result.Events.Select(e => e.Source), Is.EqualTo(new[] { "exports.zip!1/plays.json", "exports.zip!2/plays.json" }));
        Assert.That(result.Diagnostics, Is.Empty);
    }

    [Test]
    public async Task Empty_export_and_folder_without_exports_are_distinguishable()
    {
        Assert.That((await InputLoader.ImportAsync(folder)).Diagnostics, Is.Not.Empty);
        await File.WriteAllTextAsync(Path.Combine(folder, "empty.json"), "[]");
        var result = await InputLoader.ImportAsync(folder);
        Assert.That(result.Sources.Single().AcceptedRows, Is.Zero);
        Assert.That(result.Diagnostics, Is.Empty);
    }

    [Test]
    public void Cancelled_import_stops_before_reading_sources()
    {
        Assert.CatchAsync<OperationCanceledException>(async () =>
            await InputLoader.ImportAsync(folder, new CancellationToken(canceled: true)));
    }
}
