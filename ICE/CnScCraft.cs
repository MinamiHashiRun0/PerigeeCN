using Dalamud.Game.ClientState.Conditions;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using ICE.Utilities.Cosmic_Helper;
using Rank = FFXIVClientStructs.FFXIV.Client.Game.WKS.WKSMissionModule.MissionRank;

namespace ICE;

internal static class CnScCraft
{
    private enum Phase { Idle, Prepare, Open, Starting, Working, Settle, Exit }
    private static bool repeat;
    private static Phase phase;
    private static readonly CnScGate gate = new();
    private static uint mission, recipe, product, score;
    private static int initial, step, sequence, retries;
    private static long since, next, lastProgress, settleAt;
    internal static string Status { get; private set; } = "待机";
    internal static bool Active => phase != Phase.Idle;
    internal static (int Low,int High) DelayRange => C.ScNearby && CnNearby.Near
        ? (C.ScPgNearMinMs, C.ScPgNearMaxMs) : (C.ScPgMinMs, C.ScPgMaxMs);

    internal static void Reset()
    {
        CnScLink.Restore(); CnScNotebook.Reset(); CnScConsumables.Reset(); gate.Reset();
        phase=Phase.Idle; mission=recipe=product=0; retries=step=0; sequence=-1; next=settleAt=0;
        repeat=false;
        Status="待机";
    }
    private static void Transition(Phase state,string message)
    {
        phase=state; since=lastProgress=Environment.TickCount64; next=0; Status=message;
        Svc.Log.Info($"[PG/SC] 任务={mission} 配方={recipe} {message}");
    }
    private static bool Fail(string why)
    {
        string msg=$"任务 #{mission} 配方 #{recipe}：{why}";
        Svc.Log.Warning("[PG/SC] "+msg); IceLogging.ChatError(msg,"[PG/SC]");
        SchedulerMain.DisablePlugin(); return true;
    }
    internal static void Enqueue(bool dual)
    {
        var id=CosmicHelper.CurrentLunarMission;
        P.TaskManager.Enqueue(()=>Run(id,dual),"PG / SirenCraft：单件制作");
    }
    private static bool Run(uint id,bool dual)
    {
        try { return RunInner(id,dual); }
        catch(Exception e) { Svc.Log.Warning($"[PG/SC] {e}"); return Fail("制作状态异常："+e.GetType().Name); }
    }
    private static bool RunInner(uint id,bool dual)
    {
        if (SchedulerMain.State==IceState.Idle || !C.ScEnabled) { Reset(); return true; }
        if (!Player.Available || !PlayerHelper.IsInCosmicZone() || id==0 || id!=CosmicHelper.CurrentLunarMission)
        {
            Reset(); P.TaskManager.Tasks.Clear(); SchedulerMain.State=IceState.Start; return true;
        }
        long now=Environment.TickCount64;
        if (now<next) return false;
        next=now+50;
        if (phase==Phase.Idle)
        {
            mission=id;
            if (AddonHelper.IsAddonActive("Synthesis") || AddonHelper.IsAddonActive("SynthesisSimple")) return Fail("请先完成进行中的制作再启动 PG。");
            recipe=CnScPlan.Choose(id,dual,out string why);
            if (recipe==0)
            {
                if (dual && why.StartsWith("缺采集材料")) { Reset(); Task_DualClass.ScGather(); return true; }
                if (why.StartsWith("材料不足") && Task_CheckScore.CurrentRank() is Rank.Bronze or Rank.Silver or Rank.Gold)
                {
                    Reset(); P.TaskManager.Tasks.Clear(); SchedulerMain.State=IceState.TurninMission; return true;
                }
                return Fail(why);
            }
            if (!CnScLink.Ready(recipe,out string problem)) return Fail(problem);
            var sheet=CosmicHelper.SheetMissionDict[id];
            product=(sheet.Crafts_Main.TryGetValue((ushort)recipe,out var main)?main:sheet.Crafts_Pre[(ushort)recipe]).ItemId;
            Transition(Phase.Prepare,why);
        }
        if (mission!=id) return Fail("任务发生变化");
        bool synth=AddonHelper.IsAddonActive("Synthesis");
        if (phase is Phase.Prepare or Phase.Open)
        {
            if (synth || AddonHelper.IsAddonActive("SynthesisSimple")) return Fail("有其他制作正在运行");
            if (CosmicHandler.IsMissionTimedOut()) return Fail("任务已超时，未继续开工");
            if (CnCraftGuard.Loaded("Artisan")) return Fail("Artisan 仍在运行，已停止开工");
        }
        if (phase==Phase.Prepare)
        {
            if (now-since>20000) return Fail("准备超时："+Status);
            if (Player.Mounted) { if (EzThrottler.Throttle("SC.dismount",1000)) Utils.Dismount(); return false; }
            if (!CnScNotebook.ExitStance()) { Status="等待退出制作姿态"; return false; }
            if (!CnScConsumables.Prepare(id,recipe,out var status)) { Status=status; return false; }
            if (!CnScLink.Ready(recipe,out var reason)) return Fail(reason);
            if (C.ScNative && C.ScOverrideNativeDelay && !CnScLink.SetDelay(C.ScDelayMs,out reason)) return Fail(reason);
            if (!PlayerHelper.GetItemCount(product,out initial)) return Fail("无法确认成品库存");
            score=CosmicHandler.GetScore();
            Transition(Phase.Open,"准备单件开工");
        }
        if (phase==Phase.Open)
        {
            if (repeat && (!AddonHelper.IsAddonActive("WKSRecipeNotebook") || now-since>4000 ||
                !NeedsAnother(id,dual) || !CnScConsumables.Prepare(id,recipe,out _,checkOnly:true)))
            {
                Transition(Phase.Exit,"续做条件变化，返回常规检查"); return false;
            }
            int wait = repeat ? 0 : C.DelayCraft ? Math.Max(0, C.DelayCraftIncrease) : 100;
            if (now-since>10000L + wait) return Fail("打开配方超时："+Status);
            if (now-since < wait) return false;
            if (!CnScLink.Ready(recipe,out var error)) return Fail(error);
            if (!CnScNotebook.TryStart(recipe,out var status)) { Status=status; return false; }
            repeat=false;
            Transition(Phase.Starting,"等待开工"); return false;
        }
        if (phase==Phase.Starting)
        {
            if (!synth)
            {
                if (now-since<10000) return false;
                if (retries++>=2 || CnCraftGuard.InCraft || !PlayerHelper.GetItemCount(product,out var count) || count!=initial || CosmicHandler.GetScore()!=score)
                    return Fail("未确认开工，已停止，避免重复消耗材料");
                CnScNotebook.Reset(); Transition(Phase.Prepare,"重新核对开工条件"); return false;
            }
            Transition(Phase.Working,"制作中");
        }
        if (phase==Phase.Working)
        {
            if (synth)
            {
                if (now-lastProgress>30000) return Fail("30 秒无制作进展："+Status);
                return Work(now);
            }
            if (Svc.Condition[ConditionFlag.ExecutingCraftingAction])
                return now-lastProgress>30000 && Fail("等待技能动画结束超时");
            Transition(Phase.Settle,"等待评分和库存同步");
        }
        if (phase==Phase.Settle)
        {
            if (synth) { phase=Phase.Working; return false; }
            if (now-since>12000) return Fail("结算未确认，请检查成品、评分或制作失败提示");
            if (now-since<200 || Svc.Condition[ConditionFlag.ExecutingCraftingAction]) return false;
            bool gained=PlayerHelper.GetItemCount(product,out var held) && held>initial;
            if (!gained && CosmicHandler.GetScore()<=score)
            {
                if (now-since<1000) return false;
                settleAt=0;
                Svc.Log.Warning($"[PG/SC] 任务={id} 配方={recipe} 未检测到成品或评分增加，按制作失败或取消收尾");
                Transition(Phase.Exit,"制作未产出成品，结束本批并复核任务评分");
                return false;
            }
            if (settleAt==0) settleAt=now+200;
            if (now<settleAt) return false;
            if (gained && NeedsAnother(id,dual) && now-since<2200 && !AddonHelper.IsAddonActive("WKSRecipeNotebook")) return false;
            Svc.Log.Info($"[PG/SC] 任务={id} 配方={recipe} 产物={product} 库存={initial}→{held} 评分={score}→{CosmicHandler.GetScore()}");
            if (gained && NeedsAnother(id,dual) && AddonHelper.IsAddonActive("WKSRecipeNotebook"))
            {
                uint planned=CnScPlan.Choose(id,dual,out _);
                if (CnScRepeat.Eligible(recipe,planned,gained,!NeedsAnother(id,dual),CosmicHandler.IsMissionTimedOut(),
                    AddonHelper.IsAddonActive("WKSRecipeNotebook"),CnScConsumables.Prepare(id,recipe,out _,checkOnly:true)))
                {
                    CnScNotebook.Reset(); CnScLink.ResetSync(); gate.Reset(); step=retries=0; sequence=-1; settleAt=0;
                    initial=held; score=CosmicHandler.GetScore(); repeat=true;
                    Transition(Phase.Open,"同配方续做，保留制作笔记"); return false;
                }
            }
            Transition(Phase.Exit,"结束本批，复核任务评分");
        }
        if (phase==Phase.Exit)
        {
            if (now-since>12000) return Fail("退出制作姿态超时");
            if (!CnScNotebook.ExitStance()) return false;
            Reset(); SchedulerMain.State=dual?IceState.DualClass:IceState.Craft;
            return true;
        }
        return false;
    }

    private static bool NeedsAnother(uint id, bool dual)
    {
        if (id!=CosmicHelper.CurrentLunarMission || CosmicHandler.IsMissionTimedOut() ||
            !CosmicHelper.SheetMissionDict.TryGetValue(id,out var sheet) || !C.MissionConfig.TryGetValue(id,out var config)) return false;
        var rank=Task_CheckScore.CurrentRank();
        if (rank==Rank.Failed) return false;
        if (sheet.IsCritical) return CosmicHandler.GetScore()<sheet.BronzeScore;
        if (rank==Rank.None) return true;
        if (Mission_Settings.Mode==ModeSelect.LevelMode && !dual) return false;
        if (Mission_Settings.Mode==ModeSelect.DailiesMode) return rank<Task_Dailies.TargetRank(id);
        if (sheet.IsMaster) return false; // variable goals use the normal score checker
        return config.TurninGoal switch
        {
            TurninState.Gold => rank<Rank.Gold,
            TurninState.Silver => rank<Rank.Silver,
            _ => false
        };
    }

    private static unsafe bool Work(long now)
    {
        var addon=(AtkUnitBase*)Svc.GameGui.GetAddonByName("Synthesis").Address;
        var note=RecipeNote.Instance();
        if (addon==null || !addon->IsVisible || addon->AtkValues==null || addon->AtkValuesCount<26 || note==null || note->ActiveCraftRecipeId==0) return false;
        if (note->ActiveCraftRecipeId!=recipe) return Fail("实际配方与计划不符");
        var values=addon->AtkValues;
        int current=Math.Max(1,values[15].Int);
        if (step>current) return Fail("检测到制作步数倒退，请重新确认当前配方");
        if (step!=current) { step=current; lastProgress=now; gate.Invalidate(); }
        if (values[6].Int<=0 || values[5].Int>=values[6].Int || values[7].Int<=0 || !Svc.Condition[ConditionFlag.Crafting]
            || Svc.Condition[ConditionFlag.ExecutingCraftingAction] || Player.IsAnimationLocked || !PlayerHelper.IsScreenReady())
        { gate.Invalidate(); return false; }
        if (C.ScNative)
        {
            if (EzThrottler.Throttle("PG.SC.NativeReady",1000) && !CnScLink.Ready(0,out var reason)) return Fail(reason);
            Status=$"SC 原生执行 · 第 {step} 步"; return false;
        }
        if (Svc.Objects.LocalPlayer is not { } player) return false;
        var snapshot = new CnScLink.Snapshot(values[5].Int,values[9].Int,values[7].Int,(int)player.CurrentCp,values[12].Int);
        int previousMissed = CnScLink.Missed;
        bool valid = CnScLink.Next(recipe,step,out var action,out int index,out string error,snapshot,now);
        if (previousMissed != CnScLink.Missed)
            Svc.Log.Info($"[PG/SC] 配方={recipe} 步={step} 漏认累计={CnScLink.Missed}，核对实时状态 {snapshot}");
        if (!valid)
        {
            gate.Invalidate(); Status=CnScLink.Syncing ? $"第 {step} 步 · SC 漏认，等待状态同步" : $"第 {step} 步 · 等待建议";
            return error.Length>0 && Fail(error);
        }
        if (CnScLink.Missed>0 && index!=sequence)
            Svc.Log.Info($"[PG/SC] 配方={recipe} 步={step} 序号={index} 状态同步通过，建议={action}");
        if (index!=sequence) { sequence=index; lastProgress=now; }
        var manager=ActionManager.Instance();
        var type=action>=100000 ? ActionType.CraftAction : ActionType.Action;
        if (manager==null || manager->GetActionStatus(type,action)!=0) { gate.Invalidate(); return false; }
        var (low,high) = DelayRange;
        bool ready = gate.Ready(index,action,now,low,high);
        Status=$"PG 执行 · 第 {step} 步 · 本步延迟 {gate.DelayMs} ms";
        if (!ready) return false;
        if (CnCraftGuard.Loaded("Artisan")) return Fail("检测到 Artisan，暂停执行");
        bool sent=manager->UseAction(type,action);
        if (!gate.Record(sent,now)) return Fail($"技能 {action} 连续 3 次未被接受");
        return false;
    }
}
