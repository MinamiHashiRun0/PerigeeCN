using Dalamud.Game.ClientState.Conditions;
using ICE.Utilities.Cosmic_Helper;

namespace ICE;

internal static class CnCraftGuard
{
    private static readonly CnGcLease lease = new();
    private static string other = "";
    private static long next;
    internal static bool Changing => other.Length != 0;
    internal static bool InCraft => Svc.Condition[ConditionFlag.Crafting] || Svc.Condition[ConditionFlag.ExecutingCraftingAction]
        || Svc.Condition[ConditionFlag.PreparingToCraft] || AddonHelper.IsAddonActive("Synthesis");
    internal static bool Loaded(string name) => Svc.PluginInterface.InstalledPlugins.Any(p => p.IsLoaded && p.InternalName == name);

    private static bool Fail(string why, bool running)
    {
        Svc.Log.Warning("[PG/制作] " + why);
        IceLogging.ChatError(why,"[PG/制作]");
        if (running) SchedulerMain.DisablePlugin();
        return false;
    }

    internal static bool Poll(bool running, bool disposing = false)
    {
        if (!running && CnScLink.ManagingPress) CnScLink.EndPress(InCraft,disposing);
        if (!running && !Changing) return true;
        long now = Environment.TickCount64;
        if (running && Changing && now < next && lease.State is CnGcLease.Phase.Absent or CnGcLease.Phase.Disabled) return true;
        try
        {
            if (Changing && running && other != (C.ScEnabled ? "Artisan" : "SirenCraft"))
                return Fail("上一制作引擎仍在恢复，请稍后再启动。",true);
            if (!Changing)
            {
                if (running && !C.ScEnabled && !Loaded("SirenCraft")) return true;
                if (C.ScEnabled && !CnScLink.CanStart(out var why)) return Fail(why,true);
                if (!C.ScEnabled && !Loaded("Artisan")) return true; // preserve gather-only use
                other = C.ScEnabled ? "Artisan" : "SirenCraft";
            }
            if (!running && InCraft)
            {
                if (disposing && lease.State is CnGcLease.Phase.Disabled or CnGcLease.Phase.Disabling)
                    IceLogging.ChatError($"制作中卸载 PG，请在结束后手动恢复 {other}。", "[PG/制作]");
                return false;
            }
            bool loaded = Loaded(other);
            var step = lease.Poll(running,loaded,now);
            switch (step)
            {
                case CnGcLease.Step.Ready:
                    if (running && C.ScEnabled && C.ScManageAutoPress)
                    {
                        if (!CnScLink.ManagingPress && InCraft) return Fail("正在制作，暂不切换 SC 按键。",true);
                        if (!CnScLink.BeginPress(out var reason)) return Fail(reason,true);
                    }
                    next = now + 500;
                    if (!running) other = "";
                    return true;
                case CnGcLease.Step.Wait:
                    if (disposing) IceLogging.ChatError($"请稍后核对 {other} 启用状态。", "[PG/制作]");
                    return false;
                case CnGcLease.Step.Disable:
                    if (!C.ScManagePlugins || InCraft || (other == "Artisan" && (P.Artisan.IsBusy() || P.Artisan.IsListRunning() || P.Artisan.GetEnduranceStatus())))
                    {
                        lease.Reset();
                        return Fail($"请先结束制作并停用 {other}，避免两个插件同时执行技能。",true);
                    }
                    if (Svc.Commands.ProcessCommand($"/xldisableplugintemp \"{other}\"")) return false;
                    lease.Reset(); return Fail($"临时停用 {other} 失败。",true);
                case CnGcLease.Step.Restore:
                    if (Svc.Commands.ProcessCommand($"/xlenableplugintemp \"{other}\"")) return false;
                    lease.Reset(); return Fail($"请手动恢复 {other}。",false);
                case CnGcLease.Step.Conflict: return Fail($"检测到 {other} 被重新启用，已停止 PG。",true);
                default: return Fail($"{other} 状态切换超时，请检查卫月。",running);
            }
        }
        catch (Exception e)
        {
            lease.Reset(); other = "";
            return Fail($"制作插件检查失败：{e.GetType().Name}，请核对启用状态。",running);
        }
    }
}
