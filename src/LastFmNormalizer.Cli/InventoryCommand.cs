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
                .WithDescription("Plan distinct MusicBrainz lookups and conditional searches using the local cache.");
            config.AddAsyncDelegate<EnrichSettings>("enrich", (context, settings, token) =>
                    context.Remaining.Raw.Any() ? Task.FromResult(UsageError()) : WriteEnrichmentAsync(settings, settings.Mode, token))
                .WithDescription("Resolve release tracks and recordings using MusicBrainz.")
                .WithExample("enrich", "tests/fixtures/scrobbles.json", "--offline");
            config.AddAsyncDelegate<PlanSettings>("review", (context, settings, token) =>
                    context.Remaining.Raw.Any() ? Task.FromResult(UsageError()) : WriteEnrichmentAsync(settings, EnrichmentMode.Review, token))
                .WithDescription("Review unresolved plays, conflicting identities and cached evidence offline.");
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
        catch (InvalidDataException ex)
        {
            await error.WriteLineAsync(ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is SqliteException or UnauthorizedAccessException or IOException)
        {
            await error.WriteLineAsync("Cannot read or write local data. Check the input, mappings file, cache path and permissions.");
            return 1;
        }
    }

    private static IAnsiConsole CreateConsole(TextWriter writer) =>
        AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) });

    private int UsageError()
    {
        CreateConsole(error).MarkupLine("Usage: [bold]LastFmNormalizer.Cli <inventory|plan|enrich|review> <input>[/]  (see --help)");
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
        var (input, plan) = await PrepareAsync(settings, token);
        var replay = await new Enrichment().RunAsync(plan, settings.Cache, EnrichmentMode.Offline, token);
        var requests = PlannedRequest.FromOfflineRun(replay, token);
        var suppliedReleases = plan.ReleaseIds.ToHashSet();
        var report = new
        {
            SchemaVersion = 2, input.Sources, input.Diagnostics,
            Plan = new
            {
                plan.Occurrences, plan.TrackKeys,
                Releases = requests.Where(r => r.Entity == "release" && r.EntityId is { } id && suppliedReleases.Contains(id))
                    .Select(r => new PlannedLookup(r.EntityId!.Value, r.Action, r.CachedStatus)),
                Requests = requests,
                Skipped = plan.Events.Where(e => e.Issue is not null && e.Issue.Status != MatchStatus.MissingReleaseId)
                    .Select(e => new { e.Event.Source, e.Event.RowNumber, e.Issue })
            }
        };
        await WriteJsonAsync(report, token);
        return input.Diagnostics.Count == 0 && !replay.HasErrors ? 0 : 1;
    }

    private static async Task<(ImportResult, ReleasePlan)> PrepareAsync(PlanSettings settings, CancellationToken token)
    {
        var input = await InputLoader.ImportAsync(settings.Input, token);
        var plan = ReleasePlan.Create(input.Events, token);
        if (settings.Mappings is { } path)
            plan = (await ManualMappings.LoadAsync(path, token)).Apply(plan, token);
        return (input, plan);
    }

    private async Task<int> WriteEnrichmentAsync(PlanSettings settings, EnrichmentMode mode, CancellationToken token)
    {
        var (input, plan) = await PrepareAsync(settings, token);
        var result = await new Enrichment().RunAsync(plan, settings.Cache, mode, token);
        var coverage = MatchCoverage.Create(result.Mappings, token);
        if (mode == EnrichmentMode.Review)
        {
            await WriteJsonAsync(new { SchemaVersion = 1, input.Sources, input.Diagnostics, Coverage = coverage,
                result.Lookups, Items = coverage.Review(result.Mappings, token) }, token);
        }
        else
        {
            await WriteJsonAsync(new { SchemaVersion = 2, Mode = mode, input.Sources, input.Diagnostics, result.HttpRequests,
                result.Lookups, Coverage = coverage, result.Mappings }, token);
        }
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
        [Description("Path to the SQLite metadata cache.")]
        public string Cache { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LastFmNormalizer", "cache.db");

        [CommandOption("--mappings <path>")]
        [Description("Apply a local version 1 manual mappings JSON file.")]
        public string? Mappings { get; init; }

        public override ValidationResult Validate() => string.IsNullOrWhiteSpace(Cache) || (Mappings is not null && string.IsNullOrWhiteSpace(Mappings))
            ? ValidationResult.Error("Expected a file path.") : base.Validate();
    }

    private sealed class EnrichSettings : PlanSettings
    {
        [CommandOption("--offline")]
        [Description("Use only the local cache.")]
        public bool Offline { get; init; }

        [CommandOption("--refresh")]
        [Description("Request fresh metadata for the lookups and searches used in this run.")]
        public bool Refresh { get; init; }

        internal EnrichmentMode Mode => Offline ? EnrichmentMode.Offline : Refresh ? EnrichmentMode.Refresh : EnrichmentMode.Online;

        public override ValidationResult Validate() => Offline && Refresh
            ? ValidationResult.Error("Choose either offline or refresh.") : base.Validate();
    }
}
