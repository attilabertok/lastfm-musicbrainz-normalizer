namespace LastFmNormalizer.Core.Tests.Unit;

public sealed class TrackMatcherTests
{
    private static readonly Guid ReleaseId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid RecordingId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid TrackId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid ArtistId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly Guid OtherId = Guid.Parse("55555555-5555-4555-8555-555555555555");
    private static readonly Scrobble Play = new(0, " duo ", "ECHO", "suite", ArtistId.ToString(), RecordingId.ToString(), ReleaseId.ToString());
    private static readonly Recording Recording = new(RecordingId, 245000, [new("Duo", new(ArtistId, "Duo"), "")]);
    private static readonly ReleaseTrack Track = new(TrackId, "Echo", Recording, 1, 240000);
    private static MusicBrainzRelease Release(params ReleaseTrack[] tracks) =>
        new(ReleaseId, "Suite", [new(1, tracks)], "2010-06", new(OtherId, "2009"));

    [Test]
    public async Task Verified_track_retains_edition_dates_and_prefers_track_duration()
    {
        var result = TrackMatcher.Match(Play, Release(Track));
        await Assert.That(result.Status).IsEqualTo(MatchStatus.Resolved);
        await Assert.That(result.Verified).IsEqualTo(new VerifiedTrack(ReleaseId, OtherId,
            new(TrackId, RecordingId, 1, 1), "2010-06", "2009", 240000, "releaseTrack"));
    }

    [Test]
    [Arguments("artistId", MatchStatus.Conflicting)]
    [Arguments("artistName", MatchStatus.Conflicting)]
    [Arguments("recording", MatchStatus.Conflicting)]
    [Arguments("release", MatchStatus.Conflicting)]
    [Arguments("album", MatchStatus.Conflicting)]
    [Arguments("version", MatchStatus.Conflicting)]
    [Arguments("noAlbum", MatchStatus.InsufficientEvidence)]
    [Arguments("malformedRecording", MatchStatus.InvalidId)]
    [Arguments("malformedArtist", MatchStatus.InvalidId)]
    [Arguments("versionWithoutId", MatchStatus.NotFound)]
    public async Task Conflicting_or_missing_evidence_never_yields_a_verified_track(string change, MatchStatus status)
    {
        var play = change switch
        {
            "artistId" => Play with { ArtistMbid = OtherId.ToString() },
            "artistName" => Play with { Artist = "Trio" },
            "recording" => Play with { TrackMbid = OtherId.ToString() },
            "release" => Play with { AlbumMbid = OtherId.ToString() },
            "album" => Play with { Album = "Another Edition" },
            "noAlbum" => Play with { Album = "" },
            "malformedRecording" => Play with { TrackMbid = "invalid" },
            "malformedArtist" => Play with { ArtistMbid = "invalid" },
            "version" => Play with { Track = "Echo (Live)" },
            _ => Play with { Track = "Echo (Live)", TrackMbid = null }
        };
        var result = TrackMatcher.Match(play, Release(Track));
        await Assert.That(result.Status).IsEqualTo(status);
        await Assert.That(result.Verified).IsNull();
    }

    [Test]
    public async Task Recording_hint_distinguishes_two_tracks_with_the_same_title()
    {
        var release = Release(Track with { Id = OtherId, Recording = Recording with { Id = OtherId } }, Track);
        var ambiguous = TrackMatcher.Match(Play with { TrackMbid = null }, release);
        await Assert.That(ambiguous.Status).IsEqualTo(MatchStatus.Ambiguous);
        await Assert.That(ambiguous.Candidates!.Count).IsEqualTo(2);
        await Assert.That(TrackMatcher.Match(Play, release).Verified?.Track.TrackId).IsEqualTo(TrackId);
    }

    [Test]
    public async Task Recording_duration_is_the_only_fallback_for_a_verified_track()
    {
        var noLength = Track with { Length = null };
        var fallback = TrackMatcher.Match(Play, Release(noLength)).Verified!;
        await Assert.That((fallback.DurationMs, fallback.DurationSource)).IsEqualTo(((long?)245000, "recording"));
        var unknown = TrackMatcher.Match(Play, Release(noLength with { Recording = Recording with { Length = null } })).Verified!;
        await Assert.That((unknown.DurationMs, unknown.DurationSource)).IsEqualTo(((long?)null, "unknown"));
    }

    [Test]
    public async Task A_release_track_credit_verifies_the_artist_on_a_compilation()
    {
        var credits = new ArtistCredit[] { new("The Duo", new(ArtistId, "Duo"), " & "), new(null, new(OtherId, "Trio"), "") };
        var release = Release(Track with { ArtistCredit = credits });
        var credited = TrackMatcher.Match(Play with { Artist = "The Duo & Trio" }, release);
        var canonical = TrackMatcher.Match(Play with { Artist = "Duo & Trio" }, release);
        await Assert.That(credited.Status).IsEqualTo(MatchStatus.Resolved);
        await Assert.That(canonical.Status).IsEqualTo(MatchStatus.Resolved);
        await Assert.That(TrackMatcher.Match(Play, release).Status).IsEqualTo(MatchStatus.Conflicting);
    }

    [Test]
    public async Task Empty_track_credit_uses_the_recording_artist_evidence()
    {
        var result = TrackMatcher.Match(Play, Release(Track with { ArtistCredit = [] }));
        await Assert.That(result.Status).IsEqualTo(MatchStatus.Resolved);
    }

    [Test]
    public async Task An_uncredited_second_disc_candidate_prevents_a_unique_match()
    {
        var uncredited = Track with { Id = OtherId, Recording = Recording with { ArtistCredit = null } };
        var release = Release(Track) with { Media = [new(1, [Track]), new(2, [uncredited])] };
        var match = TrackMatcher.Match(Play, release);
        await Assert.That(match.Status).IsEqualTo(MatchStatus.Ambiguous);
        await Assert.That(match.Candidates!.Select(c => c.MediumPosition)).IsEquivalentTo(new int?[] { 1, 2 },
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }
}
