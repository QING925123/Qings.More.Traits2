"""离线验证正式资源与错误样本，测试中不调用游戏。"""
from pathlib import Path
import shutil
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import waylith as w
from run_regression import select


class WaylithTests(unittest.TestCase):
    def temp(self):
        d = tempfile.TemporaryDirectory()
        self.addCleanup(d.cleanup)
        return Path(d.name)

    def test_registered_profiles(self):
        for probes in w.PROFILES.values():
            self.assertEqual(select("Targeted", ",".join(probes)), list(probes))
        self.assertIn("Waylith", select("Full", None))
        with patch.object(sys, "argv", ["waylith", "--profile", "effects", "shader"]), \
                patch.object(w.subprocess, "call", return_value=3) as run:
            self.assertEqual(w.main(), 3)
            cmd = run.call_args.args[0]
            self.assertIn("-Strict", cmd)
            self.assertEqual(cmd[cmd.index("-Probe")+1], "AbilityFx,Waylith,Performance,Settings")

    def test_live_resources(self):
        programs, textures = w.resources(w.ROOT/"MoreTraits")
        self.assertGreaterEqual(programs, 1)
        self.assertGreaterEqual(textures, 1)

    def test_bad_program(self):
        root = self.temp()
        src = w.ROOT/"MoreTraits/1.7"
        dest = root/"1.7"
        for part in ("Defs/ShaderDefs", "Shaders/Map"):
            shutil.copytree(src/part, dest/part)
        f = dest/"Shaders/Map/QING_FxCrystalShield.frag.glsl"
        orig = f.read_text("utf8")
        f.write_text(orig.replace("_State", "_Lost"), encoding="utf8")
        with self.assertRaisesRegex(ValueError, "_State"):
            w.resources(root)
        f.unlink()
        with self.assertRaisesRegex(ValueError, "片元程序"):
            w.resources(root)

    def test_pair_checks(self):
        root = self.temp()
        p = root/"profile"
        p.mkdir()
        (root/"out.log").write_text("", encoding="utf8")
        log = p/"check.txt"
        ok = ("0 added 20\n350 ready=False failed=True\n380 absorbed 20->18 injury=0 hit=4 now=4\n"
              "600 partial remaining=2 energy=0\n675 done\n")
        for i in [0, 1, 2, 3, 5]:
            shutil.copyfile(w.ROOT/"MoreTraits/Textures/Things/Mote/RemnantCrystalBarrier.png", p/f"proof-{i}.png")
        log.write_text(ok, encoding="utf8")
        w.evidence(root, True)
        with self.assertRaises(ValueError):
            w.evidence(root, False)
        for bad in (ok.replace("now=4", "now=5"), ok.replace("remaining=2", "remaining=0"),
                    ok.replace("675 done", ""), ok.replace("injury=0", "injury=1")):
            log.write_text(bad, encoding="utf8")
            with self.assertRaises(ValueError):
                w.evidence(root, True)
        log.write_text(ok, encoding="utf8")
        (root/"out.log").write_text("Substituting magenta fallback", encoding="utf8")
        with self.assertRaisesRegex(ValueError, "洋红"):
            w.evidence(root, True)
