# -*- coding: utf-8 -*-
"""第二批次 ①：改造 6 个技能专用 FleckDef 的参数。

设计原则：
  * 持续存在的「场 / 壳」一律 growthRate = 0（不扩散），solidTime 铺满前摇
  * 呼吸类统一 _Interval >= 0.35（0.10~0.18 是频闪，刺眼）
  * 贴地大尺寸（>= 3 格）改走 LowPlant 图层
  * 晶片 / 镜片这类「有形状的东西」用静态 MoteGlow，不带脉冲

这 6 个 def 已确认只被各自技能引用，无跨技能依赖。
"""
import io
import sys

FL = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"


def read(p):
    with io.open(p, "r", encoding="utf-8", newline="") as f:
        return f.read()


def write(p, s):
    with io.open(p, "w", encoding="utf-8", newline="") as f:
        f.write(s)


def span(text, def_name):
    """定位一个 FleckDef 的完整块：[<FleckDef ...> ... </FleckDef>]"""
    i = text.index("<defName>%s</defName>" % def_name)
    start = text.rindex("<FleckDef", 0, i)
    end = text.index("</FleckDef>", i) + len("</FleckDef>")
    return start, end


# ---------------------------------------------------------------- 新块定义
BLOCKS = {
    # 加速：贴地加速场。呼吸 0.55 秒一拍，2.8 秒铺满 3 秒前摇，不扩散
    "QING_Fleck_SpeedRing": """<FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_SpeedRing</defName>
    <graphicData>
      <texPath>QingEffects/QING_SpeedRing</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteGlowPulseLow</shaderType>
      <shaderParameters>
        <_Color>(0.62, 0.92, 1.0, 1)</_Color>
        <_Interval>0.55</_Interval>
      </shaderParameters>
      <drawSize>3.2,3.2</drawSize>
    </graphicData>
    <!-- 贴地大尺寸场走 LowPlant，不用 MoteOverhead -->
    <altitudeLayer>LowPlant</altitudeLayer>
    <fadeInTime>0.30</fadeInTime>
    <solidTime>2.80</solidTime>
    <fadeOutTime>0.80</fadeOutTime>
    <!-- 持续呼吸的地面场不扩散，growthRate 为 0 -->
  </FleckDef>""",
    # 加速：竖直速度残影。朝向由 Effecter 的 absoluteAngle + rotation 钉死
    "QING_Fleck_SpeedLine": """<FleckDef ParentName="FleckBase_Thrown">
    <defName>QING_Fleck_SpeedLine</defName>
    <graphicData>
      <texPath>QingEffects/QING_SpeedLine</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteCircularSparks</shaderType>
      <shaderParameters>
        <_ExtraTex>/QingEffects/QING_SpeedLine</_ExtraTex>
        <_texScale>0.20</_texScale>
        <_texAScrollSpeed>-0.75</_texAScrollSpeed>
        <_texBScrollSpeed>1.25</_texBScrollSpeed>
        <_Intensity>1</_Intensity>
      </shaderParameters>
      <drawSize>0.85,0.85</drawSize>
    </graphicData>
    <altitudeLayer>MoteOverhead</altitudeLayer>
    <fadeInTime>0.05</fadeInTime>
    <solidTime>0.35</solidTime>
    <fadeOutTime>0.50</fadeOutTime>
    <!-- 残影长度固定，不能带 growthRate -->
  </FleckDef>""",
    # 晶化护盾：贴地呼吸环，铺满 2 秒前摇
    "QING_Fleck_ShieldRing": """<FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_ShieldRing</defName>
    <graphicData>
      <texPath>QingEffects/QING_ShieldRing</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteGlowPulseLow</shaderType>
      <shaderParameters>
        <_Color>(0.72, 0.85, 1.0, 1)</_Color>
        <_Interval>0.55</_Interval>
      </shaderParameters>
      <drawSize>3.4,3.4</drawSize>
    </graphicData>
    <altitudeLayer>LowPlant</altitudeLayer>
    <fadeInTime>0.20</fadeInTime>
    <solidTime>1.90</solidTime>
    <fadeOutTime>0.80</fadeOutTime>
  </FleckDef>""",
    # 晶化护盾：六边形晶片。静态发光，不带脉冲，否则整片频闪
    "QING_Fleck_ShieldShard": """<FleckDef ParentName="FleckBase_Thrown">
    <defName>QING_Fleck_ShieldShard</defName>
    <graphicData>
      <texPath>QingEffects/QING_ShieldShard</texPath>
      <graphicClass>Graphic_Fleck</graphicClass>
      <shaderType>MoteGlow</shaderType>
      <drawSize>0.55,0.55</drawSize>
    </graphicData>
    <altitudeLayer>MoteOverhead</altitudeLayer>
    <fadeInTime>0.10</fadeInTime>
    <solidTime>0.90</solidTime>
    <fadeOutTime>0.60</fadeOutTime>
  </FleckDef>""",
    # 镜影：贴地镜面法阵
    "QING_Fleck_MirrorRing": """<FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_MirrorRing</defName>
    <graphicData>
      <texPath>QingEffects/QING_MirrorRing</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteGlowPulseLow</shaderType>
      <shaderParameters>
        <_Color>(0.80, 0.78, 1.0, 1)</_Color>
        <_Interval>0.55</_Interval>
      </shaderParameters>
      <drawSize>3.0,3.0</drawSize>
    </graphicData>
    <altitudeLayer>LowPlant</altitudeLayer>
    <fadeInTime>0.20</fadeInTime>
    <solidTime>1.90</solidTime>
    <fadeOutTime>0.80</fadeOutTime>
  </FleckDef>""",
    # 镜影：菱形镜片。静态发光，保持玻璃片的硬边
    "QING_Fleck_MirrorShard": """<FleckDef ParentName="FleckBase_Thrown">
    <defName>QING_Fleck_MirrorShard</defName>
    <graphicData>
      <texPath>QingEffects/QING_MirrorShard</texPath>
      <graphicClass>Graphic_Fleck</graphicClass>
      <shaderType>MoteGlow</shaderType>
      <drawSize>0.50,0.50</drawSize>
    </graphicData>
    <altitudeLayer>MoteOverhead</altitudeLayer>
    <fadeInTime>0.08</fadeInTime>
    <solidTime>0.80</solidTime>
    <fadeOutTime>0.50</fadeOutTime>
  </FleckDef>""",
}


def main():
    text = read(FL)
    for name, block in BLOCKS.items():
        s, e = span(text, name)
        if text[s:e] == block:
            print("SKIP: %s 已是目标内容" % name)
            continue
        text = text[:s] + block + text[e:]
        print("OK  : %s" % name)
    write(FL, text)
    print("OK: 6 个 FleckDef 改造完成")


if __name__ == "__main__":
    main()
