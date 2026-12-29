#nullable enable
using System;
using System.Reflection;
using System.Text.Json;
using ECommons.Reflection;

namespace ICE;

// AutoPress is leased once per PG run, independently of per-craft delay changes.
internal static class CnScLink
{
    internal const int MinMs = 0, SliderMaxMs = 3000, MaxMs = 10000;
    private static WeakReference<object>? leased;
    private static int original, applied;
    private static bool yielded;
    private static long nextAdvice;
    private static string text = "";
    private static WeakReference<object>? pressOwner;
    private static bool pressBefore, pressApplied;
    internal static bool ManagingPress => pressOwner != null;

    private static bool Fail(string message, out string reason) { reason = message; return false; }

    private static object? Settings()
    {
        if (!DalamudReflector.TryGetDalamudPlugin("SirenCraft", out var plugin, true, true) || plugin == null) return null;
        return plugin.GetType().GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(plugin);
    }

    private static bool? Auto(object settings) => settings.GetType().GetProperty("AutoPress")?.GetValue(settings) as bool?;

    internal static bool Ready(uint recipeId, out string reason) => Ready(recipeId, out reason, C.ScNative);

    internal static bool CanStart(out string reason) => Ready(0, out reason, C.ScNative, C.ScManageAutoPress && !ManagingPress);

    private static bool ChangePress(object plugin, object settings, bool desired, out string reason)
    {
        reason = "";
        var prop = settings.GetType().GetProperty("AutoPress");
        var pilot = plugin.GetType().GetField("_auto", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(plugin);
        var reset = pilot?.GetType().GetMethod("Reset", Type.EmptyTypes);
        if (prop?.SetMethod?.IsPublic != true || reset == null) return Fail("当前 SC 版本不支持管理自动按技能。",out reason);
        reset.Invoke(pilot,null);
        prop.SetValue(settings,desired);
        return Auto(settings)==desired || Fail("SC 自动按技能开关回读失败。",out reason);
    }

    internal static bool BeginPress(out string reason)
    {
        if (!CanStart(out reason)) return false;
        if (!C.ScManageAutoPress || ManagingPress) return true;
        try
        {
            if (!DalamudReflector.TryGetDalamudPlugin("SirenCraft",out var plugin,true,true) || plugin == null ||
                plugin.GetType().GetField("_settings",BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(plugin) is not { } cfg || Auto(cfg) is not bool before)
                return Fail("未能获取 SC 自动按技能状态。",out reason);
            pressBefore=before; pressApplied=C.ScNative; pressOwner=new(plugin);
            if (before!=pressApplied && !ChangePress(plugin,cfg,pressApplied,out reason)) return false;
            Svc.Log.Info($"[PG/SC] 接管自动按技能：{before} → {pressApplied}");
            return Ready(0,out reason);
        }
        catch(Exception ex){return Fail($"切换 SC 自动按技能失败：{ex.GetType().Name}",out reason);}
    }

    internal static void EndPress(bool inCraft, bool disposing=false)
    {
        if (pressOwner==null) return;
        if (inCraft && !disposing) return;
        var owner=pressOwner; pressOwner=null;
        if (pressBefore==pressApplied) return;
        try
        {
            if (!owner.TryGetTarget(out var plugin) || !DalamudReflector.TryGetDalamudPlugin("SirenCraft",out var current,true,true) ||
                !ReferenceEquals(plugin,current) || plugin.GetType().GetField("_settings",BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(plugin) is not { } cfg || Auto(cfg)!=pressApplied) return;
            if (inCraft && pressBefore) { Svc.Log.Warning("[PG/SC] 制作中卸载 PG，保留 SC 自动按技能关闭，请在结束后手动恢复。"); return; }
            if (!ChangePress(plugin,cfg,pressBefore,out var reason)) Svc.Log.Warning(reason);
            else Svc.Log.Info($"[PG/SC] 恢复自动按技能：{pressBefore}");
        }
        catch(Exception ex){Svc.Log.Warning($"[PG/SC] 恢复自动按技能失败：{ex.GetType().Name}");}
    }

    internal static bool Ready(uint recipeId, out string reason, bool native, bool preview=false)
    {
        reason = "";
        try
        {
            var pi = Svc.PluginInterface;
            var version = pi.GetIpcSubscriber<int>("SirenCraft.ApiVersion");
            if (!version.HasFunction) return Fail("未检测到 SirenCraft，请先加载卫月插件版。", out reason);
            if (version.InvokeFunc() != 1) return Fail("SirenCraft 接口版本不兼容。", out reason);
            var ready = pi.GetIpcSubscriber<bool>("SirenCraft.IsReady");
            if (!ready.HasFunction || !ready.InvokeFunc()) return Fail("SirenCraft 尚未就绪。", out reason);
            var settings = Settings();
            var auto = settings == null ? null : Auto(settings);
            if (!auto.HasValue) return Fail("未能读取 SirenCraft 自动按技能状态，请核对插件版本。", out reason);
            if (!preview && auto.Value != native) return Fail(native ? "SC 自动按技能已关闭，请检查执行模式。" : "SC 自动按技能仍开启，已阻止 PG 双按。", out reason);
            if (recipeId != 0)
            {
                var can = pi.GetIpcSubscriber<uint, bool>("SirenCraft.CanSolve");
                if (!can.HasFunction || !can.InvokeFunc(recipeId)) return Fail($"SirenCraft 不支持配方 #{recipeId}。", out reason);
            }
            return true;
        }
        catch (Exception ex) { return Fail($"SirenCraft 就绪检查失败（{ex.GetType().Name}）。", out reason); }
    }

    // GetAdvice has the game step; specialist actions can keep that step unchanged.
    // Require the solver's own settled action sequence as well, never act on display cache.
    internal readonly record struct Snapshot(int Progress,int Quality,int Durability,int Cp,int Condition);
    private static (uint recipe,int step,int index,int missed,uint action,Snapshot state)? pendingSync;
    private static long stableSince;
    internal static int Missed { get; private set; }
    internal static bool Syncing { get; private set; }
    internal static void ResetSync() { pendingSync=null; Missed=0; Syncing=false; }
    internal static bool Next(uint recipe, int step, out uint action, out int sequence, out string error,
        Snapshot? game=null, long now=0)
    {
        action = 0; sequence = -1; error = "";
        var previousSync = pendingSync;
        pendingSync = null; // any missing, rejected or stale suggestion breaks the stability window
        if (!DalamudReflector.TryGetDalamudPlugin("SirenCraft", out var plugin, true, true) || plugin == null)
            return Fail("SirenCraft 已卸载", out error);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var settings = plugin.GetType().GetField("_settings", flags)?.GetValue(plugin);
        if (settings == null || Auto(settings) != false) return Fail("请关闭 SC 自动按技能后再由 PG 执行。", out error);
        var live = plugin.GetType().GetField("_live", flags)?.GetValue(plugin);
        if (live == null) return Fail("SC 制作状态不兼容", out error);
        object? Read(string key) => live.GetType().GetProperty(key)?.GetValue(live);
        if (Read("DataMismatch") is not false)
            return Fail($"SC 配方上限不匹配（第 {step} 步），请检查 SC 版本。", out error);
        if (Read("Unexplained") is not int missed || missed < 0) return Fail("SC 步骤计数不可用",out error);
        Missed=missed; Syncing=missed>0;
        if (Read("Waiting") is not false) { pendingSync=null; return false; }
        var steps = Read("Steps");
        if (steps?.GetType().GetProperty("Count")?.GetValue(steps) is not int index)
            return Fail("SC 步骤序列不可用", out error);
        var pi = Svc.PluginInterface;
        string json = pi.GetIpcSubscriber<string>("SirenCraft.GetAdvice").InvokeFunc();
        if (string.IsNullOrWhiteSpace(json)) return false;
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (!r.TryGetProperty("ok",out var ok) || ok.ValueKind != JsonValueKind.True ||
            (r.TryGetProperty("finished",out var end) && end.ValueKind == JsonValueKind.True) ||
            !r.TryGetProperty("recipe",out var id) || id.GetUInt32()!=recipe ||
            !r.TryGetProperty("step",out var s) || s.GetInt32()!=step ||
            !r.TryGetProperty("actionId",out var a) || a.GetUInt32()==0) return false;
        action = a.GetUInt32(); sequence = index;
        if (action != pi.GetIpcSubscriber<uint>("SirenCraft.GetNextAction").InvokeFunc()) return false;
        if (missed==0) { pendingSync=null; return true; }
        // Unexplained is cumulative. Revalidate each subsequent step against live game values.
        if (game is not { } expected || Read("State") is not { } state || index < missed) return false;
        int Number(string key) => state.GetType().GetField(key)?.GetValue(state) is { } value ? Convert.ToInt32(value) : int.MinValue;
        var observed = new Snapshot(Number("Progress"),Number("Quality"),Number("Durability"),Number("CP"),Number("Condition"));
        if (Number("Step")!=step || observed!=expected) { pendingSync=null; return false; }
        var key=(recipe,step,index,missed,action,observed);
        pendingSync=key;
        if (previousSync!=key) { stableSince=now; return false; }
        if (now-stableSince<350) return false;
        Syncing=false;
        return true;
    }

    internal static bool SetDelay(int milliseconds, out string reason)
    {
        reason = "";
        if (milliseconds == -1) return Release(out reason);
        if (milliseconds is < MinMs or > MaxMs) return Fail($"SC 技能间隔应为 {MinMs}–{MaxMs} 毫秒。", out reason);
        try
        {
            var cfg = Settings();
            object? previous = null;
            leased?.TryGetTarget(out previous);
            if (!ReferenceEquals(cfg, previous) && !Release(out reason)) return false;
            if (cfg == null || Auto(cfg) != true) return Fail("SC 未加载或未启用自动按技能。", out reason);
            var field = cfg.GetType().GetProperty("IntervalMs");
            if (field?.GetValue(cfg) is not int current || field.SetMethod?.IsPublic != true)
                return Fail("当前 SC 版本不支持临时调整技能间隔。", out reason);
            if (leased == null || previous == null)
            {
                leased = new(cfg);
                original = applied = current;
                yielded = false;
            }
            if (yielded || current != applied)
            {
                yielded = true;
                return Fail("检测到 SC 间隔被手动修改，已放弃接管，保留手动值。", out reason);
            }
            if (current != milliseconds)
            {
                field.SetValue(cfg, milliseconds);
                applied = milliseconds;
                if (field.GetValue(cfg) is not int actual || actual != milliseconds)
                    return Fail("SC 技能间隔回读不一致。", out reason);
            }
            return true;
        }
        catch (Exception ex) { return Fail($"调整 SC 间隔失败（{ex.GetType().Name}）。", out reason); }
    }

    private static bool Release(out string reason)
    {
        reason = "";
        var old = leased;
        leased = null;
        try
        {
            if (old == null || yielded || applied == original || !old.TryGetTarget(out var cfg)) return true;
            var field = cfg.GetType().GetProperty("IntervalMs");
            if (field?.GetValue(cfg) is int value && value == applied) field.SetValue(cfg, original);
            return true;
        }
        catch (Exception ex) { return Fail($"恢复 SC 间隔失败（{ex.GetType().Name}）。", out reason); }
    }

    internal static void Restore()
    {
        ResetSync();
        nextAdvice = 0;
        text = "";
        if (!Release(out var reason)) Svc.Log.Warning(reason);
    }

    internal static string Advice()
    {
        var now = System.Environment.TickCount64;
        if (now < nextAdvice) return text;
        nextAdvice = now + 300;
        try
        {
            var advice = Svc.PluginInterface.GetIpcSubscriber<string>("SirenCraft.GetAdvice");
            if (!advice.HasFunction) return text = "SC 暂未就绪";
            string json = advice.InvokeFunc();
            if (string.IsNullOrWhiteSpace(json)) return text = "等待 SC 建议";
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("finished", out var f) && f.ValueKind == JsonValueKind.True) return text = "本件制作已结束";
            if (!root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True) return text = "SC 暂无可用建议";
            var name = root.TryGetProperty("name", out var n) ? n.GetString() : null;
            var line = string.IsNullOrWhiteSpace(name) ? "SC 求解中" : $"下一步：{name}";
            if (root.TryGetProperty("chance", out var chance) && chance.TryGetDouble(out double p) && p is >= 0 and <= 1) line += $" ｜ 达标 {p:P1}";
            if (root.TryGetProperty("seconds", out var seconds) && seconds.TryGetDouble(out double s) && s > 0 && double.IsFinite(s)) line += $" ｜ 约 {s:0} 秒";
            return text = line;
        }
        catch (Exception) { return text = "SC 建议暂不可用"; }
    }
}
