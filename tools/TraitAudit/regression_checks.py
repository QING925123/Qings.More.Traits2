"""回归检查项。正式审计快照只读，所有子进程从仓库根运行。"""
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from xml.etree import ElementTree

import audit
from source_paths import CS, compiled_sources, unregistered_sources

HERE = Path(__file__).resolve().parent
TESTS = HERE / "tests"
PROJECT = CS / "QING_Traits.csproj"
REGISTRY = HERE.parent / "Check-TraitRegistry.ps1"
PYTHON = [sys.executable, "-B", "-X", "utf8"]
PROBES = {
    "Bond": "probe_bond.py",
    "Hediff": "probe_hediff_lifecycle.py",
    "Messages": "probe_trait_messages.py",
    "Repairs": "probe_trait_repairs.py",
    "Performance": "probe_runtime_performance.py",
    "AbilityFx": "probe_ability_fx.py",
    "Waylith": "probe_waylith.cs",
    "Conditions": "probe_condition_rules.py",
    "Results": "probe_result_filters.py",
    "HistorySave": "probe_history_save.cs",
    "TraitSave": "TraitSave/TraitSave.csproj",
    "AbilityBinding": "probe_ability_binding.cs",
    "Settings": "probe_settings.py",
    "Slots": "probe_trait_slots.py",
    "Armor": "probe_armor_penetration.py",
    "AttackRandom": "probe_attack_random.py",
    "Fatal": "probe_fatal_avoidance.py",
    "Ideology": "probe_ideology.cs",
    "SocialPanel": "probe_social_panel.cs",
}


def outcome(status, message, **extra):
    return dict(status=status, message=message, **extra)


def environment(selected, data):
    issues = []
    if sys.version_info < (3, 10):
        issues.append("需要 Python 3.10+")
    for name in ("powershell", "dotnet"):
        if not shutil.which(name):
            issues.append(f"缺少 {name}")
    if shutil.which("dotnet"):
        sdk = subprocess.check_output(["dotnet", "--version"], timeout=30).decode().strip()
        if not sdk.startswith("10."):
            issues.append(f"当前 SDK {sdk}，需要 .NET 10")
    required = [PROJECT, REGISTRY, HERE / "RegistryExemptions.json", HERE / "Export-AuditReport.py",
                TESTS / "test_audit.py", TESTS / "test_source_paths.py", TESTS / "test_regression.py"]
    if PROJECT.is_file():
        required.extend(CS / node.text for node in ElementTree.parse(PROJECT).iter("HintPath"))
    required.extend(TESTS / PROBES[name] for name in selected)
    issues.extend(f"缺少 {p}" for p in required if not p.is_file())
    needs_assembly = bool({"HistorySave", "AbilityBinding", "TraitSave", "Waylith", "SocialPanel"}.intersection(selected))
    if needs_assembly and not (data.parent / "Assembly-CSharp.dll").is_file():
        issues.append(f"缺少探针所需的游戏程序集 {data.parent / 'Assembly-CSharp.dll'}")
    if "Ideology" in selected:
        for pack in ("Core", "Royalty", "Ideology", "Biotech", "Anomaly", "Odyssey"):
            if not (data / pack / "Defs").is_dir():
                issues.append(f"缺少游戏数据 {data / pack}")
    with tempfile.TemporaryDirectory() as tmp:
        (Path(tmp) / "check").write_bytes(b"ok")
    return outcome("ERROR" if issues else "PASS", "，".join(issues) or "环境及所选依赖可用",
                   details=issues, python=sys.version.split()[0], gameData=str(data) if "Ideology" in selected or needs_assembly else None)


def sources():
    try:
        paths = compiled_sources()
    except (ValueError, FileNotFoundError) as exc:
        return outcome("FAIL", str(exc))
    missing = [audit.rel(p) for p in unregistered_sources(included=paths)]
    return outcome("FAIL" if missing or not paths else "PASS",
                   f"编译项 {len(paths)}，遗漏 {len(missing)}", details=missing)


def decode(raw):
    try:
        return raw.decode("utf-8-sig")
    except UnicodeDecodeError:
        return raw.decode("gb18030", errors="replace")


def process(cmd, timeout=180):
    args = list(map(str, cmd))
    env = dict(os.environ, DOTNET_CLI_UI_LANGUAGE="en-US", PYTHONUTF8="1")
    env.pop("PYTHONOPTIMIZE", None)  # 探针使用 assert
    print(subprocess.list2cmdline(args), flush=True)
    child = subprocess.Popen(args, cwd=audit.ROOT, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    timed_out = False
    try:
        stdout, stderr = child.communicate(timeout=timeout)
    except subprocess.TimeoutExpired:
        timed_out = True
        try:
            subprocess.run(["taskkill", "/PID", str(child.pid), "/T", "/F"], timeout=15,
                           capture_output=True)
        finally:
            child.kill()
        stdout, stderr = child.communicate(timeout=10)
    out, err = (decode(raw).replace("\r\n", "\n") for raw in (stdout, stderr))
    print(out, "\n[stderr]\n", err, "\nexit", child.returncode)
    meta = dict(command=args, returnCode=child.returncode)
    if timed_out:
        return outcome("ERROR", f"超时 {timeout} 秒", **meta), out
    msg = (err.strip() or out.strip() or "无输出").splitlines()[-1][:240]
    return outcome("FAIL" if child.returncode else "PASS", msg, **meta), out


def build(full):
    cmd = ["dotnet", "build", PROJECT, "-c", "Release", "--nologo", "-warnaserror"]
    if full:
        cmd.append("-t:Rebuild")
    row, out = process(cmd)
    if row["status"] == "ERROR":
        return row
    counts = re.findall(r"(?im)^\s*(\d+)\s+(Warning|Error)\(s\)", out)
    stats = {k.lower() + "s": int(n) for n, k in counts}
    row.update(stats)
    row["details"] = list(dict.fromkeys(line.strip() for line in out.splitlines()
                                        if re.search(r"\b(?:warning|error) \w+\d+:", line, re.I)))
    if not stats and row["status"] == "PASS":
        row["status"] = "ERROR"
    if stats.get("errors") or stats.get("warnings") or not (CS / "bin/Release/QING_Traits.dll").is_file():
        row["status"] = "FAIL"
    row["message"] = f'警告 {stats.get("warnings", "?")}，错误 {stats.get("errors", "?")}，退出码 {row["returnCode"]}'
    return row


def registry():
    row, out = process(["powershell", "-NoProfile", "-File", REGISTRY, "-Fail"])
    if row["status"] != "ERROR":
        ratios = re.findall(r"覆盖率\s*(\d+/\d+)", out)
        if len(ratios) < 2 or row["returnCode"] not in (0, 1):
            row.update(status="ERROR", message="登记脚本未正常完成，请检查日志")
        else:
            row["message"] = f"定档 {ratios[0]}，标签 {ratios[1]}"
    return row


def static_checks(rows):
    # 确定性结构缺陷阻断，启发式匹配和文案差异保留人工复核。
    hard = sum(rule in {"CS001", "DEF001", "TXT001", "BND001"} for rule, _, _ in rows)
    return outcome("FAIL" if hard else "WARN" if rows else "PASS",
                   f"{len(rows)} 条线索，阻断 {hard}", findings=len(rows), blocking=hard, details=[" · ".join(r) for r in rows])


def snapshot(index, path):
    if not path.is_file():
        return outcome("FAIL", f"缺少快照 {path}")
    old = json.loads(audit.read(path))
    if index == old:
        return outcome("PASS", f'{len(index["traits"])} 个特性与快照一致')
    before, after = old["traits"], index["traits"]
    added, removed = after.keys() - before.keys(), before.keys() - after.keys()
    details = ["新增 " + k for k in sorted(added)] + ["删除 " + k for k in sorted(removed)]
    location_only = 0
    for key in sorted(before.keys() & after.keys()):
        a, b = before[key], after[key]
        fields = [f for f in sorted(a.keys() | b.keys()) if a.get(f) != b.get(f)]
        if fields:
            # related 的第二列是路径和行号，其余列记录类型与加载条件。
            def related(t):
                return {k: (v[0], v[2]) for k, v in t.get("related", {}).items()}
            if set(fields) <= {"source", "code", "files", "related"} and related(a) == related(b):
                location_only += 1
            if "degrees" in fields and len(a["degrees"]) == len(b["degrees"]):
                fields.remove("degrees")
                for i, (left, right) in enumerate(zip(a["degrees"], b["degrees"])):
                    fields.extend(f"degrees[{i}].{f}" for f in sorted(left.keys() | right.keys())
                                  if left.get(f) != right.get(f))
            details.append(key + " · " + ", ".join(fields))
    details.extend("索引字段 " + f for f in sorted(old.keys() | index.keys())
                   if f != "traits" and old.get(f) != index.get(f))
    return outcome("FAIL", f"快照过期，新增 {len(added)}，删除 {len(removed)}，仅引用位置字段变化 {location_only}，差异 {len(details)} 项", details=details)


def reports(index, cases, rows, render):
    different = []
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        render(index, cases, audit.load("Findings"), output=root)
        for path in root.rglob("*.md"):
            rel = path.relative_to(root)
            saved = audit.OUT / rel
            if not saved.is_file() or audit.read(path) != audit.read(saved):
                different.append(rel.as_posix())
    report = audit.REPORT / "静态扫描报告.md"
    expected = ["|" + "|".join(row) + "|" for row in rows]
    if not report.exists() or [s for s in audit.read(report).splitlines()
                               if re.match(r"^\|[A-Z]+\d+\|", s)] != expected:
        different.append(report.name)
    return outcome("FAIL" if different else "PASS", f"报告差异 {len(different)} 份", details=different)


def review(index, cases, changed):
    stale = [k + " " + c["title"] for k, c in cases.items() if changed(c, index["traits"])]
    runtime = sum(bool(c["runtime"]) for c in cases.values())
    return outcome("WARN" if stale else "PASS",
                   f"共 {len(cases)} 案，需复审 {len(stale)}，游戏验证 {runtime}", stale=len(stale), runtime=runtime, details=stale)


def probe(name, data):
    script = TESTS / PROBES[name]
    if not script.is_file():
        return outcome("ERROR", f"缺少 {script}")
    if script.suffix == ".csproj":
        cmd = ["dotnet", "run", "--project", script, "-c", "Release", "--", data]
    elif script.suffix == ".cs":
        cmd = ["dotnet", "run", "--file", script, "--", data]
    else:
        cmd = PYTHON + [script]
        if name == "AbilityFx":
            cmd.append(data)
    row, out = process(cmd)
    if row["status"] == "PASS":
        row["message"] = next((s for s in out.splitlines() if s.startswith("PASS")), row["message"])
        if name == "TraitSave":
            warnings = [s for s in out.splitlines() if s.startswith("WARN ")]
            if warnings:
                row.update(status="WARN", message=" / ".join([row["message"], *warnings]))
    return row


def unit_status(stats):
    if not stats["total"] or stats["failed"] or stats["errors"]:
        return "FAIL"
    return "WARN" if stats["skipped"] else "PASS"


def units():
    with tempfile.TemporaryDirectory() as tmp:
        target = Path(tmp) / "unit.json"
        row, _ = process(PYTHON + [__file__, target])
        if not target.is_file():
            if row["status"] != "ERROR":
                row.update(status="ERROR", message="测试进程未产生统计")
            return row
        stats = json.loads(audit.read(target))
    row.update(stats)
    if row["status"] == "PASS":
        row["status"] = unit_status(stats)
    row["message"] = ("{passed}/{total} 通过，失败 {failed}，异常 {errors}，跳过 {skipped}").format(**stats)
    return row


if __name__ == "__main__":
    # 独立进程运行 unittest，直接使用 TestResult，避免解析本地化输出。
    suite = unittest.defaultTestLoader.discover(str(TESTS))
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    failures = [str(t) for t, _ in result.failures] + list(map(str, result.unexpectedSuccesses))
    errors = [str(t) for t, _ in result.errors]
    skipped = len(result.skipped) + len(result.expectedFailures)
    stats = dict(total=result.testsRun, failed=len(failures), errors=len(errors), skipped=skipped,
                 passed=max(0, result.testsRun - len(failures) - len(errors) - skipped), details=failures + errors)
    audit.write(Path(sys.argv[1]), json.dumps(stats))
    sys.exit(int(unit_status(stats) == "FAIL"))
