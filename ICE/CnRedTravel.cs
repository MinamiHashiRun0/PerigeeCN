using System;
using System.Linq;

namespace ICE;

// One instance per queued trip. Never interact again once a request has been issued.
internal sealed class CnRedTravel
{
    internal enum Action { Wait, Interact, Talk, Select, Confirm, Arrived, Stop }
    private enum Phase { Approach, Dialogue, MenuSent, Transit }
    private Phase phase;
    internal bool Started => phase!=Phase.Approach;
    internal bool InGrace(long now) => sentAt>=0 && now-sentAt<3000;
    private long started=-1, next, stable=-1, sentAt=-1;
    private readonly int initialDelay;
    internal string Destination { get; set; } = "";
    internal CnRedTravel(int initialDelay=400) => this.initialDelay=initialDelay;
    internal static string Normalize(string s) => new(s.Where(c=>!char.IsWhiteSpace(c)).ToArray());
    internal static bool IsMenu(string s) => Normalize(s).StartsWith("前往") && Normalize(s).EndsWith("任务地点");
    internal static bool IsConfirm(string s, string destination="")
    {
        var text=Normalize(s).TrimEnd('？','?');
        if (!text.StartsWith("要前往") || !text.EndsWith("紧急探索任务地点吗")) return false;
        return destination.Length==0 || text=="要"+Normalize(destination).Replace("任务地点","紧急探索任务地点")+"吗";
    }
    internal Action Tick(long now, bool nearNpc, bool nearSite, bool ready, bool busy, bool talk, bool menu, bool yes)
    {
        if (started<0) { started=now; next=now+initialDelay; }
        if (InGrace(now)) return Action.Wait;
        if (now-started>45000 || (sentAt>=0 && now-sentAt>30000)) return Action.Stop;
        bool inFlight = phase==Phase.Transit || !nearNpc || !ready;
        if (inFlight)
        {
            if (phase!=Phase.Approach) phase=Phase.Transit;
            if (!nearNpc && nearSite && ready && !busy && !talk && !menu && !yes)
            {
                if (stable<0) stable=now;
                if (now-stable>=800) return Action.Arrived;
            }
            else stable=-1;
            return Action.Wait;
        }
        stable=-1;
        if (now<next) return Action.Wait;
        if (phase==Phase.Approach)
        {
            if (busy || talk || menu || yes) return Action.Wait;
            phase=Phase.Dialogue;next=now+350;return Action.Interact;
        }
        if (yes)
        {
            phase=Phase.Transit;sentAt=now;return Action.Confirm;
        }
        if (phase==Phase.MenuSent) return Action.Wait;
        if (menu) {phase=Phase.MenuSent;next=now+350;return Action.Select;}
        if (talk) {next=now+300;return Action.Talk;}
        return Action.Wait;
    }
}
