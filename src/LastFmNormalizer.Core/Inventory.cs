namespace LastFmNormalizer.Core;

public sealed record RowCoverage(int Total, int WithValidMbid, int Missing, int Invalid);

public sealed record KeyCoverage(int Total, int WithValidMbid, int Conflicting)
{
    public int WithoutValidMbid => Total - WithValidMbid;
}

public sealed record ComparisonKey(string Artist, string? Album = null, string? Track = null);
public sealed record EntityEntry(ComparisonKey Key, int Occurrences, IReadOnlyList<Guid> CandidateMbids);
public sealed record EventReference(string Source, int RowNumber);
public sealed record EntityInventory(RowCoverage Rows, KeyCoverage Keys, int DistinctValidMbids,
    IReadOnlyList<EntityEntry> Entries, IReadOnlyList<EventReference> InvalidIds);

public sealed record Inventory(int Occurrences, EntityInventory Artists, EntityInventory Albums,
    EntityInventory Tracks, IReadOnlyList<IReadOnlyList<EventReference>> PotentialDuplicates)
{
    public static Inventory Create(IReadOnlyList<SourceEvent> events, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var artists = Summarize(s => new(Normalize(s.Artist)), s => s.ArtistMbid);
        var albums = Summarize(s => new(Normalize(s.Artist), s.Album?.Trim().ToUpperInvariant()), s => s.AlbumMbid);
        var tracks = Summarize(s => new(Normalize(s.Artist), s.Album?.Trim().ToUpperInvariant(), Normalize(s.Track)), s => s.TrackMbid);
        var duplicates = events.GroupBy(e => e.Raw)
            .Where(group => group.Count() > 1)
            .Select(group => group.Select(Reference).ToArray())
            .ToArray();
        return new(events.Count, artists, albums, tracks, duplicates);

        EntityInventory Summarize(Func<Scrobble, ComparisonKey> keyOf, Func<Scrobble, string?> mbidOf)
        {
            var entries = new List<EntityEntry>();
            var invalid = new List<EventReference>();
            var allIds = new HashSet<Guid>();
            int missing = 0, withValid = 0, coveredKeys = 0, conflicting = 0;
            foreach (var group in events.GroupBy(e => keyOf(e.Raw)))
            {
                var candidates = new HashSet<Guid>();
                foreach (var item in group)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var id = mbidOf(item.Raw);
                    if (string.IsNullOrWhiteSpace(id))
                        missing++;
                    else if (TryReadMbid(id, out var guid))
                    {
                        withValid++;
                        candidates.Add(guid);
                    }
                    else
                        invalid.Add(Reference(item));
                }

                allIds.UnionWith(candidates);
                if (candidates.Count > 0) coveredKeys++;
                if (candidates.Count > 1) conflicting++;
                entries.Add(new(group.Key, group.Count(), candidates.Order().ToArray()));
            }

            return new(new(events.Count, withValid, missing, invalid.Count),
                new(entries.Count, coveredKeys, conflicting), allIds.Count, entries, invalid);
        }
    }

    private static string Normalize(string value) => value.Trim().ToUpperInvariant();
    private static EventReference Reference(SourceEvent item) => new(item.Source, item.RowNumber);

    private static bool TryReadMbid(string value, out Guid guid)
    {
        var text = value.Trim();
        return Guid.TryParseExact(text, "D", out guid) && guid != Guid.Empty
            && text.Equals(guid.ToString("D"), StringComparison.OrdinalIgnoreCase);
    }
}
