using System.Net;
using System.Text.Json;

namespace LastFmNormalizer.Core.Tests.Integration;

public sealed class RecordingResolutionTests
{
    private const string RecordingId = "22222222-2222-4222-8222-222222222222";
    private const string ArtistId = "11111111-1111-4111-8111-111111111111";
    private readonly string folder = Directory.CreateTempSubdirectory("recording-test-").FullName;
    private readonly AdvancingClock clock = new();
    private string Cache => Path.Combine(folder, "cache.db");
    private static readonly Scrobble Play = new(1, "Duo", "Echo", "", ArtistId, RecordingId, null);

    [After(Test)]
    public void Cleanup() => Directory.Delete(folder, recursive: true);

    private static object Hit(string id, string title = "Echo", string artistId = ArtistId) => new
    {
        id, title, length = 245000,
        ArtistCredit = new[] { new { name = "Duo", artist = new { id = artistId, name = "Duo" } } }
    };

    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(value, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.KebabCaseLower }))
    };

    private static ReleasePlan Plan(Scrobble raw) => ReleasePlan.Create([new("a.json", 1, raw), new("b.json", 2, raw)]);

    [Test]
    public async Task Recording_id_resolves_both_occurrences_once_and_replays_offline_without_an_edition()
    {
        var paths = new List<string>();
        using var http = new HttpClient(new StubHandler((req, _) =>
        {
            paths.Add(req.RequestUri!.AbsolutePath);
            return Task.FromResult(Json(Hit(RecordingId)));
        }));
        var runner = new Enrichment(new(http, new(clock)), clock);
        var online = await runner.RunAsync(Plan(Play), Cache, EnrichmentMode.Online);
        await Assert.That(online.Mappings[0].Match.Status).IsEqualTo(MatchStatus.Resolved);
        await Assert.That(online.Mappings[1].Match.Verified).IsNull();
        var offline = await runner.RunAsync(Plan(Play), Cache, EnrichmentMode.Offline);
        await Assert.That(offline.Mappings[1].Match.Status).IsEqualTo(MatchStatus.Resolved);
        await Assert.That(offline.HttpRequests).IsEqualTo(0);
        await Assert.That(paths.Single()).IsEqualTo("/ws/2/recording/" + RecordingId);
    }

    [Test]
    public async Task Recording_search_checks_later_pages_before_accepting_a_unique_candidate()
    {
        const string other = "33333333-3333-4333-8333-333333333333";
        var queries = new List<string>();
        using var http = new HttpClient(new StubHandler((req, _) =>
        {
            var query = System.Web.HttpUtility.ParseQueryString(req.RequestUri!.Query);
            queries.Add(query["query"]!);
            int offset = int.Parse(query["offset"]!);
            return Task.FromResult(Json(new { count = 2, offset, recordings = new[] { Hit(offset == 0 ? RecordingId : other) } }));
        }));
        var runner = new Enrichment(new(http, new(clock)), clock);
        var plan = Plan(Play with { TrackMbid = null });
        var result = await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(result.Mappings[0].Match.Status).IsEqualTo(MatchStatus.Ambiguous);
        await Assert.That(queries.Count).IsEqualTo(2);
        var replay = await runner.RunAsync(plan, Cache, EnrichmentMode.Offline);
        await Assert.That(replay.Mappings[1].Match.Status).IsEqualTo(MatchStatus.Ambiguous);
        await Assert.That(replay.HttpRequests).IsEqualTo(0);
    }

    [Test]
    public async Task Review_retains_conflicting_release_candidates_after_search_freshness_expires()
    {
        const string otherRelease = "33333333-3333-4333-8333-333333333333";
        const string otherArtist = "44444444-4444-4444-8444-444444444444";
        var releases = new[] { Hit(RecordingId, "Suite"), Hit(otherRelease, "Suite", otherArtist) };
        int calls = 0;
        using var http = new HttpClient(new StubHandler((_, _) =>
        {
            calls++;
            return Task.FromResult(Json(new { count = releases.Length, offset = 0, releases }));
        }));
        var runner = new Enrichment(new(http, new(clock)), clock);
        var plan = Plan(Play with { Album = "Suite", ArtistMbid = null, TrackMbid = null });
        var original = await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(original.Mappings[0].Match.Status).IsEqualTo(MatchStatus.Conflicting);

        clock.Advance(TimeSpan.FromHours(25));
        var review = await runner.RunAsync(plan, Cache, EnrichmentMode.Review);
        var item = MatchCoverage.Create(review.Mappings).Review(review.Mappings).Single();
        await Assert.That(item.Match.Status).IsEqualTo(MatchStatus.Conflicting);
        await Assert.That(item.Match.EntityCandidates!.Select(c => c.Id)).IsEquivalentTo(
            new[] { Guid.Parse(RecordingId), Guid.Parse(otherRelease) });
        await Assert.That(review.Lookups.Single().RetrievedAt).IsEqualTo(original.Lookups.Single().RetrievedAt);
        await Assert.That(review.Lookups.Single().IsStale).IsTrue();
        await Assert.That(review.HttpRequests).IsEqualTo(0);
        await Assert.That(calls).IsEqualTo(1);

        var refreshed = await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(refreshed.HttpRequests).IsEqualTo(1);
    }

    [Test]
    public async Task Review_keeps_known_candidates_when_an_interrupted_release_search_has_a_missing_page()
    {
        int calls = 0;
        using var http = new HttpClient(new StubHandler((_, _) => Task.FromResult(++calls == 1
            ? Json(new { count = 2, offset = 0, releases = new[] { Hit(RecordingId, "Suite") } })
            : new HttpResponseMessage(HttpStatusCode.Forbidden))));
        var runner = new Enrichment(new(http, new(clock)), clock);
        var plan = Plan(Play with { Album = "Suite", TrackMbid = null });
        var interrupted = await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(interrupted.Mappings[0].Match.Status).IsEqualTo(MatchStatus.RequestFailed);

        var review = await runner.RunAsync(plan, Cache, EnrichmentMode.Review);
        var item = MatchCoverage.Create(review.Mappings).Review(review.Mappings).Single();
        await Assert.That(item.Match.Status).IsEqualTo(MatchStatus.InsufficientEvidence);
        await Assert.That(item.Match.EntityCandidates!.Single().Id).IsEqualTo(Guid.Parse(RecordingId));
        await Assert.That(review.Lookups.All(l => l.Entity == "releaseSearch")).IsTrue();
        await Assert.That(review.HttpRequests).IsEqualTo(0);
    }

    [Test]
    public async Task Missing_album_id_searches_for_the_edition_and_verifies_the_track_on_its_media()
    {
        var paths = new List<string>();
        var id = MusicBrainzClientTests.ReleaseId;
        using var http = new HttpClient(new StubHandler((req, _) =>
        {
            paths.Add(req.RequestUri!.AbsolutePath.TrimEnd('/'));
            return Task.FromResult(paths.Count == 1 ? Json(new { count = 1, offset = 0, releases = new[] {
                new { id, title = "Example Suite", ArtistCredit = new[] { new { name = "Synthetic Ensemble",
                    artist = new { id = ArtistId, name = "Synthetic Ensemble" } } } } } }) : MusicBrainzClientTests.Success(id));
        }));
        var runner = new Enrichment(new(http, new(clock)), clock);
        var raw = Play with { Artist = "Synthetic Ensemble", Album = "Example Suite", Track = "First Movement", TrackMbid = null };
        var result = await runner.RunAsync(Plan(raw), Cache, EnrichmentMode.Online);
        await Assert.That(result.Mappings[0].Match.Verified?.ReleaseId).IsEqualTo(id);
        await Assert.That(result.Mappings[0].Event.Raw.AlbumMbid).IsNull();
        await Assert.That(paths).IsEquivalentTo(new[] { "/ws/2/release", "/ws/2/release/" + id }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }
}
