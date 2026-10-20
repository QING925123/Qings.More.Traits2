# -*- coding: utf-8 -*-
"""
青的更多特性2 · 特效第一档升级脚本（纯 XML 层）
=================================================
把 MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml 里的 60 个 FleckDef
按「角色」重新分配 1.7 原版专用特效 shader。

只做文本级结构化改编，**保留全部原有注释与时间参数**，不新增/删除 def。

依据（全部来自 1.7 实测反编译与原版配方，见 1.7特效华丽化指南.md §3.5）：
  · Verse.ShaderParameter.LoadDataFromXmlCustom → <shaderParameters> 是纯 XML 的 uniform 注入口
  · Verse.Graphic_FleckPulse.DrawFleck → 往 propertyBlock 塞 _AgeSecs / _RandomPerObject，
    是脉冲、色相漂移、序列帧的时间驱动源（所以这些 shader 必须配 Graphic_FleckPulse）
  · 原版 FleckBase / FleckBase_Thrown 抽象模板（Data/Core/Defs/Effects/Fleck_Visual.xml:4-35）
    只定义了 fleckSystemClass + graphicData(graphicClass/shaderType) + altitudeLayer，
    子 def 覆盖即可，因此用 ParentName 省掉重复的 fleckSystemClass / graphicClass 声明

shader 分配：
  pulse      → MoteGlowPulse        （节奏鲜明的高频脉冲，环/爆发类）
  pulse_low  → MoteGlowPulseLow     （柔和呼吸，安抚/自然/腐朽类）
  flow       → MoteGlowCircularScrolling（UV 流动，空间/时间/数据/机械类）
  hue        → AdditiveChangeHue    （色相漂移，心理干预）
  spark      → MoteCircularSparks   （径向游走火花，抛射类小粒子）

未执行（原因见汇报）：
  · 序列帧 GlowAnimated —— 需要横向图集贴图，现有 60 张都是单帧
  · graphicData.color 染色 —— 现有贴图颜色已烘死在 PNG 里，再乘会偏色/发黑
  · randomGraphics —— 需要同主题多张贴图才有意义，留待下一批美术
"""
import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TARGET = os.path.join(ROOT, "MoreTraits", "1.7", "Defs", "QingEffects", "QING_FleckDefs.xml")

PULSE_HARD = {
    "QING_Fleck_ShieldRing": 0.05, "QING_Fleck_EMPArc": 0.04,
    "QING_Fleck_OverheatRing": 0.05, "QING_Fleck_SightRing": 0.06,
    "QING_Fleck_PainRing": 0.04, "QING_Fleck_WarRing": 0.05,
    "QING_Fleck_BloodRing": 0.06, "QING_Fleck_SacrificeRing": 0.08,
    "QING_Fleck_ChewRing": 0.10, "QING_Fleck_PawRing": 0.09,
    "QING_Fleck_ScourgeRing": 0.10, "QING_Fleck_TargetRing": 0.08,
    "QING_Fleck_HeartPulse": 0.42,
}
PULSE_SOFT = {
    "QING_Fleck_HolyRing": 0.16, "QING_Fleck_NatureRing": 0.18,
    "QING_Fleck_SpiritWoodRing": 0.20, "QING_Fleck_CalmRing": 0.20,
    "QING_Fleck_WildRing": 0.18, "QING_Fleck_DecayRing": 0.18,
}
FLOW = {
    "QING_Fleck_EMPWave": 0.50, "QING_Fleck_CraftRing": -0.40,
    "QING_Fleck_GeneRing": 0.35, "QING_Fleck_SpeedRing": -0.70,
    "QING_Fleck_MirrorRing": 0.45, "QING_Fleck_DiveRipple": 0.30,
    "QING_Fleck_PortalRing": 0.55, "QING_Fleck_PortalSwirl": 0.90,
    "QING_Fleck_ClockRing": -0.35, "QING_Fleck_DataGrid": 0.60,
    "QING_Fleck_CaravanRing": 0.45,
}
HUE = {"QING_Fleck_MindRing": 0.35}
# 抛射类但形状不是粒子的（碎片/裂纹），用脉冲保留自旋
PULSE_THROWN = {
    "QING_Fleck_ShieldShard": 0.08, "QING_Fleck_MirrorShard": 0.07,
    "QING_Fleck_PainCrack": 0.06,
}
SPARK = [
    "QING_Fleck_ShieldSpark", "QING_Fleck_HolySpark", "QING_Fleck_EMPSpark",
    "QING_Fleck_CraftSpark", "QING_Fleck_SpeedLine", "QING_Fleck_GreenMote",
    "QING_Fleck_StarDust", "QING_Fleck_CalmBead", "QING_Fleck_TimeShard",
    "QING_Fleck_DataBit", "QING_Fleck_MindCalm", "QING_Fleck_BloodSpark",
]

BLOCK_RE = re.compile(r"(?P<lead>[ \t]*)<FleckDef(?P<attrs>[^>]*)>(?P<body>.*?)</FleckDef>", re.S)
DEFNAME_RE = re.compile(r"<defName>([^<]+)</defName>")
SYSCLASS_RE = re.compile(r"\n[ \t]*<fleckSystemClass>[^<]*</fleckSystemClass>")
GC_RE = re.compile(r"<graphicClass>[^<]*</graphicClass>")
ST_RE = re.compile(r"<shaderType>[^<]*</shaderType>")
TEXPATH_RE = re.compile(r"<texPath>([^<]+)</texPath>")


def params_block(kind, value, texpath):
    """生成 <shaderParameters> 片段（缩进与 graphicData 内字段一致：6 空格）"""
    indent = "      "
    if kind in ("pulse", "pulse_low"):
        return (f"{indent}<shaderParameters>\n"
                f"{indent}  <_Color>(1, 1, 1, 1)</_Color>\n"
                f"{indent}  <_Interval>{value:.2f}</_Interval>\n"
                f"{indent}</shaderParameters>")
    if kind == "flow":
        return (f"{indent}<shaderParameters>\n"
                f"{indent}  <_ScrollSpeed>{value:.2f}</_ScrollSpeed>\n"
                f"{indent}  <_ScrollScale>0.18</_ScrollScale>\n"
                f"{indent}</shaderParameters>")
    if kind == "hue":
        return (f"{indent}<shaderParameters>\n"
                f"{indent}  <_ChangeSpeed>{value:.2f}</_ChangeSpeed>\n"
                f"{indent}</shaderParameters>")
    if kind == "spark":
        return (f"{indent}<shaderParameters>\n"
                f"{indent}  <_ExtraTex>/{texpath}</_ExtraTex>\n"
                f"{indent}  <_texScale>0.20</_texScale>\n"
                f"{indent}  <_texAScrollSpeed>-0.75</_texAScrollSpeed>\n"
                f"{indent}  <_texBScrollSpeed>1.25</_texBScrollSpeed>\n"
                f"{indent}  <_Intensity>1</_Intensity>\n"
                f"{indent}</shaderParameters>")
    return ""


def resolve(defname, sysclass):
    """返回 (kind, graphicClass, shaderType, param_value) 或 None 表示不改"""
    if defname in PULSE_HARD:
        return ("pulse", "Graphic_FleckPulse", "MoteGlowPulse", PULSE_HARD[defname])
    if defname in PULSE_SOFT:
        return ("pulse_low", "Graphic_FleckPulse", "MoteGlowPulseLow", PULSE_SOFT[defname])
    if defname in FLOW:
        return ("flow", "Graphic_Fleck", "MoteGlowCircularScrolling", FLOW[defname])
    if defname in HUE:
        return ("hue", "Graphic_FleckPulse", "AdditiveChangeHue", HUE[defname])
    if defname in PULSE_THROWN:
        return ("pulse", "Graphic_FleckPulse", "MoteGlowPulse", PULSE_THROWN[defname])
    if defname in SPARK:
        return ("spark", "Graphic_FleckPulse", "MoteCircularSparks", 0.0)
    return None


def main():
    src = io.open(TARGET, encoding="utf-8").read()
    stats = {"pulse": 0, "pulse_low": 0, "flow": 0, "hue": 0, "spark": 0, "kept": 0}
    unknown = []

    def transform(m):
        lead, attrs, body = m.group("lead"), m.group("attrs"), m.group("body")
        dm = DEFNAME_RE.search(body)
        if not dm:
            return m.group(0)
        defname = dm.group(1)
        sysclass = "FleckSystemStatic"
        sm = re.search(r"<fleckSystemClass>([^<]*)</fleckSystemClass>", body)
        if sm:
            sysclass = sm.group(1)
        tm = TEXPATH_RE.search(body)
        texpath = tm.group(1) if tm else ""

        plan = resolve(defname, sysclass)
        if plan is None:
            stats["kept"] += 1
            unknown.append(defname)
            return m.group(0)

        kind, gclass, stype, value = plan
        stats[kind] += 1

        # 1) 起始标签挂 ParentName（按原 fleckSystemClass 选模板）
        parent = "FleckBase_Thrown" if sysclass == "FleckSystemThrown" else "FleckBase"
        new_attrs = f' ParentName="{parent}"'

        # 2) 删掉 fleckSystemClass（由父模板提供）
        body = SYSCLASS_RE.sub("", body, count=1)
        # 3) 替换 graphicClass
        body = GC_RE.sub(f"<graphicClass>{gclass}</graphicClass>", body, count=1)
        # 4) 替换 shaderType 并在其后插入 shaderParameters
        body = ST_RE.sub(
            f"<shaderType>{stype}</shaderType>\n" + params_block(kind, value, texpath),
            body, count=1)

        return f"{lead}<FleckDef{new_attrs}>{body}</FleckDef>"

    out = BLOCK_RE.sub(transform, src)

    # 更新文件头说明（只替换说明段，不动开头版权注释结构）
    io.open(TARGET, "w", encoding="utf-8", newline="\n").write(out)

    print("=== 改造统计 ===")
    for k, v in stats.items():
        print(f"  {k:10s} {v}")
    print(f"\n  未改动（meta 图标，保持 Mote 通道）: {len(unknown)}")
    print("  明细: " + ", ".join(unknown))
    print(f"\n  输出: {TARGET}")


if __name__ == "__main__":
    main()
