"""元气专项：提取真实地图刷新逻辑，用可拒绝授予的替身验证重试、顺序和缓冲生命周期。"""
from pathlib import Path
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source


def production():
    src = read_source("GameComponent_YQ_*.cs")
    start = src.index("private void CheckMapForVitalityAura")
    end = src.index("#endregion", start)
    radius = src.index("private const float AURA_RANGE")
    return src[radius:src.index(";", radius) + 1] + "\n" + src[start:end]


# 此处仅隔离游戏对象。Harmony 补丁发现、真实记忆合并和气泡阈值由独立游戏测试覆盖。
STUBS = """#:property Nullable=annotations
#:property PublishAot=false
using System;
using System.Collections.Generic;

record struct IntVec3(int x) {
    public int LengthHorizontalSquared => x*x;
    public static IntVec3 operator -(IntVec3 a, IntVec3 b) => new(a.x-b.x);
}
class Map {
    public Map mapPawns => this;
    public List<Pawn> FreeColonistsSpawned = [], PrisonersOfColonySpawned = [];
}
class Pawn(int x, bool active = false) {
    public bool source = active, Dead = false, Spawned = true;
    public IntVec3 Position = new(x);
    public Pawn needs => this;
    public Pawn mood => this;
    public Pawn thoughts => this;
    public Handler memories = new();
}
class Memory(Pawn source) { public Pawn otherPawn = source; public int age; }
class Handler {
    public Memory current;
    public int calls, reads;
    public Pawn reject;
    public Action nested;
    public Memory GetFirstMemoryOfDef(object def) { reads++; return current; }
    public void TryGainMemory(object def, Pawn source) {
        calls++;
        if (reject == source) return;
        var f = nested; nested = null; f?.Invoke();
        (current ??= new Memory(source)).age = 0;
    }
}
static class QING_TraitCache { public static bool HasTrait(Pawn p, string name) => p.source && name == "QING_YQ"; }
static class LogUtil { public static void ErrorOnce(string text, int id) => throw new Exception(text); }
class Probe {
    readonly List<Pawn> relevantPawnsBuffer = [];
    readonly object vitalityAuraDef = new();
    bool bufferInUse, canMerge = true;
    static bool IsSimpleAura(object def) => true;
"""

CHECKS = """
    static void Check(bool ok, string key) { if (!ok) throw new Exception(key); }
    static void Main() {
        var probe = new Probe();
        var a = new Pawn(5,true); var b = new Pawn(-5,true); var c = new Pawn(3,true);
        var t = new Pawn(0); var h = t.memories;
        var map = new Map { FreeColonistsSpawned = [a,t], PrisonersOfColonySpawned = [b,c] };
        void Refresh() {
            h.calls = h.reads = 0;
            probe.CheckMapForVitalityAura(map);
            Check(!probe.bufferInUse && probe.relevantPawnsBuffer.Count == 0,"release");
        }
        Refresh(); Check(h.calls==1 && h.current.otherPawn==a,"first eligible, inclusive radius");
        h.current.age=150; a.source=false;
        Refresh(); Check(h.calls==1 && h.current.otherPawn==a && h.current.age==0,"retain first source");
        Refresh(); Check(h.calls==2,"zero age is ambiguous");
        a.source=true; h.reject=a; h.current.age=450;
        Refresh(); Check(h.calls==2 && h.current.age==0,"blocked renewal retries");
        h.current=null;
        Refresh(); Check(h.calls==2 && h.current.otherPawn==b,"blocked first grant retries");
        h.reject=null; probe.canMerge=false;
        Refresh(); Check(h.calls==3 && h.reads==0,"foreign callbacks see every source");
        probe.canMerge=true; b.Dead=true; c.Spawned=false;
        Refresh(); Check(h.calls==1 && h.reads==0,"single source");
        a.Position=new(6);
        Refresh(); Check(h.calls==0,"outside");
        a.Position=new(5); b.Dead=false; c.Spawned=true;
        var u=new Pawn(0); var second=new Map { FreeColonistsSpawned=[u,new Pawn(1,true),new Pawn(2,true)] };
        h.current=null; h.nested=()=>probe.CheckMapForVitalityAura(second);
        Refresh(); Check(h.calls==1 && u.memories.calls==2,"nested fallback");
        u.memories.current.age=150;
        probe.CheckMapForVitalityAura(second);
        Check(u.memories.calls==3,"next map has independent marks");
        for(int i=0;i<100;i++){ h.current.age=150; Refresh(); }
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1000;i++){ h.current.age=150; Refresh(); }
        Check(GC.GetAllocatedBytesForCurrentThread()==start,"warm scan allocation");
        Console.WriteLine("PASS vitality: retries, source, zero age, fallback, radius, nested maps, warm buffers");
    }
}
"""


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        file = Path(tmp) / "Vitality.cs"
        file.write_text(STUBS + production() + CHECKS, encoding="utf-8")
        subprocess.run(["dotnet", "run", "--file", str(file), "-c", "Release"], cwd=tmp, check=True)
