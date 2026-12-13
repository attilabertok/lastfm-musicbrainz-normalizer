using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace LastFmNormalizer.Core;

internal static class ScrobbleReader
{
    public static bool TryRead(JsonElement element, [NotNullWhen(true)] out Scrobble? play,
        [NotNullWhen(false)] out string? error)
    {
        play = null;
        if (element.ValueKind != JsonValueKind.Object)
        {
            error = "Expected an event object.";
            return false;
        }

        try
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                var name = property.Name;
                if (name is not ("timestamp" or "artist" or "album" or "track" or "artistMbid" or "albumMbid" or "trackMbid"))
                {
                    ValidateExtensionText(property.Value);
                }
                else if (!seen.Add(name))
                {
                    error = $"Repeated field {name}.";
                    return false;
                }
            }

            var raw = element.Deserialize<Scrobble>()!;
            error = raw switch
            {
                _ when !seen.Contains("timestamp") || raw.Timestamp is < -62135596800L or > 253402300799L
                    => "Expected timestamp as representable integer Unix seconds.",
                _ when string.IsNullOrWhiteSpace(raw.Artist) => "Missing or blank artist.",
                _ when string.IsNullOrWhiteSpace(raw.Track) => "Missing or blank track.",
                { Album: null } => "Expected album as a string.",
                _ => null
            };
            if (error != null)
                return false;
            play = raw;
            return true;
        }
        catch (JsonException ex)
        {
            error = $"Invalid value at {ex.Path ?? "$"}.";
            return false;
        }
        catch (InvalidOperationException)
        {
            error = "Invalid text encoding in event.";
            return false;
        }
    }

    // System.Text.Json decodes strings lazily and skips unbound fields during deserialization.
    private static void ValidateExtensionText(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                _ = value.GetString();
                break;
            case JsonValueKind.Array:
                foreach (var item in value.EnumerateArray())
                    ValidateExtensionText(item);
                break;
            case JsonValueKind.Object:
                foreach (var property in value.EnumerateObject())
                {
                    _ = property.Name;
                    ValidateExtensionText(property.Value);
                }
                break;
        }
    }
}
