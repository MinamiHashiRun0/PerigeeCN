using ECommons.GameHelpers;
using ICE.Utilities.Cosmic_Helper;
using System.Linq;

namespace ICE.Scheduler.Tasks;

internal static partial class Task_CheckMissions
{
    private static long waitingResearch;
    private static uint pendingMoon;
    internal static void ResetResearchGuard() { waitingResearch = 0; pendingMoon = 0; }

    internal static bool StopResearch(string reason)
    {
        Svc.Log.Info("[PG研究] " + reason);
        IceLogging.ChatError(reason, "[PG研究]");
        SchedulerMain.DisablePlugin();
        return true;
    }

    private static bool GuardResearch()
    {
        uint job = Mission_Settings.SelectedJob;
        if (job is < 8 or > 18 || CosmicHelper.CurrentLunarMission != 0) return false;
        var here = Player.Territory.RowId;
        if (pendingMoon != 0 && pendingMoon != here)
            return StopResearch($"未能到达{CosmicMoonRegistry.GetDisplayName(pendingMoon)}，已停止，请检查星球解锁和寻路。");
        pendingMoon = 0;
        var info = CosmicHelper.Cosmic_ClassInfo()[job];
        var action = Task_CheckState.Research(info);
        if (action == CnRelic.Decision.Loading)
        {
            if (waitingResearch == 0) waitingResearch = System.Environment.TickCount64;
            if (System.Environment.TickCount64 - waitingResearch > 10000) return StopResearch("未读到有效的阶段需求，请打开研究任务确认进度。");
            return true;
        }
        waitingResearch = 0;
        if (action == CnRelic.Decision.Finished) return StopResearch($"{CosmicHelper.GetJobName(job)}已完成最终阶段，停止强化。");
        if (action == CnRelic.Decision.Report)
        {
            if (!C.TurninRelic) return StopResearch("研究数据已达标，自动提交未开启。请向研明威提交。");
            if (C.DisableHub_Critical && CosmicHandler.EventInfo().Value.wksEvent == CosmicHandler.WKSEvents.RedAlert_Progressing)
                return StopResearch("研究数据已达标，但紧急探索期间禁止基地活动。已停止，避免重复接取任务。");
            SchedulerMain.State = IceState.Start;
            return true;
        }
        var missing = info.CurrentExp.Where(e => e.Value.Current < e.Value.Needed).Select(e => e.Key).ToHashSet();
        bool Supplies(uint zone) => CosmicHelper.SheetMissionDict.Values.Any(m => m.TerritoryId == zone && m.Jobs.Contains(job)
            && m.RelicXpInfo.Any(e => e.Value > 0 && missing.Contains(e.Key)));
        var target = CnRelic.Supply(here, CosmicMoonRegistry.All.Select(m => (m.TerritoryId, m.MaxRelicStage)), Supplies);
        if (target == here) return false;
        string types = string.Join("、", missing.OrderBy(k => k).Select(k => $"{k} 型"));
        if (target == 0) return StopResearch($"任务库找不到能提供 {types} 的任务，请核对研究数据和星球解锁。");
        string moon = CosmicMoonRegistry.GetDisplayName(target);
        if (!C.MoonTravel_AtStart) return StopResearch($"当前星球不产出所缺的 {types}，请前往{moon}。");
        if (!MoonTravel.TryHop(target, out var why)) return StopResearch($"需前往{moon}获取 {types}，移动失败：{why}");
        pendingMoon = target;
        MoonTravel.SkipAtStart();
        SchedulerMain.State = IceState.Start;
        IceLogging.ChatInfo($"当前星球不产出所缺的 {types}，前往{moon}。", "[PG研究]");
        return true;
    }
}
