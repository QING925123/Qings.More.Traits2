# -*- coding: utf-8 -*-
"""重新制作「心理干预」特效。

问题诊断：
  `QING_Fleck_MindRing` 用的是 `AdditiveChangeHue`（加法 + 色相漂移），
  `Graphic_FleckPulse` 把整张 2.6x2.6 格的 quad 加法叠上去。
  这种 shader 不读 alpha —— 所以哪怕把贴图背景的 alpha 清干净，
  整个 quad 依然在发光，看起来就是一块粉紫色的方块（边缘锯齿来自柔光渐变）。
  修 alpha 无效，必须换 shader。

重做方案：
  1. 法阵换 `Graphic_Fleck` + `MoteGlow`（和全项目另外 13 个持续环完全一致，
     这个组合已被实测证明不出方块），紫色由 graphicData 的 <color> 承担。
  2. 编排从「向外围上浮」改成「从中心向外缓缓扩散」：
     光点贴着法阵中心生成、水平向四周飘开，像浑浊的思绪一点点散干净。
     这和「凝神静气」的向心收拢正好反向，两个技能不会撞车。
  3. 收尾不再撒 16 颗，改成中心亮起一颗 + 少量外溢 —— 安抚类技能不该炸开。
"""
import io

FLECK = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"
EFFECTER = "MoreTraits/1.7/Defs/QingEffects/QING_EffecterDefs.xml"

NEW_MIND_RING = """<FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_MindRing</defName>
    <graphicData>
      <texPath>QingEffects/QING_MindRing</texPath>
      <graphicClass>Graphic_Fleck</graphicClass>
      <shaderType>MoteGlow</shaderType>
      <color>(0.80, 0.70, 0.95, 1)</color>
      <drawSize>2.6,2.6</drawSize>
    </graphicData>
    <altitudeLayer>LowPlant</altitudeLayer>
    <fadeInTime>0.25</fadeInTime>
    <solidTime>3.60</solidTime>
    <fadeOutTime>1.15</fadeOutTime>
  </FleckDef>"""


def li(cls, fleck=None, extra=(), sound=None):
    """生成一个 <li> 块。extra 里每项是 (标签名, 值)。"""
    out = ["      <li>", "        <subEffecterClass>%s</subEffecterClass>" % cls]
    if sound:
        out.append("        <soundDef>%s</soundDef>" % sound)
    if fleck:
        out.append("        <fleckDef>%s</fleckDef>" % fleck)
    for k, v in extra:
        out.append("        <%s>%s</%s>" % (k, v, k))
    out.append("      </li>")
    return "\n".join(out)


def build_calm_effecter():
    parts = []
    parts.append(li("SubEffecter_SoundTriggered", sound="QING_PsychicIntervention_Cast"))
    # 地面法阵：只生成一次，靠 FleckDef 自己的 5 秒寿命撑满前摇
    parts.append(li("SubEffecter_SprayerTriggered", "QING_Fleck_MindRing", [
        ("burstCount", "1"),
        ("scale", "1.00~1.00"),
        ("positionOffset", "(0, 0, 0.02)"),
    ]))
    parts.append(li("SubEffecter_CameraShakeSingle", None, [
        ("cameraShake", "0.01"),
        ("distanceAttenuationScale", "1"),
        ("distanceAttenuationMax", "30"),
    ]))
    # 主元素：贴着中心生成、水平向四周缓缓飘散 —— 思绪一点点散开
    parts.append(li("SubEffecter_SprayerContinuous", "QING_Fleck_MindCalm", [
        ("burstCount", "1"),
        ("ticksBetweenMotes", "70"),
        ("maxMoteCount", "5"),
        ("initialDelayTicks", "25"),
        ("scale", "0.30~0.55"),
        ("speed", "0.18~0.40"),
        ("angle", "0~360"),
        ("fleckUsesAngleForVelocity", "true"),
        ("positionRadius", "0.15"),
        ("positionOffset", "(0, 0, 0.10)"),
    ]))
    # 环境层：外围更稀、更慢的光，让法阵边缘不至于死板
    parts.append(li("SubEffecter_SprayerChance", "QING_Fleck_MindCalm", [
        ("burstCount", "1"),
        ("chancePerTick", "0.10"),
        ("chancePeriodTicks", "30"),
        ("lifespanMaxTicks", "99999"),
        ("scale", "0.20~0.38"),
        ("speed", "0.08~0.22"),
        ("angle", "0~360"),
        ("fleckUsesAngleForVelocity", "true"),
        ("positionRadius", "1.60"),
        ("positionOffset", "(0, 0, 0.10)"),
    ]))
    # 收尾：中心亮起一颗，少量外溢。安抚不炸开
    parts.append(li("SubEffecter_SprayerTriggeredDelayed", "QING_Fleck_MindCalm", [
        ("burstCount", "1"),
        ("initialDelayTicks", "282"),
        ("scale", "1.20~1.40"),
        ("speed", "0~0"),
        ("positionRadius", "0.00"),
        ("positionOffset", "(0, 0, 0.12)"),
    ]))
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
    # ---------- 1. FleckDef：MindRing 换 MoteGlow ----------
    t = io.open(FLECK, encoding="utf-8", newline="").read()
    i = t.index("<defName>QING_Fleck_MindRing</defName>")
    s = t.rindex("<FleckDef", 0, i)
    e = t.index("</FleckDef>", i) + len("</FleckDef>")
    t = t[:s] + NEW_MIND_RING + t[e:]
    io.open(FLECK, "w", encoding="utf-8", newline="").write(t)
    print("OK  QING_Fleck_MindRing -> Graphic_Fleck + MoteGlow，紫色由 <color> 承担")

    # ---------- 2. EffecterDef：重排心理干预 ----------
    t = io.open(EFFECTER, encoding="utf-8", newline="").read()
    i = t.index("<defName>QING_Effecter_PsychicIntervention</defName>")
    s = t.rindex("<EffecterDef", 0, i)
    e = t.index("</EffecterDef>", i) + len("</EffecterDef>")

    body = build_calm_effecter().replace("\n", "\r\n")
    head = (
        "  <EffecterDef>\r\n"
        "    <defName>QING_Effecter_PsychicIntervention</defName>\r\n"
        "    <children>\r\n"
        "      <!-- ~ 心理干预 · 前摇 300 ticks（5 秒） ~\r\n"
        "           法阵静置 5 秒，光点从中心水平向四周慢慢散开 ——\r\n"
        "           像浑浊的思绪一点点澄清，全程不闪不炸。\r\n"
        "           与「凝神静气」的向心收拢方向相反，两个技能不撞车。 -->\r\n"
    )
    tail = "\r\n    </children>\r\n  </EffecterDef>"
    t = t[:s] + head + body + tail + t[e:]
    io.open(EFFECTER, "w", encoding="utf-8", newline="").write(t)
    print("OK  QING_Effecter_PsychicIntervention 重排为 7 个 li")


if __name__ == "__main__":
    main()
