using System.Linq;
using ICE.Utilities.Cosmic_Helper;

namespace ICE;

internal static class CnGcGuard
{
    private static readonly CnGcLease lease = new();
    private static long next;
    internal static string Status => lease.State switch
    {
        CnGcLease.Phase.Absent => "GC 原本未启用，停止后保持原状",
        CnGcLease.Phase.Disabling => "等待 GC 临时停用",
        CnGcLease.Phase.Disabled => "GC 已由 PG 临时停用",
        CnGcLease.Phase.Restoring => "正在恢复 GC",
        _ => "待机"
    };

    private static void Warn(string text)
    {
        Svc.Log.Warning("[PG/GC] " + text);
        IceLogging.ChatError(text, "[PG/GC]");
    }

    internal static bool Tick(bool running, bool disposing = false)
    {
        if (!running && lease.State == CnGcLease.Phase.Idle) return true;
        long now = System.Environment.TickCount64;
        if (running && now < next && lease.State is CnGcLease.Phase.Disabled or CnGcLease.Phase.Absent) return true;
        next = now + 500;
        try
        {
            bool loaded = Svc.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "GatherChill" && p.IsLoaded);
            var step = lease.Poll(running, loaded, now);
            switch (step)
            {
                case CnGcLease.Step.Ready: return true;
                case CnGcLease.Step.Wait:
                    if (disposing && lease.State == CnGcLease.Phase.Disabling)
                        Warn("GC 正在卸载，请稍后检查是否需要手动重新启用。");
                    return false;
                case CnGcLease.Step.Disable:
                    var busy = Svc.PluginInterface.GetIpcSubscriber<bool>("GatherChill.IsBusy");
                    if (busy.HasFunction && busy.InvokeFunc())
                    {
                        lease.Reset();
                        Warn("GatherChill 正在执行任务，请先停止其任务，再启动 PG。");
                        break;
                    }
                    if (Svc.Commands.ProcessCommand("/xldisableplugintemp \"GatherChill\""))
                    {
                        Svc.Log.Info("[PG/GC] 已请求临时停用 GatherChill");
                        return false;
                    }
                    lease.Reset(); Warn("卫月未接受临时停用 GC 的命令，已停止 PG。"); break;
                case CnGcLease.Step.Restore:
                    if (Svc.Commands.ProcessCommand("/xlenableplugintemp \"GatherChill\""))
                    {
                        Svc.Log.Info("[PG/GC] 已请求恢复 GatherChill");
                        return false;
                    }
                    lease.Reset(); Warn("恢复 GC 的命令未被接受，请手动检查。"); break;
                case CnGcLease.Step.Conflict: Warn("运行期间 GC 被重新启用，已停止 PG，避免争抢采集。"); break;
                default: Warn("GC 状态切换超时，请在卫月检查插件状态。"); break;
            }
        }
        catch (Exception ex)
        {
            lease.Reset(); Warn($"切换 GC 时出现 {ex.GetType().Name}，请检查插件状态。");
        }
        if (running) SchedulerMain.DisablePlugin();
        return false;
    }
}
