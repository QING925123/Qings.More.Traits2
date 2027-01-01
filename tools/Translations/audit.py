"""Read-only 1.7 localization audit. All locations are relative to the repository."""
import argparse
from collections import Counter, defaultdict
import csv
from dataclasses import dataclass
from hashlib import sha256
import json
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET
from xml.parsers import expat

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
INDEX = HERE / "TranslationMap.json"
REPORT = HERE / "TranslationReport.md"
HAN = re.compile(r"[\u3400-\u9fff\uf900-\ufaff]")
KEYED = "Keyed"
BOM = b"\xef\xbb\xbf"


@dataclass
class Entry:
    value: str
    location: str
    comment: str = ""
    route: str = ""


def parse(path, data):
    # Expat supplies real opening lines even for repeated tags and multiline values.
    parser = expat.ParserCreate()
    tree = ET.TreeBuilder()
    lines, comments = {}, {}
    pending = ""

    def note(text):
        nonlocal pending
        pending = text.strip().removeprefix("EN:").strip() if text.strip().startswith("EN:") else ""

    def start(name, attrs):
        nonlocal pending
        node = tree.start(name, attrs)
        lines[node] = f"{path}:{parser.CurrentLineNumber}"
        if pending:
            comments[node] = pending
            pending = ""

    parser.StartElementHandler = start
    parser.EndElementHandler = tree.end
    parser.CharacterDataHandler = tree.data
    parser.CommentHandler = note
    parser.Parse(data.decode("utf-8-sig"), True)
    return tree.close(), lines, comments


def glossary():
    with (HERE / "Glossary.tsv").open(encoding="utf-8-sig") as stream:
        rows = csv.DictReader(stream, delimiter="\t")
        terms = []
        for row in rows:
            pattern = row["需复核的英文正则"]
            terms.append((row["中文"], row["推荐英文"], re.compile(pattern, re.I) if pattern else None))
        return terms


def normalize(text):
    return re.sub(r"\s+", "", text.replace("\\n", "").replace("<", "‹").replace(">", "›"))


def digest(entry):
    return sha256(entry.value.encode()).hexdigest()[:20] if entry else ""


class Audit:
    def __init__(self, root=ROOT):
        self.root = root
        self.rules = json.loads((HERE / "TranslationExceptions.json").read_text(encoding="utf-8"))
        self.terms = glossary()
        self.zh, self.en, self.defs = {}, {}, {}
        self.refs = defaultdict(set)
        self.issues = []
        self.rows = {}

    def issue(self, key, code, reason, level="警告"):
        self.issues.append((level, code, key, reason))

    def read(self, path, language=False):
        rel = path.relative_to(self.root).as_posix()
        data = path.read_bytes()
        if language and (not data.startswith(BOM) or data.startswith(BOM * 2)):
            self.issue(rel, "BOM", "必须恰好有一个 UTF-8 BOM", "错误")
        try:
            return parse(rel, data)
        except (expat.ExpatError, UnicodeError) as exc:
            self.issue(rel, "XML", str(exc), "错误")
            return ET.Element("invalid"), {}, {}

    def put(self, table, key, entry):
        if key in table:
            self.issue(key, "重复键", table[key].location + " / " + entry.location, "错误")
        else:
            table[key] = entry

    def languages(self, base):
        for path in sorted(base.rglob("*.xml")):
            parts = path.relative_to(base).parts
            if len(parts) < 3 or parts[1] not in ("DefInjected", KEYED):
                continue
            english = parts[0] == "English"
            if not english and parts[0] != "ChineseSimplified (简体中文)":
                continue
            kind = KEYED if parts[1] == KEYED else re.sub("Defs$", "Def", parts[2])
            doc, lines, comments = self.read(path, True)
            if doc.tag != "LanguageData":
                self.issue(path.relative_to(self.root).as_posix(), "语言根节点", doc.tag, "错误")
            for node in doc:
                entry = Entry("".join(node.itertext()).strip(), lines[node], comments.get(node, ""))
                self.put(self.en if english else self.zh, kind + ":" + node.tag, entry)

    def field(self, kind, name, parent, suffix):
        # QING_BondDef.PostLoad exposes levels via two legacy paths sharing the same instances.
        if kind == self.rules["bondType"]:
            if suffix.startswith("levels."):
                suffix = suffix.replace("levels.", "stages.", 1)
                if not suffix.endswith(".label"):
                    suffix = "comps.0." + suffix
            return "HediffDef:" + name + "." + suffix, "羁绊映射"
        rule = self.rules["inheritedUseLabel"]
        match = re.fullmatch(r"comps\.(\d+)\.useLabel", suffix)
        if kind == "ThingDef" and match and name in rule["defs"] and parent == rule["parent"]:
            suffix = f"comps.{int(match[1]) + rule['offset']}.useLabel"
            return kind + ":" + name + "." + suffix, "继承索引待实机核对"
        return kind + ":" + name + "." + suffix, ""

    def definitions(self, base):
        def leaves(node, prefix):
            if not len(node):
                yield node, prefix
            for i, child in enumerate(node):
                part = str(i) if child.tag == "li" else child.tag
                yield from leaves(child, prefix + "." + part if prefix else part)

        for path in sorted(base.rglob("*.xml")):
            doc, lines, _ = self.read(path)
            for obj in doc:
                name = obj.findtext("defName")
                if not name:
                    continue
                kind = obj.tag
                owner = ("HediffDef" if kind == self.rules["bondType"] else kind) + ":" + name
                self.defs[owner] = lines[obj]
                for leaf, suffix in leaves(obj, ""):
                    value = (leaf.text or "").strip()
                    if not value or suffix == "defName":
                        continue
                    key, route = self.field(kind, name, obj.get("ParentName"), suffix)
                    if HAN.search(value) or key in self.en:
                        self.put(self.zh, key, Entry(value, lines[leaf], route=route))
                    if re.fullmatch(r"\w+", value):
                        self.refs[owner].add(value)
                if kind == "ThoughtDef" and name in self.rules["manualThoughtLabels"]:
                    self.zh.setdefault(owner + ".label", Entry("", lines[obj], route="人工补充，定位到 Def"))

    def scan(self):
        mod = self.root / "MoreTraits"
        folders = ET.parse(mod / "LoadFolders.xml").findall("v1.7/li")
        if [x.text for x in folders] != ["/", "1.7"]:
            raise ValueError("1.7 加载目录变化，请先核对扫描范围")
        if any((mod / "Languages").rglob("*.xml")):
            raise ValueError("根目录不应含共享语言 XML，请按版本归档")
        self.languages(mod / "1.7/Languages")
        self.definitions(mod / "1.7/Defs")
        if not self.en or not self.defs or not any(k.startswith("Keyed:") for k in self.zh):
            raise ValueError("未找到完整的语言或定义目录")
        targets = defaultdict(set)
        for owner in self.defs:
            kind, name = owner.split(":", 1)
            if kind.endswith(("AbilityDef", "HediffDef", "ThoughtDef")):
                targets[name].add(owner)
        self.refs = {owner: sorted({target for name in names for target in targets.get(name, ())
                                    if target != owner})
                     for owner, names in self.refs.items()}

    def compare(self, key, src, dst):
        en, zh = dst.value, src.value
        if not en or HAN.search(en):
            self.issue(key, "英文空白或含汉字", en[:60], "错误")
        if re.search(r"\{PAWN_pronoun\}['’]s\b", en):
            self.issue(key, "代词", "检查所有格 {PAWN_possessive}")
        if not zh:
            return
        if HAN.search(dst.comment) and normalize(dst.comment) != normalize(zh):
            self.issue(key, "旧注释", "中文注释与源文不同，需对照原文", "提示")
        for pattern, code, level in [
            (r"\{\d+[^{}]*\}", "数字占位符", "错误"),
            (r"</?[a-zA-Z]+(?:=[^>]+)?>", "富文本", "警告"),
            (r"\{(?!PAWN_|\d)[^{}]+\}", "命名占位符", "警告"),
            (r"\d+(?:\.\d+)?%?", "数字", "提示"),
        ]:
            left, right = (Counter(re.findall(pattern, text)) for text in (zh, en))
            if left != right:
                self.issue(key, code, f"仅中文 {list((left-right).elements())}，仅英文 {list((right-left).elements())}", level)
        if re.search(r"冷却\s*\d", zh) and not re.search(r"cool\s*down|recharge", en, re.I):
            self.issue(key, "冷却", "中文列出冷却数值，英文未找到冷却说明")
        for term, preferred, pattern in self.terms:
            if term == "层" and not re.search(r"(?:\d+|一|每|叠|累积|增加|获得)\s*层", zh):
                continue
            if term == "个百分点" and "percentage point" in en.lower():
                continue
            if term in zh and pattern and (match := pattern.search(en)):
                self.issue(key, "术语", f"{term} / {match[0]}，建议核对 {preferred}")
            elif term == zh and key.endswith(".label") and preferred.casefold() != en.casefold():
                self.issue(key, "名称", f"{en}，术语表为 {preferred}")

    def check(self, baseline):
        for key in sorted(self.en.keys() | self.zh.keys()):
            src, dst = self.zh.get(key), self.en.get(key)
            row = dict(zh=src.location if src else "", en=dst.location if dst else "",
                       source=digest(src), translation=digest(dst))
            self.rows[key] = row
            if src and src.route:
                row["route"] = src.route
            if not dst:
                self.issue(key, "缺英文", src.location, "错误")
            elif not src:
                self.issue(key, "缺中文" if key.startswith("Keyed:") else "未定位注入",
                           dst.location, "错误" if key.startswith("Keyed:") else "警告")
            else:
                self.compare(key, src, dst)
            previous = baseline.get(key)
            if previous and previous != row:
                if previous["source"] != row["source"] and previous["translation"] == row["translation"]:
                    self.issue(key, "中文变更", "英文未同步变化，请复核后再更新索引")
                else:
                    self.issue(key, "索引变化", "位置、译文或映射已改变", "提示")
            elif baseline and not previous:
                self.issue(key, "新增", "未收入索引", "提示")
        for key in sorted(baseline.keys() - self.rows.keys()):
            self.issue(key, "移除", baseline[key]["en"], "警告")

    def related(self):
        return {k: v for k, v in sorted(self.refs.items()) if v and
                k.split(":")[0].endswith(("TraitDef", "AbilityDef", "HediffDef", "ThoughtDef"))}

    def query(self, term):
        needle = term.casefold()
        owners = set()
        direct = set()
        for key in self.rows:
            kind, name = key.split(":", 1)
            owner = kind + ":" + name.split(".")[0]
            if needle in (key.casefold(), name.casefold()):
                direct.add(key)
            elif (kind != KEYED and needle in (owner.casefold(), name.split(".")[0].casefold())) or (
                key.endswith(".label") and any(key in table and table[key].value.casefold() == needle
                                               for table in (self.zh, self.en))):
                owners.add(owner)
        if not owners and not direct:
            direct = {key for key in self.rows if needle in key.casefold()}
        links = self.related()
        for _ in range(2):
            owners.update({target for owner in owners for target in links.get(owner, ())})
        for key in self.rows:
            kind, name = key.split(":", 1)
            if key in direct or kind + ":" + name.split(".")[0] in owners:
                yield key

    def show(self, term):
        keys = list(self.query(term))
        for key in keys:
            print("\n" + key, self.rows[key].get("route", ""))
            for table in (self.zh, self.en):
                if key in table:
                    print(" ", table[key].location, table[key].value)
            for level, code, item, reason in self.issues:
                if key == item:
                    print(f"  [{level}] {code} {reason}")
        if not keys:
            print("未找到匹配条目")
        return bool(keys)

    def report(self):
        lines = ["# 1.7 翻译审计", "", f"共 {len(self.rows)} 个键。提示和警告需人工核对，数字差异包含拼写和格式差异。", ""]
        for level in ("错误", "警告", "提示"):
            for _, code, key, reason in sorted(item for item in self.issues if item[0] == level):
                lines.append(f"- **{level} · {code}** ｢{key}｣  {reason}")
                row = self.rows.get(key, {})
                for lang in ("zh", "en"):
                    if row.get(lang):
                        path, line = row[lang].rsplit(":", 1)
                        lines.append(f"  - [{path}:{line}](<../../{path}#L{line}>)")
        write(REPORT, "\n".join(lines) + "\n")

    def save(self):
        def encode(value):
            return json.dumps(value, ensure_ascii=False, sort_keys=True)
        rows = ",\n".join(f"  {encode(k)}: {encode(v)}" for k, v in self.rows.items())
        write(INDEX, '{"version":"1.7","entries":{\n' + rows + '\n},\n"related":' +
              json.dumps(self.related(), ensure_ascii=False, indent=2) + "}\n")


def write(path, text):
    temp = path.with_suffix(path.suffix + ".tmp")
    temp.write_text(text, encoding="utf-8", newline="\n")
    temp.replace(path)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--query")
    parser.add_argument("--update-index", action="store_true")
    parser.add_argument("--report", action="store_true")
    parser.add_argument("--strict", action="store_true")
    args = parser.parse_args()
    audit = Audit()
    audit.scan()
    snapshot = json.loads(INDEX.read_text(encoding="utf-8")) if INDEX.exists() else None
    audit.check(snapshot["entries"] if snapshot else {})
    if not snapshot:
        audit.issue("TranslationMap.json", "缺索引", "请使用 -UpdateIndex 初始化")
    elif snapshot["related"] != audit.related():
        audit.issue("TranslationMap.json", "关联变化", "请复核技能与状态的关联说明")
    counts = Counter(item[0] for item in audit.issues)
    keyed = sum(k.startswith("Keyed:") for k in audit.en)
    print(f"1.7 English  Keyed {keyed}  DefInjected {len(audit.en)-keyed}  术语 {len(audit.terms)}")
    print("  ".join(f"{level} {counts[level]}" for level in ("错误", "警告", "提示")))
    print("  ".join(f"{code} {n}" for code, n in Counter(i[1] for i in audit.issues).most_common()))
    for level, code, key, reason in audit.issues:
        if level == "错误":
            print(code, key, reason)
    if args.report:
        audit.report()
        print(REPORT)
    found = not args.query or audit.show(args.query)
    if counts["错误"]:
        return 1
    if args.strict and counts["警告"]:
        return 3
    if args.update_index:
        audit.save()
        print("已更新位置和内容基线", INDEX)
    return 0 if found else 4


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, KeyError, ET.ParseError, re.error) as exc:
        print(exc, file=sys.stderr)
        sys.exit(2)
