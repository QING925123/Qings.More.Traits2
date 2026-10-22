# -*- coding: utf-8 -*-
"""把六个老技能的持续环也改成静态 MoteGlow（用户「一起改」）。

对象与引用位置：
  CraftRing    工匠试炼 · QING_Effecter_CraftTrial + CFx 落定环
  HolyRing     神圣指引 · QING_Effecter_DivineGuidance 地面环
  EMPWave      电磁脉冲 · QING_Effecter_EMPWarmup + CFx 落定环
  ObsessInner  病娇执念 · QING_Effecter_ObsessionWarmup 血色内环 + CFx
  RecallCore   群体召回 · QING_Effecter_MassRecall
  HeartPulse   病娇执念 · QING_Effecter_ObsessionWarmup 心形脉冲

做法与上一批一致：`Graphic_FleckPulse` -> `Graphic_Fleck`，
`MoteGlowPulse/PulseLow` -> `MoteGlow`，删掉 shaderParameters（MoteGlow 不读），
压色改由 graphicData 的 `<color>` 承担。

压色策略：原 `_Color` 各通道 × 0.72。这几个老环原来的压色普遍偏白（0.85 上下），
换成 MoteGlow 后没有脉冲的暗相兜底，会显得更亮，所以统一压一档。

注意：**病娇执念**原本设计是「两层环靠 _Interval 的 1:2 比例交错呼吸
（0.75 秒 / 0.375 秒）」，改静态后这个交错呼吸会消失，两圈都变成恒定亮度。
"""
import io
import re

FL = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"

RINGS = [
    "QING_Fleck_CraftRing",
    "QING_Fleck_HolyRing",
    "QING_Fleck_EMPWave",
    "QING_Fleck_ObsessInner",
    "QING_Fleck_RecallCore",
    "QING_Fleck_HeartPulse",
]

DIM = 0.72


def fleck_span(t, name):
    i = t.index("<defName>%s</defName>" % name)
    return t.rindex("<FleckDef", 0, i), t.index("</FleckDef>", i)


def main():
    with io.open(FL, "r", encoding="utf-8", newline="") as f:
        t = f.read()
    sep = "\r\n" if "\r\n" in t else "\n"

    for name in RINGS:
        s, e = fleck_span(t, name)
        blk = t[s:e]
        if "<shaderType>MoteGlow</shaderType>" in blk:
            print("SKIP: %s 已是静态" % name)
            continue

        # 原压色
        m = re.search(r"<_Color>\(([^)]*)\)</_Color>", blk)
        if m:
            parts = [float(x.strip()) for x in m.group(1).split(",")]
        else:
            parts = [0.85, 0.85, 0.85, 1.0]
        while len(parts) < 4:
            parts.append(1.0)
        rgb = [round(min(1.0, c * DIM), 2) for c in parts[:3]]
        color = "(%s, %s, %s, %s)" % (rgb[0], rgb[1], rgb[2], parts[3])

        # 删 shaderParameters
        blk2 = re.sub(r"[ \t]*<shaderParameters>.*?</shaderParameters>[ \t]*", "",
                      blk, flags=re.S)

        # 换 class / shader
        blk2 = blk2.replace("<graphicClass>Graphic_FleckPulse</graphicClass>",
                            "<graphicClass>Graphic_Fleck</graphicClass>")
        blk2 = blk2.replace("<shaderType>MoteGlowPulseLow</shaderType>",
                            "<shaderType>MoteGlow</shaderType>")
        blk2 = blk2.replace("<shaderType>MoteGlowPulse</shaderType>",
                            "<shaderType>MoteGlow</shaderType>")

        # 插 color
        anchor = "<graphicClass>Graphic_Fleck</graphicClass>"
        if "<color>" not in blk2:
            k = blk2.index(anchor) + len(anchor)
            blk2 = blk2[:k] + sep + "      <color>" + color + "</color>" + blk2[k:]

        t = t[:s] + blk2 + t[e:]
        print("OK  : %-28s -> Graphic_Fleck + MoteGlow, color=%s" % (name, color))

    with io.open(FL, "w", encoding="utf-8", newline="") as f:
        f.write(t)

    # 复查
    print()
    for name in RINGS:
        s, e = fleck_span(t, name)
        blk = t[s:e]
        print("%-28s class=%-4s shader=%-4s 残留sp=%s color=%s" % (
            name,
            "OK" if "<graphicClass>Graphic_Fleck</graphicClass>" in blk else "!!",
            "OK" if "<shaderType>MoteGlow</shaderType>" in blk else "!!",
            "有" if "<shaderParameters>" in blk else "无",
            (re.search(r"<color>\(([^)]*)\)</color>", blk) or [None, "NONE"])[1]))


if __name__ == "__main__":
    main()
