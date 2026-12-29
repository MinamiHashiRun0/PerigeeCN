#nullable enable
namespace ICE;

internal sealed class CnScGate
{
    private int last = -1, candidate = -1, rejected;
    private uint action;
    private long readyAt, retryAt;
    private int sampleIndex = -1;
    private uint sampleAction;
    private double sample;
    internal int DelayMs { get; private set; }
    internal static (int Low, int High) DefaultRange(int previous)
    {
        int center = System.Math.Clamp(previous, 0, 10000);
        int spread = System.Math.Min(200, System.Math.Min(center, 10000-center));
        return (center-spread, center+spread);
    }
    internal void Reset() { last = candidate = sampleIndex = -1; rejected = DelayMs = 0; action = 0; retryAt = 0; }
    internal void Invalidate() { candidate = -1; }
    internal bool Ready(int index, uint id, long now, int delay) => Ready(index,id,now,delay,delay);
    internal bool Ready(int index, uint id, long now, int low, int high, System.Func<double>? draw = null)
    {
        if (index <= last || id == 0 || now < retryAt || rejected >= 3) return false;
        if (sampleIndex != index || sampleAction != id)
        {
            sampleIndex = index; sampleAction = id;
            sample = draw == null ? System.Random.Shared.NextDouble() : draw();
        }
        // Reuse the same percentile if the nearby profile changes while waiting.
        low = System.Math.Clamp(low,0,10000);
        high = System.Math.Clamp(high,low,10000);
        DelayMs = low + (int)(sample * (high-low+1));
        if (candidate != index || action != id)
        {
            candidate = index; action = id; readyAt = now;
            return false; // require the same recommendation on a second frame, even at 0 ms
        }
        return now - readyAt >= DelayMs;
    }
    internal bool Record(bool sent, long now)
    {
        if (!sent) { retryAt = now + 1000; return ++rejected < 3; }
        last = candidate; candidate = -1; rejected = 0; return true;
    }
}
