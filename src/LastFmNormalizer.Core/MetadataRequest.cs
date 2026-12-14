using System.Globalization;
using System.Text;

namespace LastFmNormalizer.Core;

internal sealed record MetadataRequest(string Entity, Guid? Id, string Path)
{
    public string CacheKey => "v1/" + Path;
    public static MetadataRequest Release(Guid id) =>
        new("release", id, $"release/{id:D}?inc={MusicBrainzClient.Includes}&fmt=json");
    public static MetadataRequest Recording(Guid id) =>
        new("recording", id, $"recording/{id:D}?inc=artist-credits+releases&fmt=json");

    public const int PageSize = 25;

    public static MetadataRequest Search(bool release, Scrobble play, int offset = 0)
    {
        var entity = release ? "release" : "recording";
        var query = $"{entity}:{Phrase(release ? play.Album! : play.Track)} AND artist:{Phrase(play.Artist)}";
        if (!release && !string.IsNullOrWhiteSpace(play.Album)) query += " AND release:" + Phrase(play.Album);
        return new(entity + "Search", null, string.Create(CultureInfo.InvariantCulture,
            $"{entity}/?query={Uri.EscapeDataString(query)}&limit={PageSize}&offset={offset}&fmt=json"));
    }

    private static string Phrase(string text)
    {
        var phrase = new StringBuilder().Append('"');
        foreach (char c in ComparisonKey.Normalize(text))
        {
            if ("+-!(){}[]^\"~*?:\\/&|".Contains(c)) phrase.Append('\\');
            phrase.Append(c);
        }
        return phrase.Append('"').ToString();
    }
}
