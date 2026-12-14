using System.Text.Json;

namespace LastFmNormalizer.Core;

internal sealed class MetadataSearch(LookupSession session)
{
    private sealed record Hit(Guid Id, string Title, ArtistCredit[]? ArtistCredit, int? Score);
    private sealed record Page(int? Count, int? Offset, Hit[]? Releases, Hit[]? Recordings);
    internal sealed record Selection(EntityCandidate? Candidate, MatchResult? Issue);
    private const int MaxPages = 5;

    public async Task<Selection> SelectAsync(bool release, Scrobble play, List<string> requests, CancellationToken token)
    {
        var entity = release ? "release" : "recording";
        int offset = 0;
        int? total = null;
        var seen = new HashSet<Guid>();
        var candidates = new List<EntityCandidate>();
        for (int pageNumber = 0; pageNumber < MaxPages; pageNumber++)
        {
            var request = MetadataRequest.Search(release, play, offset);
            var doc = await session.ReadAsync(request, body => ParsePage(body, release, offset), token).ConfigureAwait(false);
            requests.Add(request.Path);
            session.Checkpoint(doc, [], token);
            if (doc.Value is not { } page)
            {
                if (offset > 0 && doc.Report.Status is LookupStatus.OfflineMiss or LookupStatus.NotFound)
                    return Incomplete("A later search page is unavailable. The candidate list is incomplete.", candidates);
                return new(null, Enrichment.Unresolved(doc.Report) with { EntityCandidates = candidates });
            }

            var hits = (release ? page.Releases : page.Recordings)!;
            bool repeatedId = false;
            foreach (var hit in hits)
            {
                if (!seen.Add(hit.Id)) { repeatedId = true; continue; }
                if (TrackMatcher.SameText(hit.Title, release ? play.Album : play.Track))
                    candidates.Add(new(entity, hit.Id, hit.Title, hit.ArtistCredit, hit.Score));
            }
            if (repeatedId || (total.HasValue && total != page.Count))
                return Incomplete("Search results changed between pages.", candidates);
            total = page.Count;
            offset += hits.Length;
            if (offset == total) return Choose(candidates, play);
        }
        return Incomplete("Search page limit reached before all candidates were examined.", candidates);
    }

    private static Page? ParsePage(string body, bool release, int offset)
    {
        var page = JsonSerializer.Deserialize<Page>(body, MusicBrainzClient.WireFormat);
        var hits = release ? page?.Releases : page?.Recordings;
        if (page?.Count is not { } count || page.Offset != offset || hits is null ||
            hits.Length > MetadataRequest.PageSize || count < (long)offset + hits.Length || (hits.Length == 0 && offset != count))
            return null;
        return hits.All(h => h is not null && h.Id != Guid.Empty && !string.IsNullOrWhiteSpace(h.Title)
            && MusicBrainzClient.ValidCredits(h.ArtistCredit)) ? page : null;
    }

    private static Selection Choose(List<EntityCandidate> exactTitle, Scrobble play)
    {
        var plausible = exactTitle.Where(c => c.ArtistCredit is not { Length: > 0 } credits ||
            TrackMatcher.MatchesCredit(play.Artist, credits)).ToArray();
        if (plausible.Length == 0)
            return new(null, new(MatchStatus.NotFound, "No exact title and artist credit in the complete search.", EntityCandidates: exactTitle));
        var artistId = Mbid.Optional(play.ArtistMbid);
        var eligible = plausible.Where(c => c.ArtistCredit is not { Length: > 0 } credits || artistId is null ||
            credits.Any(a => a.Artist.Id == artistId)).ToArray();
        if (eligible.Length == 0)
            return new(null, new(MatchStatus.Conflicting, "Search artist IDs contradict the source artist ID.", EntityCandidates: plausible));
        if (eligible.Length > 1)
        {
            var creditsDiffer = eligible.Where(c => c.ArtistCredit is { Length: > 0 })
                .Select(c => string.Join(",", c.ArtistCredit!.Select(a => a.Artist.Id))).Distinct().Skip(1).Any();
            return new(null, new(creditsDiffer ? MatchStatus.Conflicting : MatchStatus.Ambiguous,
                creditsDiffer ? "Matching names have incompatible artist identities." : "Multiple plausible MusicBrainz entities.",
                EntityCandidates: eligible));
        }
        return eligible[0].ArtistCredit is { Length: > 0 } ? new(eligible[0], null)
            : Incomplete("Search candidate has no artist credit to verify.", eligible);
    }

    private static Selection Incomplete(string evidence, IReadOnlyList<EntityCandidate> candidates) =>
        new(null, new(MatchStatus.InsufficientEvidence, evidence, EntityCandidates: candidates));
}
