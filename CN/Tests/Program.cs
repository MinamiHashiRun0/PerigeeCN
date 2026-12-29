// Tests link the actual dispatch class, not a reimplementation. No game or plugin calls.
namespace ICE.Utilities.Cosmic_Helper { }
namespace ICE {
static class Environment { public static long TickCount64; }
enum IceState { Fish, ManualMode }
static class SchedulerMain { public static IceState State; }
static class EzThrottler { public static bool Throttle(string s,int n)=>true; }
static class IceLogging { public static void Info(string s,string tag){} public static void Warning(string s,string tag){} }
record Plugin(string InternalName, bool IsLoaded);
class Mock {
    public DateTime LastUpdateUTC { get; set; } = DateTime.UtcNow;
    public Plugin[] InstalledPlugins = [];
    public bool running,fail,accept=true;
    public List<string> history = [];
    public Mock GetIpcSubscriber<T>(string id) => id=="MissFisher.Manager.IsRunning" ? this : throw new Exception(id);
    public bool InvokeFunc() => fail ? throw new InvalidOperationException() : running;
    public bool ProcessCommand(string s){history.Add(s);return accept;}
    public void ShowError(string s){}
}
static class Svc {
    public static Mock Framework=new(), PluginInterface=Framework, Commands=Framework, Toasts=Framework;
}
static class Program {
    sealed class FakeArtisan {public bool ReplicateMacroDelay=true; public int AutoDelay=137;}
    static int assertions;
    static void Verify(bool ok){if(!ok)throw new Exception($"failed test {assertions+1}"); assertions++;}
    static void Main(){
        var m=Svc.Framework;
        void Set(bool ah,bool mf){m.LastUpdateUTC=m.LastUpdateUTC.AddSeconds(1);m.InstalledPlugins=[new("AutoHook",ah),new("MissFisher",mf)];SchedulerMain.State=IceState.Fish;}
        Set(false,false);Verify(!CnFishing.Check() && SchedulerMain.State==IceState.ManualMode);
        Set(true,true);Verify(!CnFishing.Check() && !CnFishing.Ready);
        Set(true,false);Verify(CnFishing.AutoOnly && CnFishing.Ready && !CnFishing.MissOnly);
        CnFishing.StartMiss(); Verify(m.history.Count==0);
        Set(false,true);Verify(CnFishing.MissOnly && CnFishing.Ready && !CnFishing.AutoOnly);
        m.running=true;Verify(CnFishing.StartMiss() && SchedulerMain.State==IceState.ManualMode);
        CnFishing.Stop();Verify(m.history.Count==0);
        Set(false,true);m.running=false; m.fail=true; Verify(CnFishing.StartMiss() && m.history.Count==0);
        Set(false,true);m.fail=false; Verify(!CnFishing.StartMiss() && m.history.SequenceEqual(["/mf cosmic"]));
        Environment.TickCount64+=5999; CnFishing.StartMiss();Verify(m.history.Count==1);
        m.running=true;Environment.TickCount64+=1; CnFishing.OnCast();CnFishing.StartMiss(); Verify(m.history.Count==1);
        CnFishing.Stop();CnFishing.Stop();Verify(m.history.SequenceEqual(["/mf cosmic","/mf stop"]));
        m.history.Clear(); m.running=false; Set(false,true);
        for(int i=0;i<3;i++){CnFishing.StartMiss();Environment.TickCount64+=6001;}
        Verify(m.history.Count==2 && SchedulerMain.State==IceState.ManualMode);
        Set(false,true);m.accept=false;Verify(CnFishing.StartMiss() && SchedulerMain.State==IceState.ManualMode);
        m.accept=true;Set(false,true);CnFishing.StartMiss();m.running=true;Set(true,true);
        Verify(!CnFishing.Check() && m.history.Last()=="/mf stop" && SchedulerMain.State==IceState.ManualMode);
        Console.WriteLine($"PASS: {assertions} dispatch checks");
        var before=assertions;
        var o=new CnOverlay();
        Verify(o.Update(true,false,0,false,true)==null);
        Verify(o.Update(true,true,1237,true,true)==true);
        Verify(o.Update(true,true,1237,true,true)==null);
        Verify(o.Update(true,false,0,false,true)==null);
        Verify(o.Update(true,true,1237,true,true)==null);
        Verify(o.Update(true,true,1291,true,true)==true);
        Verify(o.Update(true,true,100,false,true)==false);
        Verify(o.Update(true,true,1291,true,false)==null);
        Verify(o.Update(true,true,1291,true,true)==true);
        Verify(o.Update(false,false,0,false,true)==false);
        Verify(o.Update(true,true,1291,true,true)==true);
        Console.WriteLine($"PASS: {assertions-before} overlay checks");
        before=assertions;
        var saved=new System.Numerics.Vector3(-213.22823f,62.248264f,185.93398f);
        Verify(CnCraftTravel.Choose(saved,saved)==CnCraftTravel.Route.Stay);
        Verify(CnCraftTravel.Choose(saved+new System.Numerics.Vector3(1,0,1),saved)==CnCraftTravel.Route.Stay);
        Verify(CnCraftTravel.Choose(new(3,0,0),default)==CnCraftTravel.Route.Stay);
        Verify(CnCraftTravel.Choose(new(3.01f,0,0),default)==CnCraftTravel.Route.Direct);
        Verify(CnCraftTravel.Choose(new(0,30,0),default)==CnCraftTravel.Route.Direct);
        Verify(CnCraftTravel.Choose(new(0,30.01f,0),default)==CnCraftTravel.Route.Plan);
        Verify(CnCraftTravel.Choose(new(100,0,0),default)==CnCraftTravel.Route.Plan);
        Console.WriteLine($"PASS: {assertions-before} crafting location checks");
        before=assertions;
        Verify(!CnMacroSwitch.Nearby(1,1,default,default,30));
        Verify(CnMacroSwitch.Nearby(1,2,default,new(18,24,0),30));
        Verify(!CnMacroSwitch.Nearby(1,2,default,new(0,30.1f,0),30));
        var toggle=new CnMacroSwitch();var a=new FakeArtisan();
        Verify(toggle.Apply(a,0,0));Verify(toggle.Apply(a,0,1999));Verify(!toggle.Apply(a,0,2000));
        Verify(toggle.Apply(a,1,2500));Verify(toggle.Apply(a,0,3000));Verify(toggle.Apply(a,2,4500));
        Verify(toggle.Apply(a,0,5000));Verify(!toggle.Apply(a,0,7000));
        var b=new FakeArtisan{ReplicateMacroDelay=false,AutoDelay=0};
        Verify(toggle.Apply(b,1,7500));Verify(a.ReplicateMacroDelay && a.AutoDelay==137);
        toggle.Restore();toggle.Restore();Verify(!b.ReplicateMacroDelay && b.AutoDelay==0);
        try{toggle.Apply(new object(),1,8000);Verify(false);}catch(MissingFieldException){Verify(true);}
        Console.WriteLine($"PASS: {assertions-before} nearby macro checks");
        before=assertions;
        Verify(CnMacroSwitch.ClearPath(default,default,(_,_,_)=>throw new Exception()));
        Verify(CnMacroSwitch.ClearPath(default,new(10,0,0),(_,_,_)=>false));
        Verify(!CnMacroSwitch.ClearPath(default,new(10,0,0),(_,_,_)=>true));
        Verify(CnMacroSwitch.ClearPath(default,new(10,0,0),(p,_,_)=>p.Y>1));
        Verify(CnMacroSwitch.ClearPath(default,new(10,0,0),(_,v,_)=>v.X>0));
        Verify(!CnMacroSwitch.ClearPath(default,new(0,8,0),(_,v,l)=>Math.Abs(v.Y)==1 && l<8 && l>7.9f));
        Console.WriteLine($"PASS: {assertions-before} visibility checks");
        before=assertions;
        Verify(!CnOverlay.Wide(true,false,false,457,760,true));
        Verify(!CnOverlay.Wide(true,false,false,759,760,true));
        Verify(CnOverlay.Wide(true,false,false,760,760,true));
        Verify(CnOverlay.Wide(true,false,true,736,760,true));
        Verify(!CnOverlay.Wide(true,false,true,735,760,true));
        Verify(!CnOverlay.Wide(false,false,true,920,760,true));
        Verify(!CnOverlay.Wide(true,true,true,920,760,true));
        Verify(!CnOverlay.Wide(true,false,true,920,760,false));
        Verify(CnOverlay.Wide(true,false,false,660,640,true));
        Verify(!CnOverlay.Wide(true,false,false,399,0,true));
        Verify(CnOverlay.Wide(true,false,false,400,400,true));
        Verify(CnOverlay.Wide(true,false,false,460,460,true));
        Verify(!CnOverlay.Wide(true,false,false,459,460,true));
        Verify(CnOverlay.Wide(true,false,true,436,460,true));
        Verify(!CnOverlay.Wide(true,false,true,435,460,true));
        Verify(CnOverlay.Wide(true,false,false,480,480,true));
        Verify(CnOverlay.Wide(true,false,false,560,560,true));
        Verify(!CnOverlay.Wide(true,false,false,559,560,true));
        Verify(CnOverlay.Wide(true,false,true,536,560,true));
        Verify(!CnOverlay.Wide(true,false,true,535,560,true));
        Verify(CnOverlay.ProgressWidth(450)==128);
        Verify(CnOverlay.ProgressWidth(540) is > 151 and < 152);
        Verify(CnOverlay.ProgressWidth(740)==176);
        Console.WriteLine($"PASS: {assertions-before} responsive layout checks");
        before=assertions;
        foreach(var stage in new[]{9,14,17,18,19}) Verify(CnRelic.Next(stage,20)==stage+1);
        Verify(CnRelic.Next(20,20)==20);
        var e1=new[]{(7900,7900),(7900,7900),(7900,7900),(7900,7900),(3950,3950),(1900,1900)};
        Verify(CnRelic.Evaluate(17,20,e1)==CnRelic.Decision.Report);
        Verify(CnRelic.Evaluate(17,20,e1.Append((0,0)))==CnRelic.Decision.Report);
        e1[5]=(1899,1900);Verify(CnRelic.Evaluate(17,20,e1)==CnRelic.Decision.Gather);
        Verify(CnRelic.Evaluate(17,20,[])==CnRelic.Decision.Loading);
        Verify(CnRelic.Evaluate(17,20,[(0,0)])==CnRelic.Decision.Loading);
        Verify(CnRelic.Evaluate(20,20,[])==CnRelic.Decision.Finished);
        (uint,int)[] moons=[(1237,9),(1291,14),(1310,17),(1319,20)];
        Verify(CnRelic.Supply(1310,moons,z=>z==1319)==1319);
        Verify(CnRelic.Supply(1310,moons,z=>true)==1310);
        Verify(CnRelic.Supply(1237,moons,z=>z!=1237)==1291);
        Verify(CnRelic.Supply(1310,moons,z=>false)==0);
        Console.WriteLine($"PASS: {assertions-before} relic checks");
    }
}
}
