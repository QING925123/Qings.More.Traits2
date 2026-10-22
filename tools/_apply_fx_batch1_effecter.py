# -*- coding: utf-8 -*-
"""一次性脚本：1.7 特效强化第一批次 —— 重写三套 EffecterDef + 给 DNA/Gear 加 useAttachLink。
按 defName 锚定整块替换，不依赖行号。文本模式 + newline='' 保留原换行。
执行完即可删除。
"""
import sys

EFF_PATH = r"MoreTraits/1.7/Defs/QingEffects/QING_EffecterDefs.xml"
FLECK_PATH = r"MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"


def read(p):
    with open(p, "r", encoding="utf-8", newline="") as f:
        return f.read()


def write(p, s):
    with open(p, "w", encoding="utf-8", newline="") as f:
        f.write(s)


def replace_block(text, defname, new_block, tag):
    key = "<defName>%s</defName>" % defname
    i = text.find(key)
    if i < 0:
        raise SystemExit("ABORT: defName not found: " + defname)
    if text.count(key) != 1:
        raise SystemExit("ABORT: defName duplicated: " + defname)
    start = text.rindex("<%s" % tag, 0, i)
    end = text.index("</%s>" % tag, i) + len("</%s>" % tag)
    return text[:start] + new_block + text[end:]


def insert_before_close(text, defname, snippet, tag):
    """在指定 def 的闭合标签前插入一行。"""
    key = "<defName>%s</defName>" % defname
    i = text.find(key)
    if i < 0 or text.count(key) != 1:
        raise SystemExit("ABORT: defName not found/dup: " + defname)
    close = text.index("</%s>" % tag, i)
    line_start = text.rindex("\n", 0, close) + 1
    return text[:line_start] + snippet + "\n" + text[line_start:]


WILD = '''<EffecterDef>
    <defName>QING_Effecter_WildernessPrayer</defName>
    <children>
      <!-- ~~~~~ 起手：音效 + 大环荡开 + 极轻震 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_WildPrayer_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_NatureRing</fleckDef>
        <burstCount>1</burstCount>
        <scale>1.15~1.35</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <!-- cameraShake 只有 SubEffecter_CameraShakeSingle 会读，写在其它子类上是死参数 -->
      <li>
        <subEffecterClass>SubEffecter_CameraShakeSingle</subEffecterClass>
        <cameraShake>0.04</cameraShake>
        <distanceAttenuationScale>1</distanceAttenuationScale>
        <distanceAttenuationMax>30</distanceAttenuationMax>
      </li>

      <!-- ~~~~~ 主体：贴地法阵全程呼吸（50 秒里唯一的「不动的锚」） ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_RitualRing</fleckDef>
        <burstCount>1</burstCount>
        <scale>1.00</scale>
        <positionOffset>(0, 0, 0.01)</positionOffset>
      </li>

      <!-- ~~~~~ 主体：叶片从地面向上生长（angle 70~110 = 朝屏幕上方） ~~~~~
           fleckUsesAngleForVelocity 必须为 true，否则 angle 完全不生效，
           粒子会固定朝正东飞（velocityAngle 落在 0）。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_Leaf</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>45</ticksBetweenMotes>
        <maxMoteCount>9999</maxMoteCount>
        <initialDelayTicks>30</initialDelayTicks>
        <scale>0.45~0.85</scale>
        <speed>0.55~1.30</speed>
        <angle>70~110</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.85</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>

      <!-- ~~~~~ 节奏点 1：600 tick（第 10 秒）~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_NatureRing</fleckDef>
        <initialDelayTicks>600</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.00~1.20</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_GreenMote</fleckDef>
        <initialDelayTicks>600</initialDelayTicks>
        <burstCount>10~14</burstCount>
        <scale>0.40~0.80</scale>
        <speed>0.45~1.10</speed>
        <angle>65~115</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.20</positionRadius>
        <positionOffset>(0, 0, 0.08)</positionOffset>
      </li>

      <!-- ~~~~~ 节奏点 2：1200 tick（第 20 秒）~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_NatureRing</fleckDef>
        <initialDelayTicks>1200</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>0.90~1.08</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_GreenMote</fleckDef>
        <initialDelayTicks>1200</initialDelayTicks>
        <burstCount>8~12</burstCount>
        <scale>0.38~0.75</scale>
        <speed>0.40~1.00</speed>
        <angle>65~115</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.35</positionRadius>
        <positionOffset>(0, 0, 0.08)</positionOffset>
      </li>

      <!-- ~~~~~ 节奏点 3：1800 tick（第 30 秒）破土而出 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_Sprout</fleckDef>
        <initialDelayTicks>1800</initialDelayTicks>
        <burstCount>6~9</burstCount>
        <scale>0.70~1.10</scale>
        <speed>0.15~0.45</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.50</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_NatureRing</fleckDef>
        <initialDelayTicks>1800</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>0.85~1.00</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>

      <!-- ~~~~~ 节奏点 4：2400 tick（第 40 秒）收势 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_NatureRing</fleckDef>
        <initialDelayTicks>2400</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>0.80~0.95</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_GreenMote</fleckDef>
        <initialDelayTicks>2400</initialDelayTicks>
        <burstCount>6~10</burstCount>
        <scale>0.35~0.70</scale>
        <speed>0.35~0.90</speed>
        <angle>65~115</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.60</positionRadius>
        <positionOffset>(0, 0, 0.08)</positionOffset>
      </li>

      <!-- ~~~~~ 全程随机点缀：从地面缓缓浮起的光点 ~~~~~
           原配置是每 15 tick 55% 概率、从身体四周乱飞；改成向上飘之后才有「生长」意象。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_GreenMote</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.35</chancePerTick>
        <chancePeriodTicks>18</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.25~0.50</scale>
        <speed>0.20~0.60</speed>
        <angle>60~120</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.40</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>

      <!-- ~~~~~ 结束前 2982 tick：全场绽放 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_Leaf</fleckDef>
        <initialDelayTicks>2982</initialDelayTicks>
        <burstCount>16~24</burstCount>
        <scale>0.60~1.10</scale>
        <speed>1.40~2.80</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionOffset>(0, 0, 0.12)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_NatureRing</fleckDef>
        <initialDelayTicks>2982</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.30~1.55</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
    </children>
  </EffecterDef>'''

GENE = '''<EffecterDef>
    <defName>QING_Effecter_GeneStrip</defName>
    <children>
      <!-- ~~~~~ 起手 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_GeneStrip_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_GeneRing</fleckDef>
        <burstCount>1</burstCount>
        <scale>0.90~1.05</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>

      <!-- ~~~~~ 三层同心收缩环：0 / 20 / 40 tick 依次浮现，scale 递减 ~~~~~
           ContractRing 的 growthRate 是负值，所以每一层自己也在往内缩，
           三层叠加后是「被持续抽走」的观感，而不是一次性塌陷。
           注意用 SprayerTriggeredDelayed 而不是 SprayerTriggered：
           后者的 SubTrigger 立刻 MakeMote，根本不看 initialDelayTicks。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_ContractRing</fleckDef>
        <initialDelayTicks>0</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.00</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_ContractRing</fleckDef>
        <initialDelayTicks>20</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>0.74</scale>
        <positionOffset>(0, 0, 0.03)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_ContractRing</fleckDef>
        <initialDelayTicks>40</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>0.52</scale>
        <positionOffset>(0, 0, 0.04)</positionOffset>
      </li>

      <!-- ~~~~~ DNA 环绕：2 秒持续公转 ~~~~~
           orbit 生效需要三个条件同时满足，缺一不可：
           ① FleckDef 上 useAttachLink = true（QING_Fleck_DNA 已加）
           ② 这里 orbitOrigin = true 且写 orbitSpeed
           ③ spawnLocType 落在 OnTarget（SetupWarmupEffecter 走 SpawnAttached，
              所以效果器锚在目标身上，A 与 B 都是目标自己）
           orbitSpeed 单位是弧度每秒，引擎内部还有 0.2 的下限钳制；
           1.2~2.6 约等于 4.8~1.5 秒一圈，2 秒前摇里能看见小半圈。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_DNA</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>10</ticksBetweenMotes>
        <maxMoteCount>9999</maxMoteCount>
        <initialDelayTicks>6</initialDelayTicks>
        <scale>0.40~0.75</scale>
        <positionRadius>1.05</positionRadius>
        <positionRadiusMin>0.75</positionRadiusMin>
        <positionOffset>(0, 0, 0.05)</positionOffset>
        <orbitOrigin>true</orbitOrigin>
        <orbitSpeed>1.2~2.6</orbitSpeed>
        <orbitSnapStrength>0.85</orbitSnapStrength>
        <spawnLocType>OnTarget</spawnLocType>
      </li>

      <!-- ~~~~~ 星尘从下往上抽取 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_StarDust</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.5</chancePerTick>
        <chancePeriodTicks>4</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.25~0.50</scale>
        <speed>0.10~0.35</speed>
        <angle>60~120</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.60</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>

      <!-- ~~~~~ 结束前 100 tick：收缩到极限后炸开 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_ContractRing</fleckDef>
        <initialDelayTicks>100</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.30</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_DNA</fleckDef>
        <initialDelayTicks>102</initialDelayTicks>
        <burstCount>16~24</burstCount>
        <scale>0.60~1.10</scale>
        <speed>1.40~2.80</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionOffset>(0, 0, 0.12)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_GeneRing</fleckDef>
        <initialDelayTicks>102</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.10~1.35</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
    </children>
  </EffecterDef>'''

OVERCLOCK = '''<EffecterDef>
    <defName>QING_Effecter_Overclock</defName>
    <children>
      <!-- ~~~~~ 起手：音效 + 主环点亮 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_Overclock_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_OverheatRing</fleckDef>
        <burstCount>1</burstCount>
        <scale>0.90~1.05</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_CameraShakeSingle</subEffecterClass>
        <cameraShake>0.05</cameraShake>
        <distanceAttenuationScale>1</distanceAttenuationScale>
        <distanceAttenuationMax>30</distanceAttenuationMax>
      </li>

      <!-- ~~~~~ 主体：热浪扭曲在机器体表升腾 ~~~~~
           每 35 tick 一颗、最多同时 12 颗 —— 热浪是「背景质感」，堆多了整屏都在抖。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_HeatWarp</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>35</ticksBetweenMotes>
        <maxMoteCount>12</maxMoteCount>
        <initialDelayTicks>15</initialDelayTicks>
        <scale>0.80~1.30</scale>
        <speed>0.20~0.45</speed>
        <angle>70~110</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.45</positionRadius>
        <positionOffset>(0, 0, 0.05)</positionOffset>
      </li>

      <!-- ~~~~~ 齿轮环绕：与热浪分开写，两者节奏互不同步 ~~~~~
           orbit 三条件同 GeneStrip 的说明，QING_Fleck_Gear 已加 useAttachLink。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_Gear</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>14</ticksBetweenMotes>
        <maxMoteCount>10</maxMoteCount>
        <initialDelayTicks>10</initialDelayTicks>
        <scale>0.45~0.75</scale>
        <positionRadius>1.00</positionRadius>
        <positionRadiusMin>0.70</positionRadiusMin>
        <positionOffset>(0, 0, 0.05)</positionOffset>
        <orbitOrigin>true</orbitOrigin>
        <orbitSpeed>0.9~2.1</orbitSpeed>
        <orbitSnapStrength>0.85</orbitSnapStrength>
        <spawnLocType>OnTarget</spawnLocType>
      </li>

      <!-- ~~~~~ 电弧点缀：随机挑几处冒一下 ~~~~~ -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_EMPSpark</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.35</chancePerTick>
        <chancePeriodTicks>6</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.30~0.60</scale>
        <speed>0.30~0.90</speed>
        <angle>30~150</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.70</positionRadius>
        <positionOffset>(0, 0, 0.06)</positionOffset>
      </li>

      <!-- ~~~~~ 结束前 282 tick：三层同时起爆 ~~~~~
           扭曲波是「空气被顶开」，火花是「碎片」，大环是「余韵」，
           三者用不同延迟（278 / 282 / 286）错开 8 帧，避免同帧堆成一坨。 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_OverheatWave</fleckDef>
        <initialDelayTicks>278</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.00</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_CraftSpark</fleckDef>
        <initialDelayTicks>282</initialDelayTicks>
        <burstCount>16~24</burstCount>
        <scale>0.60~1.10</scale>
        <speed>1.40~2.80</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionOffset>(0, 0, 0.12)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_OverheatRing</fleckDef>
        <initialDelayTicks>286</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.20~1.45</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
    </children>
  </EffecterDef>'''


def main():
    eff = read(EFF_PATH)
    eff = replace_block(eff, "QING_Effecter_WildernessPrayer", WILD, "EffecterDef")
    eff = replace_block(eff, "QING_Effecter_GeneStrip", GENE, "EffecterDef")
    eff = replace_block(eff, "QING_Effecter_Overclock", OVERCLOCK, "EffecterDef")
    write(EFF_PATH, eff)

    fleck = read(FLECK_PATH)
    fleck = insert_before_close(
        fleck, "QING_Fleck_DNA", "    <useAttachLink>true</useAttachLink>", "FleckDef"
    )
    fleck = insert_before_close(
        fleck, "QING_Fleck_Gear", "    <useAttachLink>true</useAttachLink>", "FleckDef"
    )
    write(FLECK_PATH, fleck)

    print("OK: 3 EffecterDefs rewritten, 2 FleckDefs got useAttachLink")
    return 0


if __name__ == "__main__":
    sys.exit(main())
