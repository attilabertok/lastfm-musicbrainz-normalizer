using System.Text.Json;

namespace LastFmNormalizer.Core;

internal sealed class LookupDocument<T>(MetadataRequest request, T? value, LookupReport report,
    CacheEntry? entry, bool stored) where T : class
{
    public MetadataRequest Request => request;
    public T? Value => value;
    public LookupReport Report => report;
    public CacheEntry? Entry => entry;
    public bool Stored { get; set; } = stored;
}

// Each exact request has one result for the run, including during an explicit refresh.
internal sealed class LookupSession(MusicBrainzClient client, ReleaseCache cache, TimeProvider clock, EnrichmentMode mode)
{
    private readonly Dictionary<MetadataRequest, object> responses = [];
    private bool stopRequests;
    public List<LookupReport> Reports { get; } = [];

    public Task<LookupDocument<MusicBrainzRelease>> ReleaseAsync(Guid id, CancellationToken token) =>
        ReadAsync(MetadataRequest.Release(id), body => MusicBrainzClient.ParseRelease(id, body, 0).Release, token);

    public Task<LookupDocument<Recording>> RecordingAsync(Guid id, CancellationToken token) =>
        ReadAsync(MetadataRequest.Recording(id), body =>
        {
            var recording = JsonSerializer.Deserialize<Recording>(body, MusicBrainzClient.WireFormat);
            return recording is not null && recording.Id == id && !string.IsNullOrWhiteSpace(recording.Title)
                && recording.Length is not < 0 && MusicBrainzClient.ValidCredits(recording.ArtistCredit)
                && (recording.Releases is null || recording.Releases.All(r => r is not null && r.Id != Guid.Empty && !string.IsNullOrWhiteSpace(r.Title)))
                && IsRecordingResponse(body) ? recording : null;
        }, token);

    // The recording lookup requests releases. A release or a search envelope with a matching ID is unusable.
    private static bool IsRecordingResponse(string body)
    {
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        return !root.TryGetProperty("media", out _) && (root.TryGetProperty("length", out _) || root.TryGetProperty("releases", out _));
    }

    public async Task<LookupDocument<T>> ReadAsync<T>(MetadataRequest request, Func<string, T?> parse, CancellationToken token) where T : class
    {
        token.ThrowIfCancellationRequested();
        if (responses.TryGetValue(request, out var previous)) return (LookupDocument<T>)previous;
        var entry = mode == EnrichmentMode.Refresh ? null : cache.Find(request, includeBody: true);
        bool stale = entry?.IsStale(request, clock.GetUtcNow()) == true;
        if (stale && mode != EnrichmentMode.Review) entry = null;
        var stored = entry is not null;
        MetadataResponse response;
        if (entry is not null)
            response = new(entry.Found ? LookupStatus.Found : LookupStatus.NotFound, entry.Body, entry.Found ? "Cached response." : "Cached HTTP 404.", 0);
        else if (mode is EnrichmentMode.Offline or EnrichmentMode.Review)
            response = new(LookupStatus.OfflineMiss, null, "No current cached response.", 0);
        else if (stopRequests)
            response = new(LookupStatus.Deferred, null, "Request deferred after a service failure.", 0);
        else
            response = await client.RequestAsync(request, token).ConfigureAwait(false);

        T? value = null;
        if (response.Status == LookupStatus.Found)
        {
            try { value = parse(response.Body!); }
            catch (JsonException) { }
            if (value is null)
                response = response with { Status = LookupStatus.InvalidResponse, Evidence = $"Invalid {request.Entity} response or identity." };
        }
        if (response.Status is LookupStatus.RequestFailed or LookupStatus.TransientFailure) stopRequests = true;
        DateTimeOffset? retrieved = entry?.RetrievedAt ?? (response.Attempts > 0 ? clock.GetUtcNow() : null);
        if (!stored && response.Status is LookupStatus.Found or LookupStatus.NotFound)
            entry = new(Guid.NewGuid().ToString("N"), retrieved!.Value, value is not null, response.Body);
        var report = new LookupReport(request.Entity == "release" ? request.Id : null, response.Status,
            stored ? "cache" : response.Attempts > 0 ? "network" : "none", response.Attempts, retrieved, response.Evidence,
            request.Entity, request.Id, request.Path, stored && stale);
        Reports.Add(report);
        var document = new LookupDocument<T>(request, value, report, entry, stored);
        responses.Add(request, document);
        return document;
    }

    public void Checkpoint<T>(LookupDocument<T> doc, Dictionary<string, MatchResult> matches, CancellationToken token) where T : class
    {
        if (mode is EnrichmentMode.Offline or EnrichmentMode.Review || doc.Entry is null || (doc.Stored && matches.Count == 0)
            || doc.Report.Status is not (LookupStatus.Found or LookupStatus.NotFound)) return;
        cache.Save(doc.Request, doc.Entry, !doc.Stored, matches, token);
        doc.Stored = true;
    }
}
