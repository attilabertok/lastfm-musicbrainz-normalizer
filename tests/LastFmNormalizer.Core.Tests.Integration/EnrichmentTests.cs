using System.Net;

namespace LastFmNormalizer.Core.Tests.Integration;

public sealed class EnrichmentTests
{
    private readonly string folder = Directory.CreateTempSubdirectory("release-cache-test-").FullName;
    private string Cache => Path.Combine(folder, "lookups.db");
    private readonly AdvancingClock clock = new();
    private static readonly Guid First = MusicBrainzClientTests.ReleaseId;
    private static readonly Guid Second = Guid.Parse("66666666-6666-4666-8666-666666666666");

    [After(Test)]
    public void RemoveCache() => Directory.Delete(folder, recursive: true);

    private static ReleasePlan Plan(params Guid[] ids) => ReleasePlan.Create(ids.Select((id, i) =>
        new SourceEvent("export.json", i + 1, new Scrobble(i, "Synthetic Ensemble", "First Movement",
            id == First ? "Example Suite" : "Another Suite", null, null, id.ToString()))).ToArray());

    [Test]
    public async Task Interrupted_run_checkpoints_the_first_release_and_reuses_it_offline_and_on_resume()
    {
        using var interrupt = new CancellationTokenSource();
        var calls = new List<Guid>();
        using var http = new HttpClient(new StubHandler((request, token) =>
        {
            var id = Guid.Parse(request.RequestUri!.Segments.Last());
            calls.Add(id);
            if (calls.Count == 2)
            {
                interrupt.Cancel();
                token.ThrowIfCancellationRequested();
            }
            return Task.FromResult(MusicBrainzClientTests.Success(id));
        }));
        var plan = Plan(Second, First, First);
        Enrichment CreateRunner() => new(new MusicBrainzClient(http, new MusicBrainzRequestGate(clock)), clock);
        try
        {
            await CreateRunner().RunAsync(plan, Cache, EnrichmentMode.Online, interrupt.Token);
            Assert.Fail("Expected cancellation during the second distinct release lookup.");
        }
        catch (OperationCanceledException) when (interrupt.IsCancellationRequested) { }

        var offline = await CreateRunner().RunAsync(plan, Cache, EnrichmentMode.Offline);
        await Assert.That(calls.Count).IsEqualTo(2);
        await Assert.That(offline.Mappings[0].Match.Status).IsEqualTo(MatchStatus.OfflineMiss);
        await Assert.That(offline.Mappings[1].Match.Verified!.DurationMs).IsEqualTo(240000L);
        await Assert.That(offline.Mappings[2].Match).IsEqualTo(offline.Mappings[1].Match);
        var pending = CreateRunner().DescribePlan(plan, Cache);
        await Assert.That(pending.Select(l => l.Action)).IsEquivalentTo(new[] { "useCache", "lookup" },
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
        var resumed = await CreateRunner().RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(calls).IsEquivalentTo(new[] { First, Second, Second }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(resumed.Lookups.Single(l => l.ReleaseId == First).Origin).IsEqualTo("cache");
    }

    [Test]
    public async Task Invalid_hints_are_reported_without_opening_a_database()
    {
        var raw = new Scrobble(1, "Duo", "Track", "", null, "invalid", null);
        var plan = ReleasePlan.Create([new("export.json", 3, raw)]);
        using var http = new HttpClient(new StubHandler((_, _) => throw new InvalidOperationException("Unexpected request.")));
        var runner = new Enrichment(new(http, new(clock)), clock);
        var result = await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(result.Mappings.Single().Match.Status).IsEqualTo(MatchStatus.InvalidId);
        await Assert.That(File.Exists(Cache)).IsFalse();
    }

    [Test]
    public async Task A_cached_404_expires_and_an_offline_miss_can_later_be_resolved()
    {
        int calls = 0;
        using var http = new HttpClient(new StubHandler((request, _) => Task.FromResult(
            IsSearch(request) ? EmptyRecordingSearch() : ++calls == 1
                ? new HttpResponseMessage(HttpStatusCode.NotFound) : MusicBrainzClientTests.Success(First))));
        var runner = new Enrichment(new(http, new(clock)), clock);
        var plan = Plan(First);
        var first = await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(first.Mappings[0].Match.Status).IsEqualTo(MatchStatus.NotFound);
        clock.Advance(TimeSpan.FromHours(23));
        var cached = await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(cached.HttpRequests).IsEqualTo(0);
        await Assert.That(cached.Lookups[0].Status).IsEqualTo(LookupStatus.NotFound);
        clock.Advance(TimeSpan.FromHours(1));
        var expired = await runner.RunAsync(plan, Cache, EnrichmentMode.Offline);
        await Assert.That(expired.Mappings[0].Match.Status).IsEqualTo(MatchStatus.OfflineMiss);
        var recovered = await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(recovered.Mappings[0].Match.Status).IsEqualTo(MatchStatus.Resolved);
        await Assert.That(calls).IsEqualTo(2);
    }

    [Test]
    public async Task Failed_refresh_preserves_the_checkpoint_and_successful_refresh_replaces_its_evidence()
    {
        int calls = 0;
        using var http = new HttpClient(new StubHandler((_, _) => Task.FromResult(++calls switch
        {
            1 => MusicBrainzClientTests.Success(First),
            2 => new HttpResponseMessage(HttpStatusCode.Forbidden),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(
                MusicBrainzClientTests.Body(First).Replace("240000", "241000")) }
        })));
        var runner = new Enrichment(new(http, new(clock)), clock);
        var plan = Plan(First);
        await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        var failed = await runner.RunAsync(Plan(First, Second), Cache, EnrichmentMode.Refresh);
        await Assert.That(failed.Lookups[0].Status).IsEqualTo(LookupStatus.RequestFailed);
        await Assert.That(failed.Lookups[1].Status).IsEqualTo(LookupStatus.Deferred);
        var old = await runner.RunAsync(plan, Cache, EnrichmentMode.Offline);
        await Assert.That(old.Mappings[0].Match.Verified!.DurationMs).IsEqualTo(240000L);
        await runner.RunAsync(plan, Cache, EnrichmentMode.Refresh);
        var updated = await runner.RunAsync(plan, Cache, EnrichmentMode.Offline);
        await Assert.That(updated.Mappings[0].Match.Verified!.DurationMs).IsEqualTo(241000L);
        await Assert.That(calls).IsEqualTo(3);
    }

    [Test]
    public async Task Exhausted_retries_are_resumable_and_new_track_contexts_use_the_same_cached_release()
    {
        bool recovered = false;
        using var http = new HttpClient(new StubHandler((request, _) => Task.FromResult(IsSearch(request)
            ? EmptyRecordingSearch() : recovered ? MusicBrainzClientTests.Success(First) : new HttpResponseMessage(HttpStatusCode.BadGateway))));
        var runner = new Enrichment(new(http, new(clock)), clock);
        var plan = Plan(First);
        var failed = await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        await Assert.That(failed.Mappings[0].Match.Status).IsEqualTo(MatchStatus.TransientFailure);
        var offline = await runner.RunAsync(plan, Cache, EnrichmentMode.Offline);
        await Assert.That(offline.Mappings[0].Match.Status).IsEqualTo(MatchStatus.OfflineMiss);
        recovered = true;
        await runner.RunAsync(plan, Cache, EnrichmentMode.Online);
        var original = plan.Events.Single().Event;
        var later = ReleasePlan.Create([original with { Raw = original.Raw with { Track = "First Movement (Live)" } }]);
        var freshContext = await runner.RunAsync(later, Cache, EnrichmentMode.Online);
        await Assert.That(freshContext.Lookups.Single(l => l.Entity == "release").Attempts).IsEqualTo(0);
        await Assert.That(freshContext.Lookups.Single(l => l.Entity == "recordingSearch").Attempts).IsEqualTo(1);
        await Assert.That(freshContext.Mappings[0].Match.Status).IsEqualTo(MatchStatus.NotFound);
    }

    private static bool IsSearch(HttpRequestMessage request) => request.RequestUri!.Query.Contains("query=");
    private static HttpResponseMessage EmptyRecordingSearch() => new(HttpStatusCode.OK)
        { Content = new StringContent("""{"count":0,"offset":0,"recordings":[]}""") };
}
