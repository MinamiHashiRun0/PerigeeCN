using System;

namespace ICE;

internal sealed class CnScMaterials
{
    internal enum Step { Wait, FillHQ, FillNQ, Start }
    private int attempts, completeFrames;
    private long next;
    internal void Reset() { attempts = completeFrames = 0; next = 0; }
    internal Step Check(ReadOnlySpan<(int Required, int Nq, int Hq)> slots, bool hq, bool nq, bool synth, long now)
    {
        if (now < next) return Step.Wait;
        bool any = false, missing = false;
        foreach (var (required, normal, high) in slots)
        {
            if (required == 0) continue;
            any = true;
            if (normal + high != required) missing = true;
        }
        if (any && !missing && synth)
            return ++completeFrames >= 2 ? Step.Start : Step.Wait;
        completeFrames = 0;
        if (!any || !missing || attempts >= 6 || (!hq && !nq)) return Step.Wait;
        bool preferHq = hq && (!nq || attempts % 2 == 0);
        attempts++;
        next = now + 400;
        return preferHq ? Step.FillHQ : Step.FillNQ;
    }
}
