# -*- coding: utf-8 -*-
"""荒野祈灵特效返工（主人反馈：不要圆环 / 叶子抽象 / 要飞散叶子 + 治疗符号 + 稳定法阵）。

三处改动：
1. QING_FleckDefs.xml
   - 新增 QING_Fleck_Leaflet（同 Leaf 贴图，drawSize 0.50）：Leaf 本身是 1.0 格的整片大叶，
     连续冒出就糊成绿色团块，这才是「叶子很抽象」的真因（贴图形状没问题，是太大）。
   - 新增 QING_Fleck_HealGlyph（复用 QING_HolyGlyph 金色十字，drawSize 0.55）。
   - QING_Fleck_RitualRing 换成新画的 QING_RitualCircle 线稿法阵，并降到 LowPlant 层。
2. QING_EffecterDefs.xml：荒野整块重写，NatureRing 六处全删，只留法阵 / 叶子 / 治疗符号。
3. Abilities.xml：emittedFleck 与 ContinuousFx 改用 Leaflet / HealGlyph，去掉中心大环。

三个文件统一转 CRLF（原文件是 CRLF，之前脚本插入的段落是 LF，这次一并归一）。
"""
import sys

FL = r"MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"
EF = r"MoreTraits/1.7/Defs/QingEffects/QING_EffecterDefs.xml"
AB = r"MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml"


def read(p):
    with open(p, "r", encoding="utf-8", newline="") as f:
        return f.read().replace("\r\n", "\n")


def write(p, s):
    with open(p, "w", encoding="utf-8", newline="") as f:
        f.write(s.replace("\r\n", "\n").replace("\n", "\r\n"))


def span(text, marker, open_tag, close_tag):
    i = text.index(marker)
    start = text.rindex(open_tag, 0, i)
    end = text.index(close_tag, i) + len(close_tag)
    return start, end


# ---------------------------------------------------------------- 新 FleckDef

NEW_FLECKS = """  <!-- ========== 荒野祈灵：小叶片（飞散用） ==========
       与 QING_Fleck_Leaf 同图同混色，只把 drawSize 收到一半。
       Leaf 的 1.0 等于一格宽的整片大叶，连续冒出时叠成绿色色块，
       看起来才「很抽象」；0.5 才认得出是叶片在飞。 -->
  <FleckDef>
    <defName>QING_Fleck_Leaflet</defName>
    <fleckSystemClass>FleckSystemThrown</fleckSystemClass>
    <graphicData>
      <texPath>QingEffects/QING_Leaf</texPath>
      <graphicClass>Graphic_Fleck</graphicClass>
      <shaderType>Mote</shaderType>
      <drawSize>0.50,0.50</drawSize>
    </graphicData>
    <altitudeLayer>MetaOverlays</altitudeLayer>
    <fadeInTime>0.15</fadeInTime>
    <solidTime>1.10</solidTime>
    <fadeOutTime>1.30</fadeOutTime>
  </FleckDef>

  <!-- ========== 荒野祈灵：治疗符号 ==========
       复用 QING_HolyGlyph（十字 + 外圈）的金色底图，Mote 混合自带发光。
       不写 graphicData 的 ＜color＞：金色底图乘绿色会变成脏黄绿，反而糊。
       growthRate 保持 0，符号必须保持形状，不能被撑成光团。 -->
  <FleckDef>
    <defName>QING_Fleck_HealGlyph</defName>
    <fleckSystemClass>FleckSystemThrown</fleckSystemClass>
    <graphicData>
      <texPath>QingEffects/QING_HolyGlyph</texPath>
      <graphicClass>Graphic_Fleck</graphicClass>
      <shaderType>Mote</shaderType>
      <drawSize>0.55,0.55</drawSize>
    </graphicData>
    <altitudeLayer>MoteOverhead</altitudeLayer>
    <fadeInTime>0.20</fadeInTime>
    <solidTime>0.80</solidTime>
    <fadeOutTime>0.90</fadeOutTime>
  </FleckDef>

"""

# ---------------------------------------------------------------- 新 Effecter

NEW_EFFECTER = """  <!-- ============================================================
       QING_Effecter_WildernessPrayer ~~~~ 荒野祈灵 · 50 秒前摇
       ============================================================
       元素只有三样：
         1. 稳定的法阵：全程一张贴地法阵，只生成一次，不扩散不收缩
         2. 飞散的叶子：小叶片全向炸开，常驻底噪 + 三波节奏点
         3. 不断冒出的治疗符号：金色十字从地面缓缓浮起
       不出现任何圆环 —— 原来的 QING_Fleck_NatureRing 六处引用已全部移除。
       ============================================================ -->
  <EffecterDef>
    <defName>QING_Effecter_WildernessPrayer</defName>
    <children>
      <!-- ~~~~~ 起手：音效 + 极轻震 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_WildPrayer_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_CameraShakeSingle</subEffecterClass>
        <cameraShake>0.03</cameraShake>
        <distanceAttenuationScale>1</distanceAttenuationScale>
        <distanceAttenuationMax>30</distanceAttenuationMax>
      </li>

      <!-- ~~~~~ 元素一：贴地法阵 ~~~~~
           只 spawn 一次。RitualRing 自带 solidTime 46 秒，正好铺满前摇，
           所以这里绝不能改成 SprayerContinuous，否则会叠出一圈套一圈。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_RitualRing</fleckDef>
        <burstCount>1</burstCount>
        <scale>1.00</scale>
        <positionOffset>(0, 0, 0.01)</positionOffset>
      </li>

      <!-- ~~~~~ 元素二：不断冒出的治疗符号 ~~~~~
           每 22 tick 掷一次、35% 概率出一颗，向上缓缓浮起。
           positionRadius 1.6 让符号散布在整个法阵范围内，而不是从一点往天上射。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_HealGlyph</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.35</chancePerTick>
        <chancePeriodTicks>22</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.55~0.95</scale>
        <speed>0.25~0.55</speed>
        <angle>72~108</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.60</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>

      <!-- ~~~~~ 元素三：常驻飞散的小叶片 ~~~~~
           每 30 tick 一片、全向飞散。这是底噪，负责「一直在动」；
           真正的爆发交给下面三波节奏点。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_Leaflet</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>30</ticksBetweenMotes>
        <maxMoteCount>9999</maxMoteCount>
        <initialDelayTicks>20</initialDelayTicks>
        <scale>0.55~1.00</scale>
        <speed>0.60~1.40</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.55</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>

      <!-- ~~~~~ 节奏点一：900 tick（第 15 秒）落叶 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_Leaflet</fleckDef>
        <initialDelayTicks>900</initialDelayTicks>
        <burstCount>10~16</burstCount>
        <scale>0.60~1.10</scale>
        <speed>1.00~2.00</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.70</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>

      <!-- ~~~~~ 节奏点二：1200 tick（第 20 秒）治疗符号上扬 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_HealGlyph</fleckDef>
        <initialDelayTicks>1200</initialDelayTicks>
        <burstCount>5~8</burstCount>
        <scale>0.60~1.00</scale>
        <speed>0.45~0.85</speed>
        <angle>70~110</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.20</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>

      <!-- ~~~~~ 节奏点三：1800 tick（第 30 秒）更大的落叶 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_Leaflet</fleckDef>
        <initialDelayTicks>1800</initialDelayTicks>
        <burstCount>12~18</burstCount>
        <scale>0.65~1.15</scale>
        <speed>1.10~2.20</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.85</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>

      <!-- ~~~~~ 节奏点四：2400 tick（第 40 秒）第二波符号 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_HealGlyph</fleckDef>
        <initialDelayTicks>2400</initialDelayTicks>
        <burstCount>6~10</burstCount>
        <scale>0.65~1.05</scale>
        <speed>0.50~0.95</speed>
        <angle>70~110</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.40</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>

      <!-- ~~~~~ 节奏点五：2700 tick（第 45 秒）最后一波落叶 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_Leaflet</fleckDef>
        <initialDelayTicks>2700</initialDelayTicks>
        <burstCount>14~22</burstCount>
        <scale>0.70~1.20</scale>
        <speed>1.20~2.40</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.00</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>

      <!-- ~~~~~ 收尾 2982 tick（第 49.7 秒）~~~~~
           全部在 3000 前结束，不再往回抢。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_Leaflet</fleckDef>
        <initialDelayTicks>2982</initialDelayTicks>
        <burstCount>24~32</burstCount>
        <scale>0.70~1.30</scale>
        <speed>1.40~2.80</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionOffset>(0, 0, 0.12)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_HealGlyph</fleckDef>
        <initialDelayTicks>2982</initialDelayTicks>
        <burstCount>10~14</burstCount>
        <scale>0.70~1.20</scale>
        <speed>0.60~1.10</speed>
        <angle>65~115</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.50</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>
    </children>
  </EffecterDef>"""

# ---------------------------------------------------------------- 新 CFx 块

NEW_CFX = """\t\t\t<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">
\t\t\t\t<fleckDef>QING_Fleck_Leaflet</fleckDef>
\t\t\t\t<fleckDef2>QING_Fleck_HealGlyph</fleckDef2>
\t\t\t\t<intervalTicks>30</intervalTicks>
\t\t\t\t<countPerBurst>1</countPerBurst>
\t\t\t\t<radius>1.40</radius>
\t\t\t\t<scaleRange>0.30~0.65</scaleRange>
\t\t\t\t<speedRange>0.30~0.90</speedRange>
\t\t\t\t<rotationRateRange>-90~90</rotationRateRange>
\t\t\t\t<altitudeOffset>0.1</altitudeOffset>
\t\t\t\t<endFleckDef>QING_Fleck_HealGlyph</endFleckDef>
\t\t\t\t<finishFleckDef>QING_Fleck_Leaflet</finishFleckDef>
\t\t\t\t<finishCount>14</finishCount>
\t\t\t\t<finishSpread>0.9</finishSpread>
\t\t\t\t<endTicks>18</endTicks>
\t\t\t\t<endCount>8</endCount>
\t\t\t\t<endScale>0.85</endScale>
\t\t\t</li>"""


def main():
    # ---------- 1. FleckDefs：插入两个新 def（幂等）----------
    fl = read(FL)
    if "<defName>QING_Fleck_Leaflet</defName>" in fl:
        print("SKIP: 新 FleckDef 已存在")
    else:
        leaf_end = fl.index("  </FleckDef>\n", fl.index("<defName>QING_Fleck_Leaf</defName>"))
        ins = leaf_end + len("  </FleckDef>\n")
        fl = fl[:ins] + "\n" + NEW_FLECKS + fl[ins:]

    # ---------- 2. FleckDefs：RitualRing 换图换层（幂等）----------
    if "<texPath>QingEffects/QING_RitualCircle</texPath>" in fl:
        print("SKIP: RitualRing 已换图")
    else:
        s, e = span(fl, "<defName>QING_Fleck_RitualRing</defName>", "<FleckDef", "</FleckDef>")
        old = fl[s:e]
        new = old.replace(
            "<texPath>QingEffects/QING_NatureRing</texPath>",
            "<texPath>QingEffects/QING_RitualCircle</texPath>",
        )
        if new == old:
            raise SystemExit("ABORT: RitualRing texPath 未命中")
        old_lay = "<altitudeLayer>MoteOverhead</altitudeLayer>"
        if new.count(old_lay) != 1:
            raise SystemExit("ABORT: RitualRing altitudeLayer 不唯一")
        new = new.replace(
            old_lay,
            "<!-- 贴地大尺寸法阵按指南第 11 条走 LowPlant，不用 MoteLow -->\n    <altitudeLayer>LowPlant</altitudeLayer>",
            1,
        )
        new = new.replace("<_Interval>0.75</_Interval>", "<_Interval>1.00</_Interval>")
        fl = fl[:s] + new + fl[e:]
    write(FL, fl)

    # ---------- 3. EffecterDefs：荒野整块重写 ----------
    ef = read(EF)
    s, e = span(ef, "<defName>QING_Effecter_WildernessPrayer</defName>", "<EffecterDef", "</EffecterDef>")
    ef = ef[:s] + NEW_EFFECTER.strip("\n") + ef[e:]
    # 荒野是 NatureRing 的唯一使用者，整块换掉之后全库应当再无 XML 引用
    # （注意不能直接查裸名：新块注释里提到了这个名字，会误判）
    if ">QING_Fleck_NatureRing<" in ef:
        raise SystemExit("ABORT: 仍有 NatureRing 引用残留")
    write(EF, ef)

    # ---------- 4. Abilities：emittedFleck + CFx ----------
    ab = read(AB)
    if ab.count("<emittedFleck>QING_Fleck_Leaf</emittedFleck>") != 1:
        raise SystemExit("ABORT: emittedFleck 锚点不唯一")
    ab = ab.replace("<emittedFleck>QING_Fleck_Leaf</emittedFleck>", "<emittedFleck>QING_Fleck_Leaflet</emittedFleck>", 1)

    anchor = "<fleckDef>QING_Fleck_Leaf</fleckDef>"
    if ab.count(anchor) != 1:
        raise SystemExit("ABORT: CFx 锚点不唯一 %d" % ab.count(anchor))
    i = ab.index(anchor)
    li_s = ab.rindex('<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">', 0, i)
    li_e = ab.index("</li>", i) + len("</li>")
    line_s = ab.rindex("\n", 0, li_s) + 1
    ab = ab[:line_s] + NEW_CFX + ab[li_e:]
    write(AB, ab)

    print("OK: 荒野祈灵返工完成（2 新 FleckDef / 1 换图 / 1 Effecter 重写 / CFx 改配）")
    return 0


if __name__ == "__main__":
    sys.exit(main())
