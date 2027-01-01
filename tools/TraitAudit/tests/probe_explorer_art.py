"""按本机游戏 Def 核对探索图鉴的分类、DLC、图集格数与分辨率，并验证实际 C# 取图逻辑。"""
import json
import re
import struct
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

from combat_probe import ROOT, run

data = Path(sys.argv[1])
# 隔离验证只依赖图鉴绘制源文件，完整工程的登记检查由 BUILD002 负责。
project = ROOT / "source/QING_Traits.csproj"
source, = (project.parent / node.attrib["Include"].replace("\\", "/")
           for node in ET.parse(project).iter("Compile") if "ExplorationJournalArt_" in node.attrib["Include"])
art = source.read_text(encoding="utf-8-sig")
types = ("BiomeDef", "LandmarkDef", "TileMutatorDef")
expected = {}
for file in data.glob("*/Defs/**/*.xml"):
    raw = file.read_bytes()
    if not any(("<" + t).encode() in raw for t in types):
        continue
    for node in ET.fromstring(raw):
        name = node.findtext("defName")
        if node.tag in types and name and node.get("Abstract", "").lower() != "true":
            expected[node.tag, name] = file.relative_to(data).parts[0]

assigned = {}
slots = set()
calls = []
for kind, sheet, columns, pack, body in re.findall(
        r'Register<(\w+)>\("(\w+)", (\d+), Pack\.(\w+),([^;]+)\);', art):
    ids = re.findall(r'"(\w+)"', body)
    cols = int(columns)
    assert len(ids) % cols == 0
    rows = len(ids) // cols
    path = ROOT / "MoreTraits/Textures/UI/ExplorerJournal" / (sheet + ".png")
    width = 128 if kind == "TileMutatorDef" else 256
    with path.open("rb") as f:
        header = f.read(24)
    assert header[:8] == b"\x89PNG\r\n\x1a\n"
    assert struct.unpack(">II", header[16:]) == (width * cols, width * 9 // 16 * rows), path
    for index, name in enumerate(ids):
        assert (kind, name) not in assigned and (sheet, index) not in slots
        assigned[kind, name] = pack
        slots.add((sheet, index))
        calls.append(f'Check(new {kind} {{ defName = {json.dumps(name)} }}, "{pack}", "{sheet}", {index}, {cols}, {rows});')

assert assigned == expected, (expected.items() - assigned.items(), assigned.items() - expected.items())
assert len(slots) == 157
print("PASS 157 distinct slots, definitions, dimensions and DLC ownership")

# 四种加载组合各用独立泛型静态类，避免跨用例复用第一次初始化的图集索引。
run("""
class Def { public string defName; }
class BiomeDef:Def {}
class LandmarkDef:Def {}
class TileMutatorDef:Def {}
record Rect(float x,float y,float width,float height) { public Rect ContractedBy(float x)=>this; }
record Color(float r,float g,float b,float a=1f);
record Texture2D(string name);
static class ModsConfig { public static bool AnomalyActive, OdysseyActive; }
class CachedTexture(string path) {
    public Texture2D Texture { get; } = new(path);
}
static class Widgets {
    public static void DrawBoxSolid(Rect r,Color c){}
    public static void Label(Rect r,string s){}
}
static class GUI {
    public static Texture2D texture;
    public static Rect uv;
    public static void DrawTextureWithTexCoords(Rect r,Texture2D t,Rect u,bool blend){texture=t;uv=u;}
}
""" + art[art.index("internal static class ExplorationJournalArt"):].replace(
    "class ExplorationJournalArt", "class ExplorationJournalArt<Profile>") + """
class Program {
    static void Test<P>(bool a,bool o) {
        ModsConfig.AnomalyActive=a;
        ModsConfig.OdysseyActive=o;
        void Check<T>(T def,string pack,string sheet,int index,int cols,int rows) where T:Def {
            GUI.texture=null;
            ExplorationJournalArt<P>.CardFor(def).Draw(new Rect(0,0,160,90),false);
            bool enabled=pack=="Core" || pack=="Anomaly" && a || pack=="Odyssey" && o;
            if (!enabled) {
                if (GUI.texture!=null) throw new Exception("Inactive: "+def.defName);
                return;
            }
            var uv=GUI.uv;
            if (GUI.texture?.name!="UI/ExplorerJournal/"+sheet ||
                (int)((uv.x+uv.width/2)*cols)!=index%cols ||
                (int)((1-uv.y-uv.height/2)*rows)!=index/cols)
                throw new Exception(def.defName);
        }
        Check(new BiomeDef{defName="ThirdParty"}, "Unknown", "",0,1,1);
""" + "\n".join(calls) + """
    }
    static void Main(){
        Test<int>(false,false); Test<float>(true,false); Test<long>(false,true); Test<byte>(true,true);
        Console.WriteLine("PASS 4 packs, texture requests, UV centers and unknown definitions");
    }
}
""")
