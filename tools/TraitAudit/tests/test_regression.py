"""调度器回归。只用临时目录和模拟检查，不再次启动整套回归。"""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch, MagicMock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import audit
import regression_checks as checks
import regression_report as report
from run_regression import Run, select
from source_paths import compiled_sources


class RegressionTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix="回归 临时 ")
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)

    def test_exit_codes(self):
        for status, strict, code in (("PASS", False, 0), ("WARN", False, 0), ("WARN", True, 3),
                                     ("FAIL", True, 1), ("ERROR", False, 2)):
            self.assertEqual(report.verdict([{"status": status}], strict), (status, code))
        self.assertEqual(report.verdict([{"status": "FAIL"}, {"status": "ERROR"}], True)[1], 2)

    def test_modes(self):
        self.assertEqual(select("Quick", None), [])
        self.assertEqual(select("Full", None), list(checks.PROBES))
        self.assertEqual(select("Targeted", "Bond,performance,Bond"), ["Bond", "Performance"])
        for mode, key in [("Targeted", None), ("Full", "Bond"), ("Targeted", "Unknown")]:
            with self.assertRaises(ValueError):
                select(mode, key)

    def test_zero_discovery(self):
        self.assertEqual(checks.unit_status(dict(total=0)), "FAIL")

    def test_continue_and_timeout(self):
        child = MagicMock(pid=99999, returncode=1)
        child.communicate.side_effect = [subprocess.TimeoutExpired("fake", 1), (b"", b"")]
        run = Run(self.root)
        with patch.object(subprocess, "Popen", return_value=child), patch.object(subprocess, "run") as kill:
            def timed():
                return checks.process(["fake"])[0]
            run.step("timeout", timed)
            self.assertIn("/T", kill.call_args.args[0])
            child.kill.assert_called_once()
        run.step("failure", checks.outcome, "FAIL", "probe")
        run.step("later", checks.outcome, "PASS", "ok")
        self.assertEqual([x["status"] for x in run.rows], ["ERROR", "FAIL", "PASS"])

    def test_missing_data(self):
        with patch.object(subprocess, "check_output", return_value=b"10.0.102"), \
             patch.object(checks.shutil, "which", return_value="ok"):
            row = checks.environment(["Ideology"], self.root)
        self.assertEqual(row["status"], "ERROR")
        self.assertTrue(any("缺少游戏数据" in x for x in row["details"]))

    def test_duplicate_sources(self):
        audit.write(self.root / "QING_Traits.csproj", '<Project><Compile Include="X.cs"/><Compile Include="X.cs"/></Project>')
        with self.assertRaisesRegex(ValueError, "重复登记"):
            compiled_sources(self.root)

    def test_nonzero_probe(self):
        with patch.object(subprocess, "Popen") as popen:
            popen.return_value.communicate.return_value = (b"", b"failed")
            popen.return_value.returncode = 1
            row = checks.probe("Bond", self.root)
        self.assertEqual(report.verdict([row], False), ("FAIL", 1))

    def test_trait_save_fault_warning(self):
        output = "WARN 模拟缺失引用\nPASS 正常存读\n"
        with patch.object(checks, "process", return_value=(checks.outcome("PASS", ""), output)) as run:
            row = checks.probe("TraitSave", self.root)
        self.assertIn("--project", run.call_args.args[0])
        self.assertIn("模拟缺失引用", row["message"])
        self.assertIn("正常存读", row["message"])
        self.assertEqual(report.verdict([row], True), ("WARN", 3))

    def test_snapshot_read_only(self):
        p = self.root / "快照.json"
        audit.write(p, '{"traits": {}}')
        original = p.read_bytes()
        self.assertEqual(checks.snapshot({"traits": {"New": {}}}, p)["status"], "FAIL")
        self.assertEqual(p.read_bytes(), original)

    def test_render_error(self):
        saved = self.root / "审计总表.md"
        audit.write(saved, "原件")
        def broken(*args, output):
            audit.write(output / saved.name, "临时")
            raise ValueError("模拟异常")
        with patch.object(audit, "OUT", self.root), self.assertRaises(ValueError):
            checks.reports({}, {}, [], broken)
        self.assertEqual(audit.read(saved).strip(), "原件")

    def test_publish_and_retention(self):
        unknown = self.root / "history/20010101-101010-aaaaaaaaaaaa"
        unknown.mkdir(parents=True)
        for i in range(3):
            folder = self.root / f"history/20261201-10000{i}-aaaaaaaaaaaa"
            run = Run(folder)
            run.step("中文", checks.outcome, "WARN", "测试")
            report.save(folder, dict(started="today", mode="Quick", strict=True, checks=run.rows,
                                     durationSeconds=i, status="WARN", exitCode=3, counts={"WARN": 1}))
            report.publish(folder, keep=2)
        result = json.loads(audit.read(self.root / "latest/results.json"))
        self.assertEqual(result["exitCode"], report.verdict(result["checks"], True)[1])
        self.assertEqual(result["durationSeconds"], 2)
        self.assertTrue(unknown.exists())
        self.assertEqual(sum(report.owned(p) for p in unknown.parent.iterdir()), 2)

    def test_selected_only(self):
        for mode, selected in (("Quick", []), ("Targeted", ["Bond"])):
            run = Run(self.root / mode)
            with patch.object(run, "step", return_value={}) as step, patch.object(run, "audits"):
                run.execute(mode, selected, self.root)
            probes = [call.args[0] for call in step.call_args_list if call.args[1] is checks.probe]
            self.assertEqual(probes, selected)
