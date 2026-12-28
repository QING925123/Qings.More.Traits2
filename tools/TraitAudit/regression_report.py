"""统一判定与本地归档。每次运行只写独立目录，完成后发布 latest。"""
import json
import re
import shutil

from audit import write

OWNER = "Qing.More.Traits2/regression-v1"


def verdict(checks, strict):
    states = {row["status"] for row in checks}
    if not states or "ERROR" in states or states == {"SKIP"}:
        return "ERROR", 2
    if "FAIL" in states:
        return "FAIL", 1
    if "WARN" in states:
        return "WARN", 3 if strict else 0
    return "PASS", 0


def save(folder, result):
    write(folder / "results.json", json.dumps(result, ensure_ascii=False, indent=2))
    lines = ["# 青的更多特性 · 回归检查", "",
             f'{result["started"]} · {result["mode"]} · {"严格" if result["strict"] else "普通"}模式',
             "", f'**{result["status"]}** · 退出码 {result["exitCode"]} · 总耗时 {result["durationSeconds"]} 秒',
             "", " · ".join(f"{s} {n}" for s, n in result["counts"].items()),
             "", "|检查与日志|状态|秒|结果|", "|---|---|---:|---|"]
    for row in result["checks"]:
        msg = row["message"].replace("|", "｜").replace("\n", " ")
        lines.append(f'|[{row["id"]}]({row["log"]})|{row["status"]}|{row["seconds"]}|{msg}|')
    for row in result["checks"]:
        if row["status"] in ("FAIL", "ERROR", "WARN"):
            lines += ["", f'## {row["id"]} · {row["status"]}', "", row["message"], ""]
            lines += ["- " + item for item in row.get("details", [])]
    lines += ["", "隔离探针使用临时工程或本机游戏数据。本报告不代表游戏内验证。"]
    write(folder / "summary.md", "\n".join(lines))


def owned(folder):
    marker = folder / ".owner"
    return (folder.is_dir() and not folder.is_symlink() and
            not getattr(folder, "is_junction", lambda: False)() and
            folder.resolve().parent == folder.parent.resolve() and
            marker.is_file() and marker.read_text("utf8").strip() == OWNER)


def publish(folder, keep=10):
    history = folder.parent
    base = history.parent
    if history.resolve().parent != base.resolve():
        raise ValueError("历史目录越界")
    write(folder / ".owner", OWNER)
    latest = base / "latest"
    if latest.exists() and not owned(latest):
        raise ValueError(f"拒绝替换未知目录 {latest}")
    stage = base / ("publish-" + folder.name)
    shutil.copytree(folder, stage)
    if latest.exists():
        latest.rename(stage.with_suffix(".old"))
    previous = stage.with_suffix(".old")
    try:
        stage.rename(latest)
    except OSError:
        if not latest.exists() and owned(previous):
            previous.rename(latest)
        raise
    if owned(previous):
        shutil.rmtree(previous)
    runs = sorted((p for p in history.iterdir()
                   if re.fullmatch(r"\d{8}-\d{6}-[0-9a-f]{12}", p.name) and owned(p)),
                  key=lambda p: p.stat().st_mtime_ns, reverse=True)
    for old in runs[keep:]:
        shutil.rmtree(old)
