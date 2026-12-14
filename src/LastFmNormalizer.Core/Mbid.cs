namespace LastFmNormalizer.Core;

internal static class Mbid
{
    public static bool TryParse(string? value, out Guid guid)
    {
        var text = value?.Trim();
        return Guid.TryParseExact(text, "D", out guid) && guid != Guid.Empty
            && text.Equals(guid.ToString("D"), StringComparison.OrdinalIgnoreCase);
    }

    public static Guid? Optional(string? value) => TryParse(value, out var id) ? id : null;

    public static MatchResult? ValidateHints(Scrobble play)
    {
        if (Malformed(play.AlbumMbid)) return new(MatchStatus.InvalidId, "Malformed album MBID.");
        if (Malformed(play.TrackMbid)) return new(MatchStatus.InvalidId, "Malformed track MBID.");
        if (Malformed(play.ArtistMbid)) return new(MatchStatus.InvalidId, "Malformed artist MBID.");
        return null;
    }

    private static bool Malformed(string? value) => !string.IsNullOrWhiteSpace(value) && !TryParse(value, out _);
}
