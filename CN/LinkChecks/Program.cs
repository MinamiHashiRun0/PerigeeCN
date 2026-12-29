using ICE;
using ECommons.Reflection;

var count = 0;
void Verify(bool ok) { if (!ok) throw new Exception($"Failed #{count+1}"); count++; }
var a = new Fake();
DalamudReflector.Value = new Plugin(a);
Verify(!CnScLink.Ready(0,out _));
Verify(!a.AutoPress);
Verify(CnScLink.Ready(0,out _,false));
a.AutoPress = true;
Verify(!CnScLink.Ready(0,out _,false));
Verify(CnScLink.Ready(0,out _));
Verify(!CnScLink.Ready(468,out _));
Verify(CnScLink.Ready(36633,out _));
Verify(CnScLink.SetDelay(0, out _) && a.IntervalMs==0);
Verify(CnScLink.SetDelay(3000, out _) && a.IntervalMs==3000);
Verify(CnScLink.SetDelay(10000, out _) && a.IntervalMs==10000);
Verify(!CnScLink.SetDelay(10001,out _) && a.IntervalMs==10000);
Verify(CnScLink.SetDelay(-1,out _) && a.IntervalMs==500);
Verify(CnScLink.SetDelay(800,out _));
a.IntervalMs=610;
Verify(!CnScLink.SetDelay(800,out _));
CnScLink.Restore();
Verify(a.IntervalMs==610);
Verify(CnScLink.SetDelay(300,out _));
var b=new Fake{AutoPress=true, IntervalMs=230};
DalamudReflector.Value = new Plugin(b);
Verify(CnScLink.SetDelay(0,out _) && b.IntervalMs==0 && a.IntervalMs==610);
CnScLink.Restore();
Verify(b.IntervalMs==230);
Verify(CnScLink.Advice().Contains("闲静"));
b.AutoPress=false;
Verify(CnScLink.Next(36633,1,out var act,out var seq,out _) && act==100394 && seq==0);
Verify(!CnScLink.Next(36634,1,out _,out _,out _));
Verify(!CnScLink.Next(36633,2,out _,out _,out _));
var live=((Plugin)DalamudReflector.Value).Live;
live.Waiting=true; Verify(!CnScLink.Next(36633,1,out _,out _,out _));
live.Waiting=false; live.Steps.Add(1); Verify(CnScLink.Next(36633,1,out _,out seq,out _) && seq==1);
live.DataMismatch=true;Verify(!CnScLink.Next(36633,1,out _,out _,out var error) && error.Length>0);
live.DataMismatch=false;live.Unexplained=1;Verify(!CnScLink.Next(36633,1,out _,out _,out _));
var snap=new CnScLink.Snapshot(100,200,30,400,1);
bool TrySync(long now)=>CnScLink.Next(36633,1,out _,out _,out _,snap,now);
Verify(!TrySync(0)); Verify(!TrySync(349)); Verify(TrySync(350));
live.State.CP--; Verify(!TrySync(400)); live.State.CP++; Verify(!TrySync(500));
live.State.Condition++;Verify(!TrySync(900));live.State.Condition--;Verify(!TrySync(950));Verify(TrySync(1300));
live.State.Progress++;Verify(!TrySync(1400));live.State.Progress--;
live.State.Quality++;Verify(!TrySync(1800));live.State.Quality--;
live.State.Durability--;Verify(!TrySync(2200));live.State.Durability++;
live.State.Step++;Verify(!TrySync(2600));live.State.Step--;
Verify(!TrySync(2700));Verify(TrySync(3050));CnScLink.ResetSync();Verify(!TrySync(4000));
live.DataMismatch=true; Verify(!TrySync(4500));live.DataMismatch=false;
live.Unexplained=0;b.AutoPress=true;Verify(!CnScLink.Next(36633,1,out _,out _,out _));
C.ScNative=false; C.ScManageAutoPress=true;
Verify(CnScLink.CanStart(out _) && b.AutoPress);
Verify(CnScLink.BeginPress(out _) && !b.AutoPress);
Verify(CnScLink.BeginPress(out _) && ((Plugin)DalamudReflector.Value).Resets==1);
CnScLink.Restore();Verify(CnScLink.ManagingPress && !b.AutoPress);
CnScLink.EndPress(true);Verify(!b.AutoPress && CnScLink.ManagingPress);
CnScLink.EndPress(false);Verify(b.AutoPress && !CnScLink.ManagingPress);
Verify(((Plugin)DalamudReflector.Value).Resets==2 && b.IntervalMs==230);
b.AutoPress=false; C.ScNative=true;Verify(CnScLink.BeginPress(out _) && b.AutoPress);
CnScLink.EndPress(false);Verify(!b.AutoPress);
Verify(CnScLink.BeginPress(out _));b.AutoPress=false;Verify(!CnScLink.BeginPress(out _) && !b.AutoPress);
CnScLink.EndPress(false);Verify(!b.AutoPress);
Verify(CnScLink.BeginPress(out _));DalamudReflector.Value=new Plugin(a);a.AutoPress=true;
CnScLink.EndPress(false);Verify(a.AutoPress);
C.ScManageAutoPress=false;C.ScNative=false;Verify(!CnScLink.CanStart(out _) && a.AutoPress);
DalamudReflector.Value=null;
Verify(!CnScLink.Ready(0,out _));
Verify(!CnScLink.SetDelay(50,out _));
Console.WriteLine($"PASS {count} SC link checks");

sealed class Fake { public bool AutoPress {get;set;} public int IntervalMs {get;set;}=500; }
sealed class Pilot { public int Count; public void Reset()=>Count++; }
sealed class Plugin(Fake settings) { private readonly Fake _settings = settings; private readonly Pilot _auto=new(); public int Resets=>_auto.Count; private readonly LiveState _live=new(); public LiveState Live=>_live; }
sealed class FakeState {public int Progress=100, Quality=200, Durability=30, CP=400, Condition=1, Step=1;}
sealed class LiveState { public FakeState State{get;}=new(); public bool Waiting{get;set;} public int Unexplained{get;set;} public bool DataMismatch{get;set;} public List<int> Steps{get;}=new(); }
namespace ECommons.Reflection {
    static class DalamudReflector {
        public static object? Value;
        public static bool TryGetDalamudPlugin(string name,out object? obj,bool quiet,bool ignoreCache){obj=Value;return obj!=null;}
    }
}
namespace ICE {
    static class C { public static bool ScNative = true; public static bool ScManageAutoPress; }
    static class Svc {
        public static Api PluginInterface=new();
        public static Api Log=PluginInterface;
    }
    class Api {
        public void Info(string message) {}
        public void Warning(string message) => throw new Exception(message);
        public Gate<T> GetIpcSubscriber<T>(string name) => new(name);
        public Gate<R> GetIpcSubscriber<T,R>(string name) => new(name);
    }
    class Gate<T>(string name) {
        public bool HasFunction=>true;
        public T InvokeFunc(uint recipe=0) => (T)(object)(name switch {
            "SirenCraft.ApiVersion" => (object)1,
            "SirenCraft.IsReady" => true,
            "SirenCraft.CanSolve" => recipe==36633,
            "SirenCraft.GetAdvice" => "{\"ok\":true,\"recipe\":36633,\"step\":1,\"actionId\":100394,\"name\":\"闲静\",\"chance\":0.8,\"seconds\":99}",
            "SirenCraft.GetNextAction" => 100394u,
            _ => throw new Exception(name)
        });
    }
}
