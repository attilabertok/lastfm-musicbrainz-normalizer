using System.Text.Json.Serialization;

namespace LastFmNormalizer.Core;

// Raw export contract, not a resolved MusicBrainz identity.
public sealed record Scrobble(
    [property: JsonPropertyName("timestamp")] long Timestamp,
    [property: JsonPropertyName("artist")] string Artist,
    [property: JsonPropertyName("track")] string Track,
    [property: JsonPropertyName("album")] string? Album,
    [property: JsonPropertyName("artistMbid")] string? ArtistMbid,
    [property: JsonPropertyName("trackMbid")] string? TrackMbid,
    [property: JsonPropertyName("albumMbid")] string? AlbumMbid);

public sealed record SourceEvent(string Source, int RowNumber, Scrobble Raw);
