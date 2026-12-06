namespace IncidentAgent.Harness;

/// <summary>Sliding-window limiter for tool calls per minute.</summary>
public sealed class RateLimiter(int maxPerMinute, Func<DateTimeOffset>? clock = null)
{
    private readonly Queue<DateTimeOffset> _calls = new();
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);

    public bool TryAcquire()
    {
        var now = _now();
        while (_calls.Count > 0 && now - _calls.Peek() >= TimeSpan.FromMinutes(1)) _calls.Dequeue();
        if (_calls.Count >= maxPerMinute) return false;
        _calls.Enqueue(now);
        return true;
    }
}
