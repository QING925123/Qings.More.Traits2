# -*- coding: utf-8 -*-
"""一次性脚本：1.7 特效强化第一批次 —— 三处 ContinuousFx 调参 + 修一处 XML 注释里的尖括号。
XML 注释内出现 ASCII 尖括号虽被 expat 接受，但违反本项目既定约定（见 AGENTS.md），统一改全角。
执行完即可删除。
"""
import sys

ABS_PATH = r"MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml"
FLECK_PATH = r"MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"

T = "\t"


def read(p):
    with open(p, "r", encoding="utf-8", newline="") as f:
        return f.read()


def write(p, s):
    with open(p, "w", encoding="utf-8", newline="") as f:
        f.write(s)


def replace_cfx(text, anchor_fleck, new_li):
    """按 fleckDef 行定位所属的 ContinuousFx li 块，整块换掉。"""
    i = text.find(anchor_fleck)
    if i < 0:
        raise SystemExit("ABORT: anchor not found: " + anchor_fleck)
    if text.count(anchor_fleck) != 1:
        raise SystemExit("ABORT: anchor duplicated: " + anchor_fleck)
    li_start = text.rindex(
        '<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">', 0, i
    )
    li_end = text.index("</li>", i) + len("</li>")
    line_start = text.rindex("\n", 0, li_start) + 1
    return text[:line_start] + new_li + text[li_end:]


def li(fleck, fleck2, interval, count, radius, scale, speed, rot, altitude,
       end_fleck, core_fleck, core_scale, finish_count, finish_spread,
       end_ticks, end_count, end_scale, extra=""):
    pad = T * 4
    out = [T * 3 + '<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">']
    add = out.append
    add(pad + "<fleckDef>%s</fleckDef>" % fleck)
    if fleck2:
        add(pad + "<fleckDef2>%s</fleckDef2>" % fleck2)
    add(pad + "<intervalTicks>%s</intervalTicks>" % interval)
    add(pad + "<countPerBurst>%s</countPerBurst>" % count)
    add(pad + "<radius>%s</radius>" % radius)
    add(pad + "<scaleRange>%s</scaleRange>" % scale)
    add(pad + "<speedRange>%s</speedRange>" % speed)
    add(pad + "<rotationRateRange>%s</rotationRateRange>" % rot)
    add(pad + "<altitudeOffset>%s</altitudeOffset>" % altitude)
    add(pad + "<endFleckDef>%s</endFleckDef>" % end_fleck)
    add(pad + "<finishCoreFleckDef>%s</finishCoreFleckDef>" % core_fleck)
    add(pad + "<finishCoreScale>%s</finishCoreScale>" % core_scale)
    add(pad + "<finishCount>%s</finishCount>" % finish_count)
    add(pad + "<finishSpread>%s</finishSpread>" % finish_spread)
    if extra:
        add(extra)
    add(pad + "<endTicks>%s</endTicks>" % end_ticks)
    add(pad + "<endCount>%s</endCount>" % end_count)
    add(pad + "<endScale>%s</endScale>" % end_scale)
    add(T * 3 + "</li>")
    return "\n".join(out)


# 荒野祈灵：治疗/增益类，按指南 3.7.5 的「柔光档」收尾（不是爆闪档）
WILD_LI = li(
    "QING_Fleck_Leaf", "QING_Fleck_GreenMote",
    35, 1, 1.20, "0.35~0.70", "0.20~0.60", "-60~60", 0.10,
    "QING_Fleck_NatureRing", "QING_Fleck_NatureRing",
    "1.4", 8, "0.7", 18, 8, "0.85",
)

# 基因剥离：青白冷光向心抽取，收尾中等强度
GENE_LI = li(
    "QING_Fleck_DNA", "QING_Fleck_StarDust",
    12, 1, 0.90, "0.40~0.75", "0.10~0.40", "-60~60", 0.10,
    "QING_Fleck_GeneRing", "QING_Fleck_GeneRing",
    "1.8", 18, "0.9", 18, 10, "1.0",
    extra=T * 4 + "<endSoundDef>QING_GeneStrip_Impact</endSoundDef>",
)

# 极限超频：对机械体的过载破坏，收尾用爆闪档，并补上相机震动
OVERCLOCK_LI = li(
    "QING_Fleck_Gear", "QING_Fleck_CraftSpark",
    12, 1, 1.00, "0.35~0.70", "0.20~0.60", "-60~60", 0.10,
    "QING_Fleck_OverheatRing", "QING_Fleck_OverheatRing",
    "2.0", 22, "1.1", 18, 12, "1.2",
    extra=(T * 4 + "<endSoundDef>QING_Overclock_Impact</endSoundDef>\n"
           + T * 4 + "<finishCameraShake>0.35</finishCameraShake>"),
)


def main():
    ab = read(ABS_PATH)
    ab = replace_cfx(ab, "<fleckDef>QING_Fleck_Leaf</fleckDef>", WILD_LI)
    ab = replace_cfx(ab, "<fleckDef>QING_Fleck_DNA</fleckDef>", GENE_LI)
    ab = replace_cfx(ab, "<fleckDef>QING_Fleck_Gear</fleckDef>", OVERCLOCK_LI)
    write(ABS_PATH, ab)

    fl = read(FLECK_PATH)
    old_note = "注意 graphicData 的 <color> 与 shaderParameters 的 _Color 是两套机制"
    new_note = "注意 graphicData 的 ＜color＞ 与 shaderParameters 的 _Color 是两套机制"
    if fl.count(old_note) != 1:
        raise SystemExit("ABORT: note anchor count = %d" % fl.count(old_note))
    write(FLECK_PATH, fl.replace(old_note, new_note, 1))

    print("OK: 3 ContinuousFx tuned, 1 XML comment fixed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
