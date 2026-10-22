# -*- coding: utf-8 -*-
"""第五批次（第 1 步）：五个地面环转静态 + 寿命对齐前摇；MindRing 特殊处理。

对象与归属（前摇 → 环寿命必须卡死，否则技能结束了法阵还在）：
  MindRing     心理干预  300 tick = 5.0 秒  —— 特殊：保留 AdditiveChangeHue 色相漂移
  DecayRing    朽壤催生  180 tick = 3.0 秒
  ScourgeRing  严刑拷打 3600 tick = 60.0 秒
  WarRing      战意激发  180 tick = 3.0 秒
  CaravanRing  召唤商队  300 tick = 5.0 秒  （本来就是 Static + MoteGlow）
  TargetRing   致命锁定  600 tick = 10.0 秒

**MindRing 为什么不动 shader**：它用的是 `AdditiveChangeHue`，靠 `_ChangeSpeed`
让色相缓慢流转，不是亮度脉冲 —— 本来就不闪，反而是全项目唯一的「情绪流转」手法，
正好配心理干预。所以只拉长寿命、去掉 growthRate，shader 与 graphicClass 原样保留。

其余五个按第三/四批次的铁律转静态：`Graphic_FleckPulse`→`Graphic_Fleck`、
`MoteGlowPulse*`→`MoteGlow`、删 shaderParameters、压色改由 `<color>` 承担。
"""
import io
import re

FL = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"

# defName: (mode, color, drawSize, fadeIn, solid, fadeOut)
PLAN = {
    "QING_Fleck_MindRing":     ("keep",  None,                  "2.6,2.6", "0.25", "3.60",  "1.15"),
    "QING_Fleck_DecayRing":    ("static", "(0.62, 0.55, 0.40, 1)", "3.0,3.0", "0.18", "2.20", "0.62"),
    "QING_Fleck_ScourgeRing":  ("static", "(0.78, 0.32, 0.32, 1)", "3.2,3.2", "0.25", "59.00", "0.75"),
    "QING_Fleck_WarRing":      ("static", "(0.88, 0.40, 0.32, 1)", "3.2,3.2", "0.15", "2.10", "0.75"),
    "QING_Fleck_CaravanRing":  ("static", "(0.85, 0.72, 0.40, 1)", "3.0,3.0", "0.15", "4.00", "0.85"),
    "QING_Fleck_TargetRing":   ("static", "(0.88, 0.48, 0.38, 1)", "3.2,3.2", "0.20", "9.20", "0.60"),
}


def span(t, name):
    i = t.index("<defName>%s</defName>" % name)
    return t.rindex("<FleckDef", 0, i), t.index("</FleckDef>", i)


def set_tag(txt, tag, value, indent="      "):
    m = re.search(r"<%s>[^<]*</%s>" % (tag, tag), txt)
    if m:
        return txt[:m.start()] + "<%s>%s</%s>" % (tag, value, tag) + txt[m.end():]
    k = re.search(r"<texPath>[^<]*</texPath>", txt)
    ins = "\n%s<%s>%s</%s>" % (indent, tag, value, tag)
    return txt[:k.end()] + ins + txt[k.end():]


def drop_tag(txt, tag):
    return re.sub(r"[ \t]*<%s>[^<]*</%s>[ \t]*\r?\n" % (tag, tag), "", txt)


def main():
    with io.open(FL, "r", encoding="utf-8", newline="") as f:
        t = f.read()

    for name, (mode, color, size, fin, sol, fout) in PLAN.items():
        s, e = span(t, name)
        b = t[s:e]

        if mode == "static":
            if "<shaderParameters>" in b:
                b = re.sub(r"[ \t]*<shaderParameters>.*?</shaderParameters>[ \t]*\r?\n?", "", b, flags=re.S)
            b = b.replace("<graphicClass>Graphic_FleckPulse</graphicClass>",
                          "<graphicClass>Graphic_Fleck</graphicClass>")
            b = b.replace("<shaderType>MoteGlowPulseLow</shaderType>", "<shaderType>MoteGlow</shaderType>")
            b = b.replace("<shaderType>MoteGlowPulse</shaderType>", "<shaderType>MoteGlow</shaderType>")

        b = set_tag(b, "drawSize", size)
        b = set_tag(b, "altitudeLayer", "LowPlant")
        b = set_tag(b, "fadeInTime", fin)
        b = set_tag(b, "solidTime", sol)
        b = set_tag(b, "fadeOutTime", fout)
        b = drop_tag(b, "growthRate")

        if color:
            if re.search(r"<color>[^<]*</color>", b):
                b = re.sub(r"<color>[^<]*</color>", "<color>%s</color>" % color, b)
            else:
                k = b.index("<graphicClass>Graphic_Fleck</graphicClass>")
                k += len("<graphicClass>Graphic_Fleck</graphicClass>")
                b = b[:k] + "\n      <color>%s</color>" % color + b[k:]

        t = t[:s] + b + t[e:]
        print("OK  %-26s %-7s 寿命 %.2f 秒  color=%s" % (
            name.replace("QING_Fleck_", ""), mode, float(fin) + float(sol) + float(fout), color or "（保留）"))

    with io.open(FL, "w", encoding="utf-8", newline="") as f:
        f.write(t)

    print("\n---- 复查 ----")
    for name, (mode, color, size, fin, sol, fout) in PLAN.items():
        s, e = span(t, name)
        b = t[s:e]
        g = lambda k: (re.search(r"<%s>([^<]+)</%s>" % (k, k), b) or [None, "?"])[1]
        print("%-16s %-14s %-16s solid=%-6s layer=%-10s gr=%-2s sp=%s" % (
            name.replace("QING_Fleck_", ""), g("graphicClass"), g("shaderType"),
            g("solidTime"), g("altitudeLayer"),
            "有" if "<growthRate>" in b else "无",
            "有" if "<shaderParameters>" in b else "无"))


if __name__ == "__main__":
    main()
