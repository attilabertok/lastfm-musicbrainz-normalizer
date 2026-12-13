using LastFmNormalizer.Core;
using NUnit.Framework;

namespace LastFmNormalizer.Tests;

public sealed class InventoryTests
{
    private const string IdA = "12345678-abcd-4123-8123-000000000001";
    private const string IdB = "12345678-abcd-4123-8123-000000000002";
    private static readonly Scrobble Play = new(100, "Duo", "Echo", "Suite", null, IdA, IdB);

    [Test]
    public async Task Fixture_distinguishes_row_coverage_from_unique_key_coverage_for_each_entity()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "fixtures", "scrobbles.json");
        var input = await InputLoader.ImportAsync(path);
        var inventory = Inventory.Create(input.Events);

        Assert.That(inventory.Occurrences, Is.EqualTo(3));
        Assert.That(inventory.Artists.Rows, Is.EqualTo(new RowCoverage(3, 2, 1, 0)));
        Assert.That(inventory.Artists.Keys, Is.EqualTo(new KeyCoverage(1, 1, 0)));
        Assert.That(inventory.Albums.Rows, Is.EqualTo(new RowCoverage(3, 3, 0, 0)));
        Assert.That(inventory.Albums.Keys, Is.EqualTo(new KeyCoverage(1, 1, 0)));
        Assert.That(inventory.Tracks.Rows, Is.EqualTo(new RowCoverage(3, 2, 1, 0)));
        Assert.That(inventory.Tracks.Keys, Is.EqualTo(new KeyCoverage(2, 1, 0)));
        Assert.That(inventory.Tracks.DistinctValidMbids, Is.EqualTo(1));
    }

    [Test]
    public void Repeated_plays_on_one_release_count_as_five_occurrences_and_two_track_keys()
    {
        var inventory = From(Play, Play, Play, Play with { Track = "Other" }, Play with { Track = "Other" });
        Assert.That(inventory.Occurrences, Is.EqualTo(5));
        Assert.That(inventory.Tracks.Entries.Select(e => e.Occurrences), Is.EquivalentTo(new[] { 3, 2 }));
        Assert.That(inventory.Albums.DistinctValidMbids, Is.EqualTo(1));
    }

    [Test]
    public void Comparison_ignores_outer_spaces_and_case_and_preserves_album_artist_and_version_context()
    {
        var inventory = From(Play, Play with { Artist = " DUO ", Track = "echo " },
            Play with { Album = "Elsewhere" }, Play with { Artist = "Trio" }, Play with { Track = "Echo (Live)" });
        Assert.That(inventory.Artists.Keys.Total, Is.EqualTo(2));
        Assert.That(inventory.Albums.Keys.Total, Is.EqualTo(3));
        Assert.That(inventory.Tracks.Keys.Total, Is.EqualTo(4));
        Assert.That(inventory.Tracks.DistinctValidMbids, Is.EqualTo(1));
    }

    [Test]
    public void Conflicting_candidate_ids_remain_visible_without_resolving_the_key()
    {
        var inventory = From(Play, Play with { TrackMbid = IdA.ToUpperInvariant() }, Play with { TrackMbid = IdB });
        Assert.That(inventory.Tracks.Rows, Is.EqualTo(new RowCoverage(3, 3, 0, 0)));
        Assert.That(inventory.Tracks.Keys, Is.EqualTo(new KeyCoverage(1, 1, 1)));
        Assert.That(inventory.Tracks.Entries.Single().CandidateMbids, Is.EquivalentTo(new[] { Guid.Parse(IdA), Guid.Parse(IdB) }));
        Assert.That(inventory.Tracks.DistinctValidMbids, Is.EqualTo(2));
    }

    [Test]
    public void Blank_absent_and_malformed_ids_do_not_contribute_to_coverage()
    {
        var inventory = From(Play with { TrackMbid = "" }, Play with { TrackMbid = null },
            Play with { TrackMbid = " " }, Play with { TrackMbid = "unknown" },
            Play with { TrackMbid = "00000000-0000-0000-0000-000000000000" });
        Assert.That(inventory.Tracks.Rows, Is.EqualTo(new RowCoverage(5, 0, 3, 2)));
        Assert.That(inventory.Tracks.Keys.WithoutValidMbid, Is.EqualTo(1));
        Assert.That(inventory.Tracks.InvalidIds.Select(r => (r.Source, r.RowNumber)), Is.EqualTo(new[] { ("sample.json", 4), ("sample.json", 5) }));
    }

    [Test]
    public void Only_hyphenated_hexadecimal_guids_count_as_candidate_ids()
    {
        var inventory = From(Play with { TrackMbid = " 00000123-00AB-4C12-8123-000000000001 " },
            Play with { TrackMbid = "0x000123-00ab-4c12-8123-000000000001" },
            Play with { TrackMbid = "+0000123-00ab-4c12-8123-000000000001" });
        Assert.That(inventory.Tracks.Rows, Is.EqualTo(new RowCoverage(3, 1, 0, 2)));
        Assert.That(inventory.Tracks.DistinctValidMbids, Is.EqualTo(1));
    }

    [Test]
    public void Identical_raw_events_in_overlapping_exports_keep_both_references()
    {
        var inventory = Inventory.Create([
            new("a.json", 2, Play), new("b.json", 1, Play),
            new("b.json", 2, Play with { Timestamp = 101 }),
            new("b.json", 3, Play with { Track = "ECHO" })]);
        Assert.That(inventory.Occurrences, Is.EqualTo(4));
        Assert.That(inventory.PotentialDuplicates.Single(), Is.EqualTo(new[] {
            new EventReference("a.json", 2), new EventReference("b.json", 1) }));
    }

    [Test]
    public void Empty_inventory_has_zero_numerators_and_denominators()
    {
        var inventory = From();
        Assert.That(inventory.Tracks.Rows, Is.EqualTo(new RowCoverage(0, 0, 0, 0)));
        Assert.That(inventory.Tracks.Keys, Is.EqualTo(new KeyCoverage(0, 0, 0)));
        Assert.That(inventory.PotentialDuplicates, Is.Empty);
    }

    private static Inventory From(params Scrobble[] plays) =>
        Inventory.Create(plays.Select((p, index) => new SourceEvent("sample.json", index + 1, p)).ToArray());
}
