"""只读扫描模组。所有路径以仓库根为基准。"""
import hashlib
import json
import re
import subprocess
import xml.etree.ElementTree as ET
from collections import defaultdict
from pathlib import Path

from source_paths import CS, compiled_sources, unregistered_sources

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "特性机制审计"
DATA = OUT / "Data"
REPORT = OUT / "Reports"
MOD = ROOT / "MoreTraits"
TOKEN = re.compile(r"\bQING_[A-Za-z0-9_]+\b")
EXPECTED_ONCE = {
    ("QING_SJ", "QING_Hediff_SoulArmor"),       # 限次触发
    ("QING_YSXT", "QING_Hediff_HealersHeart"),  # 完成后发放永久奖励
}
OPTIONAL = {"Anomaly", "Odyssey", "Royalty", "Ideology"}


def read(path):
    return path.read_text(encoding="utf-8-sig")


def write(path, content):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(content.rstrip() + "\n", encoding="utf-8", newline="\n")


def dump(name, data):
    write(DATA / (name + ".json"), json.dumps(data, ensure_ascii=False, indent=2))


def load(name):
    return json.loads(read(DATA / (name + ".json")))


def rel(path):
    return path.relative_to(ROOT).as_posix()


def fingerprint(paths):
    h = hashlib.sha256()
    for path in sorted(set(paths)):
        file = ROOT / path
        h.update(path.encode())
        h.update(hashlib.sha256(file.read_bytes()).digest() if file.is_file() else b"missing")
    return h.hexdigest()


def loc(path, line):
    return f"{rel(path)}:{line}"


_AMOUNT = r"\d+(?:\.\d+)?%?"
_DECREASE = re.compile(
    r"\b(?:(?:move(?:ment)? speed|mood|consciousness|opinion(?: of (?:[a-z]+ ){0,2}[a-z]+)?) (?:falls|drops|decreases)"
    r"|(?:reduces?|reducing) (?:move(?:ment)? speed|mood|consciousness)) by "
    rf"(?P<amounts>{_AMOUNT}(?:(?:,\s*(?:and )?| and ){_AMOUNT})*)")


def nums(s):
    # 只剥离标签，保留攻击范围等使用的比较符号。
    s = re.sub(r"</?[A-Za-z]+(?:=[^<>]*)?>|\{[^}]*\}", "", s).lower().replace("−", "-")
    # 仅整点可省略分钟。保留 06:30 中的 30，不能与 6 点等同。
    s = re.sub(r"(?<!\d)([01]?\d|2[0-3]):00(?!\d)", lambda m: str(int(m[1])), s)
    s = re.sub(r"(?<=\d)[~～–—-](?=\d)", " ", s)
    # 英文降低动词只作用于紧随其后的数列，不影响后句或正向增益。
    s = _DECREASE.sub(lambda m: re.sub(_AMOUNT, r"-\g<0>", m["amounts"]), s)
    # “消耗减少”只给紧邻 less food 的百分比加负号，不改变同句的行进速度。
    s = re.sub(r"\bconsume[sd]? (\d+(?:\.\d+)?%) less food\b", r"-\1", s)
    s = re.sub(r"\bper (?:non-animal )?kill\b", "per 1 kill", s)
    s = re.sub(r"\b(?:gain|grants?) a stack\b", "gain 1 stack", s)
    s = re.sub(r"(?<=各限)五(?=级)", "5", s)
    return sorted(re.findall(r"-?\d+(?:\.\d+)?%?", s))


def probability_mismatch(text, configured):
    """只对照命中条目的概率。伤害、严重度等百分比不能充当触发概率。"""
    lines = text.replace("\\n", "\n").splitlines()
    hit_lines = [line for line in lines if "「命中」" in line or "「hit」" in line.lower()]
    body = "\n".join(hit_lines or lines)
    rates = re.findall(r"(\d+(?:\.\d+)?)\s*[%％]\s*(?:的?\s*(?:概率|几率)|chance\b|probability\b)"
                       r"|(?:概率|几率|\bchance|\bprobability)\s*(?:为|of|is|[:：])?\s*(\d+(?:\.\d+)?)\s*[%％]",
                       body, re.I)
    stated = {f"{float(left or right):g}%" for left, right in rates}
    # 直接陈述可隐含必定触发，但明确写错的概率仍需报告。
    missing = configured - stated - {"100%"}
    extra = stated - configured
    if missing or extra:
        return f"配置 {sorted(configured)}，文案 {sorted(stated)}"


def source_index():
    paths = compiled_sources(CS)
    omitted = [rel(path) for path in unregistered_sources(CS, included=paths)]
    refs, types = defaultdict(list), defaultdict(list)
    for path in paths:
        for i, line in enumerate(read(path).splitlines(), 1):
            code = line.split("//", 1)[0]
            for key in set(TOKEN.findall(code)):
                refs[key].append(loc(path, i))
            for key in re.findall(r"\b(?:class|struct|enum)\s+(\w+)", code):
                types[key].append(loc(path, i))
    return refs, types, omitted


def definitions():
    for path in sorted((MOD / "1.7/Defs").rglob("*.xml")):
        raw = read(path)
        clean = re.sub(r"<!--.*?-->", lambda m: "\n" * m[0].count("\n"), raw, flags=re.S)
        offset = 0
        for node in ET.fromstring(raw):
            key = node.findtext("defName")
            if key:
                m = re.search(r"<defName>\s*" + re.escape(key) + r"\s*</defName>", clean[offset:])
                if not m:
                    raise ValueError((path, key))
                offset += m.end()
                yield key, node, loc(path, clean.count("\n", 0, offset) + 1)


def english_traits(mod):
    entries = {}
    if any((mod / "Languages").rglob("*.xml")):
        raise ValueError("根目录不应含共享语言 XML")
    base = mod / "1.7"
    for path in sorted((base / "Languages/English/DefInjected/TraitDefs").rglob("*.xml")):
        origin = path.relative_to(mod.parent).as_posix()
        for node in ET.parse(path).getroot():
            if node.tag in entries:
                raise ValueError(f"重复英文键 {node.tag}: {entries[node.tag][1]}, {origin}")
            entries[node.tag] = (node.text or "", origin)
    return entries


def panel_text(node, key, degree, en, files):
    """只收集面板可见文案。数值槽以回退值比对，运行值另由实机探针核对。"""
    cn, us = [], []
    for index, ext in enumerate(node.findall("modExtensions/li")):
        if ext.get("Class") != "QING_Traits.TraitMechanismExtension" or ext.findtext("degree", "0") != degree:
            continue
        prefix = f"{key}.modExtensions.{index}."
        fields = [(name, ext.findtext(name)) for name in ("description", "statusDescription", "skillDescription")]
        for group in ("skills", "sections", "keywords"):
            for i, item in enumerate(ext.findall(group + "/li")):
                for name in ("label", "description", "heading"):
                    fields.append((f"{group}.{i}.{name}", item.findtext(name)))
        for field, value in fields:
            if not value:
                continue
            translated, origin = en.get(prefix + field, ("", ""))
            if not translated:
                raise ValueError("缺少面板英文注入 " + prefix + field)
            slots = r"\{([A-Za-z]+\|[^{}]+|\d+)\}"
            if sorted(re.findall(slots, value)) != sorted(re.findall(slots, translated)):
                raise ValueError("面板数值槽不一致 " + prefix + field)
            files.add(origin)
            if not field.startswith("keywords."):
                cn.append(value)
                us.append(translated)
    return tuple(re.sub(r"\{[A-Za-z]+\|([^{}]+)\}", r"\1", "\\n".join(lines)) for lines in (cn, us))


def build():
    # 与登记检查共用完整 defName，标签翻译和相似前缀都不影响分类。
    special = json.loads(read(Path(__file__).with_name("RegistryExemptions.json")))
    refs, types, omitted = source_index()
    tags, ranks, related, defs = defaultdict(list), defaultdict(list), defaultdict(list), {}
    duplicates, seen = [], set()
    en = english_traits(MOD)
    for key, node, where in definitions():
        if (node.tag, key) in seen:
            duplicates.append((key, where))
        seen.add((node.tag, key))
        defs.setdefault(key, (node, where))
        for x in node.findall("traitDefNames/li"):
            if node.findtext("rarity"):
                ranks[x.text].append(node.findtext("rarity"))
            elif "TraitTag" in node.tag:
                tags[x.text].append(key)
        if node.tag != "TraitDef" and not node.findall("traitDefNames/li"):
            for member in set((x.text or "").strip() for x in node.iter()):
                if TOKEN.fullmatch(member) and member != key:
                    related[member].append(key)
    traits = {}
    for key, (node, where) in sorted(defs.items()):
        if node.tag != "TraitDef":
            continue
        degrees = []
        files = set()
        for i, degree in enumerate(node.findall("degreeDatas/li")):
            row = {"degree": degree.findtext("degree", "0")}
            for field in ("label", "description"):
                row[field] = degree.findtext(field, "")
                val, path = en.get(f"{key}.degreeDatas.{i}.{field}", ("", ""))
                row[field + "EN"] = val
                if path:
                    files.add(path)
            for field in ("statOffsets", "statFactors", "skillGains"):
                row[field] = {a.tag: a.text for a in degree.findall(field + "/*")}
            cn, us = panel_text(node, key, row["degree"], en, files)
            if cn:
                row.update(mechanism=cn, mechanismEN=us)
            degrees.append(row)
        links, classes, missing, code = {}, set(), set(), set()
        conflicts = [x.text for x in node.findall("conflictingTraits/li")]
        todo = [(key, 0)] + [(x, 1) for x in sorted(related[key])]
        visited = set()
        while todo:
            name, depth = todo.pop(0)
            if name in visited or name not in defs:
                continue
            visited.add(name)
            obj, at = defs[name]
            files.add(at.rsplit(":", 1)[0])
            code.update(refs[name])
            if depth:
                links[name] = [obj.tag, at, obj.get("MayRequire", "")]
            for x in obj.iter():
                val = (x.text or "").strip()
                cls = x.get("Class", "") or (val if x.tag.endswith(("Class", "Type")) else "")
                if cls.startswith("QING_Traits."):
                    classes.add(cls)
                    code.update(types[cls.split(".")[-1]])
                if depth < 2 and TOKEN.fullmatch(val) and val != name:
                    if val in defs and defs[val][0].tag != "TraitDef":
                        todo.append((val, depth + 1))
                    elif val not in defs and (x.tag in ("hediffDef", "hediff", "abilityDef", "thoughtDef")
                            or x in obj.findall(".//abilities/li") or val in conflicts):
                        missing.add(val)
        for x in node.findall("modExtensions/li"):
            if "TraitRarityExtension" in x.get("Class", "") and x.findtext("rarity"):
                ranks[key].append(x.findtext("rarity"))
            if "TraitPoolTagsExtension" in x.get("Class", ""):
                tags[key].extend(a.text for a in x.findall(".//li") if a.text)
        files.update(x.rsplit(":", 1)[0] for x in code)
        label = degrees[0]["label"] if degrees else key
        category = special.get(key, "普通审计范围")
        traits[key] = dict(label=label, category=category, source=where, degrees=degrees,
                           requires=node.attrib, rarity=ranks[key], tags=tags[key], conflicts=conflicts,
                           extensions=[x.get("Class") for x in node.findall("modExtensions/li")],
                           related=links, classes=sorted(classes), code=sorted(code), missing=sorted(missing),
                           files=sorted(files))
    return dict(traits=traits, omitted=omitted, duplicates=duplicates, types=sorted(types))


def check(index):
    traits = index["traits"]
    out = []
    def flag(rule, detail):
        out.append((rule, key, detail))
    for key, path in index["duplicates"]:
        flag("DEF001", path)
    for key in index["omitted"]:
        flag("CS001", "未在 Compile 中找到")
    for key, t in traits.items():
        for ref in t["missing"]:
            flag("HED001" if "Hediff" in ref else "ABL001" if "Ability" in ref else "DEF002", ref)
        for cls in t["classes"]:
            if cls.split(".")[-1] not in index["types"]:
                flag("DEF003", cls)
        if not t["degrees"]:
            flag("TXT001", "无 degreeDatas")
        for d in t["degrees"]:
            if not all(d[f] for f in ("label", "description", "labelEN", "descriptionEN")):
                flag("TXT001", "缺少标签或描述，等级 " + d["degree"])
            elif nums(d["description"]) != nums(d["descriptionEN"]):
                flag("TXT002", f'{nums(d["description"])} / {nums(d["descriptionEN"])}')
            if d.get("mechanism") and nums(d["mechanism"]) != nums(d["mechanismEN"]):
                flag("TXT002", f'panel {nums(d["mechanism"])} / {nums(d["mechanismEN"])}')
        for other in t["conflicts"]:
            if other in traits and key not in traits[other]["conflicts"]:
                flag("CON001", "仅单向声明 " + other)
        for dlc in OPTIONAL:
            if "/" + dlc + "/" in t["source"] and dlc.lower() not in str(t["requires"]).lower():
                flag("DLC001", dlc + " 目录，根节点未见同名条件")
        if t["extensions"] and not t["code"]:
            flag("REG001", "扩展未匹配到已编译类型或字面量")
    return out


def xml_checks(index=None):
    if index is None:
        index = build()
    names = {k for k,n,_ in definitions() if n.tag == "TraitDef"}
    providers = defaultdict(list)
    for key, node, where in definitions():
        if node.tag == "TraitDef":
            rates = {f"{float(x.text)*100:g}%" for x in node.findall(".//hediffEffects/li/chance")}
            if rates:
                for i, degree in enumerate(index["traits"][key]["degrees"]):
                    for field in ("description", "descriptionEN"):
                        # 纯自动命中由面板探针核对。人物正文无概率声明时不要求在故事里复写概率。
                        text = degree.get(field.replace("description", "mechanism")) or degree[field]
                        if not re.search(r"「(?:命中|hit)」|[%％]|\{hitChance\|", text, re.I):
                            continue
                        issue = probability_mismatch(text, rates)
                        if issue:
                            yield "TXT003", key, f"degreeDatas.{i}.{field} {issue}"
            for x in node.findall(".//abilities/li"):
                providers[x.text].append(key)
            for x in node.findall(".//hediffApplications/li"):
                name = x.findtext("hediffDef")
                retained = x.findtext("removeOnTraitLost") == "false"
                unreviewed_once = x.findtext("applyOnce") == "true" and (key, name) not in EXPECTED_ONCE
                if retained or unreviewed_once:
                    yield "HED002", key, "核实一次性或保留状态 " + str(name)
        for x in node.findall("comps/li"):
            if "TraitBond" not in x.get("Class", ""):
                continue
            members = [a.text for a in x.findall("bondTraits/li") + x.findall("singleTraitDefName")]
            levels = [int(a.text) for a in x.findall("stages/li/minTraitCount")]
            if (not members or not set(members) <= names or len(set(members)) != len(members) or not levels or levels != sorted(set(levels))
                    or (x.findtext("mode") != "SingleTrait" and max(levels) > len(members))):
                yield "BND001", key, where
    for name, owners in providers.items():
        if len(set(owners)) > 1:
            yield "ABL002", name, ", ".join(owners)


def scan_rows(index):
    """纯计算入口。回归时不重新运行登记工具，也不覆盖审计报告。"""
    return sorted(set(check(index) + list(xml_checks(index))))


def run_registry(strict):
    return subprocess.run(["powershell", "-NoProfile", "-File", str(ROOT / "tools/Check-TraitRegistry.ps1")] + (["-Fail"] if strict else []),
                            cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)


def scan(index, strict=False):
    rows = scan_rows(index)
    result = run_registry(strict)
    raw = result.stdout
    try:
        registry = raw.decode("utf-8")
    except UnicodeDecodeError:
        registry = raw.decode("gb18030", errors="replace")
    registry = registry.replace(str(ROOT), ".")
    from collections import Counter
    counts = Counter(rule for rule, _, _ in rows)
    lines = ["# 静态扫描", "", " · ".join(f"{key} {n}" for key,n in counts.items()), "", f"覆盖 {len(index['traits'])} 个定义，{len(rows)} 条待核线索。命中不代表缺陷，零命中也不证明通过。",
             "", "|规则|对象|核对内容|", "|---|---|---|"]
    lines += [f"|{rule}|{key}|{detail}|" for rule,key,detail in rows]
    lines += ["", f"## 原登记工具输出（退出码 {result.returncode}）", "", "Check-TraitRegistry.ps1" + (" -Fail" if strict else "（默认提示模式）"), "", "~~~~", registry.strip(), "~~~~"]
    write(REPORT / "静态扫描报告.md", "\n".join(lines))
    print(len(rows), "candidates; registry exit", result.returncode)
    return result.returncode
