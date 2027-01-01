"""Shift 条件说明复查。读取隔离游戏导出的 raw/conditions/global.tsv，绝不更新正式审计结论。
隔离探针在 Def 加载完毕后调用 tests/ThoughtConditionExport_实机心情导出.cs 中的 ThoughtConditionExport.Run(folder)。"""
from collections import Counter
from pathlib import Path
import argparse
import json
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
MOD = ROOT / "MoreTraits/1.7"


def read(path):
    return path.read_text(encoding="utf-8-sig")


def audit(folder):
    def table(name):
        return [row.split("\t") for row in read(folder / (name + ".tsv")).splitlines()]

    def plain(text):
        return re.sub("<[^>]*>", "", text)

    failures, review = set(), set()
    raw, cards, sheets = map(table, ("raw", "conditions", "global"))
    own = {row[1] for row in sheets if row[0].lower() == "qing.more.traits2"}
    index = json.loads(read(ROOT / "特性机制审计/Data/TraitIndex.json"))["traits"]
    own = {n for n in own if index.get(n, {}).get("category", "普通审计范围") == "普通审计范围"}
    if not own or not cards or not raw:
        raise ValueError("实机导出不完整")
    definitions = {t.findtext("defName"): t for f in (MOD / "Defs/ThoughtDefs").glob("*.xml")
                   for t in ET.parse(f).findall("ThoughtDef") if t.findtext("defName")}
    expected, actual, sources = Counter(), Counter(), set()
    for trait, name, worker, cls, days, limit, effects, health, state, after in raw:
        if trait not in own or worker.endswith(".ThoughtWorker_AlwaysActive"):
            continue
        if after:
            sources.add((trait, after))
        for stage in effects.split(","):
            if stage == "_":
                continue
            mood, social = map(float, stage.split("/"))
            expected[trait, "mood"] += int(mood != 0)
            expected[trait, "opinion"] += int(social != 0)
        definition = definitions.get(name)
        if definition is None:
            continue
        if definition.findtext("durationDays") and float(definition.findtext("durationDays")) != float(days):
            review.add("TC07 时长受补丁影响 " + name)
        if trait in {x.text for x in definition.findall("nullifyingTraits/li")}:
            review.add("TC08 关联与免疫重合 " + name)
        if not worker and float(days) > 0 and not cls:
            review.add("TC01 核查记忆类型和发放入口 " + name)
    registered = {row[1] for row in raw}
    for name, d in definitions.items():
        if d.findtext("thoughtClass") == "Thought_MemorySocial" and name not in registered:
            review.add("TC03 未索引或缺少可选依赖 " + name)
    headings = Counter()
    full = {(row[1], row[2]): plain(row[-1]) for row in sheets}
    for trait, degree, group, origin, count, title, hint, detail in cards:
        if group not in ("Related", "RelatedOpinion", "Reaction"):
            failures.add("TC04 评价方向 " + trait)
        if origin == "Unknown":
            review.add("TC02 未适配 " + trait + " " + plain(title))
            if not hint:
                failures.add("TC10 未回退 " + trait)
        if origin == "Unverified":
            review.add("TC01 来源待核 " + trait + " " + plain(title))
        if int(count) > 1 and not detail:
            failures.add("TC05 缺少多档详情 " + trait)
        if "QING_Trigger_" in title + hint + detail or re.search(r"\{\d+\}", title + hint + detail):
            failures.add("TC09 翻译或参数缺失 " + trait)
        headings[trait, degree, group, title] += 1
        label = plain(title)
        if label and full[trait, degree].count(label) > 1:
            review.add("TC12 同名或重复说明 " + trait + " " + label)
        if trait in own:
            actual[trait, "mood" if group == "Related" else "opinion"] += int(count)
    for key, n in headings.items():
        if n > 1:
            review.add("TC06 同组标题重复 " + key[0] + " " + plain(key[-1]))
    for key in expected.keys() | actual.keys():
        if expected[key] != actual[key]:
            review.add(f"TC05 检查档位、隐藏或排除 {key} {expected[key]} -> {actual[key]}")
    for trait, memory in sources:
        if not any(c[0] == trait and c[3] == "Transition" for c in cards):
            failures.add("TC11 来源丢失 " + trait + " " + memory)
    for line in sorted(review):
        print("REVIEW", line)
    for line in sorted(failures):
        print("FAIL", line)
    print(len(own), "traits", sum(v for (t,k),v in actual.items() if k=="mood"), "moods",
          sum(v for (t,k),v in actual.items() if k=="opinion"), "opinions",
          len(sources), "transitions", len(review), "review", len(failures), "failures")
    return int(bool(failures))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    raise SystemExit(audit(parser.parse_args().folder))
