namespace LastFmNormalizer.Core;

public static class TrackMatcher
{
    public static MatchResult Match(Scrobble play, MusicBrainzRelease release)
    {
        if (Mbid.ValidateHints(play) is { } invalid) return invalid;
        if (!Mbid.TryParse(play.AlbumMbid, out var releaseId))
            return new(MatchStatus.MissingReleaseId, "No release MBID supplied.");
        if (releaseId != release.Id)
            return new(MatchStatus.Conflicting, "Release ID differs from the supplied album MBID.");
        if (string.IsNullOrWhiteSpace(play.Album))
            return new(MatchStatus.InsufficientEvidence, "No source album title to verify.");
        if (!SameText(release.Title, play.Album))
            return new(MatchStatus.Conflicting, "Release title differs from the supplied album.");

        var recordingId = Mbid.Optional(play.TrackMbid);
        var artistId = Mbid.Optional(play.ArtistMbid);
        var tracks = from medium in release.Media
                     from track in medium.AllTracks()
                     let sameTitle = SameText(track.Title, play.Track)
                     let sameRecording = track.Recording.Id == recordingId
                     where sameTitle || sameRecording
                     select new { Track = track, SameTitle = sameTitle, SameRecording = sameRecording,
                         Reference = new TrackReference(track.Id, track.Recording.Id, medium.Position, track.Position) };
        var related = tracks.ToArray();
        if (related.Length == 0)
            return new(MatchStatus.NotFound, "No release track matches the supplied track title or recording ID.");
        var consistent = related.Where(c => c.SameTitle && (recordingId is null || c.SameRecording)).ToArray();
        if (consistent.Length == 0)
            return new(MatchStatus.Conflicting, "Recording ID and release-track title disagree.", related.Select(c => c.Reference).ToArray());

        var credited = consistent.Select(c => (Candidate: c, Credits: c.Track.ArtistCredit is { Length: > 0 } credit
            ? credit : c.Track.Recording.ArtistCredit)).ToArray();
        var possible = credited.Where(c => c.Credits is not { Length: > 0 } ||
            (MatchesCredit(play.Artist, c.Credits) && (artistId is null || c.Credits.Any(a => a.Artist.Id == artistId)))).ToArray();
        if (possible.Length == 0)
            return new(MatchStatus.Conflicting, "Artist credit differs from the supplied artist name or MBID.",
                consistent.Select(c => c.Reference).ToArray());
        var references = possible.Select(c => c.Candidate.Reference).ToArray();
        if (possible.Length > 1)
            return new(MatchStatus.Ambiguous, "Multiple release tracks remain compatible with the evidence.", references);
        if (possible[0].Credits is not { Length: > 0 })
            return new(MatchStatus.InsufficientEvidence, "Missing track and recording artist credit.", references);

        var match = possible[0].Candidate.Track;
        string evidence = recordingId.HasValue ? "Matched release, album, track title, artist credit and recording ID."
            : "Matched release, album, track title and artist credit.";
        return new(MatchStatus.Resolved, evidence, references,
            new(release.Id, release.ReleaseGroup?.Id, references[0], DateOrNull(release.Date), DateOrNull(release.ReleaseGroup?.FirstReleaseDate),
                match.Length ?? match.Recording.Length, match.Length.HasValue ? "releaseTrack" :
                    match.Recording.Length.HasValue ? "recording" : "unknown"));
    }

    internal static bool SameText(string? left, string? right) =>
        left is not null && right is not null && ComparisonKey.Normalize(left) == ComparisonKey.Normalize(right);

    internal static bool MatchesCredit(string source, ArtistCredit[] credits) =>
        SameText(source, string.Concat(credits.Select(c => (c.Name ?? c.Artist.Name) + c.Joinphrase))) ||
        SameText(source, string.Concat(credits.Select(c => c.Artist.Name + c.Joinphrase)));

    private static string? DateOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
