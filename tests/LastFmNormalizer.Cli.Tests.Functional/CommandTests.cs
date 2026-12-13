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
}
