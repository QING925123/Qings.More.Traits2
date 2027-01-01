"""按功能选择离线回归，或单独核验两份隔离游戏实验。不会自动启动游戏。"""
import argparse
import re
import struct
import subprocess
import sys
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
PROFILES = {
    "effects": ("AbilityFx", "Waylith", "Performance"),
    "shader": ("Waylith", "AbilityFx", "Settings"),
    "interface": ("Waylith", "Results", "Settings"),
    "radius": ("Waylith", "Hediff", "Conditions", "Performance"),
    "ability": ("AbilityBinding", "AbilityFx", "Waylith"),
}


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def png_size(path):
    with path.open("rb") as stream:
        header = stream.read(24)
    require(len(header) == 24 and header.startswith(b"\x89PNG\r\n\x1a\n") and
            header[12:16] == b"IHDR", f"PNG 文件头无效 {path}")
    size = struct.unpack(">II", header[16:])
    require(min(size) > 0, f"图片尺寸无效 {path}")
    return size


def resources(mod):
    """限定项目 Map/Transparent 管线，不把其他管线误判成水晶护盾。"""
    branch = mod / "1.7"
    defs = {}
    for path in sorted((branch / "Defs/ShaderDefs").rglob("*.xml")):
        for node in ET.parse(path).getroot():
            if node.tag not in ("ShaderDef", "ShaderTypeDef"):
                continue
            key = node.tag, node.findtext("defName")
            require(key[1] and key not in defs, f"重复或空定义 {path} {key}")
            defs[key] = node
    crystal = "QING_FxCrystalShield"
    require(("ShaderDef", crystal) in defs, "缺少残晶屏障 ShaderDef")
    sources = {}
    for (kind, name), node in defs.items():
        if kind != "ShaderDef":
            continue
        program = node.find("shaderProgram")
        if name != crystal and (program is None or program.findtext("vertexShaderFileName") != "Transparent.vert.glsl"):
            continue
        require(program is not None and program.findtext("vertexShaderFileName") == "Transparent.vert.glsl",
                f"{name} 顶点程序不匹配")
        require(re.fullmatch(r"QING_\w+", name), f"非法名称 {name}")
        target = defs.get(("ShaderTypeDef", name+"Type"))
        require(target is not None and target.findtext("shaderPath") == "Map/"+name, f"{name} 材质路径不匹配")
        file = name + ".frag.glsl"
        require(program.findtext("fragmentShaderFileName") == file, f"{name} 片元文件名不匹配")
        path = branch / "Shaders/Map" / file
        require(file in {p.name for p in path.parent.iterdir()}, f"缺少同名片元程序 {path}")
        src = re.sub(r"/\*.*?\*/|//[^\n]*", "", path.read_text("utf-8-sig"), flags=re.S)
        require(re.search(r"\bvoid\s+main\s*\(", src), f"{name} 缺少入口")
        sources[name] = src
    config = defs["ShaderDef", crystal].find("shaderProgram")
    require(config.findtext("transparent") == "true" and config.findtext("depthWrite") == "false",
            "护盾透明或深度写入设置异常")
    for key, kind in {"_State": "vec4", "_Batched": "float", "_Detail": "float",
                      "_Tick": "float", "_Seconds": "float"}.items():
        require(re.search(rf"\b{kind}\s+{key}\s*;", sources[crystal]), f"护盾缺少 {kind} {key}")
    shields = ET.parse(branch / "Defs/HediffDefs/QING_ShieldHediffs.xml")
    paths = set()
    for hediff in shields.getroot():
        for comp in hediff.findall("./comps/li"):
            if comp.findtext("useCrystalShader", "").lower() != "true":
                continue
            rel = comp.findtext("shieldGraphicPath", "")
            require(re.fullmatch(r"[\w/-]+", rel) and not rel.startswith("/"), "回退贴图路径无效")
            path = mod / "Textures" / (rel+".png")
            if path not in paths:
                png_size(path)
                paths.add(path)
    require(paths, "未找到水晶护盾回退贴图")
    return len(sources), len(paths)


def evidence(folder, broken):
    """只验证显式指定的证据目录，避免拿旧的成功日志替代本次失败。"""
    profile = folder / "profile"
    log = (profile / "check.txt").read_text("utf-8-sig").strip().splitlines()
    mode = f"ready={not broken} failed={broken}"
    require(log and re.fullmatch(r"\d+ done", log[-1]), f"{folder} 实验未完成")
    pattern = [r"\d+ added 20", r"\d+ "+mode,
               r"\d+ absorbed 20->18 injury=0 hit=(\d+) now=\1", r"\d+ partial remaining=2 energy=0"]
    pos = -1
    for expr in pattern:
        hits = [i for i, line in enumerate(log) if re.fullmatch(expr, line)]
        require(len(hits) == 1 and hits[0] > pos, f"{folder} 状态缺失、重复或乱序 {expr}")
        pos = hits[0]
    require("Substituting magenta fallback" not in (folder/"out.log").read_text("utf8", errors="replace"),
            f"{folder} 引擎回退洋红")
    if not broken:
        require(any(re.fullmatch(r"\d+ batch bytes=\d+", line) for line in log), "缺少合批采样")
    sizes = {png_size(profile/f"proof-{i}.png") for i in range(6) if i != 4 or not broken}
    require(len(sizes) == 1, f"{folder} 截图尺寸变化")
    return sizes.pop()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    choice = parser.add_mutually_exclusive_group(required=True)
    choice.add_argument("--profile", nargs="+", choices=PROFILES)
    choice.add_argument("--evidence", nargs=2, type=Path, metavar=("NORMAL", "BROKEN"))
    choice.add_argument("--resources", action="store_true")
    parser.add_argument("--plan", action="store_true")
    parser.add_argument("--data", type=Path)
    args = parser.parse_args()
    if not args.profile and (args.plan or args.data):
        parser.error("--plan 和 --data 仅用于 --profile")
    if args.profile:
        names = dict.fromkeys(p for key in args.profile for p in PROFILES[key])
        cmd = ["powershell", "-NoProfile", "-File", str(ROOT / "tools/Run-Regression.ps1"),
               "-Mode", "Targeted", "-Strict", "-Probe", ",".join(names)]
        if args.data:
            cmd.extend(["-GameDataPath", str(args.data.resolve())])
        print(subprocess.list2cmdline(cmd), flush=True)
        return 0 if args.plan else subprocess.call(cmd, cwd=ROOT)
    if args.evidence:
        normal, fault = args.evidence
        require(normal.resolve() != fault.resolve(), "两份证据不能相同")
        require(evidence(normal, False) == evidence(fault, True), "两组分辨率不一致")
        print("PASS 指定的正常与故障记录，吸收、破盾、截图文件头和结束标记均通过。画面需人工检查。")
    else:
        shaders, textures = resources(ROOT / "MoreTraits")
        print(f"PASS {shaders} 个程序，{textures} 份回退贴图")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, ET.ParseError) as exc:
        sys.exit(str(exc))
