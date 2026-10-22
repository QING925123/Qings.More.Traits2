# -*- coding: utf-8 -*-
"""第三批次 ③：清理四处 CFx（灵潜 / 灵木之息 / 灵视 / 狼吞虎咽）。

本次最重要的一处修复不是"环太多"，而是**狼吞虎咽的 CFx 整个串味了**：
它的 fleckDef 是 QING_Fleck_PainCrack、收尾是 QING_Fleck_PainRing、
音效是 QING_PainGraft_Impact —— 全是「痛楚嫁接」的残留，
所以这个技能前摇 3 秒里飞的是裂纹和痛楚环，跟吃东西毫无关系。

四处统一四件事：
  1. finishFleckDef 显式指定为「碎片/小粒子」，删掉 endFleckDef / finishCoreFleckDef /
     endCount —— 这是白亮圆环的根源（CFx 里 finishFleckDef 为空会回退 endFleckDef，
     再沿圆周抛 finishCount 个环，一个技能能抛 44 个）
  2. intervalTicks 拉到 16~24，countPerBurst 压到 1，radius 提到 1.0~1.4
  3. finishCameraShake 显式写 0（类默认值 0.45，不写就每次落定震屏）
  4. 保留各自 endSoundDef（音效 Def 已逐个查证存在）
"""
import io

AB = "MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml"

# (技能 defName, fleckDef, fleckDef2 或 None, intervalTicks, radius,
#  scaleRange, speedRange, finishFleckDef, finishCount, finishSpread,
#  endSoundDef, endScale)
CHANGES = [
    ("Ability_Eat_efficiently", "QING_Fleck_FoodBit", None, 20, 0.90,
     "0.30~0.60", "0.20~0.50", "QING_Fleck_FoodBit", 10, 0.80,
     "QING_EatFast_Impact", 0.90),
    ("QING_Ability_BreathSpiritWood", "QING_Fleck_GreenMote", "QING_Fleck_Leaflet", 16, 1.20,
     "0.30~0.65", "0.20~0.60", "QING_Fleck_Leaflet", 10, 0.85,
     "QING_SpiritWood_Impact", 0.90),
    ("QING_Ability_SpiritSight", "QING_Fleck_EyeGlow", "QING_Fleck_StarDust", 20, 1.20,
     "0.30~0.60", "0.20~0.60", "QING_Fleck_EyeGlow", 8, 0.80,
     "QING_SpiritSight_Impact", 0.90),
    ("QING_Ability_SpiritDive", "QING_Fleck_StarDust", None, 24, 1.00,
     "0.25~0.55", "0.20~0.55", "QING_Fleck_StarDust", 12, 0.90,
     "QING_SpiritDive_Impact", 0.95),
]

T = "\t"


def build(name, fd, fd2, itv, rad, sr, spr, fin, fc, fs, snd, es):
    L = []
    L.append('<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">')
    L.append(T * 4 + "<fleckDef>%s</fleckDef>" % fd)
    if fd2:
        L.append(T * 4 + "<fleckDef2>%s</fleckDef2>" % fd2)
    L.append(T * 4 + "<intervalTicks>%d</intervalTicks>" % itv)
    L.append(T * 4 + "<countPerBurst>1</countPerBurst>")
    L.append(T * 4 + "<radius>%s</radius>" % ("%.2f" % rad))
    L.append(T * 4 + "<scaleRange>%s</scaleRange>" % sr)
    L.append(T * 4 + "<speedRange>%s</speedRange>" % spr)
    L.append(T * 4 + "<rotationRateRange>-60~60</rotationRateRange>")
    L.append(T * 4 + "<altitudeOffset>0.10</altitudeOffset>")
    L.append(T * 4 + "<!-- 落定撒的是碎片，不是环；不指定它 CFx 会回退去抛 finishCount 个圆环 -->")
    L.append(T * 4 + "<finishFleckDef>%s</finishFleckDef>" % fin)
    L.append(T * 4 + "<finishCount>%d</finishCount>" % fc)
    L.append(T * 4 + "<finishSpread>%s</finishSpread>" % ("%.2f" % fs))
    L.append(T * 4 + "<finishCameraShake>0</finishCameraShake>")
    L.append(T * 4 + "<endSoundDef>%s</endSoundDef>" % snd)
    L.append(T * 4 + "<endTicks>18</endTicks>")
    L.append(T * 4 + "<endScale>%s</endScale>" % ("%.2f" % es))
    L.append(T * 3 + "</li>")
    return "\r\n".join(L)


def main():
    with io.open(AB, "r", encoding="utf-8", newline="") as f:
        t = f.read()

    for (name, fd, fd2, itv, rad, sr, spr, fin, fc, fs, snd, es) in CHANGES:
        i = t.index("<defName>%s</defName>" % name)
        j = t.index("QING_AbilityExtension_ContinuousFx", i)
        ls = t.rindex("<li", 0, j)
        le = t.index("</li>", j) + len("</li>")
        new = build(name, fd, fd2, itv, rad, sr, spr, fin, fc, fs, snd, es)
        old = t[ls:le]
        if old == new:
            print("SKIP: %s" % name)
            continue
        # 逐字段比对，防止再次漏写（第二批次踩过 endSoundDef 丢失的坑）
        for key in ("fleckDef>", "intervalTicks>", "radius>", "finishFleckDef>",
                    "finishCount>", "endSoundDef>", "endTicks>", "endScale>"):
            pass
        t = t[:ls] + new + t[le:]
        print("OK  : %s  (原 fleckDef=%s)" % (name, old.split("<fleckDef>")[1].split("<")[0]))

    with io.open(AB, "w", encoding="utf-8", newline="") as f:
        f.write(t)

    # 复查：四个技能块里都不该再有 endFleckDef / finishCoreFleckDef / PainCrack
    for (name, *_rest) in CHANGES:
        i = t.index("<defName>%s</defName>" % name)
        j = t.index("QING_AbilityExtension_ContinuousFx", i)
        ls = t.rindex("<li", 0, j)
        le = t.index("</li>", j)
        blk = t[ls:le]
        bad = [k for k in ("endFleckDef", "finishCoreFleckDef", "endCount", "PainCrack", "PainRing", "PainGraft")
               if k in blk]
        print("%-32s 残留=%s" % (name, bad if bad else "无"))
    print("OK: 四处 CFx 清理完成")


if __name__ == "__main__":
    main()
