namespace ICE;

// Only react to transitions: a manual close lasts until the next visit.
internal sealed class CnOverlay
{
    internal static bool Wide(bool enabled, bool autoSize, bool wasWide, float width, int threshold, bool hasProgress)
    {
        if (!enabled || autoSize || !hasProgress) return false;
        return width >= System.Math.Clamp(threshold, 400, 1400) - (wasWide ? 24 : 0);
    }

    internal static float ProgressWidth(float available) => System.Math.Clamp(available * 0.28f, 128f, 176f);

    private uint territory;
    private bool enabled;
    public bool? Update(bool loggedIn, bool available, uint zone, bool cosmic, bool auto)
    {
        if (!loggedIn)
        {
            bool close = territory != 0;
            territory = 0;
            enabled = false;
            return close ? false : null;
        }
        if (!available || zone == 0) return null;
        bool entered = territory != zone;
        bool open = cosmic && auto && (entered || !enabled);
        bool leave = !cosmic && territory != 0 && entered;
        territory = zone;
        enabled = auto;
        return open ? true : leave ? false : null;
    }
}
