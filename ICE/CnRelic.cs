using System.Collections.Generic;
using System.Linq;
namespace ICE;

internal static class CnRelic
{
    internal static int Next(int stage, int last) => stage < last ? stage + 1 : stage;
    internal enum Decision { Loading, Gather, Report, Finished }
    internal static Decision Evaluate(int stage, int last, IEnumerable<(int Current, int Needed)> rows)
    {
        if (stage >= last) return Decision.Finished;
        bool required = false;
        foreach (var (current, needed) in rows)
        {
            if (needed <= 0) continue;
            required = true;
            if (current < needed) return Decision.Gather;
        }
        return required ? Decision.Report : Decision.Loading;
    }
    internal static uint Supply(uint here, IEnumerable<(uint Zone, int Tier)> moons, System.Func<uint,bool> supplies)
        => supplies(here) ? here : moons.OrderBy(m => m.Tier).Select(m => m.Zone).FirstOrDefault(supplies);
}
