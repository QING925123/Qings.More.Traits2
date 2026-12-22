import json
import re
import runpy
import sys
import unittest
from pathlib import Path
from unittest.mock import patch
from urllib.parse import unquote

HERE = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(HERE))
import audit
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
            if export["changed"](c,self.traits):
                continue
            for at in c["locations"]:
                name, n = at.rsplit(":",1)
                line = audit.read(audit.ROOT/name).splitlines()[int(n)-1]
                self.assertTrue(line.strip(), at)
                if name.endswith(".xml"):
                    self.assertIn("defName",line)

    def test_reports(self):
        findings = audit.load("Findings")
        for c in self.cases.values():
            self.assertTrue(set(c["findings"]) <= findings.keys())
            self.assertTrue((audit.OUT / c["path"]).is_file())
        for p in audit.OUT.rglob("*.md"):
            for target in re.findall(r"\]\(([^)]+)\)",audit.read(p)):
                self.assertTrue((p.parent/unquote(target)).exists(),(p,target))


if __name__ == "__main__":
    unittest.main()
