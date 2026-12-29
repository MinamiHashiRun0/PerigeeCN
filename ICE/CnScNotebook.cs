using Dalamud.Game.ClientState.Conditions;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using ICE.Utilities.Cosmic_Helper;
using static ECommons.UIHelpers.AddonMasterImplementations.AddonMaster;

namespace ICE;

// All UI operations run on the framework thread. Never keep an addon or recipe pointer between frames.
internal static unsafe class CnScNotebook
{
    private static uint mission, requested;
    private static long next;
    private static bool sent;
    private static readonly CnScMaterials fill = new();
    private static string lastMaterials = "";

    internal static void Reset()
    {
        mission = requested = 0;
        next = 0;
        sent = false;
        fill.Reset();
        lastMaterials = "";
    }

    private static bool InSynthesis() => Svc.Condition[ConditionFlag.ExecutingCraftingAction]
        || AddonHelper.IsAddonActive("Synthesis") || AddonHelper.IsAddonActive("SynthesisSimple");

    internal static bool ExitStance()
    {
        if (!Player.Available || !PlayerHelper.IsScreenReady() || InSynthesis()) return false;
        if (AddonHelper.IsAddonActive("WKSRecipeNotebook"))
        {
            if (EzThrottler.Throttle("PerigeeCN.SC.CloseBook", 500))
                GenericHandlers.FireCallback("WKSRecipeNotebook", true, -1);
            return false;
        }
        return !Svc.Condition[ConditionFlag.Crafting] && !Svc.Condition[ConditionFlag.PreparingToCraft]
            && !Player.IsBusy && !Player.IsCasting && !Player.IsAnimationLocked;
    }

    // A true result is one issued click, NOT proof that crafting started. The caller verifies
    // synthesis and resets the latch only on completion or after an explicit start timeout.
    internal static bool TryStart(uint recipeId, out string status)
    {
        status = "等待制作准备就绪";
        if (sent) { status = "已发出制作指令，等待开工"; return false; }
        if (!Player.Available || !PlayerHelper.IsScreenReady() || !PlayerHelper.IsInCosmicZone()
            || Player.IsCasting || Player.IsAnimationLocked || InSynthesis()
            || Svc.Condition[ConditionFlag.Gathering] || AddonHelper.IsAddonActive("SelectYesno")) return false;
        var current = CosmicHelper.CurrentLunarMission;
        if (recipeId is 0 or > ushort.MaxValue || current == 0 ||
            !CosmicHelper.SheetMissionDict.TryGetValue(current, out var info) ||
            (!info.Crafts_Main.ContainsKey((ushort)recipeId) && !info.Crafts_Pre.ContainsKey((ushort)recipeId)) ||
            (uint)Player.Job is < 8 or > 15 || !info.Jobs.Contains((uint)Player.Job))
        {
            status = $"配方 {recipeId} 与当前任务或职业不匹配";
            return false;
        }
        if (mission != current || requested != recipeId)
        {
            Reset();
            mission = current;
            requested = recipeId;
        }
        var now = Environment.TickCount64;
        if (now < next) return false;
        if (Player.Mounted)
        {
            status = "等待下坐骑";
            next = now + 1000;
            Utils.Dismount();
            return false;
        }
        if (!GenericHelpers.TryGetAddonMaster<WKSRecipeNotebook>("WKSRecipeNotebook", out var book) || !book.IsAddonReady)
        {
            fill.Reset();
            if (Svc.Condition[ConditionFlag.Crafting] || Svc.Condition[ConditionFlag.PreparingToCraft]) return false;
            next = now + 800;
            if (GenericHelpers.TryGetAddonMaster<WKSMissionInfomation>("WKSMissionInfomation", out var panel) && panel.IsAddonReady)
            {
                status = "打开宇宙制作笔记";
                var open = panel.CosmoCraftingLogButton;
                if (open != null && open->IsEnabled) panel.CosmoCraftingLog();
            }
            else
            {
                status = "打开探索任务详情";
                if (GenericHelpers.TryGetAddonMaster<WKSHud>("WKSHud", out var hud) && hud.IsAddonReady) hud.Mission();
            }
            return false;
        }

        var note = FFXIVClientStructs.FFXIV.Client.Game.UI.RecipeNote.Instance();
        if (note == null || !note->IsRecipeListReady || note->RecipeList == null)
        { status = "等待宇宙配方列表"; return false; }
        var list = note->RecipeList;
        if (list->Recipes == null || list->RecipeCount is < 1 or > 5)
        { status = "等待任务配方列表同步"; return false; }
        var selected = list->SelectedRecipe;
        if (selected == null || selected->RecipeId != recipeId)
        {
            fill.Reset();
            status = $"等待选中配方 {recipeId}";
            for (int i = 0; i < list->RecipeCount; ++i)
            {
                if (list->Recipes[i].RecipeId != recipeId) continue;
                // WKSRecipeNotebook's selection callback takes the zero-based recipe list index.
                next = now + 350;
                ECommons.Automation.Callback.Fire(book.Base, false, 0, i);
                break;
            }
            return false;
        }

        // The WKS synth button can be enabled even with unassigned ingredients.
        // Re-read the selected recipe each frame; inventory ownership is not selection.
        var ingredients = selected->Ingredients;
        Span<(int Required, int Nq, int Hq)> slots = stackalloc (int,int,int)[ingredients.Length];
        string counts = "";
        for (int i = 0; i < ingredients.Length; ++i)
        {
            ref var ing = ref ingredients[i];
            slots[i] = (ing.Amount, ing.NQCount, ing.HQCount);
            if (ing.Amount > 0) counts += $" {ing.ItemId}:NQ{ing.NQCount}+HQ{ing.HQCount}/{ing.Amount}";
        }
        var synth = book.SynthesizeButton;
        var hq = book.HQItemsButton;
        var nq = book.NQItemsButton;
        var step = fill.Check(slots, hq != null && hq->IsEnabled, nq != null && nq->IsEnabled,
            synth != null && synth->IsEnabled, now);
        status = $"配方 #{recipeId} 素材选择：{(counts.Length == 0 ? "尚未同步" : counts)}";
        if (counts != lastMaterials || step != CnScMaterials.Step.Wait)
        {
            Svc.Log.Info($"[PG/SC] {status} 操作={step}");
            lastMaterials = counts;
        }
        if (step == CnScMaterials.Step.FillHQ) { book.HQItemInput(); return false; }
        if (step == CnScMaterials.Step.FillNQ) { book.NQItemInput(); return false; }
        if (step != CnScMaterials.Step.Start) return false;
        if (CosmicHelper.CurrentLunarMission != current || InSynthesis()) return false;
        sent = true;
        status = $"已请求制作配方 {recipeId} × 1";
        book.Synthesize();
        return true;
    }
}
