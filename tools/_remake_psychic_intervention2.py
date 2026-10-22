# -*- coding: utf-8 -*-
"""心理干预特效 · A 方案（无地面图，纯光点）。

设计意图：
  地面上什么都不画 —— 项目 13 个技能的地面锚全是"一张正圆贴图"，
  再换一张圆图也还是那个味。这个技能改成纯光点：

  三层不同半径、不同生成频率的柔光在目标身周浮游。
  三层频率互质（45 / 25 / 35 tick），生成时刻自然错开，
  看起来就是"每颗光的亮灭各走各的"，不需要额外做明暗脉动。
  收尾时中心亮起一颗大光点，少量光点在周围轻轻溢出 —— 安抚类技能不该炸开。
"""
import io

EFFECTER = "MoreTraits/1.7/Defs/QingEffects/QING_EffecterDefs.xml"


def li(cls, fleck=None, extra=(), sound=None):
    out = ["      <li>", "        <subEffecterClass>%s</subEffecterClass>" % cls]
    if sound:
        out.append("        <soundDef>%s</soundDef>" % sound)
    if fleck:
        out.append("        <fleckDef>%s</fleckDef>" % fleck)
    for k, v in extra:
        out.append("        <%s>%s</%s>" % (k, v, k))
    out.append("      </li>")
    return "\n".join(out)


def layer_chance(radius, scale, speed, per, period):
    return li("SubEffecter_SprayerChance", "QING_Fleck_MindCalm", [
        ("burstCount", "1"),
        ("chancePerTick", per),
        ("chancePeriodTicks", period),
        ("lifespanMaxTicks", "99999"),
        ("scale", scale),
        ("speed", speed),
        ("angle", "0~360"),
        ("fleckUsesAngleForVelocity", "true"),
        ("positionRadius", radius),
        ("positionOffset", "(0, 0, 0.10)"),
    ])


def build():
    parts = []
    parts.append(li("SubEffecter_SoundTriggered", sound="QING_PsychicIntervention_Cast"))
    parts.append(li("SubEffecter_CameraShakeSingle", None, [
        ("cameraShake", "0.01"),
        ("distanceAttenuationScale", "1"),
        ("distanceAttenuationMax", "30"),
    ]))
    # 内层：贴着目标生成、向外慢慢飘 —— 思绪一点点散开
    parts.append(li("SubEffecter_SprayerContinuous", "QING_Fleck_MindCalm", [
        ("burstCount", "1"),
        ("ticksBetweenMotes", "45"),
        ("maxMoteCount", "6"),
        ("initialDelayTicks", "20"),
        ("scale", "0.30~0.55"),
        ("speed", "0.12~0.28"),
        ("angle", "0~360"),
        ("fleckUsesAngleForVelocity", "true"),
        ("positionRadius", "0.35"),
        ("positionOffset", "(0, 0, 0.10)"),
    ]))
    # 中层：稀疏、几乎悬停的柔光
    parts.append(layer_chance("1.10", "0.22~0.40", "0.06~0.18", "0.15", "25"))
    # 外层：更稀更淡，把范围铺到 1.75 格
    parts.append(layer_chance("1.75", "0.16~0.30", "0.04~0.12", "0.08", "35"))
    # 收尾一：中心亮起一颗，静止
    parts.append(li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_MindCalm", [
        ("burstCount", "1"),
        ("initialDelayTicks", "282"),
        ("scale", "1.20~1.40"),
        ("speed", "0~0"),
        ("positionRadius", "0.00"),
        ("positionOffset", "(0, 0, 0.12)"),
    ]))
    # 收尾二：周围少量光点轻轻溢出
    parts.append(li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_MindCalm", [
        ("burstCount", "8"),
        ("initialDelayTicks", "282"),
        ("scale", "0.30~0.50"),
        ("speed", "0.25~0.50"),
        ("angle", "0~360"),
        ("fleckUsesAngleForVelocity", "true"),
        ("positionOffset", "(0, 0, 0.12)"),
    ]))
    return "\n".join(parts)


def main():
    t = io.open(EFFECTER, encoding="utf-8", newline="").read()
    i = t.index("<defName>QING_Effecter_PsychicIntervention</defName>")
    s = t.rindex("<EffecterDef", 0, i)
    e = t.index("</EffecterDef>", i) + len("</EffecterDef>")

    body = build().replace("\n", "\r\n")
    head = (
        "  <EffecterDef>\r\n"
        "    <defName>QING_Effecter_PsychicIntervention</defName>\r\n"
        "    <children>\r\n"
        "      <!-- ~ 心理干预 · 前摇 300 ticks（5 秒） ~\r\n"
        "           刻意不铺地面贴图：三层柔光（0.35 / 1.10 / 1.75 格）各自按\r\n"
        "           45 / 25 / 35 tick 的互质节奏生成，亮灭天生错开。\r\n"
        "           收尾只在中心亮起一颗，周围少量溢出 —— 安抚不炸开。 -->\r\n"
    )
    tail = "\r\n    </children>\r\n  </EffecterDef>"
    t = t[:s] + head + body + tail + t[e:]
    io.open(EFFECTER, "w", encoding="utf-8", newline="").write(t)
    print("OK  QING_Effecter_PsychicIntervention 重做为纯光点版：7 个 li，无地面图")


if __name__ == "__main__":
    main()
