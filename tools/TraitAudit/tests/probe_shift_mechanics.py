"""核对 1.7 特性及程度的机制来源，按需输出清单。可附加隔离游戏导出的面板 TSV，未提供时只检查声明。"""
from pathlib import Path
import csv
import re
import sys
import xml.etree.ElementTree as ET
from collections import Counter

ROOT = Path(__file__).resolve().parents[3]
MOD = ROOT / "MoreTraits/1.7"
LANG = MOD / "Languages"
SRC = ROOT / "source"


def main(output=None, snapshot=None):
    # 参数顺序：CSV 输出路径、全 DLC 中文隔离探针 TSV。不能用声明数量替代面板验证。
    rendered = {}
    if snapshot:
        with Path(snapshot).open(encoding="utf-8-sig") as stream:
            for line in stream:
                name, degree, label, intro, body, behavior, search, present = line.rstrip("\r\n").split("\t")
                assert (name, degree) not in rendered, name
                assert not re.search(r"QING_(?:Behavior|Mech|Unique)_|\{[A-Za-z]+\|", search), name
                rendered[name, degree] = behavior, search, present

    definitions = [node for path in (MOD / "Defs").rglob("*.xml")
                   for node in ET.parse(path).getroot() if node.findtext("defName")]
    statuses = {n.findtext("defName"): n for n in definitions if n.tag == "HediffDef"}
    traits = [n for n in definitions if n.tag == "TraitDef"]
    en = {e.tag: e.text for p in (LANG / "English/DefInjected/TraitDefs").rglob("*.xml")
          for e in ET.parse(p).getroot()}
    assert len(traits) == len({t.findtext("defName") for t in traits})
    files = list(SRC.rglob("TraitBehavior*.cs"))
    resolvers = "\n".join(p.read_text(encoding="utf8") for p in files)
    ui = next(SRC.rglob("PatchManager_UI_*.cs")).read_text(encoding="utf8")
    assert "QING_Unique_Tip" not in ui and "QING_Unique_Detail" not in ui
    assert resolvers.count("TraitCopyPolicy.IsUnique(def)") == 1
    for folder in ("English", "ChineseSimplified (简体中文)"):
        texts = {}
        for path in (LANG / folder / "Keyed").glob("QING_*.xml"):
            if not path.name.startswith(("QING_TraitBehaviors_", "QING_TraitMechanisms_", "QING_Unique_")):
                continue
            assert path.read_bytes().startswith(b"\xef\xbb\xbf<"), path
            for e in ET.parse(path).getroot():
                assert e.tag not in texts and e.text, e.tag
                texts[e.tag] = e.text
        for key in re.findall(r'\bB\("([a-zA-Z]+)"', resolvers):
            assert "QING_Behavior_" + key in texts, key
        directory = ROOT / "MoreTraits/BookContents"
        manual = ((directory / "English" if folder == "English" else directory) /
                  "ch3_common.md").read_text(encoding="utf-8-sig").splitlines()
        for key in ("QING_Unique_Tip", "QING_Unique_Detail"):
            assert key in texts and resolvers.count('"' + key + '"') == 1, key
        if folder.startswith("Chinese"):
            unique_title = texts["QING_Unique_Tip"]
        for guide in "Unique Death Immunity Hit Attack Kill Aura Min Max Resonance ResonanceEffect".split():
            assert manual.count("### " + texts["QING_Mech_Guide" + guide]) == 1, guide

    rows = []
    for trait in traits:
        name = trait.findtext("defName")
        extensions = trait.findall("modExtensions/li")
        sources = set()
        checks = set()
        health = set()
        rewards = set()
        for ext in extensions:
            kind = ext.get("Class", "").split(".")[-1]
            if kind == "TraitMechanismExtension":
                continue
            if kind not in {"TraitMessageExtension", "TraitRarityExtension", "CompatTagExtension"}:
                sources.add(kind)
        if "TraitUniqueExtension" in sources:
            checks.add("唯一")
        immune = set(x.text for x in trait.findall(".//immuneHediffs/li"))
        if trait.find(".//hediffEffects/li") is not None:
            checks.add("攻击")
        resonance = 0
        for a in trait.findall(".//hediffApplications/li"):
            if a.find("requiredColonyTraits/li") is not None or a.find("requiredHediffs/li") is not None:
                checks.add("共鸣")
                resonance += 1
            status = a.findtext("hediffDef")
            assert status, name
            health.add(status)
            if a.findtext("activateOnKill") == "true":
                checks.add("击杀")
            if a.findtext("affectWholeMap") == "true" or float(a.findtext("effectRadius","0")) > 0:
                checks.add("光环")
            h = statuses.get(status)
            if h is None:
                assert not status.startswith("QING_"), (name, status)
                continue
            immune.update(x.text for x in h.findall("stages/li/makeImmuneTo/li"))
            for comp in h.findall("comps/li"):
                c = comp.get("Class", "").split(".")[-1]
                if c:
                    sources.add(c)
                for suffix,label in {"DeathEffectManager":"死亡","MentalImmunity":"精神免疫",
                                     "DamageLimiter":"限伤","DamageTrigger":"受伤","Shield":"护盾",
                                     "EventCounter":"任务","DynamicTrigger":"动态条件",
                                     "PeriodicEffect":"周期"}.items():
                    if c.endswith("_" + suffix):
                        assert c in resolvers, c
                        checks.add(label)
                for r in comp.findall(".//rewardType"):
                    rewards.add(r.text)
                    if c.endswith("DeathEffectManager") and r.text not in {"VisualEffect","SoundPlay"}:
                        assert '"' + r.text + '"' in resolvers, (name,r.text)
        if immune:
            checks.add("健康免疫")
        for i, d in enumerate(trait.findall("degreeDatas/li")):
            degree = d.findtext("degree","0")
            label = d.findtext("label")
            assert label and d.findtext("description"), name
            key = f"{name}.degreeDatas.{i}."
            assert en.get(key+"label") and en.get(key+"description"), name
            extra = []
            for j, x in enumerate(extensions):
                if not x.get("Class","").endswith(".TraitMechanismExtension") or x.findtext("degree","0") != degree:
                    continue
                for f in ("description","statusDescription","skillDescription"):
                    if x.findtext(f):
                        extra.append(f)
                        assert en.get(f"{name}.modExtensions.{j}.{f}"), (name,f)
                for field in ("skills", "sections"):
                    if x.find(field + "/li") is not None:
                        extra.append(field)
            result = "仅声明"
            automatic = ""
            if snapshot:
                automatic, search, present = rendered[name, degree]
                headers = [part.partition(":")[0] for part in automatic.split(";") if part]
                assert headers.count(unique_title) == int("唯一" in checks), (name, degree, headers)
                missing = []
                for kind, heading in (("受伤","受击"),("受伤","受击效果"),("动态条件","状态切换"),
                                      ("限伤","单次伤害限制"),("护盾","护盾充能"),("攻击","命中并造成伤害"),
                                      ("死亡","死亡触发"),("光环","光环"),("击杀","击杀后")):
                    if kind in checks and not any(h.startswith(heading) for h in headers):
                        missing.append(heading)
                if resonance and any(headers.count(h) != resonance for h in ("共鸣","共鸣效果")):
                    missing.append("共鸣条件与效果配对")
                for chance in trait.findall(".//hediffEffects/li/chance"):
                    expected = f"{float(chance.text)*100:g}%"
                    if float(chance.text) < 1 and expected not in automatic:
                        missing.append("命中概率 " + expected)
                if checks and not automatic:
                    missing.append("未生成行为")
                if missing:
                    result = "待核对：" + "、".join(missing)
                elif extra:
                    result = "自动与补充" if automatic else "有手写补充"
                elif automatic:
                    result = "自动行为"
                elif present == "True":
                    result = "其他面板内容"
                else:
                    result = "仅心情社交" if search else "无额外面板"
                if any(re.findall("「(受击|共鸣|共鸣奖励|共鸣效果)」", x.findtext("statusDescription",""))
                       for x in extensions if x.get("Class","").endswith(".TraitMechanismExtension")
                       and x.findtext("degree","0") == degree) and checks & {"受伤","共鸣"}:
                    result += "，疑似重复"
            category = "测试" if name == "QING_CSTX" else "空白" if name.startswith("QING_KB_") else "常规"
            rows.append([name, degree, label, en[key+"label"], category, "、".join(sorted(checks)),
                         "、".join(sorted(immune)), "、".join(sorted(health)), "、".join(sorted(rewards)),
                         "、".join(sorted(sources)), "、".join(extra), "、".join(x.tag for x in d if
                         x.tag not in {"degree","label","description"}), result, automatic])
    assert "唯一" in next(r for r in rows if r[0] == "QING_CYJC")[5].split("、")
    assert len(rows) >= len(traits) > 0
    assert len(next(r for r in rows if r[0]=="QING_YDJJ")[6].split("、")) == 6
    assert all("MuscleParasites" in next(r for r in rows if r[0]==k)[6] for k in ("QING_CT","QING_JZK"))
    assert {"死亡","健康免疫"} <= set(next(r for r in rows if r[0]=="QING_SJXH")[5].split("、"))
    if snapshot:
        assert len(rows) == len(rendered), "请使用同版全 DLC 中文快照"
        print(Counter(r[-2] for r in rows))
    if output:
        with Path(output).open("w", encoding="utf-8-sig", newline="") as f:
            writer = csv.writer(f)
            writer.writerow("特性标识 等级 中文 英文 类别 重点机制 免疫对象 状态引用 组件奖励 声明来源 补充字段 原版程度字段 来源核对 实际行为".split())
            writer.writerows(sorted(rows))
    if snapshot:
        assert not any("待核对" in r[-2] or "疑似重复" in r[-2] for r in rows), [
            (r[0],r[-2]) for r in rows if "待核对" in r[-2] or "疑似重复" in r[-2]]
    print(len(traits), "traits",len(rows),"degrees",Counter(r[4] for r in rows))
    print(Counter(x for r in rows for x in r[5].split("、") if x))


if __name__ == "__main__":
    main(*sys.argv[1:])
