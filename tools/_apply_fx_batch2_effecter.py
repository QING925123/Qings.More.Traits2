# -*- coding: utf-8 -*-
"""第二批次 ②：重写三套 Effecter。

三套原配置是同一个模板复制出来的（起手环 + 12~18 全向爆 + 4~8 全向爆 +
每 3 tick 一颗的持续流 + 每 2 tick 掷 55% 的点缀 + 两个收尾爆发），
完全没有按技能语义编排。本脚本按各自的视觉叙事重排。

关键约束（1.7 反编译实测）：
  * FleckStatic.Draw 的 rotation 直接用 exactRotation，与飞行方向无关，
    所以「速度线」类贴图必须靠 <absoluteAngle> + <rotation> 钉死朝向，
    否则每颗粒子的线条角度随机，看着就是乱飞。
  * SubEffecter_Sprayer.MakeMote：rotation = def.rotation.RandomInRange + num，
    num 在 absoluteAngle=true 时为 0。
"""
import io
import sys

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


# ------------------------------------------------------------------ 加速
ACCELERATE = """<EffecterDef>
    <defName>QING_Effecter_Accelerate</defName>
    <children>
      <!-- ~ 加速 · 前摇 180 ticks ~
           三个元素：贴地加速场 / 向上抽走的速度残影 / 环绕星尘。
           残影全部竖直：贴图本身是竖线，absoluteAngle 把 num 归零后
           rotation 固定 0 就保持竖直，angle 88~92 让它们向上飞。 -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_Accelerate_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_SpeedRing</fleckDef>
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
      <!-- 元素二：速度残影向上抽走 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_SpeedLine</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>8</ticksBetweenMotes>
        <maxMoteCount>26</maxMoteCount>
        <initialDelayTicks>10</initialDelayTicks>
        <scale>0.55~1.00</scale>
        <speed>1.20~2.60</speed>
        <angle>88~92</angle>
        <absoluteAngle>true</absoluteAngle>
        <rotation>0~0</rotation>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.55</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 元素三：环绕的细碎星尘 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_StarDust</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.25</chancePerTick>
        <chancePeriodTicks>8</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.25~0.50</scale>
        <speed>0.15~0.45</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>1.10</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 节奏点：中段一次性抽走 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_SpeedLine</fleckDef>
        <initialDelayTicks>90</initialDelayTicks>
        <burstCount>10~16</burstCount>
        <scale>0.70~1.10</scale>
        <speed>1.80~3.00</speed>
        <angle>85~95</angle>
        <absoluteAngle>true</absoluteAngle>
        <rotation>0~0</rotation>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.70</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 收尾：全部残影同时向上抽走 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_SpeedLine</fleckDef>
        <initialDelayTicks>162</initialDelayTicks>
        <burstCount>20~28</burstCount>
        <scale>0.80~1.30</scale>
        <speed>2.20~3.60</speed>
        <angle>84~96</angle>
        <absoluteAngle>true</absoluteAngle>
        <rotation>0~0</rotation>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.90</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
    </children>
  </EffecterDef>"""

# ------------------------------------------------------------------ 晶化护盾
CRYSTAL = """<EffecterDef>
    <defName>QING_Effecter_CrystalShieldWarmup</defName>
    <children>
      <!-- ~ 晶化护盾 · 前摇 120 ticks ~
           三个元素：贴地呼吸环 / 六边形晶片悬停成壳 / 凝结火花。
           护盾是包住人的，所以晶片用 positionRadius 0.85 + speed 0
           静止悬停，靠 SprayerContinuous 不断补位形成流动的晶壳。 -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>EnergyShield_Reset</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_ShieldRing</fleckDef>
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
      <!-- 元素二：晶片悬停成壳（speed 为 0 才停得住） -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_ShieldShard</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>16</ticksBetweenMotes>
        <maxMoteCount>14</maxMoteCount>
        <initialDelayTicks>6</initialDelayTicks>
        <scale>0.45~0.80</scale>
        <speed>0~0</speed>
        <rotation>0~360</rotation>
        <positionRadius>0.85</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 元素三：飞向目标的水晶火花 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_ShieldSpark</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.30</chancePerTick>
        <chancePeriodTicks>6</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.25~0.50</scale>
        <speed>0.20~0.50</speed>
        <angle>0~360</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.90</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 收尾：晶壳向外炸开一格，护盾成形 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_ShieldShard</fleckDef>
        <initialDelayTicks>102</initialDelayTicks>
        <burstCount>12~18</burstCount>
        <scale>0.55~1.00</scale>
        <speed>1.40~2.40</speed>
        <angle>0~360</angle>
        <rotation>0~360</rotation>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.70</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_ShieldRing</fleckDef>
        <initialDelayTicks>102</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.15~1.15</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
    </children>
  </EffecterDef>"""

# ------------------------------------------------------------------ 镜影
MIRROR = """<EffecterDef>
    <defName>QING_Effecter_Mirror</defName>
    <children>
      <!-- ~ 镜影 · 前摇 120 ticks ~
           三个元素：贴地镜面法阵 / 悬浮镜片 / 上浮光尘。
           收尾分两拍：96 tick 镜片向心坍缩进身体，102 tick 全向炸开，
           把「镜破」的爆点留在最后一帧。 -->
      <li>
        <subEffecterClass>SubEffecter_SoundTriggered</subEffecterClass>
        <soundDef>QING_SelfClone_Cast</soundDef>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggered</subEffecterClass>
        <fleckDef>QING_Fleck_MirrorRing</fleckDef>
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
      <!-- 元素二：镜片缓缓漂浮，speed 很小才「悬」得住 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerContinuous</subEffecterClass>
        <fleckDef>QING_Fleck_MirrorShard</fleckDef>
        <burstCount>1</burstCount>
        <ticksBetweenMotes>12</ticksBetweenMotes>
        <maxMoteCount>12</maxMoteCount>
        <initialDelayTicks>6</initialDelayTicks>
        <scale>0.40~0.70</scale>
        <speed>0.10~0.30</speed>
        <angle>0~360</angle>
        <rotation>0~360</rotation>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.90</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 元素三：向上浮起的光尘 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerChance</subEffecterClass>
        <fleckDef>QING_Fleck_StarDust</fleckDef>
        <burstCount>1</burstCount>
        <chancePerTick>0.25</chancePerTick>
        <chancePeriodTicks>6</chancePeriodTicks>
        <lifespanMaxTicks>99999</lifespanMaxTicks>
        <scale>0.25~0.50</scale>
        <speed>0.30~0.70</speed>
        <angle>85~95</angle>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.60</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 收尾第一拍：镜片向心坍缩，冲回施法者身体 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_MirrorShard</fleckDef>
        <initialDelayTicks>96</initialDelayTicks>
        <burstCount>8~12</burstCount>
        <scale>0.35~0.60</scale>
        <speed>0.80~1.40</speed>
        <angle>0~360</angle>
        <rotation>0~360</rotation>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.30</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <!-- 收尾第二拍：镜破 -->
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_MirrorShard</fleckDef>
        <initialDelayTicks>102</initialDelayTicks>
        <burstCount>16~24</burstCount>
        <scale>0.55~1.05</scale>
        <speed>1.60~3.00</speed>
        <angle>0~360</angle>
        <rotation>0~360</rotation>
        <fleckUsesAngleForVelocity>true</fleckUsesAngleForVelocity>
        <positionRadius>0.40</positionRadius>
        <positionOffset>(0, 0, 0.10)</positionOffset>
      </li>
      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_MirrorRing</fleckDef>
        <initialDelayTicks>102</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.10~1.35</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
    </children>
  </EffecterDef>"""

BLOCKS = [
    ("QING_Effecter_Accelerate", ACCELERATE),
    ("QING_Effecter_CrystalShieldWarmup", CRYSTAL),
    ("QING_Effecter_Mirror", MIRROR),
]


def main():
    text = read(EF)
    crlf = "\r\n" in text
    for name, block in BLOCKS:
        if crlf:
            block = block.replace("\n", "\r\n")
        s, e = span(text, name)
        if text[s:e] == block:
            print("SKIP: %s 已是目标内容" % name)
            continue
        text = text[:s] + block + text[e:]
        print("OK  : %s" % name)
    write(EF, text)
    print("OK: 3 套 Effecter 重写完成（CRLF=%s）" % crlf)


if __name__ == "__main__":
    main()
