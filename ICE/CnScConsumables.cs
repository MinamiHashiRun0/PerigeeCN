using Dalamud.Game.ClientState.Conditions;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using ICE.Utilities.Cosmic_Helper;
using Lumina.Excel.Sheets;

namespace ICE;

// SC only. Read the same PG profiles as ArtisanIPC, without using Artisan or modifying its settings.
internal static class CnScConsumables
{
    private enum Kind { Meal, Medicine, Manual, Squadron }
    private static uint pending;
    private static long nextUse;
    internal static void Reset() { pending = 0; nextUse = 0; }

    internal static bool Prepare(uint missionId, uint recipeId, out string status, bool checkOnly = false)
    {
        status = "等待任务和配方数据";
        if (missionId == 0 || CosmicHelper.CurrentLunarMission != missionId || recipeId is 0 or > ushort.MaxValue ||
            !CosmicHelper.SheetMissionDict.TryGetValue(missionId, out var mission)) return false;
        if (!mission.Crafts_Main.TryGetValue((ushort)recipeId, out var craft) &&
            !mission.Crafts_Pre.TryGetValue((ushort)recipeId, out craft)) return false;

        var profile = craft.ExpertCraft ? Char_Info.Artisan_GlobalExpert : Char_Info.Artisan_GlobalStandard;
        var food = !craft.ExpertCraft && C.Perigee_ExConsumables && mission.Rank >= 5
            ? Char_Info.Artisan_GlobalExpert : profile;
        var (meal, mealHq, potion, potionHq, manual, squad) =
            (food.FoodId, food.FoodHQ, food.PotionId, food.PotionHQ, profile.ManualId, profile.SquadronManual);
        if (C.MissionConfig.TryGetValue(missionId, out var config) &&
            (config.CraftSettings.TryGetValue(recipeId, out var local) ||
             config.CraftSettings.TryGetValue(craft.RecipeId, out local)) && !local.UseGlobal)
        {
            (meal, mealHq, potion, potionHq, manual, squad) =
                (local.FoodId, local.FoodHQ, local.PotionId, local.PotionHQ, local.ManualId, local.SquadronManualId);
        }

        if (!Ensure(meal, mealHq, Kind.Meal, out status, checkOnly) ||
            !Ensure(manual, false, Kind.Manual, out status, checkOnly) ||
            !Ensure(squad, false, Kind.Squadron, out status, checkOnly) ||
            !Ensure(potion, potionHq, Kind.Medicine, out status, checkOnly)) return false;
        status = "制作耗材已就绪";
        return true;
    }

    private static unsafe bool Ensure(uint id, bool hq, Kind kind, out string status, bool checkOnly)
    {
        status = "";
        if (id == 0) return true;
        status = $"耗材配置无效：#{id}";
        if (id >= 500000 || !Svc.Data.GetExcelSheet<Item>().TryGetRow(id, out var item) || !item.ItemAction.IsValid) return false;
        bool valid = kind switch
        {
            Kind.Meal => ConsumableInfo.IsCraftersFood(item),
            Kind.Medicine => ConsumableInfo.IsCraftersPot(item),
            Kind.Manual => ConsumableInfo.IsManual(item),
            Kind.Squadron => ConsumableInfo.IsSquadronManual(item),
            _ => false
        };
        if (!valid) return false;
        if (Player.Object is not { } player) { status = "等待角色就绪"; return false; }
        var action = item.ItemAction.Value;
        int nqParam = action.Data[1], hqParam = action.DataHQ[1] + 10000;
        uint itemActionId = hq ? id + 1000000u : id;
        var active = kind switch
        {
            Kind.Manual => player.StatusList.Any(s => s.StatusId == 45),
            Kind.Squadron => player.StatusList.Any(s => s.StatusId is >= 1082 and <= 1085),
            _ => player.StatusList.Any(s => s.StatusId == (kind == Kind.Meal ? 48u : 49u) && s.RemainingTime > 10 &&
                (s.Param == hqParam || (!hq && s.Param == nqParam)))
        };
        if (active)
        {
            if (pending == itemActionId) pending = 0;
            return true;
        }

        if (checkOnly) return false;
        string label = item.Name.ToString() + (hq ? " HQ" : "");
        // A successful UseAction is not proof the status was applied. Never blindly send it twice.
        if (pending == itemActionId) { status = $"等待耗材状态：{label}"; return false; }
        if (!PlayerHelper.GetItemCount(id, out var count, includeHq: hq, includeNq: !hq) || count < 1)
        {
            status = $"缺少指定耗材：{label}";
            return false;
        }
        status = $"等待可使用耗材：{label}";
        long now = Environment.TickCount64;
        if (now < nextUse || !PlayerHelper.IsScreenReady() || Player.Mounted || Player.IsBusy ||
            Svc.Condition[ConditionFlag.Crafting] || Svc.Condition[ConditionFlag.PreparingToCraft] ||
            Svc.Condition[ConditionFlag.Gathering]) return false;
        var manager = ActionManager.Instance();
        if (manager == null || manager->GetActionStatus(ActionType.Item, itemActionId) != 0) return false;
        nextUse = now + 2000;
        if (manager->UseAction(ActionType.Item, itemActionId, extraParam: 65535))
        {
            pending = itemActionId;
            Svc.Log.Info($"[PG/SC] 使用耗材：{label} (#{itemActionId})");
        }
        return false;
    }
}
