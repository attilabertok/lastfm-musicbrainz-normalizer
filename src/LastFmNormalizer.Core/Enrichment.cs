using System.Text.Json;

namespace LastFmNormalizer.Core;

public enum EnrichmentMode { Online, Offline, Refresh, Review }
public sealed record PlannedLookup(Guid ReleaseId, string Action, LookupStatus? CachedStatus);
public sealed record LookupReport(Guid? ReleaseId, LookupStatus Status, string Origin, int Attempts,
    DateTimeOffset? RetrievedAt, string Evidence, string Entity, Guid? EntityId, string Request, bool IsStale = false);
public sealed record EventMapping(SourceEvent Event, Guid? ReleaseId, MatchResult Match, IReadOnlyList<string>? Requests = null,
    MatchResult? PriorMatch = null);
public sealed record EnrichmentResult(IReadOnlyList<LookupReport> Lookups, IReadOnlyList<EventMapping> Mappings)
{
    public int HttpRequests => Lookups.Sum(l => l.Attempts);
    public bool HasErrors => Lookups.Any(l => l.Status is LookupStatus.TransientFailure or LookupStatus.RequestFailed or LookupStatus.InvalidResponse);
}

public sealed class Enrichment(MusicBrainzClient client, TimeProvider clock)
{
    public Enrichment() : this(new MusicBrainzClient(), TimeProvider.System) { }

    public IReadOnlyList<PlannedLookup> DescribePlan(ReleasePlan plan, string cachePath, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (plan.ReleaseIds.Count == 0) return [];
        using var cache = new ReleaseCache(cachePath, writable: false);
        var lookups = new List<PlannedLookup>();
        foreach (var id in plan.ReleaseIds)
        {
            token.ThrowIfCancellationRequested();
            var request = MetadataRequest.Release(id);
            var entry = cache.Find(request, includeBody: false);
            lookups.Add(entry is null || entry.IsStale(request, clock.GetUtcNow()) ? new(id, "lookup", null)
                : new(id, "useCache", entry.Found ? LookupStatus.Found : LookupStatus.NotFound));
        }
        return lookups;
    }

    public async Task<EnrichmentResult> RunAsync(ReleasePlan plan, string cachePath, EnrichmentMode mode, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var mappings = new EventMapping[plan.Occurrences];
        var batches = plan.Events.Index().ToLookup(row => row.Item.ReleaseId);
        foreach (var (index, item) in batches[null])
        {
            token.ThrowIfCancellationRequested();
            mappings[index] = new(item.Event, null, item.Issue!, [], item.PriorMatch);
        }
        if (plan.ReleaseIds.Count == 0 && !mappings.Any(RecordingFallback.Eligible)) return new([], mappings);

        using var cache = new ReleaseCache(cachePath, writable: mode is EnrichmentMode.Online or EnrichmentMode.Refresh);
        var session = new LookupSession(client, cache, clock, mode);
        foreach (var id in plan.ReleaseIds)
        {
            token.ThrowIfCancellationRequested();
            var lookup = await session.ReleaseAsync(id, token).ConfigureAwait(false);
            var saved = lookup.Stored && lookup.Entry is not null && lookup.Report.Status == LookupStatus.Found
                ? cache.ReadMatches(lookup.Entry.Revision, token) : [];
            var added = MatchEvents(batches[id], lookup, saved, mappings, token);
            session.Checkpoint(lookup, added, token);
        }
        var fallback = new RecordingFallback(session);
        var remaining = mappings.Index().Where(row => RecordingFallback.Eligible(row.Item))
            .GroupBy(row => (row.Item.ReleaseId, Context: MatchContext.For(row.Item.Event.Raw)));
        foreach (var group in remaining)
        {
            var first = group.First().Item;
            var requests = first.Requests?.ToList() ?? [];
            var match = await fallback.ResolveAsync(first.Event.Raw, requests, token).ConfigureAwait(false);
            foreach (var (index, mapping) in group)
                mappings[index] = mapping with { Match = match, Requests = requests, PriorMatch = mapping.ReleaseId.HasValue ? mapping.Match : null };
        }
        token.ThrowIfCancellationRequested();
        return new(session.Reports, mappings);
    }

    internal static MatchResult MatchRecording(Scrobble play, Recording recording)
    {
        if (!TrackMatcher.SameText(play.Track, recording.Title))
            return new(MatchStatus.Conflicting, "Recording title differs from the source track.");
        if (recording.ArtistCredit is not { Length: > 0 } credits)
            return new(MatchStatus.InsufficientEvidence, "Recording artist credit is missing.");
        if (!TrackMatcher.MatchesCredit(play.Artist, credits) ||
            (Mbid.Optional(play.ArtistMbid) is { } artist && !credits.Any(c => c.Artist.Id == artist)))
            return new(MatchStatus.Conflicting, "Recording artist credit disagrees with the source.");
        return new(MatchStatus.Resolved, "Verified recording ID, title and artist credit.",
            Recording: new(recording.Id, recording.Length));
    }

    private static Dictionary<string, MatchResult> MatchEvents(IEnumerable<(int Index, PlannedEvent Item)> batch,
        LookupDocument<MusicBrainzRelease> lookup, Dictionary<string, MatchResult> saved, EventMapping[] mappings, CancellationToken token)
    {
        var added = new Dictionary<string, MatchResult>();
        foreach (var group in batch.GroupBy(row => MatchContext.For(row.Item.Event.Raw)))
        {
            var key = JsonSerializer.Serialize(group.Key);
            if (!saved.TryGetValue(key, out var result))
            {
                result = lookup.Value is { } release ? TrackMatcher.Match(group.First().Item.Event.Raw, release)
                    : Unresolved(lookup.Report);
                added.Add(key, result);
            }
            foreach (var (index, item) in group)
            {
                token.ThrowIfCancellationRequested();
                mappings[index] = new(item.Event, item.ReleaseId, result, [lookup.Report.Request]);
            }
        }
        return added;
    }

    internal static MatchResult Unresolved(LookupReport lookup) => new(lookup.Status switch
    {
        LookupStatus.NotFound => MatchStatus.NotFound,
        LookupStatus.OfflineMiss => MatchStatus.OfflineMiss,
        LookupStatus.Deferred => MatchStatus.Deferred,
        LookupStatus.TransientFailure => MatchStatus.TransientFailure,
        LookupStatus.RequestFailed => MatchStatus.RequestFailed,
        LookupStatus.InvalidResponse => MatchStatus.InvalidResponse,
        _ => throw new InvalidOperationException("Expected an unsuccessful release lookup.")
    }, lookup.Evidence);

    private sealed record MatchContext(ComparisonKey Track, Guid? ArtistId, Guid? RecordingId)
    {
        internal static MatchContext For(Scrobble play) =>
            new(ComparisonKey.ForTrack(play), Mbid.Optional(play.ArtistMbid), Mbid.Optional(play.TrackMbid));
    }

    internal static string ContextKey(Scrobble play) => JsonSerializer.Serialize(MatchContext.For(play));
}
