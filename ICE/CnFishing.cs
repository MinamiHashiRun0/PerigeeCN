using ICE.Utilities.Cosmic_Helper;

namespace ICE;

// Keep the two providers independent. Only AutoHook knows about Perigee's anonymous presets.
internal static class CnFishing
{
    private enum Provider { None, AutoHook, MissFisher, Conflict }
    private static DateTime? checkedAt;
    private static Provider cached;
    private static Provider Current
    {
        get
        {
            var frame = Svc.Framework.LastUpdateUTC;
            if (checkedAt == frame) return cached;
            bool ah = false, mf = false;
            foreach (var plugin in Svc.PluginInterface.InstalledPlugins)
            {
                if (plugin.InternalName == "AutoHook") ah |= plugin.IsLoaded;
                if (plugin.InternalName == "MissFisher") mf |= plugin.IsLoaded;
            }
            cached = (ah, mf) switch
            {
                (true, false) => Provider.AutoHook,
                (false, true) => Provider.MissFisher,
                (true, true) => Provider.Conflict,
                _ => Provider.None,
            };
            checkedAt = frame;
            return cached;
        }
    }

    public static bool AutoOnly => Current == Provider.AutoHook;
    public static bool MissOnly => Current == Provider.MissFisher;
    public static bool Ready => Current is Provider.AutoHook or Provider.MissFisher;

    private static bool requested;
    private static long nextCheck;
    private static int attempts;

    private static bool Running() => Svc.PluginInterface
        .GetIpcSubscriber<bool>("MissFisher.Manager.IsRunning").InvokeFunc();

    private static void Manual(string reason)
    {
        Stop();
        SchedulerMain.State = IceState.ManualMode;
        if (!EzThrottler.Throttle("PerigeeCN.FishWarning", 10000)) return;
        IceLogging.Warning(reason, "Perigee CN");
        Svc.Toasts.ShowError(reason);
    }

    internal static bool Check()
    {
        if (requested && !MissOnly)
        {
            Manual("空天姬已停用或与 AutoHook 冲突。请检查插件后重试，本次转为手动模式。");
            return false;
        }
        if (Ready) return true;
        Manual(Current == Provider.Conflict
            ? "AutoHook 和 MissFisher 同时启用，请停用其中一个。已转为手动模式。"
            : "请启用 AutoHook 或 MissFisher。已转为手动模式。");
        return false;
    }

    // Return true when the scheduler should leave the current task (manual fallback).
    internal static bool StartMiss()
    {
        if (!MissOnly || Environment.TickCount64 < nextCheck) return false;
        try
        {
            if (Running())
            {
                if (!requested)
                {
                    Manual("MissFisher 正在执行其他钓法，请先停止后重试。");
                    return true;
                }
                nextCheck = Environment.TickCount64 + 1000;
                attempts = 0;
                return false;
            }
            requested = false;
            if (attempts < 2 && Svc.Commands.ProcessCommand("/mf cosmic"))
            {
                requested = true;
                attempts++;
                nextCheck = Environment.TickCount64 + 6000;
                IceLogging.Info("已请求 MissFisher 启动宇宙探索钓法。", "Perigee CN");
                return false;
            }
            Manual("MissFisher 未启动，请检查宇宙探索钓法是否支持此任务。已转为手动模式。");
        }
        catch (Exception ex)
        {
            Manual($"MissFisher 命令或状态接口异常（{ex.GetType().Name}），已转为手动模式。");
        }
        return true;
    }

    internal static void OnCast()
    {
        attempts = 0;
    }

    public static void Stop()
    {
        nextCheck = 0;
        attempts = 0;
        if (!requested) return;
        requested = false;
        try
        {
            if (Current is Provider.MissFisher or Provider.Conflict && Running()
                && !Svc.Commands.ProcessCommand("/mf stop"))
                IceLogging.Warning("MissFisher 停止命令未被接收，请核对钓鱼状态。", "Perigee CN");
        }
        catch (Exception ex)
        {
            IceLogging.Warning($"MissFisher 停止检查异常：{ex.GetType().Name}，请核对钓鱼状态。", "Perigee CN");
        }
    }
}
