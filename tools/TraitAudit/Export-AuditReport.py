"""根据已审核记录生成 Markdown，绝不自动更新复审基线。"""
from collections import Counter, defaultdict
from urllib.parse import quote
from audit import OUT, build, dump, fingerprint, load, write

DIMS = "定义 描述 触发 数值 时间 增删 抑制 存读档 特殊状态 组合 兼容 界面".split()


def link(label, path, prefix=""):
    return f"[{label}]({prefix}{quote(path, safe='/')})"


def changed(case, traits):
    files = set(case["files"])
    for member in case["members"]:
        if member not in traits:
            return True
        files.update(traits[member]["files"])
    return fingerprint(files) != case["baseline"]


def render(index, cases, problems, *, output=None):
    out = OUT if output is None else output
    reports = out / "Reports"
    traits = index["traits"]
    owners, by_trait = defaultdict(list), defaultdict(list)
    overview = ["# 首轮审计进度", "", "每个案例只覆盖列明的判断。E3 仅指隔离探针实际覆盖的部分，羁绊两案共用同一探针。", "",
                "|案例|证据|判定|文件变动|", "|---|---|---|---|"]
    stale = []
    for cid, c in cases.items():
        dirty = changed(c, traits)
        if dirty:
            stale.append(cid)
        marks = []
        for fid in c["findings"]:
            owners[fid].append(cid)
            marks.append(fid+" "+problems[fid]["state"])
        verdict = "、".join(marks) or "PASS（限已查项）"
        name = cid + " " + c["title"]
        overview.append(f'|{link(name,c["path"],"../")}|{c["evidence"]}|{verdict}|{"需复审" if dirty else "未变"}|')
        for key in c["keys"]:
            if key in traits:
                by_trait[key].append(cid)
        lines = ["# " + name, "", " · ".join(c["keys"] or ["公共框架"]), "",
                 f'**{c["evidence"]} · {verdict}**', ""]
        if dirty:
            lines += ["> 文件已变，以下是原审计快照。行号和结论需复核。", ""]
        lines += ["## 核对结果", "", c["observation"], "", "## 预期与复测", "", c["expected"]+"。",
                  "", c["test"], "", "游戏验证已记录。" if c["runtime"] else "尚未在游戏内运行。请使用独立测试存档。",
                  "", "## 证据位置", ""]
        for at in c["locations"]:
            path, num = at.rsplit(":",1)
            lines.append("- "+link(path.split("/")[-1]+" 第 "+num+" 行",path,"../../"))
        lines += ["", "## 检查范围", "", "|维度|本轮记录|", "|---|---|"]
        for i, dim in enumerate(DIMS,1):
            code = f"A{i:02}"
            mark = "已抽查，见上文" if code in c["dimensions"] else "PENDING"
            lines.append(f"|{code} {dim}|{mark}|")
        lines += ["", "[问题追踪](../问题追踪.md) · [审计标准](../审计标准.md) · [进度](../Reports/审计进度报告.md)"]
        target = out / c["path"]
        if not target.resolve().is_relative_to(out.resolve()):
            raise ValueError(f"案例路径越界 {target}")
        write(target, "\n".join(lines))

    issues = ["# 问题追踪", "", "问题按根因去重。每项的源码位置和复测步骤在关联案例内。"]
    if not problems:
        issues += ["", "当前清单为空。已处理事项见 [首轮结案记录](Reports/首轮结案记录.md)。"]
    for key, p in problems.items():
        issues += ["", "## "+key+" · "+p["title"], "",
                   " · ".join(p[x] for x in ("severity","state","evidence","progress")), "",
                   p["detail"], "", p["action"], "",
                   "、".join(link(cid+" "+cases[cid]["title"],cases[cid]["path"]) for cid in owners[key])]
    write(out/"问题追踪.md", "\n".join(issues))
    table = ["# 特性审计总表", "", "单体审计和组合审计分别列出。仅被羁绊引用不算单体完成。", "",
             "|名称|DefName|范围|稀有度|单体|组合|", "|---|---|---|---|---|---|"]
    single = 0
    for key,t in traits.items():
        cols = [[],[]]
        for cid in by_trait[key]:
            c = cases[cid]
            cols[int(len(c["keys"])>1)].append(link(cid + (" 复审" if cid in stale else ""),c["path"]))
        single += bool(cols[0])
        table.append("|"+"|".join([t["label"],key,t["category"],",".join(t["rarity"]) or "—",
                                  " ".join(cols[0]) or "PENDING"," ".join(cols[1]) or "—"])+"|")
    write(out/"审计总表.md", "\n".join(table))
    counts = Counter(t["category"] for t in traits.values())
    intro = [f'索引 {len(traits)} 项，常规 {counts["普通审计范围"]}、空白 {counts["空白"]}、测试 {counts["测试"]}。单体抽查 {single} 项。',
             "",f'共 {len(cases)} 案，{sum(c["automated"] for c in cases.values())} 案关联隔离探针，游戏内验证 {sum(c["runtime"] for c in cases.values())} 案。需复审 {len(stale)} 案。',
             "", " · ".join(f"{state} {n}" for state,n in Counter(p["state"] for p in problems.values()).items()),
             "", "[问题追踪](../问题追踪.md) · [全部特性](../审计总表.md) · [静态线索](静态扫描报告.md)", ""]
    overview[2:2] = intro
    write(reports/"审计进度报告.md", "\n".join(overview))
    print(len(cases), "cases;", len(stale), "stale;", single, "single traits")


if __name__ == "__main__":
    index = build()
    dump("TraitIndex",index)
    render(index,load("AuditStatus"),load("Findings"))
