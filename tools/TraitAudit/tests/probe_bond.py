"""隔离调用当前源码中的羁绊分配方法。用对象身份模拟 Pawn。"""
from pathlib import Path
import subprocess
import tempfile

root = Path(__file__).resolve().parents[3]
source = next((root / "source").glob("3*/**/GlobalBondScanCache_*.cs"))
text = source.read_text(encoding="utf-8-sig")
start = text.index("private static MultiTraitResult ComputeMultiTraitResult(")
end = text.index("#endregion", start)
scan_start = text.index("for (int t = 0; t < allTraits.Count; t++)")
scan_end = text.index("entry.ScanTick = currentTick;", scan_start)
scan_loop = text[scan_start:scan_end].rstrip()
scan_loop = scan_loop[:scan_loop.rfind("}")]
code = """
using System;
using System.Collections.Generic;
class Probe {
    class Pawn {}
    record Def(string defName);
    record Trait(Def def, bool Suppressed);
    record ScanEntry : MapCacheEntry {
        public ScanEntry() : base(new Dictionary<string,List<Pawn>>()) {}
        public readonly Dictionary<string,int> TraitCounts = new();
    }
    static int CountActive(Pawn pawn, List<Trait> allTraits) {
        var entry = new ScanEntry();
""" + scan_loop + """
        return entry.TraitCounts.TryGetValue("QING_CDYS", out int count) ? count : 0;
    }
    record MapCacheEntry(Dictionary<string,List<Pawn>> TraitPawnLists);
    record MultiTraitResult(int Count, Dictionary<string,bool> Flags);
    static readonly Dictionary<Pawn,string> assignedPawnsBuffer = [];
    static readonly HashSet<Pawn> visitedPawnsBuffer = [];
""" + text[start:end] + """
    static void Main() {
        Pawn x = new(), y = new(), z = new();
        List<string> traits = ["QING_CDYS","QING_FKHX","QING_CZHX"];
        foreach (bool reversed in new[] {false,true}) {
            MapCacheEntry entry = new(new() {
                [traits[0]]=reversed ? [y,x] : [x,y],
                [traits[1]]=[x], [traits[2]]=[z]
            });
            foreach (var order in new[] {
                new List<string> {traits[0],traits[1],traits[2]},
                new List<string> {traits[0],traits[2],traits[1]},
                new List<string> {traits[1],traits[0],traits[2]},
                new List<string> {traits[1],traits[2],traits[0]},
                new List<string> {traits[2],traits[0],traits[1]},
                new List<string> {traits[2],traits[1],traits[0]}
            }) {
                var result = ComputeMultiTraitResult(entry,order);
                if (result.Count != 3) throw new Exception("expected three members");
            }
            entry.TraitPawnLists[traits[1]].Clear();
            if (ComputeMultiTraitResult(entry, traits).Count != 2)
                throw new Exception("expected two active members");
            entry.TraitPawnLists[traits[1]].Add(x);
            if (ComputeMultiTraitResult(entry, traits).Count != 3)
                throw new Exception("expected three restored members");
            if (assignedPawnsBuffer.Count != 0 || visitedPawnsBuffer.Count != 0)
                throw new Exception("buffer not empty");
        }
        var one = new MapCacheEntry(new() { [traits[0]] = [x], [traits[1]] = [x] });
        var tied = ComputeMultiTraitResult(one, traits);
        if (tied.Count != 1 || !tied.Flags[traits[0]] || tied.Flags[traits[1]])
            throw new Exception("stable trait priority failed");
        Def traitDef = new(traits[0]);
        if (CountActive(x, [new(traitDef, true)]) != 0 ||
            CountActive(x, [new(traitDef, true), new(traitDef, false), new(traitDef, false)]) != 1)
            throw new Exception("suppressed trait filtering or duplicate handling failed");
        Console.WriteLine("12 permutations; priority, suppression, restoration and deduplication passed");
    }
}
"""
with tempfile.TemporaryDirectory(prefix="QingBondProbe") as temp:
    work = Path(temp)
    (work / "Probe.cs").write_text(code, encoding="utf-8")
    (work / "Probe.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
        '<TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>'
        '<NuGetAudit>false</NuGetAudit></PropertyGroup></Project>', encoding="utf-8")
    subprocess.run(["dotnet","run","--project","Probe.csproj","-c","Release"],cwd=work,check=True)
