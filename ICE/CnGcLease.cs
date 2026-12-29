namespace ICE;

// The plugin manager processes temporary commands asynchronously. Only release a confirmed lease.
internal sealed class CnGcLease
{
    internal enum Phase { Idle, Absent, Disabling, Disabled, Restoring }
    internal enum Step { Ready, Wait, Disable, Restore, Conflict, Timeout }
    internal Phase State { get; private set; }
    private long deadline;
    internal void Reset() => State = Phase.Idle;
    internal Step Poll(bool running, bool loaded, long now)
    {
        if (State == Phase.Restoring)
        {
            if (loaded) Reset();
            else if (now >= deadline) { Reset(); return Step.Timeout; }
            else return Step.Wait;
        }
        if (State == Phase.Disabling)
        {
            if (!loaded) State = Phase.Disabled;
            else if (now >= deadline) { Reset(); return Step.Timeout; }
            else return Step.Wait;
        }
        if (State == Phase.Disabled && loaded)
        {
            Reset();
            return running ? Step.Conflict : Step.Ready;
        }
        if (!running)
        {
            if (State == Phase.Disabled)
            {
                State = Phase.Restoring;
                deadline = now + 15000;
                return Step.Restore;
            }
            Reset();
            return Step.Ready;
        }
        if (State == Phase.Absent && loaded) { Reset(); return Step.Conflict; }
        if (State == Phase.Idle)
        {
            if (!loaded) State = Phase.Absent;
            else
            {
                State = Phase.Disabling;
                deadline = now + 15000;
                return Step.Disable;
            }
        }
        return Step.Ready;
    }
}
