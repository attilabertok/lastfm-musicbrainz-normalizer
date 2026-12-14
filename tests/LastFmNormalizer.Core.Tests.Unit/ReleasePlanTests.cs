namespace LastFmNormalizer.Core.Tests.Unit;

public sealed class ReleasePlanTests
{
    private const string Release = "11111111-1111-4111-8111-111111111111";
    private const string Other = "22222222-2222-4222-8222-222222222222";

    [Test]
    public async Task Inconsistent_hints_across_files_stay_unresolved_and_invalid_ids_are_distinct_from_missing_ids()
    {
        var play = new Scrobble(1, "Duo", "Echo", "Suite", null, Release, Release);
        var plan = ReleasePlan.Create([
            new("a.json", 1, play),
            new("b.json", 1, play with { Track = " echo ", TrackMbid = Other }),
            new("b.json", 2, play with { Track = "Next", AlbumMbid = "bad-id" }),
            new("b.json", 3, play with { Track = "Last", AlbumMbid = null })]);

        await Assert.That(plan.ReleaseIds).IsEmpty();
        await Assert.That(plan.Events.Select(e => e.Issue?.Status).ToArray())
            .IsEquivalentTo(new MatchStatus?[] { MatchStatus.Conflicting, MatchStatus.Conflicting,
                MatchStatus.InvalidId, MatchStatus.MissingReleaseId }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }
}
