# -*- coding: utf-8 -*-
"""第四批次（第 3 步）：清理七处 ContinuousFx 的旧账。

老配置清一色是模板值：intervalTicks 3~7（每秒十几颗）、countPerBurst 2、
endFleckDef + finishCoreFleckDef 都指向环、finishCount 28、endCount 14 ——
一个技能落定要抛 44 个环，这就是主人说的「白亮圆环屏闪叠加」。

本轮统一改成：
  * 删 endFleckDef / finishCoreFleckDef / endCount（不再在落定时抛环）
  * finishFleckDef 显式指向「粒子」而不是环
  * finishCameraShake 一律 0（增益/治疗类不吃震屏）
  * intervalTicks 拉长到 24~36（长前摇）或 6（1 秒的瞬发技能）

始源驯化的 fleckDef 从 `WildRing`（环）改成 `GreenMote`（光点）——
15 秒里不断生成环正是「一闪一闪」的另一个来源。

群体召回已经是翻新过的样板（fleckDef PortalSwirl / finishFleckDef RecallRune /
endTicks 60），只把它偏高的 finishCameraShake 0.45 降到 0.15、finishCount 28 降到 16，
保留它原有的 endFleckDef / finishFleckDef 不动。
"""
import io
import re

P = "MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml"
T = "\t\t\t\t"

CFG = {
    # defName: (dict of fields)
    "QING_Ability_ConcentrateCalm": dict(
        fleckDef="QING_Fleck_CalmBead", intervalTicks=24, countPerBurst=1, radius=1.20,
        scaleRange="0.25~0.50", speedRange="0.10~0.30", rotationRateRange="-60~60",
        altitudeOffset=0.10, endSoundDef="QING_Calm_Impact", endTicks=18,
        finishFleckDef="QING_Fleck_CalmBead", finishCount=10, finishSpread=0.80,
        endScale=0.85, finishCameraShake=0),
    "QING_Ability_SelfSacrifice": dict(
        fleckDef="QING_Fleck_SacrificeHeart", intervalTicks=36, countPerBurst=1, radius=1.00,
        scaleRange="0.30~0.65", speedRange="0.15~0.45", rotationRateRange="-60~60",
        altitudeOffset=0.10, endSoundDef="QING_Sacrifice_Impact", endTicks=18,
        finishFleckDef="QING_Fleck_SacrificeHeart", finishCount=12, finishSpread=0.90,
        endScale=1.0, finishCameraShake=0),
    "QING_Ability_TimeAcceleration": dict(
        fleckDef="QING_Fleck_TimeShard", intervalTicks=28, countPerBurst=1, radius=1.20,
        scaleRange="0.25~0.55", speedRange="0.15~0.40", rotationRateRange="-60~60",
        altitudeOffset=0.10, endSoundDef="QING_TimeAccel_Impact", endTicks=18,
        finishFleckDef="QING_Fleck_TimeShard", finishCount=14, finishSpread=0.85,
        endScale=1.0, finishCameraShake=0),
    "QING_PrimalTaming": dict(
        fleckDef="QING_Fleck_GreenMote", intervalTicks=32, countPerBurst=1, radius=1.20,
        scaleRange="0.25~0.45", speedRange="0.15~0.40", rotationRateRange="-60~60",
        altitudeOffset=0.10, endSoundDef="QING_PrimalTame_Impact", endTicks=18,
        finishFleckDef="QING_Fleck_GreenMote", finishCount=14, finishSpread=0.90,
        endScale=1.0, finishCameraShake=0),
    "QING_Ability_DigitalAnalysis": dict(
        fleckDef="QING_Fleck_DataBit", intervalTicks=6, countPerBurst=2, radius=0.60,
        scaleRange="0.30~0.60", speedRange="0.30~0.80", rotationRateRange="-60~60",
        altitudeOffset=0.10, endSoundDef="QING_Digital_Impact", endTicks=18,
        finishFleckDef="QING_Fleck_DataBit", finishCount=10, finishSpread=0.70,
        endScale=1.0, finishCameraShake=0),
    "QING_Ability_PortablePlasma": dict(
        fleckDef="QING_Fleck_BloodDrop", intervalTicks=6, countPerBurst=2, radius=0.50,
        scaleRange="0.30~0.60", speedRange="0.30~0.80", rotationRateRange="-60~60",
        altitudeOffset=0.10, endSoundDef="QING_Plasma_Impact", endTicks=18,
        finishFleckDef="QING_Fleck_BloodDrop", finishCount=10, finishSpread=0.70,
        endScale=1.0, finishCameraShake=0),
}

# 群体召回：只动两个数，保留它原有的 endFleckDef / finishFleckDef / endTicks
RECALL = dict(finishCount=16, finishSpread=1.0, finishCameraShake=0.15)

ORDER = [
    "fleckDef", "fleckDef2", "intervalTicks", "countPerBurst", "radius", "scaleRange",
    "speedRange", "rotationRateRange", "angleRange", "altitudeOffset",
    "endFleckDef", "endSoundDef", "endTicks", "endCount", "endScale", "endSpeed",
    "finishFleckDef", "finishCount", "finishSpread", "finishCoreFleckDef",
    "finishCoreScale", "finishCameraShake",
]


def build(cfg):
    out = ['<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">']
    for k in ORDER:
        if k in cfg:
            out.append("%s<%s>%s</%s>" % (T, k, cfg[k], k))
    out.append("\t\t\t</li>")
    return "\r\n".join(out)


def find_span(t, def_name):
    i = t.index("<defName>%s</defName>" % def_name)
    j = t.index("QING_Traits.QING_AbilityExtension_ContinuousFx", i)
    s = t.rindex('<li Class=', 0, j)
    e = t.index("</li>", j) + len("</li>")
    return s, e


def main():
    with io.open(P, "r", encoding="utf-8", newline="") as f:
        t = f.read()

    for dn, cfg in CFG.items():
        s, e = find_span(t, dn)
        t = t[:s] + build(cfg) + t[e:]
        print("OK  %-30s %d 字段" % (dn, len(cfg)))

    # 群体召回：只改三个数
    i = t.index("<defName>QING_Ability_MassRecall</defName>")
    j = t.index("QING_Traits.QING_AbilityExtension_ContinuousFx", i)
    s = t.rindex("<li Class=", 0, j)
    e = t.index("</li>", j)
    blk = t[s:e]
    for k, v in RECALL.items():
        if re.search(r"<%s>[^<]*</%s>" % (k, k), blk):
            blk = re.sub(r"<%s>[^<]*</%s>" % (k, k), "<%s>%s</%s>" % (k, v, k), blk)
        else:
            blk = blk.rstrip() + "\r\n%s<%s>%s</%s>" % (T, k, v, k) + "\r\n\t\t\t"
    # 删它的 finishCoreFleckDef / finishCoreScale
    blk = re.sub(r"[ \t]*<finishCoreFleckDef>[^<]*</finishCoreFleckDef>\r?\n", "", blk)
    blk = re.sub(r"[ \t]*<finishCoreScale>[^<]*</finishCoreScale>\r?\n", "", blk)
    t = t[:s] + blk + t[e:]
    print("OK  QING_Ability_MassRecall        只调 finishCount/finishSpread/finishCameraShake，删 finishCore*")

    with io.open(P, "w", encoding="utf-8", newline="") as f:
        f.write(t)

    print("\n---- 复查（七处 CFx 的关键字段）----")
    for dn in list(CFG.keys()) + ["QING_Ability_MassRecall"]:
        s, e = find_span(t, dn)
        b = t[s:e]
        g = lambda k: (re.search(r"<%s>([^<]*)</%s>" % (k, k), b) or [None, "-"])[1]
        print("%-30s fleck=%-24s it=%-3s r=%-5s end=%-22s fin=%-22s cnt=%-3s shake=%-4s 残留环=%s" % (
            dn.replace("QING_Ability_", "").replace("QING_", ""),
            g("fleckDef").replace("QING_Fleck_", ""), g("intervalTicks"), g("radius"),
            (g("endFleckDef") or "-").replace("QING_Fleck_", ""),
            (g("finishFleckDef") or "-").replace("QING_Fleck_", ""),
            g("finishCount"), g("finishCameraShake"),
            "有" if g("finishCoreFleckDef") != "-" else "无"))


if __name__ == "__main__":
    main()
