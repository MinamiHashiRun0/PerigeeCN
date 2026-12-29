using ICE;
using ICE.Utilities;
using ICE.Utilities.Cosmic_Helper;

const uint crate=48233;
int assertions=0;
void Check(bool ok){ if(!ok) throw new Exception($"Planning test {assertions+1} failed"); assertions++; }
uint Choose(bool dual=false)=>CnScPlan.Choose(1,dual,out _);
Mission m=new();CosmicHelper.SheetMissionDict[1]=m;
var stock=PlayerHelper.Stock;
void Add(ushort id,uint product,int need,bool pre,params (uint id,byte n)[] costs){
    (pre?m.Crafts_Pre:m.Crafts_Main)[id]=new(product,need);
    ExcelHelper.RecipeSheet!.Rows[id]=new(new(product),costs.Select(x=>new Ref(x.id)).ToList(),costs.Select(x=>x.n).ToList());
}
Check(Choose()==0);
Add(37757,49916,3,false,(crate,1));stock[crate]=3;
Check(Choose()==37757);stock[49916]=2;stock[crate]=1;Check(Choose()==37757);
stock[49916]=3;Check(Choose()==37757);stock[crate]=0;Check(Choose()==0);
CosmicHelper.CurrentLunarMission=2;stock[crate]=3;Check(Choose()==0);CosmicHelper.CurrentLunarMission=1;
m.Crafts_Main.Clear();stock.Clear();Add(36174,48287,2,true,(crate,1));Add(36175,48283,1,false,(48287,2));
stock[crate]=2;Check(Choose()==36174);stock[48287]=1;stock[crate]=1;Check(Choose()==36174);
stock[48287]=2;stock[crate]=0;Check(Choose()==36175);
stock[48287]=0;stock[crate]=1;Check(Choose()==0);
m.Crafts_Main.Clear();m.Crafts_Pre.Clear();stock.Clear();Add(36198,48303,1,false,(crate,1));Add(36197,48302,1,false,(crate,1));Add(36196,48301,1,false,(crate,1));
stock[crate]=2;Check(Choose()==0);stock[crate]=3;Check(Choose()==36198);
stock[48303]=1;stock[crate]=2;Check(Choose()==36197);stock[48302]=1;stock[crate]=1;Check(Choose()==36196);
ExcelHelper.ToDoSheet!.Rows[1]=new([new(123,new(new(48302)))],[2]);Check(Choose()==0);stock[crate]=2;Check(Choose()==36197);
ExcelHelper.ToDoSheet.Rows.Clear();m.Crafts_Main.Clear();stock.Clear();Add(36669,46858,3,false,(48648,9),(crate,1));
Check(CnScPlan.Choose(1,true,out string why)==0 && why.StartsWith("材料不足"));stock[crate]=1;
Check(CnScPlan.Choose(1,true,out why)==0 && why.StartsWith("缺采集材料"));stock[48648]=9;Check(Choose(true)==36669);
stock[46858]=3;stock[48648]=0;Check(CnScPlan.Choose(1,true,out why)==0 && why.StartsWith("缺采集材料"));
PlayerHelper.Fault=true;Check(CnScPlan.Choose(1,true,out why)==0 && why.StartsWith("库存未就绪"));
Console.WriteLine($"PASS: {assertions} SC recipe planning checks");

namespace ICE.Utilities {
    record Ref(uint RowId);
    record ItemInfo(Ref Item);
    record ItemRef(uint RowId,ItemInfo Value);
    record Todo(List<ItemRef> RequiredItem,List<int> RequiredItemQuantity);
    record Recipe(Ref ItemResult,List<Ref> Ingredient,List<byte> AmountIngredient,byte AmountResult=1);
    class Sheet<T>{public Dictionary<uint,T> Rows=new();public bool TryGetRow(uint k,out T item)=>Rows.TryGetValue(k,out item!);}
    static class ExcelHelper{public static Sheet<Todo>? ToDoSheet=new();public static Sheet<Recipe>? RecipeSheet=new();}
    static class PlayerHelper{public static bool Fault;public static Dictionary<uint,int> Stock=new();public static bool GetItemCount(uint k,out int count){count=Stock.GetValueOrDefault(k);return !Fault;}}
}
namespace ICE.Utilities.Cosmic_Helper {
    record Craft(uint ItemId,int RequiredAmount);
    class Mission{public Dictionary<ushort,Craft> Crafts_Main=new(),Crafts_Pre=new();public uint ToDoId=1;}
    static class CosmicHelper{public static uint CurrentLunarMission=1;public static Dictionary<uint,Mission> SheetMissionDict=new();}
}
