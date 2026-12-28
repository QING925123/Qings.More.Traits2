"""按本项目显式 Compile 清单定位源码，不依赖目录编号。"""
import os
from collections import Counter
from pathlib import Path
from xml.etree import ElementTree

CS = Path(__file__).resolve().parents[2] / "source"


def compiled_sources(root=CS):
    project = root / "QING_Traits.csproj"
    paths = [root / node.attrib["Include"].replace("\\", "/")
             for node in ElementTree.parse(project).iter("Compile")]
    duplicates = [str(p) for p, count in Counter(paths).items() if count > 1]
    if duplicates:
        raise ValueError(f"{project} 重复登记: {duplicates}")
    missing = [str(path) for path in paths if not path.is_file()]
    if missing:
        raise FileNotFoundError(f"{project} 登记的源码不存在: {missing}")
    return sorted(paths)


def find_source(pattern, root=CS):
    matches = [path for path in compiled_sources(root) if path.match(pattern)]
    if len(matches) != 1:
        raise ValueError(f"{root}/QING_Traits.csproj 中 {pattern} 应唯一匹配，"
                         f"实际 {len(matches)} 项: {[str(p) for p in matches]}")
    return matches[0]


def read_source(pattern, root=CS):
    return find_source(pattern, root).read_text(encoding="utf-8-sig")


def unregistered_sources(root=CS, *, included=None):
    registered = set(compiled_sources(root) if included is None else included)
    omitted = []
    for directory, subdirs, files in os.walk(root):
        directory = Path(directory)
        subdirs[:] = [d for d in subdirs if d.lower() not in ("bin", "obj")]
        omitted.extend(directory / name for name in files
                       if name.lower().endswith(".cs") and directory / name not in registered)
    return sorted(omitted)
