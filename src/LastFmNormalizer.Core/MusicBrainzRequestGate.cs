namespace LastFmNormalizer.Core;

internal sealed class MusicBrainzRequestGate(TimeProvider clock)
{
    internal static MusicBrainzRequestGate Shared { get; } = new(TimeProvider.System);
    internal TimeProvider Clock => clock;
    private readonly SemaphoreSlim slot = new(1, 1);
    private long since;
    private TimeSpan delay;

    public async Task<T> RunAsync<T>(Func<Task<(T Value, TimeSpan Backoff)>> send, CancellationToken token)
    {
        await slot.WaitAsync(token).ConfigureAwait(false);
        try
        {
            while (delay > TimeSpan.Zero)
            {
                var remaining = delay - clock.GetElapsedTime(since);
                if (remaining <= TimeSpan.Zero) break;
                // Keep even a long server-specified cooldown cancellable and within timer limits.
                var wait = remaining > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : remaining;
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(wait.TotalMilliseconds)), clock, token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            since = clock.GetTimestamp();
            delay = TimeSpan.FromMilliseconds(1200);
            var (value, backoff) = await send().ConfigureAwait(false);
            if (backoff > TimeSpan.Zero)
            {
                delay = backoff > delay ? backoff : delay;
                since = clock.GetTimestamp();
            }
            return value;
        }
        finally
        {
            slot.Release();
        }
    }
}
