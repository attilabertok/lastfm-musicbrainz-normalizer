using AutoFixture;
using Bogus;
using TUnit.Assertions.Enums;

namespace LastFmNormalizer.Core.Tests.Unit;

[MethodDataSource(nameof(CreatePlay))]
public sealed class InventoryTests(Scrobble sample)
{
    private const string IdA = "12345678-abcd-4123-8123-000000000001";
    private const string IdB = "12345678-abcd-4123-8123-000000000002";

    public static Scrobble CreatePlay()
    {
        var random = new Randomizer(42);
        var fixture = new Fixture();
        fixture.Register(() => random.AlphaNumeric(12));
        fixture.Register(() => random.Long(1, 2_000_000_000));
        return fixture.Create<Scrobble>() with { ArtistMbid = null, TrackMbid = IdA, AlbumMbid = IdB };
    }

    [Test]
    public async Task Repeated_plays_on_one_release_count_as_five_occurrences_and_two_track_keys()
    {
        var other = sample with { Track = "Other" };
        var inventory = From(sample, sample, sample, other, other);
        await Assert.That(inventory.Occurrences).IsEqualTo(5);
        await Assert.That(inventory.Tracks.Entries.Select(e => e.Occurrences)).IsEquivalentTo(new[] { 3, 2 }, CollectionOrdering.Any);
        await Assert.That(inventory.Albums.DistinctValidMbids).IsEqualTo(1);
    }

    [Test]
    public async Task Comparison_ignores_outer_spaces_and_case_and_preserves_album_artist_and_version_context()
    {
        var play = sample with { Artist = "Duo", Track = "Echo", Album = "Suite" };
        var inventory = From(play, play with { Artist = " DUO ", Track = "echo " },
            play with { Album = "Elsewhere" }, play with { Artist = "Trio" }, play with { Track = "Echo (Live)" });
        await Assert.That(inventory.Artists.Keys.Total).IsEqualTo(2);
        await Assert.That(inventory.Albums.Keys.Total).IsEqualTo(3);
        await Assert.That(inventory.Tracks.Keys.Total).IsEqualTo(4);
        await Assert.That(inventory.Tracks.DistinctValidMbids).IsEqualTo(1);
    }

    [Test]
    public async Task Conflicting_candidate_ids_remain_visible_without_resolving_the_key()
    {
        var inventory = From(sample, sample with { TrackMbid = IdA.ToUpperInvariant() }, sample with { TrackMbid = IdB });
        await Assert.That(inventory.Tracks.Rows).IsEqualTo(new RowCoverage(3, 3, 0, 0));
        await Assert.That(inventory.Tracks.Keys).IsEqualTo(new KeyCoverage(1, 1, 1));
        await Assert.That(inventory.Tracks.Entries.Single().CandidateMbids).IsEquivalentTo(new[] { Guid.Parse(IdA), Guid.Parse(IdB) }, CollectionOrdering.Any);
        await Assert.That(inventory.Tracks.DistinctValidMbids).IsEqualTo(2);
    }

    [Test]
    public async Task Blank_absent_and_malformed_ids_do_not_contribute_to_coverage()
    {
        var inventory = From(sample with { TrackMbid = "" }, sample with { TrackMbid = null },
            sample with { TrackMbid = " " }, sample with { TrackMbid = "unknown" },
            sample with { TrackMbid = "00000000-0000-0000-0000-000000000000" });
        await Assert.That(inventory.Tracks.Rows).IsEqualTo(new RowCoverage(5, 0, 3, 2));
        await Assert.That(inventory.Tracks.Keys.WithoutValidMbid).IsEqualTo(1);
        await Assert.That(inventory.Tracks.InvalidIds.Select(r => (r.Source, r.RowNumber))).IsEquivalentTo(new[] { ("sample.json", 4), ("sample.json", 5) }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Only_hyphenated_hexadecimal_guids_count_as_candidate_ids()
    {
        var inventory = From(sample with { TrackMbid = " 00000123-00AB-4C12-8123-000000000001 " },
            sample with { TrackMbid = "0x000123-00ab-4c12-8123-000000000001" },
            sample with { TrackMbid = "+0000123-00ab-4c12-8123-000000000001" });
        await Assert.That(inventory.Tracks.Rows).IsEqualTo(new RowCoverage(3, 1, 0, 2));
        await Assert.That(inventory.Tracks.DistinctValidMbids).IsEqualTo(1);
    }

    [Test]
    public async Task Identical_raw_events_in_overlapping_exports_keep_both_references()
    {
        var play = sample with { Timestamp = 100, Track = "Echo" };
        var inventory = Inventory.Create([
            new("a.json", 2, play), new("b.json", 1, play),
            new("b.json", 2, play with { Timestamp = 101 }),
            new("b.json", 3, play with { Track = "ECHO" })]);
        await Assert.That(inventory.Occurrences).IsEqualTo(4);
        await Assert.That(inventory.PotentialDuplicates.Single()).IsEquivalentTo(new[] {
            new EventReference("a.json", 2), new EventReference("b.json", 1) }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Empty_inventory_has_zero_numerators_and_denominators()
    {
        var inventory = From();
        await Assert.That(inventory.Tracks.Rows).IsEqualTo(new RowCoverage(0, 0, 0, 0));
        await Assert.That(inventory.Tracks.Keys).IsEqualTo(new KeyCoverage(0, 0, 0));
        await Assert.That(inventory.PotentialDuplicates).IsEmpty();
    }

    private static Inventory From(params Scrobble[] plays) =>
        Inventory.Create(plays.Select((p, index) => new SourceEvent("sample.json", index + 1, p)).ToArray());
}
