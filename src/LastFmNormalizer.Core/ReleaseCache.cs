using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace LastFmNormalizer.Core;

internal sealed record CacheEntry(string Revision, DateTimeOffset RetrievedAt, bool Found, string? Body);

internal sealed class ReleaseCache : IDisposable
{
    private readonly SqliteConnection? connection;

    public ReleaseCache(string path, bool writable)
    {
        if (!writable)
        {
            if (Directory.Exists(path)) throw new IOException("Expected a SQLite file, received a directory.");
            var file = new FileInfo(path);
            if (!file.Exists || file.Length == 0) return;
        }
        var fullPath = Path.GetFullPath(path);
        if (writable) Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        connection = new(new SqliteConnectionStringBuilder
        {
            DataSource = fullPath, Mode = writable ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadOnly,
            Pooling = false, ForeignKeys = true
        }.ToString());
        try
        {
            connection.Open();
            if (!writable) return;
            using var schema = connection.CreateCommand();
            schema.CommandText = """
                CREATE TABLE IF NOT EXISTS lookup_cache (
                    request TEXT PRIMARY KEY, revision TEXT UNIQUE NOT NULL, retrieved_ms INTEGER NOT NULL, body TEXT
                );
                CREATE TABLE IF NOT EXISTS track_match (
                    revision TEXT NOT NULL REFERENCES lookup_cache(revision) ON DELETE CASCADE,
                    context TEXT NOT NULL, result TEXT NOT NULL, PRIMARY KEY (revision, context)
                );
                """;
            schema.ExecuteNonQuery();
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    // A null body is a 404. The key versions both the wire projection and the matching rules.
    public CacheEntry? Find(MetadataRequest request, DateTimeOffset now, bool includeBody)
    {
        if (connection is null) return null;
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT revision, retrieved_ms, body IS NOT NULL, CASE WHEN $includeBody THEN body END
            FROM lookup_cache WHERE request = $key AND ((body IS NOT NULL AND $permanent) OR retrieved_ms > $cutoff)
            """;
        command.Parameters.AddWithValue("$key", request.CacheKey);
        command.Parameters.AddWithValue("$permanent", request.Id.HasValue);
        command.Parameters.AddWithValue("$includeBody", includeBody);
        command.Parameters.AddWithValue("$cutoff", now.ToUnixTimeMilliseconds() - (long)TimeSpan.FromDays(1).TotalMilliseconds);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new(reader.GetString(0), DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(1)),
            reader.GetBoolean(2), reader.IsDBNull(3) ? null : reader.GetString(3)) : null;
    }

    public Dictionary<string, MatchResult> ReadMatches(string revision, CancellationToken token)
    {
        var matches = new Dictionary<string, MatchResult>();
        using var command = connection!.CreateCommand();
        command.CommandText = "SELECT context, result FROM track_match WHERE revision = $revision";
        command.Parameters.AddWithValue("$revision", revision);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            matches.Add(reader.GetString(0), JsonSerializer.Deserialize<MatchResult>(reader.GetString(1))
                ?? throw new InvalidDataException("Invalid cached track evidence."));
        }
        return matches;
    }

    public void Save(MetadataRequest request, CacheEntry entry, bool replace, Dictionary<string, MatchResult> newMatches, CancellationToken token)
    {
        using var transaction = connection!.BeginTransaction();
        if (replace)
        {
            using var lookup = connection.CreateCommand();
            lookup.Transaction = transaction;
            lookup.CommandText = """
                INSERT OR REPLACE INTO lookup_cache (request, revision, retrieved_ms, body)
                VALUES ($key, $revision, $retrieved, $body)
                """;
            lookup.Parameters.AddWithValue("$key", request.CacheKey);
            lookup.Parameters.AddWithValue("$revision", entry.Revision);
            lookup.Parameters.AddWithValue("$retrieved", entry.RetrievedAt.ToUnixTimeMilliseconds());
            lookup.Parameters.AddWithValue("$body", (object?)entry.Body ?? DBNull.Value);
            lookup.ExecuteNonQuery();
        }
        using var match = connection.CreateCommand();
        match.Transaction = transaction;
        // A concurrent refresh may have replaced the revision since it was read.
        match.CommandText = """
            INSERT OR IGNORE INTO track_match (revision, context, result)
            SELECT revision, $context, $result FROM lookup_cache WHERE revision = $revision
            """;
        match.Parameters.AddWithValue("$revision", entry.Revision);
        var context = match.Parameters.Add("$context", SqliteType.Text);
        var result = match.Parameters.Add("$result", SqliteType.Text);
        foreach (var pair in newMatches)
        {
            token.ThrowIfCancellationRequested();
            context.Value = pair.Key;
            result.Value = JsonSerializer.Serialize(pair.Value);
            match.ExecuteNonQuery();
        }
        token.ThrowIfCancellationRequested();
        transaction.Commit();
    }

    public void Dispose() => connection?.Dispose();
}
