namespace LastFmNormalizer.Core;

public enum MatchStatus
{
    Resolved, Ambiguous, Conflicting, NotFound, InvalidId, MissingReleaseId, InsufficientEvidence,
    OfflineMiss, TransientFailure, RequestFailed, InvalidResponse, Deferred, Manual
}

public sealed record TrackReference(Guid TrackId, Guid RecordingId, int? MediumPosition, int? TrackPosition);
public sealed record VerifiedTrack(Guid ReleaseId, Guid? ReleaseGroupId, TrackReference Track,
    string? ReleaseDate, string? FirstReleaseDate, long? DurationMs, string DurationSource);
public sealed record MatchResult(MatchStatus Status, string Evidence,
    IReadOnlyList<TrackReference>? Candidates = null, VerifiedTrack? Verified = null,
    VerifiedRecording? Recording = null, IReadOnlyList<EntityCandidate>? EntityCandidates = null, ManualMapping? Manual = null)
{
    internal Guid? AssignedRecordingId => Verified?.Track.RecordingId ?? Recording?.RecordingId ?? Manual?.RecordingId;
}
public sealed record EntityCandidate(string Entity, Guid Id, string Title, ArtistCredit[]? ArtistCredit, int? Score = null);
public sealed record VerifiedRecording(Guid RecordingId, long? DurationMs)
{
    public string DurationSource => DurationMs.HasValue ? "recording" : "unknown";
}
