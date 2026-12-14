using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LastFmNormalizer.Core;

public enum LookupStatus { Found, NotFound, InvalidResponse, RequestFailed, TransientFailure, OfflineMiss, Deferred }
public sealed record ReleaseLookup(LookupStatus Status, MusicBrainzRelease? Release, string? Body, string Evidence, int Attempts);
internal sealed record MetadataResponse(LookupStatus Status, string? Body, string Evidence, int Attempts);

public sealed class MusicBrainzClient
{
    internal const string Includes = "recordings+release-groups+artist-credits";
    private const int MaxAttempts = 6;
    private static readonly string UserAgent = $"LastFmMusicBrainzNormalizer/{typeof(MusicBrainzClient).Assembly.GetName().Version!.ToString(3)} " +
        "(https://github.com/attilabertok/lastfm-musicbrainz-normalizer)";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false });
    internal static readonly JsonSerializerOptions WireFormat = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.KebabCaseLower,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };
    private readonly HttpClient http;
    private readonly MusicBrainzRequestGate gate;
    public MusicBrainzClient() : this(Http, MusicBrainzRequestGate.Shared) { }
    internal MusicBrainzClient(HttpClient http, MusicBrainzRequestGate gate) => (this.http, this.gate) = (http, gate);

    public async Task<ReleaseLookup> LookupReleaseAsync(Guid id, CancellationToken token = default)
    {
        if (id == Guid.Empty) throw new ArgumentException("A release MBID is required.", nameof(id));
        var response = await RequestAsync(MetadataRequest.Release(id), token).ConfigureAwait(false);
        return response.Status == LookupStatus.Found ? ParseRelease(id, response.Body!, response.Attempts)
            : new(response.Status, null, null, response.Evidence, response.Attempts);
    }

    internal async Task<MetadataResponse> RequestAsync(MetadataRequest request, CancellationToken token)
    {
        for (int attempt = 1; ; attempt++)
        {
            var lookup = await gate.RunAsync(() => SendAsync(request, attempt, token), token).ConfigureAwait(false);
            if (lookup.Status != LookupStatus.TransientFailure || attempt == MaxAttempts)
                return lookup;
        }
    }

    private async Task<(MetadataResponse, TimeSpan)> SendAsync(MetadataRequest lookup, int attempt, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://musicbrainz.org/ws/2/" + lookup.Path);
        request.Headers.UserAgent.ParseAdd(UserAgent);
        try
        {
            using var response = await http.SendAsync(request, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var body = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                return (new(LookupStatus.Found, body, "MusicBrainz returned HTTP 200.", attempt), TimeSpan.Zero);
            }
            var evidence = $"MusicBrainz returned HTTP {(int)response.StatusCode}.";
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout || (int)response.StatusCode >= 500)
            {
                var retry = response.Headers.RetryAfter;
                return Transient(evidence, retry?.Delta ?? (retry?.Date - gate.Clock.GetUtcNow()));
            }
            var status = response.StatusCode == HttpStatusCode.NotFound ? LookupStatus.NotFound : LookupStatus.RequestFailed;
            return (new(status, null, evidence, attempt), TimeSpan.Zero);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return Transient("MusicBrainz request timed out.", null);
        }
        catch (HttpRequestException)
        {
            token.ThrowIfCancellationRequested();
            return Transient("Network error during MusicBrainz request.", null);
        }

        (MetadataResponse, TimeSpan) Transient(string evidence, TimeSpan? retryAfter)
        {
            var backoff = TimeSpan.FromSeconds(5 * (1 << (attempt - 1)) + Random.Shared.NextDouble());
            return (new(LookupStatus.TransientFailure, null, evidence, attempt),
                retryAfter > backoff ? retryAfter.Value : backoff);
        }
    }

    internal static ReleaseLookup ParseRelease(Guid expectedId, string body, int attempts)
    {
        try
        {
            var release = JsonSerializer.Deserialize<MusicBrainzRelease>(body, WireFormat);
            if (release is not null && release.Id == expectedId && !string.IsNullOrWhiteSpace(release.Title)
                && release.Media is not null && release.Media.All(ValidMedium)
                && release.ReleaseGroup?.Id != Guid.Empty)
                return new(LookupStatus.Found, release, body, "Verified release lookup.", attempts);
        }
        catch (JsonException) { }
        return new(LookupStatus.InvalidResponse, null, null, "Invalid release response, track list or release identity.", attempts);
    }

    private static bool ValidMedium(Medium medium) =>
        medium is not null && medium.TrackOffset is null or 0 && (medium.Tracks is not null || medium.TrackCount == 0)
        && (medium.TrackCount is null || medium.TrackCount == (medium.Tracks?.Length ?? 0))
        && medium.AllTracks().All(ValidTrack);

    private static bool ValidTrack(ReleaseTrack track) =>
        track is not null && track.Id != Guid.Empty && !string.IsNullOrWhiteSpace(track.Title)
        && track.Recording is { } recording && recording.Id != Guid.Empty && recording.Length is not < 0
        && track.Length is not < 0 && ValidCredits(track.ArtistCredit) && ValidCredits(recording.ArtistCredit);

    internal static bool ValidCredits(ArtistCredit[]? credits) => credits is null ||
        credits.All(c => c?.Artist is { } a && a.Id != Guid.Empty && !string.IsNullOrWhiteSpace(a.Name));
}
