namespace ICE;

internal static class CnScRepeat
{
    internal static bool Eligible(uint previous, uint planned, bool inventoryAdvanced, bool reachedGoal,
        bool expired, bool bookOpen, bool consumablesReady) => previous != 0 && previous == planned &&
        inventoryAdvanced && !reachedGoal && !expired && bookOpen && consumablesReady;
}
