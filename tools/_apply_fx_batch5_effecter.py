# -*- coding: utf-8 -*-
"""第五批次（第 2 步）：重写六套 Effecter。

六种手法各不相同（这是本批次的核心目标 —— 前面几批被批"换了皮没换骨"）：
  心理干预  5 秒  —— 色相流转：MindRing 保留 AdditiveChangeHue，5 秒里颜色缓慢走一遍
  朽壤催生  3 秒  —— 破土上涌：嫩芽从地面不断向上冒，两波由疏到密
  严刑拷打 60 秒  —— 离散鞭打：底层血火花慢流 + 600/1800/3000 三次鞭打（每次配震屏）
  战意激发  3 秒  —— 刀锋上射：刀尖垂直上冲，收尾一次爆发
  召唤商队  5 秒  —— 信号升空：金币向上飘（fleck 抬不高，做不了"从天而降"），收尾散落
  致命锁定 10 秒  —— 向心收紧：准星 positionRadius 2.4→1.4→0.7 三段收紧，speed 0 原地出现

铁律不变：
  * 地面环只 spawn 一次（SprayerTriggered）
  * 收尾 delay = 前摇 − 18（282 / 162 / 3582 / 162 / 282 / 582）
  * 原地出现的粒子必须 speed 0~0
  * 上浮一律 angle 85~95 + fleckUsesAngleForVelocity
"""
import io

EF = "MoreTraits/1.7/Defs/QingEffects/QING_EffecterDefs.xml"

ORDER = [
    "burstCount", "ticksBetweenMotes", "maxMoteCount", "initialDelayTicks",
    "chancePerTick", "chancePeriodTicks", "lifespanMaxTicks",
    "cameraShake", "distanceAttenuationScale", "distanceAttenuationMax",
    "scale", "speed", "angle", "rotation", "absoluteAngle",
    "fleckUsesAngleForVelocity", "positionRadius", "positionRadiusMin", "positionOffset",
]


def li(cls, fleck=None, sound=None, **kw):
    L = ["      <li>", "        <subEffecterClass>%s</subEffecterClass>" % cls]
    if sound:
        L.append("        <soundDef>%s</soundDef>" % sound)
    if fleck:
        L.append("        <fleckDef>%s</fleckDef>" % fleck)
    for k in ORDER:
        if k in kw:
            v = kw[k]
            if isinstance(v, bool):
                v = "true" if v else "false"
            L.append("        <%s>%s</%s>" % (k, v, k))
    L.append("      </li>")
    return "\n".join(L)


def shake(v):
    return li("SubEffecter_CameraShakeSingle", cameraShake=v,
              distanceAttenuationScale="1", distanceAttenuationMax="30")


def ring(fleck, scale="1.00~1.00"):
    return li("SubEffecter_SprayerTriggered", fleck, burstCount="1", scale=scale,
              positionOffset="(0, 0, 0.02)")


# ------------------------------------------------------ ① 心理干预 300 tick
PSYCHIC = """<EffecterDef>
    <defName>QING_Effecter_PsychicIntervention</defName>
    <children>
      <!-- ~ 心理干预 · 前摇 300 ticks（5 秒） ~
           全项目唯一的「色相流转」：地面 MindRing 走 AdditiveChangeHue，
           5 秒里色相缓慢走一遍 —— 像情绪被一点点抚平，而不是亮度在闪。
           上面垫一层极慢上浮的 MindCalm 光点，收尾一次平静的散开。 -->
%s
%s
%s
%s
%s
%s
    </children>
  </EffecterDef>""" % (
    li("SubEffecter_SoundTriggered", sound="QING_PsychicIntervention_Cast"),
    ring("QING_Fleck_MindRing"),
    shake("0.01"),
    li("SubEffecter_SprayerContinuous", "QING_Fleck_MindCalm",
       burstCount="1", ticksBetweenMotes="45", maxMoteCount="10", initialDelayTicks="20",
       scale="0.25~0.50", speed="0.15~0.40", angle="85~95",
       fleckUsesAngleForVelocity="true", positionRadius="1.20", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerChance", "QING_Fleck_MindCalm",
       burstCount="1", chancePerTick="0.12", chancePeriodTicks="25", lifespanMaxTicks="99999",
       scale="0.20~0.40", speed="0.10~0.30", angle="0~360",
       fleckUsesAngleForVelocity="true", positionRadius="1.80", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_MindCalm",
       initialDelayTicks="282", burstCount="16", scale="0.55~0.85",
       speed="0.50~1.00", angle="0~360", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.12)"),
)

# ------------------------------------------------------ ② 朽壤催生 180 tick
DECAY = """<EffecterDef>
    <defName>QING_Effecter_Decay</defName>
    <children>
      <!-- ~ 朽壤催生 · 前摇 180 ticks（3 秒） ~
           枯土里瞬间长出植物。地面褐色 DecayRing 铺底；
           嫩芽全部朝上冒（angle 85~95），脚边持续不断地钻出来，外围也随机冒，
           收尾 162 一次成片涌出 —— 三秒里"由疏到密"而不是一次性炸开。 -->
%s
%s
%s
%s
%s
%s
    </children>
  </EffecterDef>""" % (
    li("SubEffecter_SoundTriggered", sound="QING_Decay_Cast"),
    ring("QING_Fleck_DecayRing"),
    shake("0.02"),
    li("SubEffecter_SprayerContinuous", "QING_Fleck_Sprout",
       burstCount="1", ticksBetweenMotes="20", maxMoteCount="20", initialDelayTicks="8",
       scale="0.40~0.70", speed="0.40~0.90", angle="85~95",
       fleckUsesAngleForVelocity="true", positionRadius="1.10", positionOffset="(0, 0, 0.08)"),
    li("SubEffecter_SprayerChance", "QING_Fleck_Sprout",
       burstCount="1", chancePerTick="0.20", chancePeriodTicks="10", lifespanMaxTicks="99999",
       scale="0.30~0.55", speed="0.30~0.70", angle="85~95",
       fleckUsesAngleForVelocity="true", positionRadius="1.80", positionOffset="(0, 0, 0.08)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_Sprout",
       initialDelayTicks="162", burstCount="18", scale="0.60~1.00",
       speed="0.80~1.60", angle="85~95", fleckUsesAngleForVelocity="true",
       positionRadius="1.40", positionOffset="(0, 0, 0.10)"),
)

# ------------------------------------------------------ ③ 严刑拷打 3600 tick
TORTURE = """<EffecterDef>
    <defName>QING_Effecter_Torture</defName>
    <children>
      <!-- ~ 严刑拷打 · 前摇 3600 ticks（60 秒） ~
           全场最长的前摇，和灵潜同档，但手法相反：灵潜是"零编排均匀呼吸"，
           拷打是"离散的鞭打"。底层血火花以 40 tick 的慢流维持存在感，
           600 / 1800 / 3000 tick 三次鞭打，一次比一次重（burst 14 → 18 → 22，
           震屏 0.10 → 0.12 → 0.15），收尾 3582 全部散开。
           中段的空档是故意的 —— 拷打本来就有喘息。 -->
%s
%s
%s
%s
%s
%s
%s
%s
%s
%s
%s
%s
    </children>
  </EffecterDef>""" % (
    li("SubEffecter_SoundTriggered", sound="QING_Torture_Cast"),
    ring("QING_Fleck_ScourgeRing"),
    shake("0.03"),
    li("SubEffecter_SprayerContinuous", "QING_Fleck_BloodSpark",
       burstCount="1", ticksBetweenMotes="40", maxMoteCount="30", initialDelayTicks="15",
       scale="0.25~0.50", speed="0.30~0.90", angle="30~150",
       fleckUsesAngleForVelocity="true", positionRadius="0.90", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerChance", "QING_Fleck_BloodSpark",
       burstCount="1", chancePerTick="0.12", chancePeriodTicks="45", lifespanMaxTicks="99999",
       scale="0.20~0.40", speed="0.20~0.60", angle="0~360",
       fleckUsesAngleForVelocity="true", positionRadius="1.80", positionOffset="(0, 0, 0.10)"),
    # 第一次鞭打
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_BloodSpark",
       initialDelayTicks="600", burstCount="14", scale="0.45~0.80",
       speed="1.00~2.00", angle="0~360", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.12)"),
    shake("0.10"),
    # 第二次鞭打
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_BloodSpark",
       initialDelayTicks="1800", burstCount="18", scale="0.50~0.90",
       speed="1.10~2.20", angle="0~360", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.12)"),
    shake("0.12"),
    # 第三次鞭打
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_BloodSpark",
       initialDelayTicks="3000", burstCount="22", scale="0.55~1.00",
       speed="1.20~2.40", angle="0~360", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.12)"),
    shake("0.15"),
    # 收尾
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_BloodSpark",
       initialDelayTicks="3582", burstCount="26", scale="0.60~1.10",
       speed="1.40~2.80", angle="0~360", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.12)"),
)

# ------------------------------------------------------ ④ 战意激发 180 tick
BATTLESPIRIT = """<EffecterDef>
    <defName>QING_Effecter_BattleSpirit</defName>
    <children>
      <!-- ~ 战意激发 · 前摇 180 ticks（3 秒） ~
           血气上涌。地面赤红 WarRing 铺底；刀锋竖直向上冲（angle 85~95），
           12 tick 一把，三秒里持续有刀刃从脚边往上抽，收尾 162 一次总爆发。
           全部朝上，没有一把是横着飞的 —— 横飞会变成"刀片乱舞"。 -->
%s
%s
%s
%s
%s
    </children>
  </EffecterDef>""" % (
    li("SubEffecter_SoundTriggered", sound="QING_BattleSpirit_Cast"),
    ring("QING_Fleck_WarRing"),
    shake("0.06"),
    li("SubEffecter_SprayerContinuous", "QING_Fleck_Blade",
       burstCount="1", ticksBetweenMotes="12", maxMoteCount="16", initialDelayTicks="6",
       scale="0.35~0.60", speed="1.20~2.20", angle="85~95",
       fleckUsesAngleForVelocity="true", positionRadius="0.45", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_Blade",
       initialDelayTicks="162", burstCount="14", scale="0.80~1.20",
       speed="1.60~2.60", angle="85~95", fleckUsesAngleForVelocity="true",
       positionRadius="0.70", positionOffset="(0, 0, 0.12)"),
)

# ------------------------------------------------------ ⑤ 召唤商队 300 tick
CARAVAN = """<EffecterDef>
    <defName>QING_Effecter_Caravan</defName>
    <children>
      <!-- ~ 召唤商队 · 前摇 300 ticks（5 秒） ~
           私频信号升空。地面金色 CaravanRing 铺底；金币一律向上飘（angle 85~95），
           像信号一点点发出去。fleck 抬不高，"从天而降的商队"做不到，
           所以方向反着走：信号升空 —— 收尾 282 一次散落，当作"商队已收到"。 -->
%s
%s
%s
%s
%s
%s
    </children>
  </EffecterDef>""" % (
    li("SubEffecter_SoundTriggered", sound="QING_Caravan_Cast"),
    ring("QING_Fleck_CaravanRing"),
    shake("0.02"),
    li("SubEffecter_SprayerContinuous", "QING_Fleck_Coin",
       burstCount="1", ticksBetweenMotes="30", maxMoteCount="12", initialDelayTicks="10",
       scale="0.35~0.60", speed="0.40~0.90", angle="85~95",
       fleckUsesAngleForVelocity="true", positionRadius="0.80", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerChance", "QING_Fleck_Coin",
       burstCount="1", chancePerTick="0.15", chancePeriodTicks="20", lifespanMaxTicks="99999",
       scale="0.25~0.50", speed="0.20~0.60", angle="0~360",
       fleckUsesAngleForVelocity="true", positionRadius="1.50", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_Coin",
       initialDelayTicks="282", burstCount="20", scale="0.70~1.10",
       speed="0.80~1.60", angle="0~360", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.12)"),
)

# ------------------------------------------------------ ⑥ 致命锁定 600 tick
FATALLOCK = """<EffecterDef>
    <defName>QING_Effecter_FatalLock</defName>
    <children>
      <!-- ~ 致命锁定 · 前摇 600 ticks（10 秒） ~
           准星一路收紧。地面橙红 TargetRing 铺底；准星分三段向内收
           （positionRadius 2.40 → 1.40 → 0.70，scale 反过来 0.60 → 0.80 → 1.00），
           speed 全是 0，所以是"凭空出现在某个距离上"而不是飞过来 ——
           读起来就是锁定在逐级收紧。收尾 582 准星定死在中心。 -->
%s
%s
%s
%s
%s
%s
%s
    </children>
  </EffecterDef>""" % (
    li("SubEffecter_SoundTriggered", sound="QING_FatalLock_Cast"),
    ring("QING_Fleck_TargetRing"),
    shake("0.02"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_Crosshair",
       initialDelayTicks="120", burstCount="4", scale="0.60~0.75",
       speed="0~0", positionRadius="2.40", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_Crosshair",
       initialDelayTicks="300", burstCount="6", scale="0.80~0.90",
       speed="0~0", positionRadius="1.40", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_Crosshair",
       initialDelayTicks="480", burstCount="8", scale="0.95~1.05",
       speed="0~0", positionRadius="0.70", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_Crosshair",
       initialDelayTicks="582", burstCount="12", scale="1.10~1.30",
       speed="0~0", positionRadius="0.50", positionOffset="(0, 0, 0.12)"),
)

NEW = [PSYCHIC, DECAY, TORTURE, BATTLESPIRIT, CARAVAN, FATALLOCK]


def span(text, def_name):
    i = text.index("<defName>%s</defName>" % def_name)
    s = text.rindex("<EffecterDef>", 0, i)
    e = text.index("</EffecterDef>", i) + len("</EffecterDef>")
    return s, e


def main():
    with io.open(EF, "r", encoding="utf-8", newline="") as f:
        t = f.read()
    t = t.replace("\r\n", "\n")

    for blk in NEW:
        name = blk.split("<defName>")[1].split("</defName>")[0]
        s, e = span(t, name)
        t = t[:s] + blk + t[e:]
        print("OK  %-34s li=%d" % (name, blk.count("<li>")))

    t = t.replace("\n", "\r\n")
    with io.open(EF, "w", encoding="utf-8", newline="") as f:
        f.write(t)

    print("\n---- 复查 ----")
    import re
    tt = t.replace("\r\n", "\n")
    print("EffecterDef 总数 =", tt.count("<EffecterDef>"))
    for blk in NEW:
        name = blk.split("<defName>")[1].split("</defName>")[0]
        s, e = span(tt, name)
        seg = tt[s:e]
        fk = re.findall(r"<fleckDef>([^<]+)</fleckDef>", seg)
        dl = sorted(set(int(x) for x in re.findall(r"<initialDelayTicks>(\d+)</initialDelayTicks>", seg)))
        print("%-34s li=%-2d delay=%-28s flecks=%s" % (
            name.replace("QING_Effecter_", ""), seg.count("<li>"), str(dl),
            ",".join(x.replace("QING_Fleck_", "") for x in fk)))


if __name__ == "__main__":
    main()
