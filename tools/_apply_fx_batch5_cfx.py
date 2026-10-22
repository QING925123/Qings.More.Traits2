# -*- coding: utf-8 -*-
"""第五批次（第 3 步）：清理六处 ContinuousFx。

老配置全是模板值：intervalTicks 3~5、countPerBurst 2、endFleckDef 指向环、
finishCount 28、endCount 14 → 一个技能落定抛 44 个环。

本轮：
  * 删 endFleckDef / finishCoreFleckDef / endCount
  * finishFleckDef 显式指向粒子
  * finishCameraShake 0
  * **原块的 endSoundDef 原样保留**（上一批踩过漏写 endSoundDef 的坑，
    这次直接从原块里读出来再写回去，不硬编码）
"""
import io
import re

P = "MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml"
T = "\t\t\t\t"

CFG = {
    "QING_Ability_PsychicIntervention": dict(
        fleckDef="QING_Fleck_MindCalm", intervalTicks=26, countPerBurst=1, radius=1.40,
        scaleRange="0.25~0.50", speedRange="0.10~0.30", rotationRateRange="-60~60",
        altitudeOffset=0.10, finishFleckDef="QING_Fleck_MindCalm",
        finishCount=12, finishSpread=0.85, endScale=0.95, finishCameraShake=0),
    "QING_Ability_DecayingBirthe": dict(
        fleckDef="QING_Fleck_Sprout", intervalTicks=18, countPerBurst=1, radius=1.20,
        scaleRange="0.30~0.60", speedRange="0.30~0.70", rotationRateRange="-60~60",
        altitudeOffset=0.08, finishFleckDef="QING_Fleck_Sprout",
        finishCount=12, finishSpread=0.85, endScale=1.0, finishCameraShake=0),
    "TortureInterrogation": dict(
        fleckDef="QING_Fleck_BloodSpark", intervalTicks=40, countPerBurst=1, radius=0.90,
        scaleRange="0.25~0.50", speedRange="0.20~0.60", rotationRateRange="-60~60",
        altitudeOffset=0.10, finishFleckDef="QING_Fleck_BloodSpark",
        finishCount=14, finishSpread=0.90, endScale=1.0, finishCameraShake=0),
    "QING_Ability_BattleSpiritActivation": dict(
        fleckDef="QING_Fleck_Blade", intervalTicks=20, countPerBurst=1, radius=0.80,
        scaleRange="0.30~0.55", speedRange="0.60~1.20", rotationRateRange="-60~60",
        altitudeOffset=0.10, finishFleckDef="QING_Fleck_Blade",
        finishCount=12, finishSpread=0.80, endScale=1.0, finishCameraShake=0),
    "QING_Ability_SummonCaravan": dict(
        fleckDef="QING_Fleck_Coin", intervalTicks=24, countPerBurst=1, radius=1.00,
        scaleRange="0.30~0.55", speedRange="0.30~0.70", rotationRateRange="-60~60",
        altitudeOffset=0.10, finishFleckDef="QING_Fleck_Coin",
        finishCount=14, finishSpread=0.90, endScale=1.0, finishCameraShake=0),
    "Ability_FatalLock": dict(
        fleckDef="QING_Fleck_Crosshair", intervalTicks=20, countPerBurst=1, radius=1.50,
        scaleRange="0.30~0.60", speedRange="0.20~0.50", rotationRateRange="-60~60",
        altitudeOffset=0.10, finishFleckDef="QING_Fleck_Crosshair",
        finishCount=12, finishSpread=0.85, endScale=1.0, finishCameraShake=0),
}

ORDER = [
    "fleckDef", "fleckDef2", "intervalTicks", "countPerBurst", "radius", "scaleRange",
    "speedRange", "rotationRateRange", "angleRange", "altitudeOffset",
    "endSoundDef", "endTicks", "endScale", "endSpeed",
    "finishFleckDef", "finishCount", "finishSpread", "finishCameraShake",
]


def find_span(t, def_name):
    i = t.index("<defName>%s</defName>" % def_name)
    j = t.index("QING_Traits.QING_AbilityExtension_ContinuousFx", i)
    s = t.rindex("<li Class=", 0, j)
    e = t.index("</li>", j) + len("</li>")
    return s, e


def main():
    with io.open(P, "r", encoding="utf-8", newline="") as f:
        t = f.read()

    for dn, cfg in CFG.items():
        s, e = find_span(t, dn)
        old = t[s:e]
        # 保留原有音效与 endTicks
        snd = re.search(r"<endSoundDef>([^<]+)</endSoundDef>", old)
        et = re.search(r"<endTicks>([^<]+)</endTicks>", old)
        cfg = dict(cfg)
        if snd:
            cfg["endSoundDef"] = snd.group(1)
        cfg["endTicks"] = et.group(1) if et else 18

        out = ['<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">']
        for k in ORDER:
            if k in cfg:
                out.append("%s<%s>%s</%s>" % (T, k, cfg[k], k))
        out.append("\t\t\t</li>")
        t = t[:s] + "\r\n".join(out) + t[e:]
        print("OK  %-34s %d 字段  音效=%s" % (dn, len(cfg), cfg.get("endSoundDef", "无")))

    with io.open(P, "w", encoding="utf-8", newline="") as f:
        f.write(t)

    print("\n---- 复查 ----")
    for dn in CFG:
        s, e = find_span(t, dn)
        b = t[s:e]
        g = lambda k: (re.search(r"<%s>([^<]*)</%s>" % (k, k), b) or [None, "-"])[1]
        print("%-34s fleck=%-14s it=%-3s fin=%-14s cnt=%-3s shake=%-3s 环残留=%s 音效=%s" % (
            dn.replace("QING_Ability_", "").replace("QING_", ""),
            g("fleckDef").replace("QING_Fleck_", ""), g("intervalTicks"),
            g("finishFleckDef").replace("QING_Fleck_", ""), g("finishCount"),
            g("finishCameraShake"),
            "有" if g("endFleckDef") != "-" or g("finishCoreFleckDef") != "-" else "无",
            g("endSoundDef")))


if __name__ == "__main__":
    main()
