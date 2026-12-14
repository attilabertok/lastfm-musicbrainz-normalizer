namespace LastFmNormalizer.Core;

public sealed record PlannedEvent(SourceEvent Event, Guid? ReleaseId, MatchResult? Issue, MatchResult? PriorMatch = null);

public sealed record ReleasePlan(IReadOnlyList<PlannedEvent> Events, int TrackKeys, IReadOnlyList<Guid> ReleaseIds)
{
    public int Occurrences => Events.Count;

    public static ReleasePlan Create(IReadOnlyList<SourceEvent> events, CancellationToken token = default)
    {
        var inventory = Inventory.Create(events, token);
        var artistConflicts = Conflicts(inventory.Artists);
        var albumConflicts = Conflicts(inventory.Albums);
        var trackConflicts = Conflicts(inventory.Tracks);
        var planned = new List<PlannedEvent>(events.Count);
        var releases = new SortedSet<Guid>();
        foreach (var item in events)
        {
            token.ThrowIfCancellationRequested();
            var play = item.Raw;
            var issue = Mbid.ValidateHints(play) ?? CheckConflicts(play);
            if (issue is null && Mbid.TryParse(play.AlbumMbid, out var id))
            {
                releases.Add(id);
                planned.Add(new(item, id, null));
            }
            else
                planned.Add(new(item, null, issue ?? new(MatchStatus.MissingReleaseId, "No release MBID supplied.")));
        }
        return new(planned, inventory.Tracks.Keys.Total, releases.ToArray());

        MatchResult? CheckConflicts(Scrobble play)
        {
            if (artistConflicts.TryGetValue(ComparisonKey.ForArtist(play), out var artists))
                return Conflict("artist", artists);
            if (albumConflicts.TryGetValue(ComparisonKey.ForAlbum(play), out var albums))
                return Conflict("release", albums);
            if (trackConflicts.TryGetValue(ComparisonKey.ForTrack(play), out var tracks))
                return Conflict("recording", tracks);
            return null;
        }
    }

    private static Dictionary<ComparisonKey, IReadOnlyList<Guid>> Conflicts(EntityInventory inventory) =>
        inventory.Entries.Where(e => e.CandidateMbids.Count > 1).ToDictionary(e => e.Key, e => e.CandidateMbids);

    private static MatchResult Conflict(string kind, IReadOnlyList<Guid> ids) =>
        new(MatchStatus.Conflicting, $"Multiple {kind} MBIDs for the same comparison key: {string.Join(", ", ids)}.");

}
