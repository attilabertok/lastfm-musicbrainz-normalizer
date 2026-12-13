using System.ComponentModel;
using System.Text.Json;
using LastFmNormalizer.Core;
using Spectre.Console;
using Spectre.Console.Cli;

namespace LastFmNormalizer.Cli;

public sealed class InventoryCommand(IAnsiConsole console, TextWriter error)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static Task<int> RunAsync(string[] args, TextWriter output, TextWriter error,
        CancellationToken cancellationToken = default) =>
        new InventoryCommand(CreateConsole(output), error).RunAsync(args, cancellationToken);

    public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        if (args.Length == 0)
            return UsageError();

        var app = new CommandApp();
        app.Configure(config =>
        {
            config.SetApplicationName("LastFmNormalizer.Cli");
            config.ConfigureConsole(console);
            config.UseStrictParsing();
            config.PropagateExceptions();
            config.CancellationExitCode(130);
            config.AddAsyncDelegate<Settings>("inventory", (context, settings, token) =>
                    context.Remaining.Raw.Any()
                        ? Task.FromResult(UsageError())
                        : WriteReportAsync(settings.Input, token))
                .WithDescription("Report scrobble counts and candidate MBID coverage as JSON.")
                .WithExample("inventory", "tests/fixtures/scrobbles.json");
        });

        try
        {
            return await app.RunAsync(args, cancellationToken);
        }
        catch (CommandAppException)
        {
            return UsageError();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
    }

    private static IAnsiConsole CreateConsole(TextWriter writer) =>
        AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) });

    private int UsageError()
    {
        CreateConsole(error).MarkupLine("Usage: [bold]LastFmNormalizer.Cli inventory <input>[/]  (see --help)");
        return 2;
    }

    private async Task<int> WriteReportAsync(string path, CancellationToken cancellationToken)
    {
        var input = await InputLoader.ImportAsync(path, cancellationToken);
        var report = new
        {
            SchemaVersion = 1,
            input.Sources,
            input.Diagnostics,
            Inventory = Inventory.Create(input.Events, cancellationToken)
        };
        await console.Profile.Out.Writer.WriteLineAsync(JsonSerializer.Serialize(report, JsonOptions).AsMemory(), cancellationToken);
        return input.Diagnostics.Count == 0 ? 0 : 1;
    }

    private sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<input>")]
        [Description("Path to a JSON export, directory of exports, or ZIP archive.")]
        public string Input { get; init; } = "";

        public override ValidationResult Validate() => string.IsNullOrWhiteSpace(Input)
            ? ValidationResult.Error("An input path is required.")
            : ValidationResult.Success();
    }
}
