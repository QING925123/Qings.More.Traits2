"""在临时 .NET 工程中编译生产方法。替身只提供本次调用所需的游戏对象。"""
from pathlib import Path
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools/TraitAudit"))
from source_paths import read_source


def method(file, signature):
    text = read_source(file + "*.cs")
    start = text.index(signature)
    depth = 0
    for i in range(text.index("{", start), len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if not depth:
                return text[start:i+1] + "\n"
    raise ValueError(signature)


def definition(path, key):
    return ET.parse(ROOT / "MoreTraits/1.7/Defs" / path).find(f"./*[defName='{key}']")


def run(code):
    with tempfile.TemporaryDirectory() as tmp:
        p = Path(tmp) / "Test.cs"
        p.write_text("#:property NuGetAudit=false\n#nullable disable\nusing System;\nusing System.Collections.Generic;\n" + code, encoding="utf8")
        subprocess.run(["dotnet", "run", "--file", str(p), "-c", "Release"], cwd=tmp, check=True)
