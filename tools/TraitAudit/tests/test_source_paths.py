"""用临时工程验证源码迁移和分版本译文索引。"""
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import audit
from source_paths import compiled_sources, find_source, read_source, unregistered_sources


class SourceTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)

    def project(self, *paths):
        items = "".join(f'<Compile Include="{p}" />' for p in paths)
        audit.write(self.root / "QING_Traits.csproj",
                    f"<Project><ItemGroup>{items}</ItemGroup></Project>")

    def test_move(self):
        for folder in ("3 Traits", "03 Traits", "任意目录/子目录"):
            path = folder + "/Foo_示例.cs"
            audit.write(self.root / path, folder)
            self.project(path.replace("/", chr(92)))
            self.assertEqual(read_source("Foo_*.cs", self.root).strip(), folder)

    def test_missing_include(self):
        self.project("Lost.cs")
        with self.assertRaisesRegex(FileNotFoundError, "Lost.cs"):
            compiled_sources(self.root)

    def test_no_match(self):
        self.project()
        with self.assertRaisesRegex(ValueError, "Foo"):
            find_source("Foo*.cs", self.root)

    def test_ambiguous(self):
        self.project("A/Foo.cs", "B/Foo.cs")
        for directory in ("A", "B"):
            audit.write(self.root / directory / "Foo.cs", "")
        with self.assertRaisesRegex(ValueError, "A.*Foo.cs.*B.*Foo.cs"):
            find_source("Foo.cs", self.root)

    def test_omitted_and_generated(self):
        self.project("Known.cs")
        for path in ("Known.cs", "Later/New.cs", "bin/Build.cs", "obj/Auto.cs"):
            audit.write(self.root / path, "")
        self.assertEqual(unregistered_sources(self.root), [self.root / "Later/New.cs"])

    def translation(self, folder, key):
        audit.write(self.root / folder / "Languages/English/DefInjected/TraitDefs/Test.xml",
                    f"<LanguageData><{key}>value</{key}></LanguageData>")

    def test_active_translations(self):
        self.translation("1.7", "Current")
        self.translation("1.6", "Current")
        entries = audit.english_traits(self.root)
        self.assertEqual(set(entries), {"Current"})
        self.assertIn("/1.7/", entries["Current"][1])

    def test_shared_xml_rejected(self):
        self.translation("", "Shared")
        with self.assertRaisesRegex(ValueError, "共享语言"):
            audit.english_traits(self.root)

    def test_duplicate_translation(self):
        audit.write(self.root / "1.7/Languages/English/DefInjected/TraitDefs/Other.xml",
                    "<LanguageData><Shared>value</Shared></LanguageData>")
        self.translation("1.7", "Shared")
        with self.assertRaisesRegex(ValueError, "Shared"):
            audit.english_traits(self.root)


if __name__ == "__main__":
    unittest.main()
