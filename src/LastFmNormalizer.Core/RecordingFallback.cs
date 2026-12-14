using System.Text.Json;

namespace LastFmNormalizer.Core;

internal sealed class RecordingFallback(LookupSession session)
{
    public static bool Eligible(EventMapping mapping) => mapping.Match.Status is
        MatchStatus.MissingReleaseId or MatchStatus.NotFound or MatchStatus.OfflineMiss ||
        (mapping.Match.Status == MatchStatus.InsufficientEvidence && Mbid.Optional(mapping.Event.Raw.TrackMbid).HasValue);

    public async Task<MatchResult> ResolveAsync(Scrobble play, List<string> requests, CancellationToken token)
    {
        var recordingId = Mbid.Optional(play.TrackMbid);
        if (recordingId is { } supplied)
        {
            var byId = await VerifyRecordingAsync(supplied, play, fromSearch: false, requests, token).ConfigureAwait(false);
            if (byId.Status is not (MatchStatus.NotFound or MatchStatus.OfflineMiss)) return byId;
        }

        var search = new MetadataSearch(session);
        if (Mbid.Optional(play.AlbumMbid) is null && !string.IsNullOrWhiteSpace(play.Album))
        {
            var edition = await search.SelectAsync(true, play, requests, token).ConfigureAwait(false);
            if (edition.Candidate is { } hit)
            {
                var doc = await session.ReleaseAsync(hit.Id, token).ConfigureAwait(false);
                requests.Add(doc.Request.Path);
                var context = play with { AlbumMbid = hit.Id.ToString() };
                var match = doc.Value is null ? Enrichment.Unresolved(doc.Report) : TrackMatcher.Match(context, doc.Value);
                session.Checkpoint(doc, new() { [Enrichment.ContextKey(context)] = match }, token);
                if (match.Status is not (MatchStatus.NotFound or MatchStatus.OfflineMiss))
                    return match with { EntityCandidates = [hit] };
            }
            else if (edition.Issue!.Status is not (MatchStatus.NotFound or MatchStatus.OfflineMiss))
                return edition.Issue;
        }

        var selection = await search.SelectAsync(false, play, requests, token).ConfigureAwait(false);
        if (selection.Candidate is not { } candidate) return selection.Issue!;
        if (recordingId.HasValue && recordingId != candidate.Id)
            return new(MatchStatus.Conflicting, "Search candidate differs from the supplied recording ID.", EntityCandidates: [candidate]);
        var verified = await VerifyRecordingAsync(candidate.Id, play, fromSearch: true, requests, token).ConfigureAwait(false);
        return verified with { EntityCandidates = [candidate] };
    }

    private async Task<MatchResult> VerifyRecordingAsync(Guid id, Scrobble play, bool fromSearch, List<string> requests, CancellationToken token)
    {
        var doc = await session.RecordingAsync(id, token).ConfigureAwait(false);
        if (!requests.Contains(doc.Request.Path)) requests.Add(doc.Request.Path);
        var match = doc.Value is null ? Enrichment.Unresolved(doc.Report) : Enrichment.MatchRecording(play, doc.Value);
        if (doc.Value is { } recording)
        {
            if (fromSearch && match.Status == MatchStatus.Resolved && !HasAlbumEvidence(play, recording))
                match = new(MatchStatus.InsufficientEvidence, "Recording lookup does not confirm the source album context.");
            match = match with { EntityCandidates = [new("recording", id, recording.Title!, recording.ArtistCredit)] };
        }
        var key = JsonSerializer.Serialize(new { Context = Enrichment.ContextKey(play), ReleaseId = Mbid.Optional(play.AlbumMbid), FromSearch = fromSearch });
        session.Checkpoint(doc, new() { [key] = match }, token);
        return match;
    }

    private static bool HasAlbumEvidence(Scrobble play, Recording recording)
    {
        var id = Mbid.Optional(play.AlbumMbid);
        if (id is null && string.IsNullOrWhiteSpace(play.Album)) return true;
        return recording.Releases?.Any(r => (id is null || r.Id == id) &&
            (string.IsNullOrWhiteSpace(play.Album) || TrackMatcher.SameText(r.Title, play.Album))) == true;
    }
}
