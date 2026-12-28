"""编译实际筛选器、成果补丁方法与计数分流，使用替身模拟原版重置及延迟枚举。"""
from pathlib import Path
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source


def block(code, signature):
    start = code.index(signature)
    depth = 0
    for i in range(code.index("{", start), len(code)):
        depth += (code[i] == "{") - (code[i] == "}")
        if depth == 0:
            return code[start:i+1]
    raise ValueError(signature)


STUBS = r"""
#nullable disable
using System;
using System.Linq;
using System.Collections.Generic;
using QING_Traits.EventSystem;
namespace Verse {}
namespace RimWorld {}
public class ThingCategoryDef {}
public class ThingDef {
    public ThingCategoryDef category;
    public bool IsWithinCategory(ThingCategoryDef c) => c == category;
}
public enum QualityCategory { Normal, Excellent, Legendary }
public class RecipeDef {}
class Thing {
    public ThingDef def, Stuff;
    public int stackCount=1;
    public QualityCategory? quality;
    public float MarketValue;
    public bool TryGetQuality(out QualityCategory v) { v=quality??default; return quality.HasValue; }
}
enum TradeAction { None, PlayerSells, PlayerBuys }
record Tradeable(ThingDef ThingDef, TradeAction ActionToDo, int CountToTransfer, float price,
    bool IsCurrency=false, bool IsFavor=false) {
    public float GetPriceFor(TradeAction action) => price;
}
class TradeDeal { public List<Tradeable> AllTradeables=[]; }
class Pawn { public Pawn health => this; public Pawn hediffSet => this; }
class TradeSession { public static Pawn playerNegotiator=new(); public static bool giftMode; }
class ResultCounters { public static bool Trade=true, Craft=true; }
enum QING_EventTriggerNodeType { CraftResult, TradeResult, TradeCompleted }
enum CounterType { Craft, Trade, Kill }
class LogUtil { public static void Error(string error) => throw new Exception(error); }
class Props {
    public CounterType counterType;
    public TradeResultFilter tradeResult;
    public CraftResultFilter craftResult;
}
class HediffComp_QING_EventCounter {
    public Props Props=new();
    public int value;
    public bool IsValidKillTarget(Pawn p)=>true;
    public void OnEventTriggered(float delta)=>value++;
    public void AdvanceCounter(float delta,int units)=>value+=units;
}
class Qing_EventCounterCache {
    public static List<HediffComp_QING_EventCounter> list=[];
    public static List<HediffComp_QING_EventCounter> GetCounters(Pawn p)=>list;
}
class Qing_EventDispatch {
    public static void NotifyCounter(Pawn pawn,CounterType type)=>PawnCounterEventHandler.ApplyCounter(pawn,type,1);
}
class PawnCounterEventHandler {
COUNTERS
}
class Probe {
    static int checks, completed, craftEvents, tradeEvents;
    static List<int> nodes=[];
    static List<int> GetNodes(QING_EventTriggerNodeType type)=>nodes;
    static void TriggerSingle(QING_EventTriggerNodeType type, Pawn p)=>completed++;
    static void TriggerNodesCore(QING_EventTriggerNodeType type,object list,Pawn p,
        TradeLine[] trade=null, CraftOutcome craft=default) {
        if (trade!=null) tradeEvents++;
        if (craft.Product!=null) craftEvents++;
    }
    static void Check(bool ok) { if(!ok) throw new Exception("failed "+(checks+1)); checks++; }
PATCHES
    static void Main() {
        var pawn=TradeSession.playerNegotiator;
        ThingDef metal=new(), wood=new(), sword=new(){category=new()}, silver=new();
        Thing item=new(){def=sword,Stuff=metal,MarketValue=350,stackCount=3,quality=QualityCategory.Excellent};
        RecipeDef recipe=new();
        List<Thing> inputs=[new(){def=metal},new(){def=wood}];
        var cf=new CraftResultFilter{recipeDef=recipe,productDef=sword,productCategory=sword.category,
            madeFrom=metal,ingredients=[wood,metal],minQuality=QualityCategory.Excellent,
            minMarketValue=350,minStackCount=3,countItems=true};
        Check(cf.Units(new(recipe,item,inputs))==3);
        Check(cf.Units(new(recipe,item,[inputs[0]]))==0);
        Check(cf.Units(new(new(),item,inputs))==0);
        item.quality=null;
        Check(cf.Units(new(recipe,item,inputs))==0);
        item.quality=QualityCategory.Excellent;
        int enumerations=0;
        IEnumerable<Thing> Produce(){enumerations++;yield return item;yield return new(){def=wood};}
        var untouched=Produce();
        Check(ReferenceEquals(Observe(untouched,pawn,recipe,inputs),untouched));
        var craft=new HediffComp_QING_EventCounter{Props=new(){counterType=CounterType.Craft,craftResult=cf}};
        var old=new HediffComp_QING_EventCounter{Props=new(){counterType=CounterType.Craft}};
        Qing_EventCounterCache.list=[craft,old];
        nodes.Add(1);
        var output=Observe(Produce(),pawn,recipe,inputs);
        Check(enumerations==0);
        var made=output.ToList();
        Check(enumerations==1 && made.Count==2 && made[0]==item && craftEvents==2);
        PawnCounterEventHandler.ApplyCounter(pawn,CounterType.Craft,1);
        Check(craft.value==3 && old.value==1);
        TradeDeal deal=new(){AllTradeables=[
            new(sword,TradeAction.PlayerSells,-2,10),
            new(sword,TradeAction.PlayerSells,-3,20),
            new(wood,TradeAction.PlayerBuys,2,5),
            new(silver,TradeAction.PlayerBuys,70,1,true),
            new(metal,TradeAction.None,0,30)]};
        var tf=new TradeResultFilter{minSold=5,minBought=2,minKinds=2,minNetIncome=70,measure=TradeMeasure.Sales};
        var filtered=new HediffComp_QING_EventCounter{Props=new(){counterType=CounterType.Trade,tradeResult=tf}};
        var basic=new HediffComp_QING_EventCounter{Props=new(){counterType=CounterType.Trade}};
        Qing_EventCounterCache.list=[filtered,basic];
        TradeSession.giftMode=true;
        Prefix(deal,out var gift);
        TradeSession.giftMode=false;
        Postfix(true,true,true,gift);
        Prefix(deal,out var state);
        deal.AllTradeables.Clear();
        Postfix(true,false,false,state);
        Postfix(true,true,false,state);
        Postfix(false,true,true,state);
        Check(completed==0 && basic.value==0 && filtered.value==0 && tradeEvents==0);
        Check(state.Lines.Length==3);
        Check(new TradeResultFilter{measure=TradeMeasure.Kinds}.Units(state.Lines)==2);
        Check(new TradeResultFilter{measure=TradeMeasure.NetIncome}.Units(state.Lines)==70);
        Check(new TradeResultFilter{itemCategory=sword.category,measure=TradeMeasure.Sold}.Units(state.Lines)==5);
        Check(new TradeResultFilter{itemDef=metal}.Units(state.Lines)==0);
        Check(new TradeResultFilter{minSales=81}.Units(state.Lines)==0);
        Postfix(true,true,true,state);
        Check(completed==1 && basic.value==1 && filtered.value==80 && tradeEvents==1);
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) { tf.Units(state.Lines); cf.Units(new(recipe,item,inputs)); }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes==0);
        Console.WriteLine($"PASS {checks} assertions, 20000 filter calls: {bytes} bytes");
    }
}
"""

patch = read_source("PatchManager_EventTriggerNodes_*.cs")
counter = read_source("PawnCounterEvent_*.cs")
trade = patch[patch.index("internal static class NodePatch_TradeCompleted"):]
methods = [block(trade, sig) for sig in ("public static void Prefix(", "public static void Postfix(",
           "public static IEnumerable<Thing> Observe(", "private static IEnumerable<Thing> Forward(")]
counters = [block(counter, sig) for sig in ("internal static bool HasResultCounter(",
            "internal static void ApplyResult(", "internal static void ApplyCounter(")]
with tempfile.TemporaryDirectory() as folder:
    root = Path(folder)
    for prefix in ("TradeResultFilter", "CraftResultFilter"):
        (root / (prefix + ".cs")).write_text(read_source(prefix + "_*.cs"), encoding="utf8")
    (root / "Program.cs").write_text(STUBS.replace("COUNTERS", "\n".join(counters))
                                    .replace("PATCHES", "\n".join(methods)), encoding="utf8")
    (root / "Probe.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
        '<OutputType>Exe</OutputType></PropertyGroup></Project>', encoding="utf8")
    subprocess.run(["dotnet", "run", "-c", "Release", "--project", "Probe.csproj"], cwd=root, check=True)
