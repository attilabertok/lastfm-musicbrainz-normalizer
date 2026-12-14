using System.Text.Json;
using AutoFixture;
using Spectre.Console;

namespace LastFmNormalizer.Cli.Tests.Functional;

public sealed class CommandTests : IDisposable
{
    private readonly StringWriter output = new();
    private readonly StringWriter errors = new();
    private readonly InventoryCommand command;

    public CommandTests()
    {
        var fixture = new Fixture();
        fixture.Inject(AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(output) }));
        fixture.Inject<TextWriter>(errors);
        command = fixture.Create<InventoryCommand>();
    }

    public void Dispose()
    {
        output.Dispose();
        errors.Dispose();
    }

    [Test]
    [Arguments("--help")]
    [Arguments("-h")]
    public async Task Root_help_lists_the_inventory_command(string helpOption)
    {
        var code = await command.RunAsync([helpOption]);

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(output.ToString()).Contains("inventory");
        await Assert.That(errors.ToString()).IsEmpty();
    }

    [Test]
    public async Task Inventory_help_describes_the_input_without_attempting_an_import()
    {
        var code = await command.RunAsync(["inventory", "--help"]);

        await Assert.That(code).IsEqualTo(0);
        await Assert.That(output.ToString()).Contains("<input>");
        await Assert.That(output.ToString()).Contains("ZIP");
        await Assert.That(errors.ToString()).IsEmpty();
    }

    [Test]
    [Arguments()]
    [Arguments("enrich")]
    [Arguments("enrich", "plays.json", "--offline", "--refresh")]
    [Arguments("plan", "plays.json", "--cache", " ")]
    [Arguments("inventory")]
    [Arguments("inventory", " ")]
    [Arguments("inventory", "plays.json", "extra")]
    [Arguments("inventory", "plays.json", "--unknown")]
    [Arguments("inventory", "plays.json", "--", "extra")]
    public async Task Invalid_arguments_leave_stdout_empty(params string[] args)
    {
        var code = await command.RunAsync(args);

        await Assert.That(code).IsEqualTo(2);
        await Assert.That(errors.ToString()).Contains("inventory");
        await Assert.That(output.ToString()).IsEmpty();
    }

    [Test]
    public async Task Inventory_emits_a_versioned_json_report_for_the_fixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "scrobbles.json");
        var code = await InventoryCommand.RunAsync(["inventory", path], output, errors);

        await Assert.That(code).IsEqualTo(0);
        using var json = JsonDocument.Parse(output.ToString());
        var report = json.RootElement;
        await Assert.That(report.GetProperty("schemaVersion").GetInt32()).IsEqualTo(1);
        await Assert.That(report.GetProperty("sources")[0].GetProperty("acceptedRows").GetInt32()).IsEqualTo(3);
        await Assert.That(report.GetProperty("inventory").GetProperty("occurrences").GetInt32()).IsEqualTo(3);
        await Assert.That(report.GetProperty("diagnostics").GetArrayLength()).IsEqualTo(0);
        await Assert.That(errors.ToString()).IsEmpty();
    }

    [Test]
    public async Task Plan_counts_all_five_plays_and_requests_the_shared_release_once()
    {
        var path = Path.GetTempFileName();
        try
        {
            const string albumMbid = "33333333-3333-4333-8333-333333333333";
            var plays = new[] { "First", "First", "First", "Second", "Second" }
                .Select(track => new { timestamp = 1, artist = "Duo", album = "Suite", track, albumMbid });
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(plays));
            var code = await command.RunAsync(["plan", path, "--cache", path + ".db"]);

            await Assert.That(code).IsEqualTo(0);
            using var json = JsonDocument.Parse(output.ToString());
            var plan = json.RootElement.GetProperty("plan");
            await Assert.That(plan.GetProperty("occurrences").GetInt32()).IsEqualTo(5);
            await Assert.That(plan.GetProperty("trackKeys").GetInt32()).IsEqualTo(2);
            await Assert.That(plan.GetProperty("releases").EnumerateArray().Single()
                .GetProperty("releaseId").GetString()).IsEqualTo(albumMbid);
            await Assert.That(File.Exists(path + ".db")).IsFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Plan_shows_recording_lookup_and_conditional_searches_once_for_repeated_plays()
    {
        var path = Path.GetTempFileName();
        try
        {
            const string recordingId = "22222222-2222-4222-8222-222222222222";
            var play = new { timestamp = 1, artist = "Duo", album = "Suite", track = "Echo", trackMbid = recordingId };
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new[] { play, play }));
            var code = await command.RunAsync(["plan", path, "--cache", path + ".db"]);
            await Assert.That(code).IsEqualTo(0);
            using var json = JsonDocument.Parse(output.ToString());
            var plan = json.RootElement.GetProperty("plan");
            await Assert.That(plan.TryGetProperty("requests", out var requests)).IsTrue();
            var steps = requests.EnumerateArray().ToArray();
            await Assert.That(steps.Select(s => s.GetProperty("entity").GetString()!)).IsEquivalentTo(
                new[] { "recording", "releaseSearch", "recordingSearch" }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
            await Assert.That(steps[0].GetProperty("entityId").GetString()).IsEqualTo(recordingId);
            await Assert.That(steps.Select(s => s.GetProperty("conditional").GetBoolean())).IsEquivalentTo(
                new[] { false, true, true }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
            await Assert.That(steps.All(s => s.GetProperty("action").GetString() == "lookup")).IsTrue();
            await Assert.That(File.Exists(path + ".db")).IsFalse();
        }
        finally { File.Delete(path); }
    }

    [Test]
    public async Task Offline_enrichment_of_an_uncached_fixture_reports_each_play_without_creating_a_cache()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "scrobbles.json");
        var cache = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "missing.db");
        var code = await command.RunAsync(["enrich", path, "--offline", "--cache", cache]);

        await Assert.That(code).IsEqualTo(0);
        using var json = JsonDocument.Parse(output.ToString());
        var report = json.RootElement;
        var lookups = report.GetProperty("lookups").EnumerateArray().ToArray();
        await Assert.That(lookups.Count(l => l.GetProperty("entity").GetString() == "release")).IsEqualTo(1);
        await Assert.That(lookups.All(l => l.GetProperty("status").GetString() == "offlineMiss")).IsTrue();
        await Assert.That(report.GetProperty("httpRequests").GetInt32()).IsEqualTo(0);
        var mappings = report.GetProperty("mappings");
        await Assert.That(mappings.GetArrayLength()).IsEqualTo(3);
        await Assert.That(mappings[0].GetProperty("match").GetProperty("status").GetString()).IsEqualTo("offlineMiss");
        await Assert.That(mappings[0].GetProperty("event").GetProperty("raw").GetProperty("artist").GetString()).IsEqualTo("Synthetic Ensemble");
        await Assert.That(Directory.Exists(Path.GetDirectoryName(cache))).IsFalse();
    }

    [Test]
    public async Task A_new_empty_cache_file_can_be_used_for_an_offline_run()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "scrobbles.json");
        var cache = Path.GetTempFileName();
        try
        {
            var code = await command.RunAsync(["enrich", path, "--offline", "--cache", cache]);
            await Assert.That(code).IsEqualTo(0);
            using var json = JsonDocument.Parse(output.ToString());
            await Assert.That(json.RootElement.GetProperty("lookups")[0].GetProperty("status").GetString()).IsEqualTo("offlineMiss");
            await Assert.That(new FileInfo(cache).Length).IsEqualTo(0L);
        }
        finally
        {
            File.Delete(cache);
        }
    }

    [Test]
    public async Task Review_groups_occurrences_and_a_scoped_manual_mapping_applies_on_the_next_offline_run()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "scrobbles.json");
        var mappingFile = Path.GetTempFileName();
        var cache = mappingFile + ".db";
        try
        {
            var reviewCode = await command.RunAsync(["review", path, "--cache", cache]);
            await Assert.That(reviewCode).IsEqualTo(0);
            using var review = JsonDocument.Parse(output.ToString());
            var items = review.RootElement.GetProperty("items");
            await Assert.That(items.GetArrayLength()).IsEqualTo(2);
            await Assert.That(items[0].GetProperty("occurrences").GetArrayLength()).IsEqualTo(2);
            var scope = items[0].GetProperty("scope");
            const string selected = "99999999-9999-4999-8999-999999999999";
            await File.WriteAllTextAsync(mappingFile, JsonSerializer.Serialize(new { schemaVersion = 1,
                mappings = new[] { new { scope, recordingId = selected, reason = "Checked the edition booklet." } } }));

            output.GetStringBuilder().Clear();
            var code = await command.RunAsync(["enrich", path, "--offline", "--cache", cache, "--mappings", mappingFile]);
            await Assert.That(code).IsEqualTo(0);
            using var enriched = JsonDocument.Parse(output.ToString());
            var report = enriched.RootElement;
            var match = report.GetProperty("mappings")[0].GetProperty("match");
            await Assert.That(match.GetProperty("status").GetString()).IsEqualTo("manual");
            await Assert.That(match.GetProperty("manual").GetProperty("recordingId").GetString()).IsEqualTo(selected);
            await Assert.That(match.GetProperty("verified").ValueKind).IsEqualTo(JsonValueKind.Null);
            await Assert.That(report.GetProperty("mappings")[0].GetProperty("event").GetProperty("raw").GetProperty("trackMbid").GetString())
                .IsEqualTo("22222222-2222-4222-8222-222222222222");
            await Assert.That(report.GetProperty("coverage").GetProperty("rows").GetProperty("manual").GetInt32()).IsEqualTo(2);
            await Assert.That(report.GetProperty("coverage").GetProperty("trackKeys").GetProperty("manual").GetInt32()).IsEqualTo(1);
            await Assert.That(report.GetProperty("httpRequests").GetInt32()).IsEqualTo(0);
            output.GetStringBuilder().Clear();
            await command.RunAsync(["review", path, "--cache", cache, "--mappings", mappingFile]);
            using var next = JsonDocument.Parse(output.ToString());
            await Assert.That(next.RootElement.GetProperty("items").GetArrayLength()).IsEqualTo(1);
            await Assert.That(File.Exists(cache)).IsFalse();
        }
        finally { File.Delete(mappingFile); }
    }

    [Test]
    public async Task Partial_import_returns_a_report_with_valid_plays_and_a_failure_exit_code()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """[null,{"timestamp":5,"artist":"Duo","track":"Echo","album":""}]""");
            var code = await command.RunAsync(["inventory", path]);
            await Assert.That(code).IsEqualTo(1);
            using var json = JsonDocument.Parse(output.ToString());
            var report = json.RootElement;
            await Assert.That(report.GetProperty("inventory").GetProperty("occurrences").GetInt32()).IsEqualTo(1);
            await Assert.That(report.GetProperty("diagnostics")[0].GetProperty("rowNumber").GetInt32()).IsEqualTo(1);
            await Assert.That(errors.ToString()).IsEmpty();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Missing_input_path_returns_source_diagnostic()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "missing.json");
        var code = await command.RunAsync(["inventory", path]);
        await Assert.That(code).IsEqualTo(1);
        using var json = JsonDocument.Parse(output.ToString());
        var diagnostic = json.RootElement.GetProperty("diagnostics")[0];
        await Assert.That(diagnostic.GetProperty("source").GetString()).IsEqualTo("missing.json");
        await Assert.That(diagnostic.GetProperty("rowNumber").ValueKind).IsEqualTo(JsonValueKind.Null);
    }

    [Test]
    public async Task Cancelled_inventory_returns_interrupt_exit_code()
    {
        var code = await command.RunAsync(["inventory", "sample.json"], new CancellationToken(canceled: true));
        await Assert.That(code).IsEqualTo(130);
        await Assert.That(output.ToString()).IsEmpty();
    }

    [Test]
    [Arguments("plan")]
    [Arguments("enrich")]
    public async Task Cancelled_release_commands_return_interrupt_exit_code(string name)
    {
        var code = await command.RunAsync([name, "sample.json"], new CancellationToken(canceled: true));
        await Assert.That(code).IsEqualTo(130);
        await Assert.That(output.ToString()).IsEmpty();
    }
}
