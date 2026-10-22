# -*- coding: utf-8 -*-
"""第四批次（第 1 步）：四个地面法阵转静态 + 寿命对齐前摇。

对象与归属：
  CalmRing       凝神静气  前摇 240 tick = 4.0 秒
  SacrificeRing  舍己救人  前摇 900 tick = 15.0 秒
  ClockRing      时空加速  前摇 600 tick = 10.0 秒（本来就是 Static + MoteGlow，只补寿命与压色）
  PawRing        始源驯化  前摇 900 tick = 15.0 秒

做法沿用第三批次的铁律：
  常亮法阵必须用 `Graphic_Fleck` + `MoteGlow`（MoteGlowPulse* 是脉冲 shader，
  `_Interval` 只改脉动快慢，永远停不下来）；MoteGlow 不读 shaderParameters._Color，
  压色走 graphicData 的 `<color>`。
  寿命 = fadeIn + solidTime + fadeOutTime 必须等于前摇，否则技能结束了法阵还在。

**不动的环**：WildRing 保留脉冲 + growthRate（它在始源驯化里当「大地波纹」用，
就是要一次次向外扩开的一次性波纹，不是常亮法阵）；DataGrid / BloodRing 保留
短命外扩（数字分析与随身血浆前摇只有 1 秒，主人已定「就做成瞬发闪光」）。
"""
import io
import re

FL = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"

# defName: (color, drawSize, fadeIn, solid, fadeOut)
PLAN = {
    "QING_Fleck_CalmRing":      ("(0.55, 0.68, 0.82, 1)", "3.0,3.0",  "0.25", "3.55",  "0.20"),
    "QING_Fleck_SacrificeRing": ("(0.78, 0.42, 0.44, 1)", "3.2,3.2",  "0.40", "14.30", "0.30"),
    "QING_Fleck_ClockRing":     ("(0.85, 0.74, 0.42, 1)", "3.2,3.2",  "0.25", "9.50",  "0.25"),
    "QING_Fleck_PawRing":       ("(0.52, 0.74, 0.46, 1)", "3.2,3.2",  "0.40", "14.30", "0.30"),
}


def span(t, name):
    i = t.index("<defName>%s</defName>" % name)
    return t.rindex("<FleckDef", 0, i), t.index("</FleckDef>", i)


def set_tag(txt, tag, value, indent="      "):
    """有则替换，无则加在 texPath 后面。"""
    m = re.search(r"<%s>[^<]*</%s>" % (tag, tag), txt)
    if m:
        return txt[:m.start()] + "<%s>%s</%s>" % (tag, value, tag) + txt[m.end():]
    k = re.search(r"<texPath>[^<]*</texPath>", txt)
    if not k:
        raise RuntimeError("找不到 texPath 作插入锚点")
    ins = "\n%s<%s>%s</%s>" % (indent, tag, value, tag)
    return txt[:k.end()] + ins + txt[k.end():]


def drop_tag(txt, tag):
    return re.sub(r"[ \t]*<%s>[^<]*</%s>[ \t]*\r?\n" % (tag, tag), "", txt)


def main():
    with io.open(FL, "r", encoding="utf-8", newline="") as f:
        t = f.read()

    for name, (color, size, fin, sol, fout) in PLAN.items():
        s, e = span(t, name)
        b = t[s:e]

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

        # 压色：始终重写 <color>，保证幂等
        if re.search(r"<color>[^<]*</color>", b):
            b = re.sub(r"<color>[^<]*</color>", "<color>%s</color>" % color, b)
        else:
            k = b.index("<graphicClass>Graphic_Fleck</graphicClass>")
            k += len("<graphicClass>Graphic_Fleck</graphicClass>")
            b = b[:k] + "\n      <color>%s</color>" % color + b[k:]

        t = t[:s] + b + t[e:]
        total = float(fin) + float(sol) + float(fout)
        print("OK  %-26s %s  size=%s  寿命=%.2f 秒" % (
            name.replace("QING_Fleck_", ""), color, size, total))

    with io.open(FL, "w", encoding="utf-8", newline="") as f:
        f.write(t)

    print("\n---- 复查 ----")
    for name, (color, size, fin, sol, fout) in PLAN.items():
        s, e = span(t, name)
        b = t[s:e]
        print("%-26s class=%-4s shader=%-4s sp=%-2s gr=%-2s solid=%-6s layer=%s" % (
            name.replace("QING_Fleck_", ""),
            "OK" if "<graphicClass>Graphic_Fleck<" in b else "!!",
            "OK" if "<shaderType>MoteGlow</shaderType>" in b else "!!",
            "有" if "<shaderParameters>" in b else "无",
            "有" if "<growthRate>" in b else "无",
            (re.search(r"<solidTime>([^<]+)</solidTime>", b) or [None, "?"])[1],
            (re.search(r"<altitudeLayer>([^<]+)</altitudeLayer>", b) or [None, "?"])[1]))


if __name__ == "__main__":
    main()
