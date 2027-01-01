import json
import re
import runpy
import sys
import subprocess
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from urllib.parse import unquote

HERE = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(HERE))
import audit
from source_paths import find_source
export = runpy.run_path(str(HERE / "Export-AuditReport.py"))


class AuditTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.index = audit.build()
        cls.cases = audit.load("AuditStatus")
        cls.traits = cls.index["traits"]

    def test_snapshot(self):
        self.assertEqual(self.index, audit.load("TraitIndex"))
        self.assertTrue(self.traits["QING_JXZ"]["degrees"][0]["labelEN"])

    def test_special_definitions(self):
        expected = {"QING_CSTX": "测试", **{"QING_KB_" + rank: "空白" for rank in ("B", "N", "R", "SR", "SSR", "UR")}}
        self.assertEqual(json.loads(audit.read(HERE / "RegistryExemptions.json")), expected)
        self.assertEqual({k: t["category"] for k, t in self.traits.items()
                          if t["category"] != "普通审计范围"}, expected)
        runtime = find_source("TraitAvailability_*.cs")
        self.assertEqual(set(re.findall(r'"(QING_\w+)"', audit.read(runtime))), expected.keys())
        for key, category in expected.items():
            self.assertFalse(self.traits[key]["tags"], key)
            self.assertEqual(self.traits[key]["rarity"], [] if category == "测试" else [key.split("_")[-1]])

    def test_only_flawless_shooter_grants_internal_trait(self):
        special = set(json.loads(audit.read(HERE / "RegistryExemptions.json")))
        references = []
        for path in (audit.MOD / "1.7").rglob("*.xml"):
            root = audit.ET.parse(path).getroot()
            for node in root.iter():
                if node.tag == "defName":
                    continue
                for value in (node.text or "", *node.attrib.values()):
                    references.extend((path, node.tag, key) for key in audit.TOKEN.findall(value) if key in special)
        self.assertEqual(references, [(audit.MOD / "1.7/Defs/HediffDefs/QING_EventCounter.xml", "traitDef", "QING_KB_SR")])
        counter = next(n for k, n, _ in audit.definitions() if k == "QING_Hediff_FlawlessShot")
        comp = counter.find("comps/li[counterType='Kill']")
        self.assertEqual(comp.findtext("maxCount"), "30")
        self.assertEqual(comp.findtext("countAnimals", "false"), "false")
        self.assertEqual(comp.findtext("removeOnTrigger"), "true")
        self.assertEqual([(r.findtext("rewardType"), r.findtext("target"), r.findtext("sourceTraitDef"),
                           r.findtext("sourceTraitDegree", "0"), r.findtext("traitDef"), r.findtext("traitDegree", "0"))
                          for r in comp.findall("rewards/li")], [("TraitReplace", "Self", "QING_WXSS", "0", "QING_KB_SR", "0")])
        degree = self.traits["QING_WXSS"]["degrees"][0]
        self.assertNotIn("mechanism", degree)
        self.assertNotIn("mechanismEN", degree)
        # 和面板一样从计数目标、奖励目标、双语词条模板取值，不再要求重复写一遍任务。
        target = self.traits[comp.findtext("rewards/li/traitDef")]["degrees"][0]
        for folder, field, expected in (
            ("ChineseSimplified (简体中文)", "label", "击杀非动物目标 × 30 · 奖励 转为空白特性•史诗"),
            ("English", "labelEN", "Non-animal kills × 30 · Reward Change to Blank Trait • Epic"),
        ):
            texts = {x.tag:x.text for p in (audit.MOD/"1.7/Languages"/folder/"Keyed").glob("QING_Trait*.xml")
                     for x in audit.ET.parse(p).getroot()}
            goal = texts["QING_Behavior_Goal"].format(comp.findtext("maxCount"), texts["QING_Mech_" + comp.findtext("counterType")])
            reward = texts["QING_Behavior_Change"].format(re.sub("<[^>]+>", "", target[field]))
            self.assertEqual(goal + " " + reward, expected)

    def test_strict_registry_boundaries(self):
        # 在独立目录中故意制造错误，防止“零权重、相似名称、跳过整份 XML”变成隐式豁免。
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            path = root / "Defs/TraitDefs/Example.xml"
            def check(body, code, *markers):
                audit.write(path, "<Defs>" + body + "</Defs>")
                result = subprocess.run(["powershell", "-NoProfile", "-File", str(HERE.parent / "Check-TraitRegistry.ps1"),
                                         "-ModRoot", temp, "-Fail"], stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
                self.assertEqual(result.returncode, code, result.stdout)
                for marker in markers:
                    self.assertIn(marker.encode("ascii"), result.stdout)

            test = "<TraitDef><defName>QING_CSTX</defName><commonality>0</commonality></TraitDef>"
            blank = ('<TraitDef><defName>QING_KB_SR</defName><commonality>0</commonality>'
                     '<modExtensions><li Class="QING_Traits.TraitRaritySystem.TraitRarityExtension">'
                     '<rarity>SR</rarity><applyCommonality>false</applyCommonality></li></modExtensions></TraitDef>')
            check(test + blank, 0, "1/1", "0/0")
            other = ('<TraitDef Abstract="true"/><TraitDef><defName>QING_KB_NEW</defName><commonality>0</commonality>'
                     '<degreeDatas><li><label>空白特性</label></li></degreeDatas></TraitDef>')
            check(test + blank + other, 1, "QING_KB_NEW", "1/2", "0/1")
            check(test + blank.replace("<rarity>SR</rarity>", "<!-- <rarity>SR</rarity> -->"), 1, "0/1")
            check(test.replace(">0<", ">1<") + blank, 1, "commonality")
            check(test.replace("</TraitDef>", "<commonalityFemale>1</commonalityFemale></TraitDef>"), 1, "commonalityFemale")
            check(blank.replace(">false<", ">true<"), 1, "applyCommonality")
            audit.write(root / "Defs/TraitPool/Qing_TraitTagDefs.xml",
                        "<Defs><QING_Traits.TraitPool.QING_TraitTagDef><defName>Test</defName>"
                        "<traitDefNames><li>QING_KB_SR:0</li></traitDefNames></QING_Traits.TraitPool.QING_TraitTagDef></Defs>")
            check(test + blank, 1, "QING_KB_SR")

    def test_bond_link(self):
        self.assertIn("QING_MechanistNetworkResonance", self.traits["QING_CDYS"]["related"])

    def test_nested_hediff(self):
        self.assertIn("QING_Hediff_Berserker", self.traits["QING_KZS"]["related"])

    def test_markup(self):
        self.assertEqual(audit.nums("<color=#123456>15%</color>{0}"),["15%"])

    def test_description_numbers(self):
        self.assertEqual(audit.nums("贴近＜3，近＜12，中＜25，远＞40"), audit.nums("Point-blank <3, close <12, medium <25, far >40"))
        self.assertEqual(audit.nums("6点到22点，1~2只"), audit.nums("6:00 to 22:00, 1-2 creatures"))
        self.assertEqual(audit.nums("−2"), audit.nums("-2"))

    def test_clock_boundaries(self):
        self.assertEqual(audit.nums("23点至次日6点前"), audit.nums("23:00 until 06:00"))
        for wrong in ("05:00", "06:30"):
            self.assertNotEqual(audit.nums("6点"), audit.nums(wrong))

    def test_signed_effects(self):
        for cn, en in [("移速−0.4", "reduces movement speed by 0.4"),
                       ("心情−10", "mood drops by 10"),
                       ("意识-10%", "reducing consciousness by 10%"),
                       ("移速−0.15、−0.3、−0.45，伤害+15%",
                        "move speed falls by 0.15, 0.3 and 0.45. Damage rises by 15%")]:
            self.assertEqual(audit.nums(cn), audit.nums(en))
        self.assertNotEqual(audit.nums("-0.4"), audit.nums("increases movement speed by 0.4"))
        self.assertNotEqual(audit.nums("+10%"), audit.nums("consciousness decreases by 10%"))
        self.assertNotEqual(audit.nums("-15%"), audit.nums("consciousness decreases by 25%"))

    def test_opinion_and_food_signs(self):
        self.assertEqual(audit.nums("好感+15，对方好感−5"),
                         audit.nums("+15 opinion. Their opinion of this person drops by 5."))
        self.assertEqual(audit.nums("行进速度+50%，食物消耗-25%"),
                         audit.nums("Moves 50% faster and members consume 25% less food."))
        self.assertEqual(audit.nums("Consumes 12.5% less food for 2 days."), ["-12.5%", "2"])
        self.assertEqual(audit.nums("Opinion rises by 5. Consume 25% more food."), ["25%", "5"])
        self.assertNotEqual(audit.nums("-25%"), audit.nums("Consume 20% less food."))
        self.assertEqual(audit.nums("Consume 25% less fuel."), ["25%"])

    def test_single_counts(self):
        self.assertEqual(audit.nums("每击杀1个非动物目标，获得50白银"),
                         audit.nums("50 silver per non-animal kill"))
        self.assertNotEqual(audit.nums("每击杀2个"), audit.nums("per kill"))
        self.assertEqual(audit.nums("获得1层"), audit.nums("gain a stack"))
        self.assertEqual(audit.nums("各限五级"), audit.nums("5 ranks each"))
        self.assertEqual(audit.nums("他一生来过五次"), [])

    def test_direct_effect_probability(self):
        for line in ("「命中」护甲降低20%", "「Hit」 reduce armor by 20%", "有100%概率施加"):
            self.assertIsNone(audit.probability_mismatch(line, {"100%"}))
        for line in ("「命中」有50%概率施加", "「Hit」 with a 50% chance"):
            self.assertTrue(audit.probability_mismatch(line, {"100%"}))

    def test_probability_is_not_magnitude(self):
        for line in ("「命中」造成伤害", "「命中」加重70%", "「Hit」 50% chance to deal 70% damage",
                     "有70%概率治疗\\n - 「命中」施加疾病"):
            self.assertTrue(audit.probability_mismatch(line, {"70%"}))
        self.assertIsNone(audit.probability_mismatch("「命中」有70%概率，初始5%", {"70%"}))
        self.assertNotEqual(audit.nums("感染5%，加重5个百分点"),
                            audit.nums("start at 5% and increase by 10 percentage points"))

    def test_probability_checks_each_language(self):
        node = audit.ET.fromstring("<TraitDef><hediffEffects><li><chance>0.7</chance></li></hediffEffects></TraitDef>")
        degree = dict(description="有70%概率", descriptionEN="50% chance")
        index = {"traits": {"x": {"degrees": [degree]}}}
        with patch.object(audit, "definitions", return_value=[("x", node, "example")]):
            issue, = audit.xml_checks(index)
            self.assertIn("descriptionEN", issue[2])
            degree.update(description="有50%概率", descriptionEN="70% chance")
            issue, = audit.xml_checks(index)
            self.assertIn(".description ", issue[2])

    def test_bilingual_effect_markup(self):
        for key, trait in self.traits.items():
            for degree in trait["degrees"]:
                for field in ("description", "descriptionEN"):
                    self.assertNotIn("<color=#00ff00>", degree[field].lower(), key)
        for code, rule in {"XZLH":"CountMental","XGZM":"Hour","YYMS":"Hour",
                           "YLBC":"Different","MSYY":"Ranged","YYXH":"Reach"}.items():
            degree = self.traits["QING_" + code]["degrees"][0]
            self.assertNotIn("mechanism", degree, code)
            self.assertNotIn("mechanismEN", degree, code)
            values = [audit.ET.parse(p).findtext("QING_Behavior_" + rule)
                      for p in (audit.MOD/"1.7/Languages").glob("*/Keyed/QING_TraitBehaviors_*.xml")]
            self.assertEqual(len(values), 2)
            self.assertTrue(all(values), code)
            self.assertEqual(*[sorted(re.findall(r"\{[^}]+\}", v)) for v in values])
        for code in "WYSZ WXGX".split():
            degree = self.traits["QING_" + code]["degrees"][0]
            cn, en = degree["mechanism"], degree["mechanismEN"]
            self.assertTrue(cn and en, code)
            self.assertEqual(sorted(re.findall(r"\{[^}]+\}", cn)), sorted(re.findall(r"\{[^}]+\}", en)), code)
            self.assertEqual(audit.nums(cn), audit.nums(en), code)

    def test_versioned_trait_descriptions(self):
        config = audit.ET.parse(audit.MOD / "LoadFolders.xml")
        for folder in ("1.6", "1.7"):
            self.assertEqual([n.text for n in config.findall(f"./v{folder}/li")], ["/", folder])
            files = (audit.MOD / folder / "Languages/English/DefInjected/TraitDefs").rglob("*.xml")
            keys = [n.tag for f in files for n in audit.ET.parse(f).getroot()]
            for code in "WYSZ XZLH XGZM YYMS YLBC MSYY YYXH".split():
                self.assertEqual(keys.count(f"QING_{code}.degreeDatas.0.description"), 1, (folder, code))

    def test_flags(self):
        obj = json.loads(json.dumps(self.index))
        t = obj["traits"]["QING_JXZ"]
        t["missing"] = ["QING_Hediff_Gone","QING_Ability_Lost","QING_Bad"]
        t["classes"] = ["QING_Traits.NoSuchClass"]
        t["degrees"][0]["labelEN"] = ""
        t["code"] = []
        t["source"] = "Defs/Royalty/Example.xml:1"
        obj["duplicates"] = [("QING_JXZ", "example")]
        obj["omitted"] = ["notbuilt.cs"]
        flags = {row[0] for row in audit.check(obj)}
        self.assertTrue(set("CS001 HED001 ABL001 DEF002 DEF003 DEF001 TXT001 REG001 DLC001".split()) <= flags)

    def test_invalid_bond(self):
        node = audit.ET.fromstring('<HediffDef><comps><li Class="TraitBond"><singleTraitDefName>Missing</singleTraitDefName></li></comps></HediffDef>')
        with patch.object(audit,"definitions",return_value=[("x",node,"file")]):
            self.assertEqual(list(audit.xml_checks()),[("BND001","x","file")])

    def test_conflicts_for_all_dlc_combinations(self):
        import itertools

        defs = {k: node for k, node, _ in audit.definitions() if node.tag == "TraitDef"}
        dlcs = ["Ludeon.RimWorld." + name for name in sorted(audit.OPTIONAL)]

        def loaded(node, enabled):
            return all(req in enabled for req in node.get("MayRequire", "").split(",") if req)

        for enabled_mask in itertools.product((False, True), repeat=len(dlcs)):
            enabled = {"Ludeon.RimWorld.Biotech", *(d for d, on in zip(dlcs, enabled_mask) if on)}
            active = {k for k, node in defs.items() if loaded(node, enabled)}
            edges = {k: {li.text for li in defs[k].findall("conflictingTraits/li") if loaded(li, enabled)
                         and li.text in defs} for k in active}
            for k, others in edges.items():
                for other in others:
                    self.assertIn(other, active, (k, other, enabled))
                    self.assertIn(k, edges[other], (k, other, enabled))

    def test_stale(self):
        case = dict(self.cases["00-03"],baseline="old")
        self.assertTrue(export["changed"](case,self.traits))

    def test_evidence(self):
        for c in self.cases.values():
            # 需复审的结论也应指向可定位的证据。
            for at in c["locations"]:
                name, n = at.rsplit(":",1)
                lines = audit.read(audit.ROOT / name).splitlines()
                self.assertTrue(1 <= int(n) <= len(lines), at)
                line = lines[int(n) - 1]
                self.assertTrue(line.strip(), at)
                if name.endswith(".xml"):
                    self.assertIn("defName",line)

    def test_reports(self):
        findings = audit.load("Findings")
        for c in self.cases.values():
            self.assertTrue(set(c["findings"]) <= findings.keys())
            self.assertTrue((audit.OUT / c["path"]).is_file())
        broken = []
        for p in audit.OUT.rglob("*.md"):
            for target in re.findall(r"\]\(([^)]+)\)",audit.read(p)):
                if not (p.parent / unquote(target)).exists():
                    broken.append(f"{p.name} -> {unquote(target)}")
        self.assertFalse(broken, "\n".join(broken))

    def test_case_paths(self):
        missing = []
        for cid, case in self.cases.items():
            paths = set(case["files"])
            paths.update(loc.rsplit(":", 1)[0] for loc in case["locations"])
            missing.extend(f"{cid} {path}" for path in sorted(paths)
                           if not (audit.ROOT / path).is_file())
        self.assertFalse(missing, "\n".join(missing))

    def test_export_preserves_baselines(self):
        before = {key: case["baseline"] for key, case in self.cases.items()}
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            export["render"](self.index, self.cases, audit.load("Findings"), output=root)
            self.assertTrue((root / "Reports/审计进度报告.md").is_file())
        self.assertEqual(before, {key: case["baseline"] for key, case in self.cases.items()})

    def test_repeat_build(self):
        self.assertEqual(self.index, audit.build())


if __name__ == "__main__":
    unittest.main()
