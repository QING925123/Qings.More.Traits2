# -*- coding: utf-8 -*-
"""修正「地面法阵一闪一闪」+ 灵潜收尾环活得比技能久。

## 一、为什么一直闪

`MoteGlowPulse` / `MoteGlowPulseLow` 是**脉冲** shader，`_Interval` 只决定脉动快慢，
脉动本身永远不会停 —— 把 `_Interval` 从 0.18 调到 0.70，结果是「慢慢闪」，
不是「不闪」。想要常亮必须换 `MoteGlow`。

代价：`MoteGlow` 不读 `shaderParameters` 里的 `_Color`，压色改由 `graphicData` 的
`<color>` 承担（`Graphic_Fleck.DrawFleck` 里 `color = base.Color * drawData.color`）。

本次只改我们这几批次动过的 7 个持续环（爆环型的短命环不动，它们闪得对）：
  RitualRing 荒野 / SpeedRing 加速 / ShieldRing 护盾 / MirrorRing 镜影
  SpiritWoodRing 灵木 / DiveRipple 灵潜 / SightRing 灵视

## 二、灵潜收尾环超时

`QING_Effecter_SpiritDive` 收尾那颗 `TriggeredDelayed 3582 → DiveRipple`，
而 DiveRipple 的 solidTime 是 58 秒 —— 它在第 59.7 秒生成，要活到第 119 秒，
技能 60 秒就结束了，环还在原地亮一分钟。删掉，收尾只留星尘溃散。
"""
import io
import re

FL = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"
EF = "MoreTraits/1.7/Defs/QingEffects/QING_EffecterDefs.xml"

# 7 个持续环：defName -> 压色（沿用原 _Color 值，只是改由 graphicData.color 承担）
RINGS = [
    "QING_Fleck_RitualRing",
    "QING_Fleck_SpeedRing",
    "QING_Fleck_ShieldRing",
    "QING_Fleck_MirrorRing",
    "QING_Fleck_SpiritWoodRing",
    "QING_Fleck_DiveRipple",
    "QING_Fleck_SightRing",
]


def read(p):
    with io.open(p, "r", encoding="utf-8", newline="") as f:
        return f.read()


def write(p, s):
    with io.open(p, "w", encoding="utf-8", newline="") as f:
        f.write(s)


def fleck_span(text, def_name):
    i = text.index("<defName>%s</defName>" % def_name)
    s = text.rindex("<FleckDef", 0, i)
    e = text.index("</FleckDef>", i) + len("</FleckDef>")
    return s, e


def main():
    t = read(FL)
    sep = "\r\n" if "\r\n" in t else "\n"

    for name in RINGS:
        s, e = fleck_span(t, name)
        blk = t[s:e]
        if "<shaderType>MoteGlow</shaderType>" in blk:
            print("SKIP: %s 已是静态 MoteGlow" % name)
            continue

        # 1) 取原压色值
        m = re.search(r"<_Color>\(([^)]*)\)</_Color>", blk)
        color = "(%s)" % m.group(1).strip() if m else "(0.85, 0.85, 0.85, 1)"

        # 2) 删整个 shaderParameters 块（MoteGlow 不读它）
        blk2 = re.sub(r"[ \t]*<shaderParameters>.*?</shaderParameters>[ \t]*" + re.escape(sep) + "?",
                      "", blk, flags=re.S)
        if blk2 == blk:
            print("!!   %s 没找到 shaderParameters" % name)

        # 3) 换 graphicClass / shaderType
        blk2 = blk2.replace("<graphicClass>Graphic_FleckPulse</graphicClass>",
                            "<graphicClass>Graphic_Fleck</graphicClass>")
        blk2 = blk2.replace("<shaderType>MoteGlowPulseLow</shaderType>",
                            "<shaderType>MoteGlow</shaderType>")
        blk2 = blk2.replace("<shaderType>MoteGlowPulse</shaderType>",
                            "<shaderType>MoteGlow</shaderType>")

        # 4) 在 graphicClass 后插入 color（MoteGlow 靠它压色）
        anchor = "<graphicClass>Graphic_Fleck</graphicClass>"
        if "<color>" not in blk2:
            indent = "      "
            k = blk2.index(anchor) + len(anchor)
            blk2 = (blk2[:k] + sep + indent + "<color>" + color + "</color>"
                    + blk2[k:])

        t = t[:s] + blk2 + t[e:]
        print("OK  : %-30s -> Graphic_Fleck + MoteGlow, color=%s" % (name, color))

    write(FL, t)

    # ---- 灵潜收尾：删掉那颗活 58 秒的环 ----
    e = read(EF)
    csep = "\r\n" if "\r\n" in e else "\n"
    i = e.index("<defName>QING_Effecter_SpiritDive</defName>")
    s = e.rindex("<EffecterDef>", 0, i)
    end = e.index("</EffecterDef>", i)
    blk = e[s:end]
    # 找「TriggeredDelayed 3582 且 fleckDef 是本 Effecter 里唯一的 DiveRipple」
    pat = re.compile(
        r"[ \t]*<li>[ \t]*" + re.escape(csep) +
        r"(?:(?!</li>).)*?<fleckDef>QING_Fleck_DiveRipple</fleckDef>"
        r"(?:(?!</li>).)*?</li>", re.S)
    hits = pat.findall(blk)
    if not hits:
        print("SKIP: 灵潜收尾环已删")
    else:
        # 只删收尾那颗（带 initialDelayTicks 的），起手那颗是 SprayerTriggered 不带延迟
        for h in hits:
            if "initialDelayTicks" in h:
                blk = blk.replace(h, "")
                print("OK  : 灵潜收尾环已删除（solidTime 58 秒，会活到第 119 秒）")
        e = e[:s] + blk + e[end:]
        write(EF, e)

    print("OK: 修正完成")


if __name__ == "__main__":
    main()
