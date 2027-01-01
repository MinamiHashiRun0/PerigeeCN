using System.Collections.Generic;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace PerigeeCnBridge;

#if PGCN_EMBEDDED
internal sealed class Bridge : IDisposable
#else
public sealed class Bridge : IDalamudPlugin
#endif
{
    private readonly IDalamudPluginInterface pi;
    private readonly Stack<Action> undo = new();
    public Bridge(IDalamudPluginInterface pi)
    {
        this.pi = pi;
#if !PGCN_EMBEDDED
        if (pi.InstalledPlugins.Any(p => p.IsLoaded && (p.InternalName=="Perigee" ||
            (p.InternalName=="ICE" && !(p.IsDev && p.Name=="Perigee CN - ICE Bridge")))))
            throw new InvalidOperationException("先停用原版 ICE 和 Perigee。");
#endif
#if PGCN_EMBEDDED
        // The plugin embedded in PerigeeCN is the only ICE.* IPC provider. The standalone
        // dev bridge exists only so MissFisher can see a loaded plugin named ICE; it must not
        // register the same IPC a second time.
        try
        {
            Query("IsRunning",false); Query("CurrentState","Idle"); Query("CurrentMission",0u);
            foreach(var name in new[]{"Enable","Disable","ClearAllMissions"}) Command(name);
            foreach(var name in new[]{"AddMissions","RemoveMissions","ToggleMissions","OnlyMissions"}) Command<HashSet<uint>>(name);
            Command<uint>("FlagMissionArea"); Command<string,bool>("ChangeSetting"); Command<string,int>("ChangeSettingAmount");
        }
        catch { Dispose(); throw; }
#endif
    }
    private void Check(string name, ICallGateSubscriber legacy)
    {
        if(legacy.HasAction || legacy.HasFunction) throw new InvalidOperationException("接口已占用：ICE."+name);
    }
    private void Query<T>(string name,T idle)
    {
        Check(name,pi.GetIpcSubscriber<T>("ICE."+name));
        var src=pi.GetIpcSubscriber<T>("PerigeeCN."+name);
        var dst=pi.GetIpcProvider<T>("ICE."+name);
        dst.RegisterFunc(()=>src.HasFunction ? src.InvokeFunc() : idle);
        undo.Push(dst.UnregisterFunc);
    }
    private static void Ready(ICallGateSubscriber src)
    {
        if(!src.HasAction) throw new InvalidOperationException("Perigee CN 未就绪，未执行命令。");
    }
    private void Command(string name)
    {
        Check(name,pi.GetIpcSubscriber<object>("ICE."+name));
        var src=pi.GetIpcSubscriber<object>("PerigeeCN."+name);
        var dst=pi.GetIpcProvider<object>("ICE."+name);
        dst.RegisterAction(()=>{ Ready(src); src.InvokeAction(); });
        undo.Push(dst.UnregisterAction);
    }
    private void Command<T>(string name)
    {
        Check(name,pi.GetIpcSubscriber<T,object>("ICE."+name));
        var src=pi.GetIpcSubscriber<T,object>("PerigeeCN."+name);
        var dst=pi.GetIpcProvider<T,object>("ICE."+name);
        dst.RegisterAction(x=>{ Ready(src); src.InvokeAction(x); });
        undo.Push(dst.UnregisterAction);
    }
    private void Command<T,U>(string name)
    {
        Check(name,pi.GetIpcSubscriber<T,U,object>("ICE."+name));
        var src=pi.GetIpcSubscriber<T,U,object>("PerigeeCN."+name);
        var dst=pi.GetIpcProvider<T,U,object>("ICE."+name);
        dst.RegisterAction((x,y)=>{ Ready(src); src.InvokeAction(x,y); });
        undo.Push(dst.UnregisterAction);
    }
    public void Dispose(){while(undo.TryPop(out var release)) release();}
}
