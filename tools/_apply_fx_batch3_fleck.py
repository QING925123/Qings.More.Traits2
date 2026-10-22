# -*- coding: utf-8 -*-
"""第三批次 ①：改造三个地面环 + 新增眼芒 + 缩小食物粒。

设计依据（按重量分级）：
  S 灵潜   60 秒 → DiveRipple  改成呼吸 58 秒的紫色涟漪法阵（drawSize 6.0 = 半径 3 格）
  A 灵木之息 5 秒 → SpiritWoodRing 改成呼吸 4.6 秒的绿色年轮（drawSize 6.0）
  B 灵视   10 秒 → SightRing   改成呼吸 9 秒的青色扫描盘（drawSize 4.4）
  C 狼吞虎咽      → 没有地面锚，只把 FoodBit 从 0.50 缩到 0.40

三条铁律（前两批次验证过）：
  1. 持续存在的场一律 growthRate 删掉（不扩散），solidTime 铺满前摇
  2. 呼吸节拍 _Interval >= 0.35，0.10~0.20 是频闪
  3. 贴地大尺寸走 LowPlant 层，不用 MoteOverhead（指南 §9 第 11 条）
  4. 三通道都压在 1.0 以下，加法混合才不发白
"""
import io

FL = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"


def read(p):
    with io.open(p, "r", encoding="utf-8", newline="") as f:
        return f.read()


def write(p, s):
    with io.open(p, "w", encoding="utf-8", newline="") as f:
        f.write(s)


def span(text, def_name):
    i = text.index("<defName>%s</defName>" % def_name)
    start = text.rindex("<FleckDef", 0, i)
    end = text.index("</FleckDef>", i) + len("</FleckDef>")
    return start, end


BLOCKS = {
    # 灵木之息：年轮当主菜，呼吸铺满 5 秒前摇
    "QING_Fleck_SpiritWoodRing": """<FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_SpiritWoodRing</defName>
    <graphicData>
      <texPath>QingEffects/QING_SpiritWoodRing</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteGlowPulseLow</shaderType>
      <shaderParameters>
        <!-- 年轮压成墨绿：三通道都不到 1.0，加法混合叠几层也不发白 -->
        <_Color>(0.42, 0.80, 0.48, 1)</_Color>
        <_Interval>0.60</_Interval>
      </shaderParameters>
      <drawSize>6.0,6.0</drawSize>
    </graphicData>
    <!-- 贴地 6 格大图案走 LowPlant，不用 MoteOverhead -->
    <altitudeLayer>LowPlant</altitudeLayer>
    <fadeInTime>0.30</fadeInTime>
    <solidTime>4.60</solidTime>
    <fadeOutTime>0.80</fadeOutTime>
    <!-- 持续呼吸的地面年轮不扩散，growthRate 为 0 -->
  </FleckDef>""",
    # 灵潜：60 秒的地面锚，呼吸一拍 0.7 秒
    "QING_Fleck_DiveRipple": """<FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_DiveRipple</defName>
    <graphicData>
      <texPath>QingEffects/QING_DiveRipple</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteGlowPulseLow</shaderType>
      <shaderParameters>
        <!-- 紫色涟漪当 60 秒地面锚：呼吸一拍 0.7 秒，solidTime 铺满整段前摇 -->
        <_Color>(0.52, 0.42, 0.86, 1)</_Color>
        <_Interval>0.70</_Interval>
      </shaderParameters>
      <drawSize>6.0,6.0</drawSize>
    </graphicData>
    <altitudeLayer>LowPlant</altitudeLayer>
    <fadeInTime>0.60</fadeInTime>
    <solidTime>58.00</solidTime>
    <fadeOutTime>1.20</fadeOutTime>
    <!-- 不扩散：涟漪要一直待在原地，扩散就变成「不断长大的廉价圆环」 -->
  </FleckDef>""",
    # 灵视：扫描盘，呼吸铺满 10 秒
    "QING_Fleck_SightRing": """<FleckDef ParentName="FleckBase">
    <defName>QING_Fleck_SightRing</defName>
    <graphicData>
      <texPath>QingEffects/QING_SightRing</texPath>
      <graphicClass>Graphic_FleckPulse</graphicClass>
      <shaderType>MoteGlowPulseLow</shaderType>
      <shaderParameters>
        <!-- 扫描盘压成冷青：蓝通道 0.86，叠不出纯白 -->
        <_Color>(0.40, 0.74, 0.86, 1)</_Color>
        <_Interval>0.55</_Interval>
      </shaderParameters>
      <drawSize>4.4,4.4</drawSize>
    </graphicData>
    <altitudeLayer>LowPlant</altitudeLayer>
    <fadeInTime>0.30</fadeInTime>
    <solidTime>9.00</solidTime>
    <fadeOutTime>0.90</fadeOutTime>
    <!-- 扫描盘不自己外扩，扩张交给星尘波次来做 -->
  </FleckDef>""",
}

# 新 def：复用 EyeSigil 贴图做一颗小的「眼芒」，跟着目标向上浮
EYE_GLOW = """<FleckDef ParentName="FleckBase_Thrown">
    <defName>QING_Fleck_EyeGlow</defName>
    <graphicData>
      <texPath>QingEffects/QING_EyeSigil</texPath>
      <graphicClass>Graphic_Fleck</graphicClass>
      <shaderType>MoteGlow</shaderType>
      <drawSize>0.75,0.75</drawSize>
    </graphicData>
    <altitudeLayer>MoteOverhead</altitudeLayer>
    <fadeInTime>0.20</fadeInTime>
    <solidTime>1.20</solidTime>
    <fadeOutTime>1.00</fadeOutTime>
  </FleckDef>"""


def main():
    text = read(FL)
    sep = "\r\n" if "\r\n" in text else "\n"
    for name, block in BLOCKS.items():
        if sep == "\r\n":
            block = block.replace("\n", "\r\n")
        s, e = span(text, name)
        if text[s:e] == block:
            print("SKIP: %s" % name)
            continue
        text = text[:s] + block + text[e:]
        print("OK  : %s" % name)

    # 新增眼芒：插在 EyeSigil 之后
    if "<defName>QING_Fleck_EyeGlow</defName>" in text:
        print("SKIP: QING_Fleck_EyeGlow 已存在")
    else:
        s, e = span(text, "QING_Fleck_EyeSigil")
        ins = sep + "  " + EYE_GLOW.replace("\n", sep)
        text = text[:e] + ins + text[e:]
        print("OK  : 新增 QING_Fleck_EyeGlow")

    # 食物粒缩小
    if "<drawSize>0.50,0.50</drawSize>" in text:
        i = text.index("<defName>QING_Fleck_FoodBit</defName>")
        s = text.rindex("<FleckDef", 0, i)
        e = text.index("</FleckDef>", i)
        blk = text[s:e]
        if "<drawSize>0.40,0.40</drawSize>" not in blk:
            blk = blk.replace("<drawSize>0.50,0.50</drawSize>", "<drawSize>0.40,0.40</drawSize>")
            text = text[:s] + blk + text[e:]
            print("OK  : FoodBit drawSize 0.50 -> 0.40")
        else:
            print("SKIP: FoodBit 已是 0.40")

    write(FL, text)
    print("OK: FleckDef 改造完成")


if __name__ == "__main__":
    main()
