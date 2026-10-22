# -*- coding: utf-8 -*-
"""一次性脚本：1.7 特效强化第一批次 —— 向 QING_FleckDefs.xml 插入 4 个新 FleckDef。
用文本模式 + newline='' 保留原文件的 CRLF，不做任何换行符转换。
执行完即可删除。
"""
import sys

PATH = r"MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"

OLD = (
    "    <growthRate>1.00</growthRate>\n"
    "  </FleckDef>\n"
    "\n"
    "  <!-- ========== 加速：速度线 ========== -->"
)

NEW = '''    <growthRate>1.00</growthRate>
  </FleckDef>

  <!-- ========== 荒野祈灵：贴地仪式法阵（1.7 强化第一批次） ==========
       痛点：荒野祈灵前摇 3000 tick（50 秒），旧配置只有一颗 0.3 秒就散掉的 NatureRing，
       整个前摇期地面是空的，观感像「站着发呆 50 秒」。
       本 def 与 NatureRing 的分工：NatureRing 是「一次性荡开的爆环」（growthRate 0.50 外扩），
       本 def 是「长期驻留的地面法阵」（growthRate 0 不扩散、solidTime 46 秒常亮、_Interval 0.75 慢呼吸）。
       两者用途不同，故新增而不改 NatureRing —— 避免破坏其它技能对爆环的调用。
       贴图复用 QING_NatureRing，零新增图片。 -->
  <FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_RitualRing</defName>
    <graphicData>
      <texPath>QingEffects/QING_NatureRing</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteGlowPulseLow</shaderType>
      <shaderParameters>
        <!-- 淡青绿：比 NatureRing 更冷，避免和技能自身的绿叶撞色 -->
        <_Color>(0.62, 1.0, 0.72, 1)</_Color>
        <!-- 0.75 秒一次明暗呼吸：50 秒里约 61 次，慢到不抢戏，快过 1 秒才看得出「活的」 -->
        <_Interval>0.75</_Interval>
      </shaderParameters>
      <!-- drawSize 是直径：6.0 格 = 覆盖半径 3 格的施法圈 -->
      <drawSize>6.0,6.0</drawSize>
    </graphicData>
    <altitudeLayer>MoteOverhead</altitudeLayer>
    <fadeInTime>1.50</fadeInTime>
    <!-- 46 秒常亮：技能 50 秒，留 4 秒淡出，收尾不突兀 -->
    <solidTime>46.0</solidTime>
    <fadeOutTime>3.00</fadeOutTime>
    <!-- 0 = 不扩散。这是「法阵」与「爆环」的根本差别 -->
    <growthRate>0</growthRate>
  </FleckDef>

  <!-- ========== 基因剥离：向心收缩环（1.7 强化第一批次） ==========
       痛点：基因剥离 120 tick（2 秒）里 DNA 全向飞散，看不出「基因被抽走」的方向感。
       本 def 用 growthRate 取负值实现「向内塌缩」，配三个不同延迟的实例做同心收缩。
       shader 特意留在 MoteGlowPulse（项目已验证档），不启用 MoteMultiplyAddCircular：
       后者需要 _DistortionTex 扭曲采样，换贴图后观感不可预判，留给第二批次单独验证。 -->
  <FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_ContractRing</defName>
    <graphicData>
      <texPath>QingEffects/QING_GeneRing</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteGlowPulse</shaderType>
      <shaderParameters>
        <!-- 青白冷光：基因数据语义 -->
        <_Color>(0.55, 0.95, 1.0, 1)</_Color>
        <!-- 0.16 秒一脉冲：收缩全程只有 0.9 秒，要抖得密才看得见 -->
        <_Interval>0.16</_Interval>
      </shaderParameters>
      <drawSize>3.4,3.4</drawSize>
    </graphicData>
    <altitudeLayer>MoteOverhead</altitudeLayer>
    <fadeInTime>0.05</fadeInTime>
    <solidTime>0.30</solidTime>
    <fadeOutTime>0.55</fadeOutTime>
    <!-- 负值 = 每秒收缩 1.8 倍初始尺寸：3.4 格在 0.9 秒内收到约 0.4 格，视觉上是「吸进去」 -->
    <growthRate>-1.80</growthRate>
  </FleckDef>

  <!-- ========== 极限超频：热浪扭曲（1.7 强化第一批次） ==========
       原版配方来源：Core/Defs/Effects/Fleck_Visual.xml 的 Fleck_HeatDiffusion（第 782 行）。
       本 def 相对原版的改动：drawSize 从 9 格缩到 1.8 格、growthRate 从 1.25 提到 2.5、
       _Intensity 从 13 降到 8 —— 原版是「大火场」级别，用在单体机械体身上会糊满屏。
       注意 graphicData 的 <color> 与 shaderParameters 的 _Color 是两套机制，此处跟原版一样用前者。 -->
  <FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_HeatWarp</defName>
    <graphicData>
      <texPath>Things/Mote/HeatDiffusion</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <!-- 橙红：过热 -->
      <color>(1.0, 0.5, 0.22, 1.0)</color>
      <shaderType>MoteHeatDiffusion</shaderType>
      <shaderParameters>
        <_MultiplyTex>/Things/Mote/RadiationDistortion_A</_MultiplyTex>
        <_texBScale>0.2</_texBScale>
        <_texBScrollSpeed>-0.5</_texBScrollSpeed>
        <_Intensity>8</_Intensity>
        <_Clip>0</_Clip>
      </shaderParameters>
      <drawSize>(1.8, 1.8)</drawSize>
    </graphicData>
    <altitudeLayer>MoteOverhead</altitudeLayer>
    <fadeInTime>0.10</fadeInTime>
    <solidTime>0.60</solidTime>
    <fadeOutTime>0.70</fadeOutTime>
    <growthRate>2.50</growthRate>
  </FleckDef>

  <!-- ========== 极限超频：收尾扭曲冲击波（1.7 强化第一批次） ==========
       原版配方来源：Core/Defs/Effects/Fleck_Visual.xml 的 ShockwaveFast（第 1090 行）。
       这是全项目第一个「屏幕空间扭曲」粒子 —— 贴图是纯黑 Things/Mote/Black，
       画面完全由 shader 采样 _DistortionTex 产生，因此不存在「贴图边框」问题。
       本 def 相对原版的改动：growthRate 100 降到 8（原版 0.4 秒内炸到 41 格，太夸张），
       fadeOutTime 0.4 拉到 0.9（配合 5 秒技能，留出可读的扩散过程）。 -->
  <FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_OverheatWave</defName>
    <altitudeLayer>MoteLow</altitudeLayer>
    <fadeInTime>0.0</fadeInTime>
    <solidTime>0.0</solidTime>
    <fadeOutTime>0.90</fadeOutTime>
    <growthRate>8.0</growthRate>
    <graphicData>
      <texPath>Things/Mote/Black</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteLargeDistortionWave</shaderType>
      <shaderParameters>
        <_DistortionTex>/Things/Mote/PsychicDistortionCurrents</_DistortionTex>
        <_NoiseTex>/Things/Mote/PsycastNoise</_NoiseTex>
        <!-- 0.25 比原版 0.2 略强：单体技能需要更明显的「空气被顶开」 -->
        <_distortionIntensity>0.25</_distortionIntensity>
        <_brightnessMultiplier>4.0</_brightnessMultiplier>
      </shaderParameters>
      <drawSize>2.4</drawSize>
    </graphicData>
  </FleckDef>

  <!-- ========== 加速：速度线 ========== -->'''


def main():
    with open(PATH, "r", encoding="utf-8", newline="") as f:
        src = f.read()

    n = src.count(OLD)
    if n != 1:
        print("ABORT: anchor matched %d times (expect 1)" % n)
        return 1

    with open(PATH, "w", encoding="utf-8", newline="") as f:
        f.write(src.replace(OLD, NEW, 1))
    return 0


if __name__ == "__main__":
    sys.exit(main())
