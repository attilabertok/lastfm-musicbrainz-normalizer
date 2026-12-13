using System.Text.Json;
using LastFmNormalizer.Cli;
using NUnit.Framework;

namespace LastFmNormalizer.Tests;

public sealed class CommandTests
{
    [Test]
    public async Task Inventory_emits_a_versioned_json_report_for_the_fixture()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "fixtures", "scrobbles.json");
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var code = await InventoryCommand.RunAsync(["inventory", path], output, errors);

        Assert.That(code, Is.Zero);
        using var json = JsonDocument.Parse(output.ToString());
        var report = json.RootElement;
        Assert.That(report.GetProperty("schemaVersion").GetInt32(), Is.EqualTo(1));
        Assert.That(report.GetProperty("sources")[0].GetProperty("acceptedRows").GetInt32(), Is.EqualTo(3));
        Assert.That(report.GetProperty("inventory").GetProperty("occurrences").GetInt32(), Is.EqualTo(3));
        Assert.That(report.GetProperty("diagnostics").GetArrayLength(), Is.Zero);
        Assert.That(errors.ToString(), Is.Empty);
    }

    [Test]
    public async Task Partial_import_returns_a_report_with_valid_plays_and_a_failure_exit_code()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """[null,{"timestamp":5,"artist":"Duo","track":"Echo","album":""}]""");
            using var output = new StringWriter();
            using var errors = new StringWriter();
            var code = await InventoryCommand.RunAsync(["inventory", path], output, errors);
            Assert.That(code, Is.EqualTo(1));
            using var json = JsonDocument.Parse(output.ToString());
            var report = json.RootElement;
            Assert.That(report.GetProperty("inventory").GetProperty("occurrences").GetInt32(), Is.EqualTo(1));
            Assert.That(report.GetProperty("diagnostics")[0].GetProperty("rowNumber").GetInt32(), Is.EqualTo(1));
            Assert.That(errors.ToString(), Is.Empty);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Missing_input_path_returns_source_diagnostic()
    {
        using var output = new StringWriter();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "missing.json");
        var code = await InventoryCommand.RunAsync(["inventory", path], output, TextWriter.Null);
        Assert.That(code, Is.EqualTo(1));
        using var json = JsonDocument.Parse(output.ToString());
        var diagnostic = json.RootElement.GetProperty("diagnostics")[0];
        Assert.That(diagnostic.GetProperty("source").GetString(), Is.EqualTo("missing.json"));
        Assert.That(diagnostic.GetProperty("rowNumber").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [TestCase("enrich")]
    [TestCase("inventory")]
    public async Task Invalid_invocation_prints_usage_and_returns_usage_exit_code(string argument)
    {
        using var errors = new StringWriter();
        using var output = new StringWriter();
        Assert.That(await InventoryCommand.RunAsync([argument], output, errors), Is.EqualTo(2));
        Assert.That(errors.ToString(), Does.Contain("inventory"));
        Assert.That(output.ToString(), Is.Empty);
    }

    [Test]
    public async Task Cancelled_inventory_returns_interrupt_exit_code()
    {
        using var output = new StringWriter();
        var code = await InventoryCommand.RunAsync(["inventory", "sample.json"], output, TextWriter.Null,
            new CancellationToken(canceled: true));
        Assert.That(code, Is.EqualTo(130));
        Assert.That(output.ToString(), Is.Empty);
    }
}
