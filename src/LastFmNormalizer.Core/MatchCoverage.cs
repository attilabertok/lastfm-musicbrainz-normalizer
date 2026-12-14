namespace LastFmNormalizer.Core;

public sealed record ResolutionCounts(int Total, int Verified, int Manual, int Unresolved, int Conflicting, int Ambiguous);
public sealed record IdentityConflict(ComparisonKey Key, IReadOnlyList<Guid> RecordingIds);
public sealed record ReviewItem(MappingScope Scope, MatchResult Match, MatchResult? PriorMatch, IReadOnlyList<string> Requests,
    IReadOnlyList<EventReference> Occurrences);

public sealed record MatchCoverage(ResolutionCounts Rows, ResolutionCounts TrackKeys, IReadOnlyList<IdentityConflict> IdentityConflicts)
{
    public static MatchCoverage Create(IReadOnlyList<EventMapping> mappings, CancellationToken token = default)
    {
        var conflicts = new List<IdentityConflict>();
        var keys = new List<MatchStatus>();
        foreach (var group in mappings.GroupBy(m => ComparisonKey.ForTrack(m.Event.Raw)))
        {
            token.ThrowIfCancellationRequested();
            var identities = group.Select(m => m.Match.AssignedRecordingId).OfType<Guid>().Distinct().Order().ToArray();
            var statuses = group.Select(m => m.Match.Status).ToHashSet();
            if (identities.Length > 1)
            {
                conflicts.Add(new(group.Key, identities));
                keys.Add(MatchStatus.Conflicting);
            }
            else if (statuses.Contains(MatchStatus.Conflicting)) keys.Add(MatchStatus.Conflicting);
            else if (statuses.Contains(MatchStatus.Ambiguous)) keys.Add(MatchStatus.Ambiguous);
            else if (statuses.All(IsAssigned)) keys.Add(statuses.Contains(MatchStatus.Manual) ? MatchStatus.Manual : MatchStatus.Resolved);
            else keys.Add(MatchStatus.InsufficientEvidence);
        }
        return new(Count(mappings.Select(m => m.Match.Status)), Count(keys), conflicts);
    }

    public IReadOnlyList<ReviewItem> Review(IReadOnlyList<EventMapping> mappings, CancellationToken token = default)
    {
        var conflicts = IdentityConflicts.Select(c => c.Key).ToHashSet();
        var items = new List<ReviewItem>();
        var unresolved = mappings.Where(m => !IsAssigned(m.Match.Status) || conflicts.Contains(ComparisonKey.ForTrack(m.Event.Raw)));
        foreach (var group in unresolved.GroupBy(m => MappingScope.From(m.Event.Raw)))
        {
            token.ThrowIfCancellationRequested();
            var first = group.First();
            items.Add(new(group.Key, first.Match, first.PriorMatch, first.Requests ?? [],
                group.Select(m => new EventReference(m.Event.Source, m.Event.RowNumber)).ToArray()));
        }
        return items;
    }

    private static bool IsAssigned(MatchStatus status) => status is MatchStatus.Resolved or MatchStatus.Manual;

    private static ResolutionCounts Count(IEnumerable<MatchStatus> statuses)
    {
        var counts = statuses.CountBy(s => s).ToDictionary();
        var total = counts.Values.Sum();
        int verified = counts.GetValueOrDefault(MatchStatus.Resolved), manual = counts.GetValueOrDefault(MatchStatus.Manual);
        return new(total, verified, manual, total - verified - manual, counts.GetValueOrDefault(MatchStatus.Conflicting),
            counts.GetValueOrDefault(MatchStatus.Ambiguous));
    }
}
