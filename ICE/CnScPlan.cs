using System;
using System.Collections.Generic;
using System.Linq;
using ICE.Utilities;
using ICE.Utilities.Cosmic_Helper;

namespace ICE;

// Called only after the current score/rank has been checked. Never queue more than one craft.
internal static class CnScPlan
{
    private const uint Crate = 48233;
    private sealed record Step(uint Recipe, uint Product, int Quantity, int Yield, Dictionary<uint,int> Cost);

    internal static uint Choose(uint missionId, bool dual, out string reason)
    {
        reason = "任务或配方数据尚未就绪";
        if (missionId == 0 || CosmicHelper.CurrentLunarMission != missionId ||
            !CosmicHelper.SheetMissionDict.TryGetValue(missionId, out var mission) || mission.Crafts_Main.Count == 0 ||
            ExcelHelper.RecipeSheet is not { } recipes) return 0;

        // PG reverses the recipe list when building its dictionary. Match quotas by result item, not slot.
        var quotas = new Dictionary<uint,int>();
        if (ExcelHelper.ToDoSheet is { } todos && todos.TryGetRow(mission.ToDoId, out var todo))
        {
            for (int i = 0; i < todo.RequiredItem.Count; i++)
            {
                if (todo.RequiredItemQuantity[i] == 0 || todo.RequiredItem[i].RowId == 0) continue;
                uint product = todo.RequiredItem[i].Value.Item.RowId;
                if (product != 0) quotas[product] = todo.RequiredItemQuantity[i];
            }
        }

        var mains = new List<Step>();
        var precrafts = new Dictionary<uint,Step>();
        var stock = new Dictionary<uint,int>();
        foreach (var (rowId, craft) in mission.Crafts_Main.Concat(mission.Crafts_Pre))
        {
            // Critical missions can store a WKSMissionRecipe row in craft.RecipeId, not a Recipe row.
            if (rowId == 0 || !recipes.TryGetRow(rowId, out var recipe) || recipe.ItemResult.RowId == 0 ||
                recipe.ItemResult.RowId != craft.ItemId || recipe.AmountResult == 0) return 0;
            var cost = new Dictionary<uint,int>();
            for (int i = 0; i < recipe.AmountIngredient.Count; i++)
            {
                int amount = recipe.AmountIngredient[i];
                if (amount == 0) continue;
                uint id = recipe.Ingredient[i].RowId;
                if (id is 0 or uint.MaxValue) return 0;
                cost[id] = cost.GetValueOrDefault(id) + amount;
            }
            if (cost.Count == 0) return 0;
            var entry = new Step(rowId, craft.ItemId, Math.Max(1, quotas.GetValueOrDefault(craft.ItemId, craft.RequiredAmount)), recipe.AmountResult, cost);
            if (mission.Crafts_Main.ContainsKey(rowId)) mains.Add(entry);
            else if (!precrafts.TryAdd(craft.ItemId, entry)) return 0;
            foreach (var id in cost.Keys.Append(craft.ItemId))
            {
                if (stock.ContainsKey(id)) continue;
                if (!PlayerHelper.GetItemCount(id, out int n) || n < 0)
                {
                    reason = $"库存未就绪：{id}";
                    return 0;
                }
                stock[id] = n;
            }
        }

        bool CanMake(Step s) => s.Cost.All(kv => stock[kv.Key] >= kv.Value);
        var missing = mains.Where(s => stock[s.Product] < s.Quantity).ToList();
        // Reserve enough for every unfinished product before consuming shared supplies.
        // Dual-class missions replenish gathered materials between crafts, so require only one set.
        var demand = new Dictionary<uint,int>();
        foreach (var s in missing)
        {
            int batches = dual ? 1 : (s.Quantity - stock[s.Product] + s.Yield - 1) / s.Yield;
            foreach (var (id, n) in s.Cost) demand[id] = demand.GetValueOrDefault(id) + n * batches;
        }
        foreach (var prep in precrafts.Values)
        {
            int deficit = demand.GetValueOrDefault(prep.Product) - stock[prep.Product];
            demand.Remove(prep.Product);
            if (deficit <= 0) continue;
            int batches = (deficit + prep.Yield - 1) / prep.Yield;
            foreach (var (id,n) in prep.Cost) demand[id] = demand.GetValueOrDefault(id) + n * batches;
        }
        foreach (var (id,n) in demand.OrderByDescending(kv => kv.Key == Crate))
        {
            if (stock[id] >= n) continue;
            reason = $"{(dual && id != Crate ? "缺采集材料" : "材料不足")}：{id}（{stock[id]}/{n}）";
            return 0;
        }
        // Only supplement score after every mandatory product has been covered.
        var candidates = missing.Count > 0 ? missing : mains;
        foreach (var s in candidates)
        {
            if (CanMake(s))
            {
                reason = missing.Count == 0 ? $"补分：{s.Product}" : $"成品：{s.Product}（{stock[s.Product]}/{s.Quantity}）";
                return s.Recipe;
            }
        }
        foreach (var s in candidates)
        {
            foreach (var (id,n) in s.Cost)
            {
                if (stock[id] >= n || !precrafts.TryGetValue(id, out var prep) || !CanMake(prep)) continue;
                reason = $"前置：{id}（{stock[id]}/{n}）";
                return prep.Recipe;
            }
        }
        bool gather = dual && candidates.Any(s => stock.GetValueOrDefault(Crate) >= s.Cost.GetValueOrDefault(Crate) &&
            s.Cost.Any(kv => kv.Key != Crate && stock[kv.Key] < kv.Value));
        reason = gather ? "缺采集材料：需补采后继续" : "材料不足：没有可继续制作的配方";
        return 0;
    }
}
