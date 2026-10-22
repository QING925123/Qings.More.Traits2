# -*- coding: utf-8 -*-
"""第四批次（第 2 步）：重写六套 Effecter（凝神静气 / 舍己救人 / 时空加速 /
始源驯化 / 数字分析 / 随身血浆）。群体召回已经是翻新样板，本脚本不动它。

设计原则（承第三批次「按重量分档」+ 本轮新定的「四种运动方向」）：
  凝神静气 4 秒  —— 向心收拢：全项目唯一什么都不向外炸的技能，光点从四周收进身体
  舍己救人 15 秒 —— 先聚后散：心从身上浮起，中段心跳式二次涌出，收尾碎成光点播撒
  时空加速 10 秒 —— 倒流：时间碎片从外向内倒着聚回原点（越靠内越大）
  始源驯化 15 秒 —— 低频波纹：爪印阵 + 三圈大地波纹逐波外扩
  数字分析 1 秒  —— 一次性完成：网格亮起 + 数据点炸开（主人选「就做成瞬发闪光」）
  随身血浆 1 秒  —— 一次性完成：血环亮起 + 血滴上涌

铁律：
  * 地面环只在起手 spawn 一次（SprayerTriggered），绝不能换成 SprayerContinuous
  * 收尾的 initialDelayTicks = 前摇 − 18（Calm 222 / Sacrifice 882 / TimeAccel 582 /
    PrimalTame 882 / Digital 42 / Plasma 42），改前摇要同步这个数
  * 原地浮现的粒子必须写 <speed>0~0</speed>，否则会被默认速度带走
  * 向外播撒 / 收尾才用 angle 0~360；上浮一律 angle 85~95 + fleckUsesAngleForVelocity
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
    """相机微抖：只抖一次，带距离衰减。"""
    return li("SubEffecter_CameraShakeSingle", cameraShake=v,
              distanceAttenuationScale="1", distanceAttenuationMax="30")


# ------------------------------------------------------------ ① 凝神静气 240 tick
CALM = """<EffecterDef>
    <defName>QING_Effecter_Calm</defName>
    <children>
      <!-- ~ 凝神静气 · 前摇 240 ticks（4 秒） ~
           全项目唯一「向内收」的技能：杂念不是被炸掉，是沉下去。
           地面淡蓝法阵常亮满 4 秒；光点分三段从外向内收拢（positionRadius 2.2 → 1.4 → 0.8，
           scale 同步内缩），读起来是"一圈圈向身体聚拢"。
           收尾只给一口极轻的散开当作「杂念散去」，刻意不放任何爆环 —— 那会把「静」变成「炸」。 -->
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
    li("SubEffecter_SoundTriggered", sound="QING_Calm_Cast"),
    li("SubEffecter_SprayerTriggered", "QING_Fleck_CalmRing",
       burstCount="1", scale="1.00~1.00", positionOffset="(0, 0, 0.02)"),
    shake("0.01"),
    # 三段向心：越收越近、越小
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_CalmBead",
       initialDelayTicks="30", burstCount="6", scale="0.90~1.10",
       speed="0~0", positionRadius="2.20", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_CalmBead",
       initialDelayTicks="120", burstCount="8", scale="0.70~0.85",
       speed="0~0", positionRadius="1.40", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_CalmBead",
       initialDelayTicks="210", burstCount="10", scale="0.50~0.65",
       speed="0~0", positionRadius="0.80", positionOffset="(0, 0, 0.10)"),
    # 细水长流：脚边光点极慢上浮
    li("SubEffecter_SprayerContinuous", "QING_Fleck_CalmBead",
       burstCount="1", ticksBetweenMotes="30", maxMoteCount="10", initialDelayTicks="15",
       scale="0.30~0.50", speed="0.10~0.30", angle="85~95",
       fleckUsesAngleForVelocity="true", positionRadius="0.55", positionOffset="(0, 0, 0.10)"),
    # 随机点缀：让气流不规整
    li("SubEffecter_SprayerChance", "QING_Fleck_CalmBead",
       burstCount="1", chancePerTick="0.12", chancePeriodTicks="20", lifespanMaxTicks="99999",
       scale="0.25~0.45", speed="0.10~0.25", angle="0~360",
       fleckUsesAngleForVelocity="true", positionRadius="1.40", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_CalmBead",
       initialDelayTicks="222", burstCount="14", scale="0.50~0.80",
       speed="0.50~1.00", angle="0~360", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.12)"),
)

# ------------------------------------------------------------ ② 舍己救人 900 tick
SACRIFICE = """<EffecterDef>
    <defName>QING_Effecter_Sacrifice</defName>
    <children>
      <!-- ~ 舍己救人 · 前摇 900 ticks（15 秒） ~
           意象是"把心血掏出来分给同伴"。地面血色法阵常亮满 15 秒，
           心从身上一颗颗缓缓浮起，中段 450 / 660 ticks 两次心跳式涌出（越涌越大），
           收尾 882 一次全部散开向外播撒 —— 这是技能里唯一一次"向外"，因为它是给予。
           注意：Self 技能 Effecter 的 A/B 都是施法者自己，做不到"定向飞向某个友军"，
           所以收尾是向四周播撒，不是定向输送。 -->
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
    li("SubEffecter_SoundTriggered", sound="QING_Sacrifice_Cast"),
    li("SubEffecter_SprayerTriggered", "QING_Fleck_SacrificeRing",
       burstCount="1", scale="1.00~1.00", positionOffset="(0, 0, 0.02)"),
    shake("0.02"),
    li("SubEffecter_SprayerContinuous", "QING_Fleck_SacrificeHeart",
       burstCount="1", ticksBetweenMotes="60", maxMoteCount="8", initialDelayTicks="20",
       scale="0.50~0.80", speed="0.30~0.60", angle="85~95",
       fleckUsesAngleForVelocity="true", positionRadius="0.55", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerChance", "QING_Fleck_SacrificeHeart",
       burstCount="1", chancePerTick="0.12", chancePeriodTicks="40", lifespanMaxTicks="99999",
       scale="0.30~0.55", speed="0.15~0.40", angle="0~360",
       fleckUsesAngleForVelocity="true", positionRadius="1.20", positionOffset="(0, 0, 0.10)"),
    # 第一下心跳
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_SacrificeHeart",
       initialDelayTicks="450", burstCount="6", scale="1.00~1.30",
       speed="0.45~0.85", angle="85~95", fleckUsesAngleForVelocity="true",
       positionRadius="0.45", positionOffset="(0, 0, 0.10)"),
    # 第二下心跳
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_SacrificeHeart",
       initialDelayTicks="660", burstCount="8", scale="0.90~1.20",
       speed="0.50~0.95", angle="85~95", fleckUsesAngleForVelocity="true",
       positionRadius="0.55", positionOffset="(0, 0, 0.10)"),
    # 收尾：播撒
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_SacrificeHeart",
       initialDelayTicks="882", burstCount="14", scale="0.70~1.00",
       speed="0.80~1.60", angle="0~360", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.12)"),
)

# ------------------------------------------------------------ ③ 时空加速 600 tick
TIMEACCEL = """<EffecterDef>
    <defName>QING_Effecter_TimeAccel</defName>
    <children>
      <!-- ~ 时空加速 · 前摇 600 ticks（10 秒） ~
           意象是"时间倒流"。金色表盘法阵常亮 10 秒；
           时间碎片分三段从外向内倒着聚回原点 —— positionRadius 2.2 → 1.4 → 0.8 递减，
           而 scale 反过来递增（0.6 → 0.8 → 1.0），越靠近原点碎片越大，读起来才是"聚拢"而不是"散开"。
           收尾 582 一次向内归位。 -->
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
    li("SubEffecter_SoundTriggered", sound="QING_TimeAccel_Cast"),
    li("SubEffecter_SprayerTriggered", "QING_Fleck_ClockRing",
       burstCount="1", scale="1.00~1.00", positionOffset="(0, 0, 0.02)"),
    shake("0.02"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_TimeShard",
       initialDelayTicks="90", burstCount="6", scale="0.55~0.70",
       speed="0~0", positionRadius="2.20", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_TimeShard",
       initialDelayTicks="240", burstCount="8", scale="0.70~0.85",
       speed="0~0", positionRadius="1.40", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_TimeShard",
       initialDelayTicks="390", burstCount="10", scale="0.85~1.00",
       speed="0~0", positionRadius="0.80", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerContinuous", "QING_Fleck_TimeShard",
       burstCount="1", ticksBetweenMotes="25", maxMoteCount="12", initialDelayTicks="15",
       scale="0.25~0.45", speed="0.20~0.50", angle="85~95",
       fleckUsesAngleForVelocity="true", positionRadius="0.60", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerChance", "QING_Fleck_TimeShard",
       burstCount="1", chancePerTick="0.15", chancePeriodTicks="20", lifespanMaxTicks="99999",
       scale="0.20~0.40", speed="0.10~0.30", angle="0~360",
       fleckUsesAngleForVelocity="true", positionRadius="1.60", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_TimeShard",
       initialDelayTicks="582", burstCount="18", scale="1.00~1.30",
       speed="0.30~0.70", angle="85~95", fleckUsesAngleForVelocity="true",
       positionRadius="0.70", positionOffset="(0, 0, 0.12)"),
)

# ------------------------------------------------------------ ④ 始源驯化 900 tick
PRIMALTAME = """<EffecterDef>
    <defName>QING_Effecter_PrimalTame</defName>
    <children>
      <!-- ~ 始源驯化 · 前摇 900 ticks（15 秒） ~
           意象是"大地共鸣"。绿色爪印阵常亮 15 秒；
           大地波纹分三圈在 120 / 420 / 720 ticks 逐波外扩（scale 递增 1.0 → 1.3 → 1.6），
           圈子越推越远，正好对应"信号一层层传进虫族本能"。
           法阵外面垫一层缓缓上浮的绿光，让 15 秒不至于空。 -->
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
    li("SubEffecter_SoundTriggered", sound="QING_PrimalTame_Cast"),
    li("SubEffecter_SprayerTriggered", "QING_Fleck_PawRing",
       burstCount="1", scale="1.00~1.00", positionOffset="(0, 0, 0.02)"),
    shake("0.05"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_WildRing",
       initialDelayTicks="120", burstCount="1", scale="1.00~1.20", positionOffset="(0, 0, 0.02)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_WildRing",
       initialDelayTicks="420", burstCount="1", scale="1.30~1.50", positionOffset="(0, 0, 0.02)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_WildRing",
       initialDelayTicks="720", burstCount="1", scale="1.60~1.90", positionOffset="(0, 0, 0.02)"),
    li("SubEffecter_SprayerChance", "QING_Fleck_PawRing",
       burstCount="1", chancePerTick="0.10", chancePeriodTicks="30", lifespanMaxTicks="99999",
       scale="0.40~0.70", speed="0~0", positionRadius="1.50", positionOffset="(0, 0, 0.02)"),
    li("SubEffecter_SprayerContinuous", "QING_Fleck_GreenMote",
       burstCount="1", ticksBetweenMotes="40", maxMoteCount="14", initialDelayTicks="20",
       scale="0.25~0.45", speed="0.15~0.40", angle="80~100",
       fleckUsesAngleForVelocity="true", positionRadius="0.80", positionOffset="(0, 0, 0.10)"),
)

# ------------------------------------------------------------ ⑤ 数字分析 60 tick
DIGITAL = """<EffecterDef>
    <defName>QING_Effecter_Digital</defName>
    <children>
      <!-- ~ 数字分析 · 前摇 60 ticks（1 秒） ~
           1 秒装不下任何编排，主人已定"就做成瞬发闪光"。
           所以只留四件事：网格亮起 → 数据点一次性炸开 → 42 tick 收尾再补一把。
           刻意没有持续流 —— 1 秒里塞持续流只会糊成一团。 -->
%s
%s
%s
%s
%s
    </children>
  </EffecterDef>""" % (
    li("SubEffecter_SoundTriggered", sound="QING_Digital_Cast"),
    li("SubEffecter_SprayerTriggered", "QING_Fleck_DataGrid",
       burstCount="1", scale="1.00~1.00", positionOffset="(0, 0, 0.02)"),
    shake("0.02"),
    li("SubEffecter_SprayerTriggered", "QING_Fleck_DataBit",
       burstCount="16", scale="0.50~0.90", speed="1.00~2.00", angle="0~360",
       fleckUsesAngleForVelocity="true", positionRadius="0.30", positionOffset="(0, 0, 0.12)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_DataBit",
       initialDelayTicks="42", burstCount="12", scale="0.90~1.20",
       speed="1.20~1.80", angle="0~360", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.12)"),
)

# ------------------------------------------------------------ ⑥ 随身血浆 60 tick
PLASMA = """<EffecterDef>
    <defName>QING_Effecter_Plasma</defName>
    <children>
      <!-- ~ 随身血浆 · 前摇 60 ticks（1 秒） ~
           同为 1 秒瞬发技能。血环亮一下，血滴从下往上涌一次，42 tick 收尾再补一把。
           方向统一朝上（angle 85~95），因为血浆是"注入"不是"泼出去"。 -->
%s
%s
%s
%s
%s
    </children>
  </EffecterDef>""" % (
    li("SubEffecter_SoundTriggered", sound="QING_Plasma_Cast"),
    li("SubEffecter_SprayerTriggered", "QING_Fleck_BloodRing",
       burstCount="1", scale="1.00~1.00", positionOffset="(0, 0, 0.02)"),
    shake("0.01"),
    li("SubEffecter_SprayerTriggered", "QING_Fleck_BloodDrop",
       burstCount="16", scale="0.50~0.90", speed="0.80~1.60", angle="85~95",
       fleckUsesAngleForVelocity="true", positionRadius="0.35", positionOffset="(0, 0, 0.10)"),
    li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_BloodDrop",
       initialDelayTicks="42", burstCount="12", scale="0.90~1.20",
       speed="0.80~1.40", angle="85~95", fleckUsesAngleForVelocity="true",
       positionOffset="(0, 0, 0.10)"),
)

NEW = [CALM, SACRIFICE, TIMEACCEL, PRIMALTAME, DIGITAL, PLASMA]


def span(text, def_name):
    i = text.index("<defName>%s</defName>" % def_name)
    s = text.rindex("<EffecterDef>", 0, i)
    e = text.index("</EffecterDef>", i) + len("</EffecterDef>")
    return s, e


def main():
    with io.open(EF, "r", encoding="utf-8", newline="") as f:
        t = f.read()

    # 统一成 LF 处理，末尾整体转回 CRLF
    t = t.replace("\r\n", "\n")

    for blk in NEW:
        name = blk.split("<defName>")[1].split("</defName>")[0]
        s, e = span(t, name)
        t = t[:s] + blk + t[e:]
        print("OK  %-28s li=%d" % (name, blk.count("<li>")))

    t = t.replace("\n", "\r\n")
    with io.open(EF, "w", encoding="utf-8", newline="") as f:
        f.write(t)

    print("\n---- 复查 ----")
    import re
    print("EffecterDef 总数 =", t.count("<EffecterDef>"))
    for blk in NEW:
        name = blk.split("<defName>")[1].split("</defName>")[0]
        s, e = span(t.replace("\r\n", "\n"), name)
        seg = t.replace("\r\n", "\n")[s:e]
        fk = re.findall(r"<fleckDef>([^<]+)</fleckDef>", seg)
        print("%-28s li=%-2d flecks=%s" % (name, seg.count("<li>"),
              ", ".join(x.replace("QING_Fleck_", "") for x in fk)))


if __name__ == "__main__":
    main()
