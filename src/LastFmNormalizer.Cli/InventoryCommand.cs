using System.Text.Json;
using LastFmNormalizer.Core;

namespace LastFmNormalizer.Cli;

public static class InventoryCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error,
        CancellationToken cancellationToken = default)
    {
        if (args is not ["inventory", var path] || string.IsNullOrWhiteSpace(path))
        {
            await error.WriteLineAsync("Usage: inventory <file | directory | zip>");
            return 2;
        }

        try
        {
            var input = await InputLoader.ImportAsync(path, cancellationToken);
            var report = new
            {
                SchemaVersion = 1,
                input.Sources,
                input.Diagnostics,
                Inventory = Inventory.Create(input.Events, cancellationToken)
            };
            await output.WriteLineAsync(JsonSerializer.Serialize(report, JsonOptions).AsMemory(), cancellationToken);
            return input.Diagnostics.Count == 0 ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
    }
}
