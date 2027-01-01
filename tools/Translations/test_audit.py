"""Standalone checks. No mod files or baselines are written."""
import json
import tempfile
import unittest
from pathlib import Path

from audit import Audit, Entry, INDEX


class Checks(unittest.TestCase):
    def setUp(self):
        self.audit = Audit()

    def codes(self):
        return [x[1] for x in self.audit.issues]

    def test_language_locations_duplicates_and_bom(self):
        with tempfile.TemporaryDirectory() as folder:
            audit = Audit(Path(folder))
            base = Path(folder) / "Languages"
            for kind in ("TraitDefs", "HediffDefs", "TraitDef"):
                path = base / "English/DefInjected" / kind / "DLC/Test.xml"
                path.parent.mkdir(parents=True)
                path.write_text("<LanguageData>\n<!-- EN: 示例 -->\n<X.label>Test</X.label></LanguageData>",
                                encoding="utf-8" if kind == "TraitDef" else "utf-8-sig")
            audit.languages(base)
            self.assertCountEqual([x[1] for x in audit.issues], ["重复键", "BOM"])
            self.assertEqual(len(audit.en), 2)
            entry = audit.en["TraitDef:X.label"]
            self.assertTrue(entry.location.endswith("Test.xml:3"))
            self.assertEqual(entry.comment, "示例")

    def test_changed_source_vs_relocation(self):
        a = self.audit
        a.zh["Keyed:X"] = Entry("旧文", "cn:1")
        a.en["Keyed:X"] = Entry("Old", "en:1")
        a.check({})
        before = dict(a.rows)
        a.zh["Keyed:X"] = Entry("旧文", "cn:2")
        a.check(before)
        self.assertEqual(self.codes(), ["索引变化"])
        a.zh["Keyed:X"] = Entry("新文", "cn:2")
        a.check(before)
        self.assertIn("中文变更", self.codes())

    def test_rules(self):
        self.audit.compare("X", Entry("冷却7天，致命规避 {0} <b>测试</b>", "cn"),
                           Entry("{PAWN_pronoun}'s Lethal Dodge {1}", "en"))
        self.assertTrue({"代词", "冷却", "术语", "数字占位符", "富文本"} <= set(self.codes()))

    def test_percentage_and_world_tiles(self):
        self.audit.compare("X", Entry("提升5个百分点，90%，世界地图格子", "cn"),
                           Entry("5 percentage points, 90%, world tiles", "en"))
        self.assertNotIn("术语", self.codes())

    def test_mapping_is_scoped(self):
        a = self.audit
        self.assertEqual(a.field(a.rules["bondType"], "X", "", "levels.2.messageKey")[0],
                         "HediffDef:X.comps.0.stages.2.messageKey")
        for name, idx in (("TraitExtractor", 1), ("Other", 0)):
            self.assertEqual(a.field("ThingDef", name, "MechSerumBase", "comps.0.useLabel")[0],
                             f"ThingDef:{name}.comps.{idx}.useLabel")

    def test_source_layout_and_order(self):
        a = self.audit
        a.scan()
        by_file = {}
        for key, entry in a.en.items():
            path = Path(entry.location.rsplit(":", 1)[0])
            by_file.setdefault(path, []).append(key)

        # The source traversal keeps XML order even for fields on the same line.
        source_order = {key: i for i, key in enumerate(a.zh)}
        for path, keys in by_file.items():
            with self.subTest(path=path):
                sources = {Path(a.zh[k].location.rsplit(":", 1)[0]) for k in keys}
                self.assertEqual(len(sources), 1)
                source = sources.pop()
                self.assertEqual(keys, sorted(keys, key=source_order.__getitem__))
                if "Keyed" in path.parts:
                    self.assertEqual(path.name, source.name)
                    self.assertEqual(path.parts[:path.parts.index("Languages")],
                                     source.parts[:source.parts.index("Languages")])
                    continue
                # Keep the injection type directory, including legacy BondDef mappings.
                root = Path(*path.parts[:path.parts.index("DefInjected") + 2])
                expected = root.joinpath(*source.relative_to("MoreTraits/1.7/Defs").parts[1:])
                self.assertEqual(path, expected)

    def test_live_queries_and_index(self):
        a = self.audit
        a.scan()
        saved = json.loads(INDEX.read_text(encoding="utf-8"))
        a.check(saved["entries"])
        self.assertEqual(saved["entries"], a.rows)
        self.assertEqual(saved["related"], a.related())
        self.assertIn("AbilityDef:QING_Ability_PainGraft.description", a.query("不朽"))
        self.assertIn("HediffDef:QING_Hediff_Stardust.description", a.query("QING_YYXH"))
        self.assertEqual(len(list(a.query("QING_CrystalShield.label"))), 2)
        self.assertFalse(any(k.startswith("MoreTraits/1.6/") for row in a.rows.values()
                             for k in [row["zh"], row["en"]]))


if __name__ == "__main__":
    unittest.main()
