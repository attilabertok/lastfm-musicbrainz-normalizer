using System.Text.Json;
using System.Text.Json.Serialization;

namespace LastFmNormalizer.Core;

public sealed record MappingScope(string Artist, string Album, string Track,
    string? ArtistMbid = null, string? AlbumMbid = null, string? TrackMbid = null)
{
    public static MappingScope From(Scrobble play) => new MappingScope(play.Artist, play.Album ?? "", play.Track,
        play.ArtistMbid, play.AlbumMbid, play.TrackMbid).Normalized();

    internal MappingScope Normalized() => new(ComparisonKey.Normalize(Artist), ComparisonKey.Normalize(Album),
        ComparisonKey.Normalize(Track), Hint(ArtistMbid), Hint(AlbumMbid), Hint(TrackMbid));

    private static string? Hint(string? text) => string.IsNullOrWhiteSpace(text) ? null :
        Mbid.Optional(text)?.ToString("D") ?? ComparisonKey.Normalize(text);
}

public sealed record ManualMapping(MappingScope Scope, Guid RecordingId, string Reason, Guid? ReleaseId = null, Guid? TrackId = null);

public sealed class ManualMappings
{
    private sealed record Document(int SchemaVersion, ManualMapping[] Mappings);
    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };
    private readonly Dictionary<MappingScope, ManualMapping> entries = [];
    private ManualMappings() { }

    public static async Task<ManualMappings> LoadAsync(string path, CancellationToken token = default)
    {
        using var stream = File.OpenRead(path);
        Document? document;
        try { document = await JsonSerializer.DeserializeAsync<Document>(stream, Format, token).ConfigureAwait(false); }
        catch (JsonException ex) { throw new InvalidDataException("Invalid mappings JSON. Check field names, types and required fields.", ex); }
        if (document is not { SchemaVersion: 1, Mappings: not null })
            throw new InvalidDataException("Expected a version 1 mappings document.");
        var result = new ManualMappings();
        foreach (var (index, mapping) in document.Mappings.Index())
        {
            token.ThrowIfCancellationRequested();
            if (mapping?.Scope is not { } scope || string.IsNullOrWhiteSpace(scope.Artist) || string.IsNullOrWhiteSpace(scope.Track)
                || mapping.RecordingId == Guid.Empty || string.IsNullOrWhiteSpace(mapping.Reason)
                || mapping.ReleaseId == Guid.Empty || mapping.TrackId == Guid.Empty || mapping.ReleaseId.HasValue != mapping.TrackId.HasValue)
                throw new InvalidDataException($"Invalid scope, IDs or reason in manual mapping {index + 1}.");
            var key = scope.Normalized();
            if (!result.entries.TryAdd(key, mapping with { Scope = key }))
                throw new InvalidDataException($"Duplicate scope in manual mapping {index + 1}.");
        }
        return result;
    }

    public ReleasePlan Apply(ReleasePlan plan, CancellationToken token = default)
    {
        var events = new List<PlannedEvent>(plan.Occurrences);
        var releases = new SortedSet<Guid>();
        foreach (var item in plan.Events)
        {
            token.ThrowIfCancellationRequested();
            if (entries.TryGetValue(MappingScope.From(item.Event.Raw), out var decision))
                events.Add(new(item.Event, null, new(MatchStatus.Manual, decision.Reason, Manual: decision), item.Issue));
            else
            {
                events.Add(item);
                if (item.ReleaseId is { } id) releases.Add(id);
            }
        }
        return new(events, plan.TrackKeys, releases.ToArray());
    }
}
