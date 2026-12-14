namespace LastFmNormalizer.Core;

public sealed record PlannedRequest(string Request, string Entity, Guid? EntityId, string Action,
    LookupStatus? CachedStatus, bool Conditional)
{
    public static IReadOnlyList<PlannedRequest> FromOfflineRun(EnrichmentResult result, CancellationToken cancellationToken = default)
    {
        var cacheMisses = result.Lookups.Where(l => l.Status == LookupStatus.OfflineMiss).Select(l => l.Request).ToHashSet();
        var required = new HashSet<string>();
        foreach (var mapping in result.Mappings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // A response for the first cache miss can change which later steps this play needs.
            foreach (var request in mapping.Requests ?? [])
            {
                required.Add(request);
                if (cacheMisses.Contains(request)) break;
            }
        }

        return result.Lookups.Select(l => new PlannedRequest(l.Request, l.Entity, l.EntityId,
            l.Status == LookupStatus.OfflineMiss ? "lookup" : "useCache",
            l.Status == LookupStatus.OfflineMiss ? null : l.Status, !required.Contains(l.Request))).ToArray();
    }
}
