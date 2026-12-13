namespace LastFmNormalizer.Core;

public sealed record ImportSource(string Source, int AcceptedRows, int InvalidRows);
public sealed record ImportDiagnostic(string Source, int? RowNumber, string Message);
public sealed record ImportResult(
    IReadOnlyList<SourceEvent> Events,
    IReadOnlyList<ImportSource> Sources,
    IReadOnlyList<ImportDiagnostic> Diagnostics);
