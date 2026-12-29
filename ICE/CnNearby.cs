using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.GameHelpers;
using ECommons.Reflection;
using ICE.Utilities.Cosmic_Helper;
using System.Reflection;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace ICE;

internal static class CnNearby
{
    private static readonly CnMacroSwitch toggle = new();
    private static long next;
    private static long clearAt;
    internal static bool Near { get; private set; } = true;
    private static bool Blocked(Vector3 from, Vector3 direction, float length) =>
        BGCollisionModule.RaycastMaterialFilter(from, direction, out _, length);
    internal static string Status { get; private set; } = "待机";

    internal static void Stop()
    {
        next = 0;
        Near = true;
        clearAt = 0;
        Status = "待机";
        try { toggle.Restore(); }
        catch (Exception ex) { IceLogging.Warning($"恢复模拟宏延迟失败：{ex.GetType().Name}", "PG CN"); }
    }

    internal static void Tick()
    {
        bool sc = C.ScEnabled;
        if (!(sc ? C.ScNearby && !C.ScNative : C.CnNearbyMacro) || SchedulerMain.State is IceState.Idle or IceState.ManualMode ||
            !Player.Available || !PlayerHelper.IsInCosmicZone() || (uint)Player.Job is < 8 or > 15)
        {
            if (next != 0) Stop();
            return;
        }
        var now = System.Environment.TickCount64;
        if (now < next) return;
        next = now + 500;
        try
        {
            if (Svc.Objects.LocalPlayer is not { } self || !PlayerHelper.IsScreenReady())
            {
                Stop();
                return;
            }
            var radius = Math.Clamp(C.CnNearbyRadius, 1, 100);
            var pos = self.Position;
            int count = 0, checkedPlayers = 0;
            bool visible = false, uncertain = false;
            foreach (var obj in Svc.Objects.PlayerObjects)
            {
                if (obj is not IPlayerCharacter player || !CnMacroSwitch.Nearby(self.GameObjectId, player.GameObjectId, pos, player.Position, radius)) continue;
                count++;
                if (!C.CnNearbySight || visible || uncertain) continue;
                if (++checkedPlayers > 16) { uncertain = true; continue; }
                try { visible = CnMacroSwitch.ClearPath(pos, player.Position, Blocked); }
                catch (Exception) { uncertain = true; }
            }
            bool active = C.CnNearbySight ? visible || uncertain : count > 0;
            var sight = !C.CnNearbySight || count == 0 ? "" : uncertain ? " ｜ 遮挡未确定" : visible ? " ｜ 有人通视" : " ｜ 全部遮挡";
            if (sc)
            {
                if (active) { Near = true; clearAt = 0; }
                else if (clearAt == 0) clearAt = now + 2000;
                else if (now >= clearAt) Near = false;
                var (low,high) = CnScCraft.DelayRange;
                Status = $"附近玩家：{count} 人{sight} ｜ PG 步间延迟：{low}–{high} ms";
                return;
            }
            if (!DalamudReflector.TryGetDalamudPlugin("Artisan", out var plugin, true, true))
            {
                toggle.Restore();
                Status = "等待 Artisan 加载";
                return;
            }
            var config = plugin.GetType().GetField("Config", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(plugin)
                ?? throw new MissingFieldException("Artisan.Config");
            bool enabled = toggle.Apply(config, active ? 1 : 0, now);
            Status = $"附近玩家：{count} 人{sight} ｜ 模拟宏延迟：{(enabled ? "开启" : "关闭")}";
        }
        catch (Exception ex)
        {
            Stop();
            next = now + 5000;
            Status = $"联动暂不可用：{ex.GetType().Name}";
            if (EzThrottler.Throttle("PG.NearbyDelay.Warning", 60000)) IceLogging.Warning(Status, "PG CN");
        }
    }
}
