namespace LastFmNormalizer.Core;

public enum MatchStatus
{
    Resolved, Ambiguous, Conflicting, NotFound, InvalidId, MissingReleaseId, InsufficientEvidence,
    OfflineMiss, TransientFailure, RequestFailed, InvalidResponse, Deferred
}

public sealed record TrackReference(Guid TrackId, Guid RecordingId, int? MediumPosition, int? TrackPosition);
public sealed record VerifiedTrack(Guid ReleaseId, Guid? ReleaseGroupId, TrackReference Track,
    string? ReleaseDate, string? FirstReleaseDate, long? DurationMs, string DurationSource);
public sealed record MatchResult(MatchStatus Status, string Evidence,
    IReadOnlyList<TrackReference>? Candidates = null, VerifiedTrack? Verified = null);
