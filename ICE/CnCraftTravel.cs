using System.Numerics;

namespace ICE;

internal static class CnCraftTravel
{
    internal enum Route { Stay, Direct, Plan }
    internal static Route Choose(Vector3 current, Vector3 saved)
    {
        // World coordinates: floors may share the same horizontal coordinates.
        var distance = Vector3.Distance(current, saved);
        return distance <= 3f ? Route.Stay : distance <= 30f ? Route.Direct : Route.Plan;
    }
}
