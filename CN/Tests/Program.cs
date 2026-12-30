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
        before=assertions;
        var lease=new CnGcLease();
        Verify(lease.Poll(true,false,0)==CnGcLease.Step.Ready);
        Verify(lease.Poll(false,false,1)==CnGcLease.Step.Ready);
        Verify(lease.Poll(true,true,2)==CnGcLease.Step.Disable);
        Verify(lease.Poll(true,true,100)==CnGcLease.Step.Wait);
        Verify(lease.Poll(true,false,1100)==CnGcLease.Step.Ready);
        Verify(lease.Poll(false,false,1200)==CnGcLease.Step.Restore);
        Verify(lease.Poll(false,false,1300)==CnGcLease.Step.Wait);
        Verify(lease.Poll(false,true,1900)==CnGcLease.Step.Ready);
        Verify(lease.Poll(true,true,2000)==CnGcLease.Step.Disable);
        Verify(lease.Poll(false,true,2100)==CnGcLease.Step.Wait);
        Verify(lease.Poll(false,false,2500)==CnGcLease.Step.Restore);
        Verify(lease.Poll(true,false,2800)==CnGcLease.Step.Wait);
        Verify(lease.Poll(true,true,2900)==CnGcLease.Step.Disable);
        Verify(lease.Poll(true,true,17900)==CnGcLease.Step.Timeout);
        Verify(lease.Poll(false,false,18000)==CnGcLease.Step.Ready);
        lease.Poll(true,true,18100);lease.Poll(true,false,18200);
        Verify(lease.Poll(true,true,19000)==CnGcLease.Step.Conflict);
        Verify(lease.Poll(false,true,19100)==CnGcLease.Step.Ready);
        Console.WriteLine($"PASS: {assertions-before} GC lifecycle checks");
        before=assertions;
        var gate=new CnScGate();
        Verify(!gate.Ready(0,123,0,0));Verify(gate.Ready(0,123,50,0));Verify(gate.Record(true,50));
        Verify(!gate.Ready(0,123,5000,0));Verify(!gate.Ready(0,456,6000,0));
        Verify(!gate.Ready(1,456,6100,500));Verify(!gate.Ready(1,456,6550,500));
        Verify(gate.Ready(1,456,6600,500));Verify(!gate.Ready(1,456,6600,1000));
        gate.Invalidate();Verify(!gate.Ready(1,456,7000,0));Verify(gate.Ready(1,456,7050,0));
        Verify(gate.Record(false,7050));Verify(!gate.Ready(1,456,7100,0));Verify(gate.Ready(1,456,8050,0));
        Verify(gate.Record(false,8050));Verify(!gate.Record(false,9050));Verify(!gate.Ready(1,456,11000,0));
        gate.Reset();Verify(!gate.Ready(0,111,12000,0));Verify(gate.Ready(0,111,12050,0));
        Console.WriteLine($"PASS: {assertions-before} SC gate checks");
        before=assertions;
        Verify(CnScGate.DefaultRange(1690)==(1490,1890)); Verify(CnScGate.DefaultRange(0)==(0,0));
        Verify(CnScGate.DefaultRange(9999)==(9998,10000));
        gate.Reset();int draws=0;double Draw(){draws++;return draws==1 ? 0 : 0.999999;}
        Verify(!gate.Ready(0,123,0,100,200,Draw) && gate.DelayMs==100);
        Verify(!gate.Ready(0,123,99,100,200,Draw)); Verify(gate.Ready(0,123,100,100,200,Draw));
        Verify(!gate.Ready(0,123,101,1490,1890,Draw) && gate.DelayMs==1490 && draws==1);
        gate.Invalidate();Verify(!gate.Ready(0,123,200,100,200,Draw) && draws==1);
        Verify(gate.Ready(0,123,300,100,200,Draw));gate.Record(true,300);
        Verify(!gate.Ready(1,123,400,100,200,Draw) && gate.DelayMs==200 && draws==2);
        Verify(gate.Ready(1,123,600,100,200,Draw));gate.Record(false,600);
        Verify(gate.Ready(1,123,1600,100,200,Draw) && draws==2);
        Verify(gate.Ready(1,123,1700,50,50,Draw) && gate.DelayMs==50);
        Console.WriteLine($"PASS: {assertions-before} PG delay range checks");
        before=assertions;
        var fill=new CnScMaterials();
        Verify(fill.Check([(2,0,0)],true,true,true,0)==CnScMaterials.Step.FillHQ);
        Verify(fill.Check([(2,0,0)],true,true,true,399)==CnScMaterials.Step.Wait);
        Verify(fill.Check([(2,0,1)],true,true,true,400)==CnScMaterials.Step.FillNQ);
        Verify(fill.Check([(2,1,1)],true,true,true,800)==CnScMaterials.Step.Wait);
        Verify(fill.Check([(2,1,1)],true,true,true,850)==CnScMaterials.Step.Start);
        fill.Reset();Verify(fill.Check([(1,1,0),(2,1,0)],false,true,true,0)==CnScMaterials.Step.FillNQ);
        Verify(fill.Check([(1,1,0),(2,2,0)],false,false,false,500)==CnScMaterials.Step.Wait);
        Verify(fill.Check([(1,1,0),(2,2,0)],false,false,true,550)==CnScMaterials.Step.Wait);
        Verify(fill.Check([(1,1,0),(2,2,0)],false,false,true,600)==CnScMaterials.Step.Start);
        fill.Reset();Verify(fill.Check([(0,0,0)],true,true,true,0)==CnScMaterials.Step.Wait);
        for(int k=0;k<6;k++) Verify(fill.Check([(2,0,0)],true,false,true,k*400)==CnScMaterials.Step.FillHQ);
        Verify(fill.Check([(2,0,0)],true,false,true,3000)==CnScMaterials.Step.Wait);
        Verify(fill.Check([(2,0,2)],true,false,true,3400)==CnScMaterials.Step.Wait);
        Verify(fill.Check([(2,0,2)],true,false,true,3500)==CnScMaterials.Step.Start);
        Console.WriteLine($"PASS: {assertions-before} ingredient checks");
        before=assertions;
        for(int n=1;n<=3;n++) Verify(CnScRepeat.Eligible(37962,37962,true,n==3,false,true,true)==(n<3));
        Verify(CnScRepeat.Eligible(37965,37965,true,false,false,true,true));
        Verify(!CnScRepeat.Eligible(37965,37966,true,false,false,true,true));
        Verify(!CnScRepeat.Eligible(37962,0,true,false,false,true,true));
        Verify(!CnScRepeat.Eligible(37962,37962,false,false,false,true,true));
        Verify(!CnScRepeat.Eligible(37962,37962,true,false,true,true,true));
        Verify(!CnScRepeat.Eligible(37962,37962,true,false,false,false,true));
        Verify(!CnScRepeat.Eligible(37962,37962,true,false,false,true,false));
        Console.WriteLine($"PASS: {assertions-before} repeat checks");
        before=assertions;
        const string route="前往锻铁匠、烹调师、采矿工的任务地点";
        const string prompt="要前往锻铁匠、烹调师、采矿工的 紧急探索任务地点吗？";
        Verify(CnRedTravel.IsMenu(route) && CnRedTravel.IsConfirm(prompt,route));
        Verify(!CnRedTravel.IsConfirm(prompt,"前往刻木匠的任务地点"));
        Verify(!CnRedTravel.IsConfirm("确定要提交研究数据吗？"));
        Verify(!CnRedTravel.IsMenu("取消"));
        foreach(var fade in new[]{false,true}){
            var trip=new CnRedTravel();
            bool Check(long time,CnRedTravel.Action expected,bool npc=true,bool site=false,bool busy=false,bool talk=false,bool menu=false,bool yes=false,bool ready=true)
                => trip.Tick(time,npc,site,ready,busy,talk,menu,yes)==expected;
            Verify(Check(0,CnRedTravel.Action.Wait));Verify(Check(400,CnRedTravel.Action.Interact));
            Verify(Check(850,CnRedTravel.Action.Talk,talk:true));Verify(Check(1224,CnRedTravel.Action.Select,menu:true));
            Verify(Check(1377,CnRedTravel.Action.Wait,yes:true));Verify(Check(1574,CnRedTravel.Action.Confirm,yes:true));
            Verify(Check(1700,CnRedTravel.Action.Wait,yes:true));Verify(Check(2543,CnRedTravel.Action.Wait,ready:!fade));
            Verify(Check(2892,CnRedTravel.Action.Wait,menu:true));Verify(Check(2916,CnRedTravel.Action.Wait,yes:true));
            Verify(Check(3100,CnRedTravel.Action.Wait,false,true,busy:true));Verify(Check(4200,CnRedTravel.Action.Wait,false,true,talk:true));
            Verify(Check(5000,CnRedTravel.Action.Wait,false,true));Verify(Check(5799,CnRedTravel.Action.Wait,false,true));
            Verify(Check(5800,CnRedTravel.Action.Arrived,false,true));
        }
        var stuck=new CnRedTravel(0);stuck.Tick(0,true,false,true,false,false,false,false);
        Verify(stuck.Tick(500,true,false,true,true,false,false,true)==CnRedTravel.Action.Confirm);
        foreach (var ms in new long[]{501,1666,2039,2499,3499,3500,4500,10000,30000})
            Verify(stuck.Tick(ms,true,false,true,false,false,false,false)==CnRedTravel.Action.Wait);
        Verify(stuck.Tick(30501,true,false,true,false,false,false,false)==CnRedTravel.Action.Stop);
        var instant=new CnRedTravel(0);
        Verify(instant.Tick(0,true,false,true,false,false,false,false)==CnRedTravel.Action.Interact);
        Verify(instant.Tick(500,true,false,true,true,false,false,true)==CnRedTravel.Action.Confirm);
        Verify(instant.Tick(600,false,true,true,false,false,false,false)==CnRedTravel.Action.Wait);
        Verify(instant.Tick(3499,false,true,true,false,false,false,false)==CnRedTravel.Action.Wait);
        Verify(instant.Tick(3500,false,true,true,false,false,false,false)==CnRedTravel.Action.Wait);
        Verify(instant.Tick(4300,false,true,true,false,false,false,false)==CnRedTravel.Action.Arrived);
        Console.WriteLine($"PASS: {assertions-before} Red Alert travel checks");
    }
}
}
