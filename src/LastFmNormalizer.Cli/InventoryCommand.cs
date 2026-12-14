using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using LastFmNormalizer.Core;
using Microsoft.Data.Sqlite;
using Spectre.Console;
using Spectre.Console.Cli;

namespace LastFmNormalizer.Cli;

public sealed class InventoryCommand(IAnsiConsole console, TextWriter error)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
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
            config.AddAsyncDelegate<PlanSettings>("plan", (context, settings, token) =>
                    context.Remaining.Raw.Any() ? Task.FromResult(UsageError()) : WritePlanAsync(settings, token))
                .WithDescription("Plan distinct MusicBrainz release lookups without making requests.");
            config.AddAsyncDelegate<EnrichSettings>("enrich", (context, settings, token) =>
                    context.Remaining.Raw.Any() ? Task.FromResult(UsageError()) : WriteEnrichmentAsync(settings, token))
                .WithDescription("Match source plays to tracks on MusicBrainz releases.")
                .WithExample("enrich", "tests/fixtures/scrobbles.json", "--offline");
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
        catch (Exception ex) when (ex is SqliteException or UnauthorizedAccessException or IOException or InvalidDataException)
        {
            await error.WriteLineAsync("Cannot read or write local data. Check the input, --cache path and file permissions.");
            return 1;
        }
    }

    private static IAnsiConsole CreateConsole(TextWriter writer) =>
        AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) });

    private int UsageError()
    {
        CreateConsole(error).MarkupLine("Usage: [bold]LastFmNormalizer.Cli <inventory|plan|enrich> <input>[/]  (see --help)");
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
        await WriteJsonAsync(report, cancellationToken);
        return input.Diagnostics.Count == 0 ? 0 : 1;
    }

    private async Task<int> WritePlanAsync(PlanSettings settings, CancellationToken token)
    {
        var input = await InputLoader.ImportAsync(settings.Input, token);
        var plan = ReleasePlan.Create(input.Events, token);
        var report = new
        {
            SchemaVersion = 1, input.Sources, input.Diagnostics,
            Plan = new
            {
                plan.Occurrences, plan.TrackKeys,
                Releases = new Enrichment().DescribePlan(plan, settings.Cache, token),
                Skipped = plan.Events.Where(e => e.Issue is not null).Select(e => new { e.Event.Source, e.Event.RowNumber, e.Issue })
            }
        };
        await WriteJsonAsync(report, token);
        return input.Diagnostics.Count == 0 ? 0 : 1;
    }

    private async Task<int> WriteEnrichmentAsync(EnrichSettings settings, CancellationToken token)
    {
        var input = await InputLoader.ImportAsync(settings.Input, token);
        var plan = ReleasePlan.Create(input.Events, token);
        var mode = settings.Offline ? EnrichmentMode.Offline : settings.Refresh ? EnrichmentMode.Refresh : EnrichmentMode.Online;
        var result = await new Enrichment().RunAsync(plan, settings.Cache, mode, token);
        await WriteJsonAsync(new
        {
            SchemaVersion = 1, Mode = mode, input.Sources, input.Diagnostics, result.HttpRequests, result.Lookups, result.Mappings
        }, token);
        return input.Diagnostics.Count == 0 && !result.HasErrors ? 0 : 1;
    }

    private Task WriteJsonAsync<T>(T report, CancellationToken token) =>
        console.Profile.Out.Writer.WriteLineAsync(JsonSerializer.Serialize(report, JsonOptions).AsMemory(), token);

    private class Settings : CommandSettings
    {
        [CommandArgument(0, "<input>")]
        [Description("Path to a JSON export, directory of exports, or ZIP archive.")]
        public string Input { get; init; } = "";

        public override ValidationResult Validate() => string.IsNullOrWhiteSpace(Input)
            ? ValidationResult.Error("An input path is required.")
            : ValidationResult.Success();
    }

    private class PlanSettings : Settings
    {
        [CommandOption("--cache <path>")]
        [Description("Path to the SQLite release cache.")]
        public string Cache { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LastFmNormalizer", "cache.db");

        public override ValidationResult Validate() => string.IsNullOrWhiteSpace(Cache)
            ? ValidationResult.Error("A cache path is required.") : base.Validate();
    }

    private sealed class EnrichSettings : PlanSettings
    {
        [CommandOption("--offline")]
        [Description("Use only the local cache.")]
        public bool Offline { get; init; }

        [CommandOption("--refresh")]
        [Description("Request fresh release metadata and update the cache.")]
        public bool Refresh { get; init; }

        public override ValidationResult Validate() => Offline && Refresh
            ? ValidationResult.Error("Choose either offline or refresh.") : base.Validate();
    }
}
