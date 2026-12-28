namespace Summerdawn.Evelyn.Tests.Agents;

/// <summary>
/// Shortens retry delays while preserving the provider's timeout timers.
/// </summary>
internal sealed class FastRetryTimeProvider : TimeProvider
{
    private int retryTimerCount;

    public int RetryTimerCount => retryTimerCount;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        // Timeout timers start disabled and are armed through Change; keep those unchanged.
        if (dueTime != Timeout.InfiniteTimeSpan)
        {
            Interlocked.Increment(ref retryTimerCount);
            dueTime = TimeSpan.FromMilliseconds(1);
        }

        return new Timer(callback, state, dueTime, period);
    }
}
