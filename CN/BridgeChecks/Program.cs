using Dalamud.Plugin;
using PerigeeCnBridge;
var pi=new IDalamudPluginInterface();
var calls=new List<string>();
void Assert(bool ok){if(!ok)throw new Exception("Bridge check failed");}
var g=pi.gates;
g["PerigeeCN.IsRunning"]=(Func<bool>)(()=>true);
g["PerigeeCN.CurrentState"]=(Func<string>)(()=>"Fish");
g["PerigeeCN.CurrentMission"]=(Func<uint>)(()=>123u);
foreach(var k in new[]{"Enable","Disable","ClearAllMissions"})g["PerigeeCN."+k]=(Action)(()=>calls.Add(k));
foreach(var k in new[]{"AddMissions","RemoveMissions","OnlyMissions","ToggleMissions"})g["PerigeeCN."+k]=(Action<HashSet<uint>>)(v=>{Assert(v.SetEquals([123u]));calls.Add(k);});
g["PerigeeCN.FlagMissionArea"]=(Action<uint>)(v=>{Assert(v==123);calls.Add("FlagMissionArea");});
g["PerigeeCN.ChangeSetting"]=(Action<string,bool>)((s,b)=>{Assert(s=="x"&&b);calls.Add("ChangeSetting");});
g["PerigeeCN.ChangeSettingAmount"]=(Action<string,int>)((s,n)=>{Assert(s=="y"&&n==3);calls.Add("ChangeSettingAmount");});
using(var bridge=new Bridge(pi)){
 Assert(g.Count==26 && (bool)g["ICE.IsRunning"].DynamicInvoke()! && (string)g["ICE.CurrentState"].DynamicInvoke()! == "Fish" && (uint)g["ICE.CurrentMission"].DynamicInvoke()! ==123);
 foreach(var (k,f) in g.Where(x=>x.Key.StartsWith("ICE.")&&x.Value.Method.ReturnType==typeof(void))){
  object[] args1=k switch {"ICE.ChangeSetting"=>["x",true],"ICE.ChangeSettingAmount"=>["y",3],"ICE.FlagMissionArea"=>[123u],_=>f.Method.GetParameters().Length==0?[]:[new HashSet<uint>{123u}]};
  f.DynamicInvoke(args1);Assert(calls.Last()==k[4..]);
 }
 Assert(calls.Count==10);g.Remove("PerigeeCN.IsRunning");Assert(!(bool)g["ICE.IsRunning"].DynamicInvoke()!);
}
Assert(g.Count==12);g["ICE.Disable"]=(Action)(()=>{});
try{using var b=new Bridge(pi);Assert(false);}catch(InvalidOperationException){}
Assert(g.Count==13 && g.ContainsKey("ICE.Disable"));Console.WriteLine("PASS 13 forwards, provider loss, disposal, conflict rollback");
namespace Dalamud.Plugin.Ipc { public interface ICallGateSubscriber{bool HasAction{get;}bool HasFunction{get;}} }
namespace Dalamud.Plugin {
 public interface IDalamudPlugin:IDisposable{}
 public record Plugin(bool IsLoaded,string Name,string InternalName,bool IsDev);
 public class IDalamudPluginInterface {
  public Dictionary<string,Delegate> gates=new(); public Plugin[] InstalledPlugins=[];
  public Gate<T> GetIpcSubscriber<T>(string n)=>new(gates,n);public Gate<T> GetIpcProvider<T>(string n)=>new(gates,n);
  public Gate1<T> GetIpcSubscriber<T,R>(string n)=>new(gates,n);public Gate1<T> GetIpcProvider<T,R>(string n)=>new(gates,n);
  public Gate2<T,U> GetIpcSubscriber<T,U,R>(string n)=>new(gates,n);public Gate2<T,U> GetIpcProvider<T,U,R>(string n)=>new(gates,n);
 }
 public class Base(Dictionary<string,Delegate> g,string n):Ipc.ICallGateSubscriber{
  public bool HasAction=>g.TryGetValue(n,out var f)&&f.Method.ReturnType==typeof(void);public bool HasFunction=>g.ContainsKey(n)&&!HasAction;
  public void UnregisterAction()=>g.Remove(n);public void UnregisterFunc()=>g.Remove(n);
 }
 public class Gate<T>(Dictionary<string,Delegate> g,string n):Base(g,n){public void RegisterFunc(Func<T> f)=>g.Add(n,f);public T InvokeFunc()=>((Func<T>)g[n])();public void RegisterAction(Action f)=>g.Add(n,f);public void InvokeAction()=>((Action)g[n])();}
 public class Gate1<T>(Dictionary<string,Delegate> g,string n):Base(g,n){public void RegisterAction(Action<T> f)=>g.Add(n,f);public void InvokeAction(T x)=>((Action<T>)g[n])(x);}
 public class Gate2<T,U>(Dictionary<string,Delegate> g,string n):Base(g,n){public void RegisterAction(Action<T,U> f)=>g.Add(n,f);public void InvokeAction(T x,U y)=>((Action<T,U>)g[n])(x,y);}
}
