using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace LastFmNormalizer.Core.Tests.Integration;

public sealed class MusicBrainzClientTests
{
    internal static readonly Guid ReleaseId = Guid.Parse("33333333-3333-4333-8333-333333333333");

    internal static string Body(Guid id) => $$$"""
        {"id":"{{{id}}}","title":"Example Suite","date":"2014","release-group":{"id":"44444444-4444-4444-8444-444444444444","first-release-date":"2013-10"},
         "media":[{"position":1,"tracks":[{"id":"55555555-5555-4555-8555-555555555555","position":1,"title":"First Movement","length":240000,
         "recording":{"id":"22222222-2222-4222-8222-222222222222","length":245000,"artist-credit":[{"name":"Synthetic Ensemble","joinphrase":"",
         "artist":{"id":"11111111-1111-4111-8111-111111111111","name":"Synthetic Ensemble"}}]}}]}]}
        """;

    internal static HttpResponseMessage Success(Guid id) => new(HttpStatusCode.OK)
        { Content = new StringContent(Body(id), Encoding.UTF8, "application/json") };

    [Test]
    public async Task Busy_service_then_success_honors_retry_after_and_gates_the_next_client()
    {
        var clock = new AdvancingClock();
        var starts = new List<DateTimeOffset>();
        using var http = new HttpClient(new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsoluteUri != $"https://musicbrainz.org/ws/2/release/{ReleaseId}?inc=recordings+release-groups+artist-credits&fmt=json"
                || request.Headers.UserAgent.First().Product?.Version != typeof(MusicBrainzClient).Assembly.GetName().Version!.ToString(3)
                || !request.Headers.UserAgent.ToString().Contains("https://github.com/attilabertok/lastfm-musicbrainz-normalizer"))
                throw new InvalidOperationException("Unexpected lookup or unidentified client.");
            starts.Add(clock.GetUtcNow());
            var response = Success(ReleaseId);
            if (starts.Count == 1)
            {
                response.StatusCode = HttpStatusCode.ServiceUnavailable;
                response.Headers.RetryAfter = new RetryConditionHeaderValue(clock.GetUtcNow().AddSeconds(12));
            }
            return Task.FromResult(response);
        }));
        var gate = new MusicBrainzRequestGate(clock);
        var first = await new MusicBrainzClient(http, gate).LookupReleaseAsync(ReleaseId);
        var second = await new MusicBrainzClient(http, gate).LookupReleaseAsync(ReleaseId);
        await Assert.That(first.Attempts).IsEqualTo(2);
        await Assert.That(first.Release!.Media[0].Tracks![0].Recording.Length).IsEqualTo(245000L);
        await Assert.That(second.Attempts).IsEqualTo(1);
        await Assert.That(starts[1] - starts[0]).IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(12));
        await Assert.That(starts[2] - starts[1]).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(1200));
    }

    [Test]
    [Arguments("brokenJson")]
    [Arguments("otherId")]
    [Arguments("otherEntity")]
    [Arguments("partialMedium")]
    public async Task Invalid_or_incomplete_release_response_is_an_error(string scenario)
    {
        var body = scenario switch
        {
            "brokenJson" => "{",
            "otherId" => Body(Guid.Parse("66666666-6666-4666-8666-666666666666")),
            "otherEntity" => $$"""{"id":"{{ReleaseId}}","title":"First Movement","releases":[]}""",
            _ => Body(ReleaseId).Replace("\"tracks\":[", "\"track-count\":2,\"tracks\":[")
        };
        using var http = new HttpClient(new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(body) })));
        var result = await new MusicBrainzClient(http, new(new AdvancingClock())).LookupReleaseAsync(ReleaseId);
        await Assert.That(result.Status).IsEqualTo(LookupStatus.InvalidResponse);
        await Assert.That(result.Attempts).IsEqualTo(1);
        await Assert.That(result.Release).IsNull();
    }

    [Test]
    [Arguments("pregap")]
    [Arguments("data-tracks")]
    public async Task Tracks_outside_the_regular_track_list_are_considered_when_matching(string field)
    {
        var json = JsonNode.Parse(Body(ReleaseId))!;
        var medium = json["media"]![0]!;
        var track = medium["tracks"]![0]!.DeepClone();
        medium.AsObject().Remove("tracks");
        medium["track-count"] = 0;
        medium[field] = field == "pregap" ? track : new JsonArray(track);
        using var http = new HttpClient(new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(json.ToJsonString()) })));
        var result = await new MusicBrainzClient(http, new(new AdvancingClock())).LookupReleaseAsync(ReleaseId);
        var play = new Scrobble(0, "Synthetic Ensemble", "First Movement", "Example Suite", null, null, ReleaseId.ToString());
        await Assert.That(result.Status).IsEqualTo(LookupStatus.Found);
        await Assert.That(TrackMatcher.Match(play, result.Release!).Status).IsEqualTo(MatchStatus.Resolved);
    }

    [Test]
    public async Task Network_failure_and_rate_limits_share_a_bounded_exponential_backoff()
    {
        var clock = new AdvancingClock();
        var starts = new List<DateTimeOffset>();
        using var http = new HttpClient(new StubHandler((_, _) =>
        {
            starts.Add(clock.GetUtcNow());
            if (starts.Count == 1) throw new HttpRequestException("Synthetic network failure.");
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(11));
            return Task.FromResult(response);
        }));
        var result = await new MusicBrainzClient(http, new(clock)).LookupReleaseAsync(ReleaseId);
        await Assert.That(result.Status).IsEqualTo(LookupStatus.TransientFailure);
        await Assert.That(starts.Count).IsEqualTo(6);
        var minimum = new[] { 5, 11, 20, 40, 80 };
        for (int i = 0; i < minimum.Length; i++)
            await Assert.That(starts[i + 1] - starts[i]).IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(minimum[i]));
    }

    [Test]
    public async Task A_queued_client_can_cancel_while_another_response_is_in_flight()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        using var http = new HttpClient(new StubHandler(async (_, token) =>
        {
            Interlocked.Increment(ref calls);
            entered.TrySetResult();
            await finish.Task.WaitAsync(token);
            return Success(ReleaseId);
        }));
        var gate = new MusicBrainzRequestGate(new AdvancingClock());
        var first = new MusicBrainzClient(http, gate).LookupReleaseAsync(ReleaseId);
        await entered.Task;
        using var cancel = new CancellationTokenSource();
        var second = new MusicBrainzClient(http, gate).LookupReleaseAsync(ReleaseId, cancel.Token);
        cancel.Cancel();
        try { await second; Assert.Fail("Expected the queued request to be cancelled."); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally { finish.TrySetResult(); }
        await first;
        await Assert.That(calls).IsEqualTo(1);
    }
}

internal sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
}

// No wall-clock sleeps. A timer advances monotonically to the requested instant.
internal sealed class AdvancingClock : TimeProvider
{
    private long ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Interlocked.Read(ref ticks);
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(GetTimestamp());
    public void Advance(TimeSpan span) => Interlocked.Add(ref ticks, span.Ticks);
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Advance(dueTime);
        callback(state);
        return new Timer(_ => { }, null, Timeout.Infinite, Timeout.Infinite);
    }
}
