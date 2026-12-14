using System.Text.Json;

namespace LastFmNormalizer.Core;

public enum EnrichmentMode { Online, Offline, Refresh }
public sealed record PlannedLookup(Guid ReleaseId, string Action, LookupStatus? CachedStatus);
public sealed record LookupReport(Guid ReleaseId, LookupStatus Status, string Origin, int Attempts,
    DateTimeOffset? RetrievedAt, string Evidence);
public sealed record EventMapping(SourceEvent Event, Guid? ReleaseId, MatchResult Match);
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
            var entry = cache.Find(id, clock.GetUtcNow(), includeBody: false);
            lookups.Add(entry is null ? new(id, "lookup", null)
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
            mappings[index] = new(item.Event, null, item.Issue!);
        }
        if (plan.ReleaseIds.Count == 0) return new([], mappings);

        using var cache = new ReleaseCache(cachePath, writable: mode != EnrichmentMode.Offline);
        var lookups = new List<LookupReport>();
        bool stopRequests = false;
        foreach (var id in plan.ReleaseIds)
        {
            token.ThrowIfCancellationRequested();
            var entry = mode == EnrichmentMode.Refresh ? null : cache.Find(id, clock.GetUtcNow(), includeBody: true);
            bool fromCache = entry is not null;
            var lookup = await GetLookupAsync(id, entry, mode, stopRequests, token).ConfigureAwait(false);
            bool cacheable = lookup.Status is LookupStatus.Found or LookupStatus.NotFound;
            if (lookup.Status is LookupStatus.TransientFailure or LookupStatus.RequestFailed)
                stopRequests = true;
            DateTimeOffset? retrieved = entry?.RetrievedAt ?? (lookup.Attempts > 0 ? clock.GetUtcNow() : null);
            lookups.Add(new(id, lookup.Status, fromCache ? "cache" : lookup.Attempts > 0 ? "network" : "none",
                lookup.Attempts, retrieved, lookup.Evidence));

            var saved = entry is not null && cacheable ? cache.ReadMatches(entry.Revision, token) : [];
            var added = MatchEvents(batches[id], lookup, saved, mappings, token);
            if (mode != EnrichmentMode.Offline && cacheable && (!fromCache || added.Count > 0))
            {
                entry ??= new(Guid.NewGuid().ToString("N"), retrieved!.Value, lookup.Status == LookupStatus.Found, lookup.Body);
                cache.Save(id, entry, !fromCache, added, token);
            }
        }
        token.ThrowIfCancellationRequested();
        return new(lookups, mappings);
    }

    private async Task<ReleaseLookup> GetLookupAsync(Guid id, CacheEntry? entry, EnrichmentMode mode,
        bool stopRequests, CancellationToken token)
    {
        if (entry is not null)
            return entry.Found ? MusicBrainzClient.ParseRelease(id, entry.Body!, 0)
                : new(LookupStatus.NotFound, null, null, "Cached HTTP 404 for this release.", 0);
        if (mode == EnrichmentMode.Offline)
            return new(LookupStatus.OfflineMiss, null, null, "No usable cached release lookup.", 0);
        if (stopRequests)
            return new(LookupStatus.Deferred, null, null, "Lookup deferred after a service failure.", 0);
        return await client.LookupReleaseAsync(id, token).ConfigureAwait(false);
    }

    private static Dictionary<string, MatchResult> MatchEvents(IEnumerable<(int Index, PlannedEvent Item)> batch,
        ReleaseLookup lookup, Dictionary<string, MatchResult> saved, EventMapping[] mappings, CancellationToken token)
    {
        var added = new Dictionary<string, MatchResult>();
        foreach (var group in batch.GroupBy(row => MatchContext.For(row.Item.Event.Raw)))
        {
            var key = JsonSerializer.Serialize(group.Key);
            if (!saved.TryGetValue(key, out var result))
            {
                result = lookup.Release is { } release ? TrackMatcher.Match(group.First().Item.Event.Raw, release)
                    : Unresolved(lookup);
                added.Add(key, result);
            }
            foreach (var (index, item) in group)
            {
                token.ThrowIfCancellationRequested();
                mappings[index] = new(item.Event, item.ReleaseId, result);
            }
        }
        return added;
    }

    private static MatchResult Unresolved(ReleaseLookup lookup) => new(lookup.Status switch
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
}
