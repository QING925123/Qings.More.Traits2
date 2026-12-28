"""从任意目录运行。审计结果只读，过程日志按检查项分开保存。"""
import argparse
from collections import Counter
from contextlib import redirect_stdout, redirect_stderr
from datetime import datetime
import runpy
import sys
import time
import traceback
import uuid
from pathlib import Path

import audit
import regression_checks as checks
import regression_report as report

BASE = checks.HERE / ".regression"


def select(mode, probe):
    if mode != "Targeted":
        if probe is not None:
            raise ValueError("仅 Targeted 模式接受 -Probe")
        return list(checks.PROBES) if mode == "Full" else []
    names = {key.lower(): key for key in checks.PROBES}
    requested = [s.strip().lower() for s in (probe or "").split(",")]
    if not all(name in names for name in requested):
        raise ValueError("请指定有效探针 " + ", ".join(checks.PROBES))
    return list(dict.fromkeys(names[s] for s in requested))


class Run:
    def __init__(self, folder):
        self.folder = folder
        self.rows = []
        (folder / "logs").mkdir(parents=True)

    def step(self, key, func, *args):
        start = time.monotonic()
        name = f"logs/{key}.log"
        print(f"[RUN] {key}", flush=True)
        with (self.folder / name).open("w", encoding="utf8") as log:
            with redirect_stdout(log), redirect_stderr(log):
                try:
                    row = func(*args)
                except Exception as exc:
                    traceback.print_exc()
                    row = checks.outcome("ERROR", f"{type(exc).__name__} {exc}")
                print(row["message"])
                for detail in row.get("details", []):
                    print(detail)
        row.update(id=key, seconds=round(time.monotonic() - start, 3), log=name)
        self.rows.append(row)
        print(f'[{row["status"]}] {key}  {row["seconds"]}s  {row["message"]}', flush=True)
        return row

    def skip(self, key, reason):
        self.step(key, checks.outcome, "SKIP", reason)

    def audits(self, full):
        context = {}

        def scan():
            index = context["index"] = audit.build()
            rows = context["rows"] = audit.scan_rows(index)
            return checks.static_checks(rows)

        def load_cases():
            context["export"] = runpy.run_path(str(checks.HERE / "Export-AuditReport.py"))
            context["cases"] = audit.load("AuditStatus")
            return checks.review(index, context["cases"], context["export"]["changed"])

        self.step("AUDIT001", scan)
        index = context.get("index")
        if index is None:
            for key in ("AUDIT002", "AUDIT003", "AUDIT004"):
                self.skip(key, "无法构建索引")
            return
        self.step("AUDIT002", checks.snapshot, index, audit.DATA / "TraitIndex.json")
        self.step("AUDIT004", load_cases)
        if not full:
            self.skip("AUDIT003", "仅 Full 比较报告")
        elif "cases" in context and "rows" in context:
            self.step("AUDIT003", checks.reports, index, context["cases"],
                      context["rows"], context["export"]["render"])
        else:
            self.skip("AUDIT003", "缺少审计数据")

    def execute(self, mode, selected, data):
        full = mode == "Full"
        env = self.step("ENV", checks.environment, selected, data)
        self.step("BUILD002", checks.sources)
        self.step("REG001", checks.registry)
        self.audits(full)
        self.step("BUILD001", checks.build, full)
        self.step("UNIT", checks.units)
        for key in checks.PROBES:
            if key not in selected:
                self.skip(key, "模式未选择")
            elif key == "Ideology" and any("缺少游戏数据" in d for d in env.get("details", [])):
                self.skip(key, "游戏数据目录不完整")
            else:
                self.step(key, checks.probe, key, data)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mode", type=str.title, choices=("Quick", "Full", "Targeted"), default="Full")
    parser.add_argument("--probe")
    parser.add_argument("--data", type=Path, required=True)
    parser.add_argument("--strict", action="store_true")
    args = parser.parse_args()
    try:
        selected = select(args.mode, args.probe)
    except ValueError as exc:
        parser.error(str(exc))
    started = datetime.now().astimezone()
    clock = time.monotonic()
    folder = BASE / "history" / (started.strftime("%Y%m%d-%H%M%S-") + uuid.uuid4().hex[:12])
    if folder.resolve().parents[1] != BASE.resolve() or BASE.resolve().parent != checks.HERE:
        raise ValueError("报告路径越界")
    run = Run(folder)
    print(f"青的更多特性 · {args.mode} · {folder}")
    run.execute(args.mode, selected, args.data.resolve())
    status, code = report.verdict(run.rows, args.strict)
    elapsed = round(time.monotonic() - clock, 3)
    counts = dict(Counter(row["status"] for row in run.rows))
    result = dict(started=started.isoformat(), mode=args.mode, strict=args.strict, probes=selected,
                  status=status, exitCode=code, durationSeconds=elapsed, counts=counts, checks=run.rows)
    report.save(folder, result)
    report.publish(folder)
    for row in run.rows:
        if row["status"] in ("FAIL", "ERROR"):
            print(row["id"], row["message"], folder / row["log"])
    if selected:
        passed = sum(r["id"] in selected and r["status"] == "PASS" for r in run.rows)
        print(f"探针通过 {passed}/{len(selected)}")
    print(f"{status} · {elapsed}s · {counts} · exit {code}")
    print(folder / "summary.md")
    return code


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        traceback.print_exc()
        sys.exit(2)
