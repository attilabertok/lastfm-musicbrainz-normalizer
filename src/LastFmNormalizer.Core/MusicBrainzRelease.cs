namespace LastFmNormalizer.Core;

public sealed record MusicBrainzRelease(Guid Id, string Title, Medium[] Media, string? Date = null,
    ReleaseGroup? ReleaseGroup = null);
public sealed record ReleaseGroup(Guid Id, string? FirstReleaseDate);
public sealed record Medium(int? Position, ReleaseTrack[]? Tracks, ReleaseTrack? Pregap = null,
    ReleaseTrack[]? DataTracks = null, int? TrackCount = null, int? TrackOffset = null)
{
    internal IEnumerable<ReleaseTrack> AllTracks()
    {
        if (Pregap is not null) yield return Pregap;
        foreach (var track in Tracks ?? []) yield return track;
        foreach (var track in DataTracks ?? []) yield return track;
    }
}
public sealed record ReleaseTrack(Guid Id, string Title, Recording Recording, int? Position, long? Length,
    ArtistCredit[]? ArtistCredit = null);
public sealed record Recording(Guid Id, long? Length, ArtistCredit[]? ArtistCredit, string? Title = null,
    RecordingRelease[]? Releases = null);
public sealed record RecordingRelease(Guid Id, string Title);
public sealed record ArtistCredit(string? Name, Artist Artist, string? Joinphrase);
public sealed record Artist(Guid Id, string Name);
