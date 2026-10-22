# -*- coding: utf-8 -*-
"""第三批次 ②：重写四套 Effecter（灵潜 / 灵木之息 / 灵视 / 狼吞虎咽）。

原配置四套全是同一个 8-li 模板复制，编排为「起手环 + 12~18 全向爆 + 4~8 全向爆
+ 每 3 tick 一颗的持续流 + 每 2 tick 掷 55% 的点缀 + 收尾爆 + 收尾环」，
既没按重量分级，也和技能语义无关。

本批次按四档重量重新编排：
  S 灵潜   60 秒：涟漪法阵 + 星尘双频段（24 tick 底层 / 30 tick 远景点缀），零编排
  A 灵木之息 5 秒：年轮法阵 + 小叶片向上飘 + 三波落叶
  B 灵视   10 秒：扫描盘 + 眼芒浮起 + 三波向外扫描
  C 狼吞虎咽 3 秒：无地面锚，只有食物粒飞溅 + 两次大口 + 收尾喷一把

关键限制：
  * 收尾的 initialDelayTicks 仍是「前摇 − 18」（162 / 282 / 582 / 3582），改前摇要同步
  * 环只在起手 spawn 一次（SprayerTriggered），绝不能改成 SprayerContinuous
  * 每个技能只保留一个地面环，CFx 那边也会把 endFleckDef 删掉
"""
import io

EF = "MoreTraits/1.7/Defs/QingEffects/QING_EffecterDefs.xml"


def read(p):
    with io.open(p, "r", encoding="utf-8", newline="") as f:
        return f.read()


def write(p, s):
    with io.open(p, "w", encoding="utf-8", newline="") as f:
        f.write(s)


def span(text, def_name):
    i = text.index("<defName>%s</defName>" % def_name)
    start = text.rindex("<EffecterDef>", 0, i)
    end = text.index("</EffecterDef>", i) + len("</EffecterDef>")
    return start, end


# ------------------------------------------------------------------ S 灵潜
SPIRIT_DIVE = """<EffecterDef>
    <defName>QING_Effecter_SpiritDive</defName>
    <children>
      <!-- ~ 灵潜 · 前摇 3600 ticks（60 秒） ~
           S 档：唯一的长前摇技能，所以重点不是"排波次"而是"别让 60 秒空掉"。
           地面锚是紫色涟漪法阵，自己呼吸满 58 秒；上面垫两股不同频率的星尘，
           24 tick 的稳定气流 + 30 tick 掷 15% 的远景光点，两股频率差会自然
           产生疏密错落，全程不需要任何 initialDelayTicks 编排。 -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_SpiritDive_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_DiveRipple</fleckDef>
        <burstCount>1</burstCount>
        <scale>1.00~1.00</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_CameraShakeSingle</subEffecterClass>
        <cameraShake>0.03</cameraShake>
        <distanceAttenuationScale>1</distanceAttenuationScale>
        <distanceAttenuationMax>30</distanceAttenuationMax>
      </li>
      <!-- 星尘底层：贴着身体向上浮，撑住整条时间轴 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_StarDust</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>24</ticksBetweenMotes>
        <maxMoteCount>9999</maxMoteCount>
        <initialDelayTicks>8</initialDelayTicks>
        <scale>0.22~0.45</scale>
        <speed>0.30~0.70</speed>
        <angle>80~100</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.50</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 星尘远景：低频随机冒出的光点，负责疏密变化 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_StarDust</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.15</chancePerTick>
        <chancePeriodTicks>30</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.20~0.40</scale>
        <speed>0.15~0.45</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.60</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 收尾 3582：星尘溃散，涟漪最后荡开一次 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_StarDust</fleckDef>
        <initialDelayTicks>3582</initialDelayTicks>
        <burstCount>26</burstCount>
        <scale>0.40~0.80</scale>
        <speed>0.80~1.80</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_DiveRipple</fleckDef>
        <initialDelayTicks>3582</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.30~1.30</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
    </children>
  </EffecterDef>"""

# ------------------------------------------------------------------ A 灵木之息
SPIRIT_WOOD = """<EffecterDef>
    <defName>QING_Effecter_SpiritWood</defName>
    <children>
      <!-- ~ 灵木之息 · 前摇 300 ticks（5 秒），影响半径 5 格 ~
           A 档：范围型增益。年轮法阵铺满 5 秒，小叶片一路向上飘（不是四散），
           中途三波落叶由小到大，最后一波全向散开收在 282 tick。 -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_SpiritWood_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_SpiritWoodRing</fleckDef>
        <burstCount>1</burstCount>
        <scale>1.00~1.00</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_CameraShakeSingle</subEffecterClass>
        <cameraShake>0.02</cameraShake>
        <distanceAttenuationScale>1</distanceAttenuationScale>
        <distanceAttenuationMax>30</distanceAttenuationMax>
      </li>
      <!-- 叶片向上生长：angle 70~110 是"往上飘"而不是四散 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_Leaflet</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>18</ticksBetweenMotes>
        <maxMoteCount>20</maxMoteCount>
        <initialDelayTicks>10</initialDelayTicks>
        <scale>0.45~0.85</scale>
        <speed>0.40~0.90</speed>
        <angle>70~110</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.20</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 绿色光点上浮，补足"灵气" -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_GreenMote</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.25</chancePerTick>
        <chancePeriodTicks>10</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.22~0.45</scale>
        <speed>0.20~0.50</speed>
        <angle>60~120</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.60</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 三波落叶：96 / 186 / 282，一波比一波大 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_Leaflet</fleckDef>
        <initialDelayTicks>96</initialDelayTicks>
        <burstCount>8~12</burstCount>
        <scale>0.50~0.90</scale>
        <speed>0.60~1.20</speed>
        <angle>65~115</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.60</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_Leaflet</fleckDef>
        <initialDelayTicks>186</initialDelayTicks>
        <burstCount>10~14</burstCount>
        <scale>0.50~0.90</scale>
        <speed>0.70~1.40</speed>
        <angle>65~115</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.90</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_Leaflet</fleckDef>
        <initialDelayTicks>282</initialDelayTicks>
        <burstCount>16~22</burstCount>
        <scale>0.55~1.00</scale>
        <speed>0.90~1.80</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.10</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
    </children>
  </EffecterDef>"""

# ------------------------------------------------------------------ B 灵视
SPIRIT_SIGHT = """<EffecterDef>
    <defName>QING_Effecter_SpiritSight</defName>
    <children>
      <!-- ~ 灵视 · 前摇 600 ticks（10 秒） ~
           B 档：侦测型。扫描盘铺满 9 秒，眼芒慢慢从身上浮起，三波星尘由近及远
           向外扫（200 / 400 / 582），把"视野在扩张"这件事做成动作而不是状态。 -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_SpiritSight_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_SightRing</fleckDef>
        <burstCount>1</burstCount>
        <scale>1.00~1.00</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_CameraShakeSingle</subEffecterClass>
        <cameraShake>0.02</cameraShake>
        <distanceAttenuationScale>1</distanceAttenuationScale>
        <distanceAttenuationMax>30</distanceAttenuationMax>
      </li>
      <!-- 眼芒：极少量的、缓慢上浮的小眼睛 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_EyeGlow</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>60</ticksBetweenMotes>
        <maxMoteCount>8</maxMoteCount>
        <initialDelayTicks>20</initialDelayTicks>
        <scale>0.55~0.90</scale>
        <speed>0.15~0.35</speed>
        <angle>85~95</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.55</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 远景光点：从远处向外飘的"被看见的东西" -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_StarDust</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.20</chancePerTick>
        <chancePeriodTicks>8</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.18~0.35</scale>
        <speed>0.60~1.40</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.80</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 三波向外扫描：一波比一波远 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_StarDust</fleckDef>
        <initialDelayTicks>200</initialDelayTicks>
        <burstCount>14~20</burstCount>
        <scale>0.22~0.45</scale>
        <speed>1.20~2.20</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.20</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_StarDust</fleckDef>
        <initialDelayTicks>400</initialDelayTicks>
        <burstCount>18~24</burstCount>
        <scale>0.22~0.45</scale>
        <speed>1.40~2.40</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.50</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 收尾 582：眼芒浮起后散开 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_EyeGlow</fleckDef>
        <initialDelayTicks>582</initialDelayTicks>
        <burstCount>6~10</burstCount>
        <scale>0.60~1.00</scale>
        <speed>0.40~0.90</speed>
        <angle>80~100</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.70</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
    </children>
  </EffecterDef>"""

# ------------------------------------------------------------------ C 狼吞虎咽
EAT_FAST = """<EffecterDef>
    <defName>QING_Effecter_EatFast</defName>
    <children>
      <!-- ~ 狼吞虎咽 · 前摇 180 ticks（3 秒） ~
           C 档：轻快型。刻意不放任何地面法阵，吃东西不该踩在魔法阵上。
           全部视觉来自食物碎屑：细流从嘴边向上飞、两次"大口"、最后喷一把。 -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_EatFast_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_CameraShakeSingle</subEffecterClass>
        <cameraShake>0.02</cameraShake>
        <distanceAttenuationScale>1</distanceAttenuationScale>
        <distanceAttenuationMax>30</distanceAttenuationMax>
      </li>
      <!-- 细流：从嘴边往上飞，angle 40~140 是"喷溅"而不是四散 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_FoodBit</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>20</ticksBetweenMotes>
        <maxMoteCount>12</maxMoteCount>
        <initialDelayTicks>6</initialDelayTicks>
        <scale>0.35~0.65</scale>
        <speed>0.30~0.80</speed>
        <angle>40~140</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.35</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 零星的渣 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_FoodBit</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.20</chancePerTick>
        <chancePeriodTicks>12</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.25~0.45</scale>
        <speed>0.20~0.60</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.55</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 两次大口：60 / 120，第二口比第一口猛 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_FoodBit</fleckDef>
        <initialDelayTicks>60</initialDelayTicks>
        <burstCount>8~12</burstCount>
        <scale>0.40~0.80</scale>
        <speed>0.80~1.60</speed>
        <angle>45~135</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.40</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_FoodBit</fleckDef>
        <initialDelayTicks>120</initialDelayTicks>
        <burstCount>10~14</burstCount>
        <scale>0.40~0.80</scale>
        <speed>0.90~1.80</speed>
        <angle>45~135</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.50</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 收尾 162：吃饱了，喷一把 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_FoodBit</fleckDef>
        <initialDelayTicks>162</initialDelayTicks>
        <burstCount>16~24</burstCount>
        <scale>0.45~0.90</scale>
        <speed>1.20~2.40</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionOffset>(0, 0, 0.12)</positionOffset>
      </li>
    </children>
  </EffecterDef>"""

BLOCKS = [
    ("QING_Effecter_SpiritDive", SPIRIT_DIVE),
    ("QING_Effecter_SpiritWood", SPIRIT_WOOD),
    ("QING_Effecter_SpiritSight", SPIRIT_SIGHT),
    ("QING_Effecter_EatFast", EAT_FAST),
]


def main():
    text = read(EF)
    crlf = "\r\n" in text
    for name, block in BLOCKS:
        if crlf:
            block = block.replace("\n", "\r\n")
        s, e = span(text, name)
        if text[s:e] == block:
            print("SKIP: %s" % name)
            continue
        text = text[:s] + block + text[e:]
        print("OK  : %s" % name)
    write(EF, text)
    print("OK: 四套 Effecter 重写完成（CRLF=%s）" % crlf)


if __name__ == "__main__":
    main()
