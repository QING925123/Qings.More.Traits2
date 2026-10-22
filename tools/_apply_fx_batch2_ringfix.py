# -*- coding: utf-8 -*-
"""第二批次修正：消灭「白亮圆环屏闪叠加」。

问题定位（ContinuousFx 源码）：
    FleckDef burst = finishFleckDef != null ? finishFleckDef : endFleckDef;
    int count = finishCount > 0 ? finishCount : 24;
`finishFleckDef` 为空时会回退到 `endFleckDef`，而 endFleckDef 填的是圆环，
于是落定那一帧沿圆周抛出 finishCount 个「环」。加上 endTicks 那帧的 endCount 个，
单个技能最多能叠出 1 + 1 + 9 + 12 = 23 个环。

本脚本做四件事：
  1. 三个环换贴图 + 压色：加速换径向射线场、晶化护盾换六边形晶格、镜影保留紫八边形
  2. 删掉护盾与镜影 Effecter 收尾处的圆环 li（加速上一轮已无收尾环）
  3. CFx：删 endFleckDef / endCount，显式指定 finishFleckDef 为碎片，压低 finishCount
  4. CFx：补 <finishCameraShake>0</finishCameraShake>（类里默认 0.45，增益技能不该震屏）
"""
import io

FL = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"
EF = "MoreTraits/1.7/Defs/QingEffects/QING_EffecterDefs.xml"
AB = "MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml"


def read(p):
    with io.open(p, "r", encoding="utf-8", newline="") as f:
        return f.read()


def write(p, s):
    with io.open(p, "w", encoding="utf-8", newline="") as f:
        f.write(s)


def nl(text):
    return "\r\n" if "\r\n" in text else "\n"


# ============================================================ 1. FleckDefs
# (defName, 旧 texPath, 新 texPath, 旧 _Color, 新 _Color, 注释行)
RING_PATCHES = [
    (
        "QING_Fleck_SpeedRing",
        "QingEffects/QING_SpeedRing",
        "QingEffects/QING_SpeedField",
        "(0.62, 0.92, 1.0, 1)",
        "(0.48, 0.72, 0.88, 1)",
        "贴图为径向射线场；_Color 三通道均压到 1.0 以下，加法混合下不再发白",
    ),
    (
        "QING_Fleck_ShieldRing",
        "QingEffects/QING_ShieldRing",
        "QingEffects/QING_CrystalLattice",
        "(0.72, 0.85, 1.0, 1)",
        "(0.45, 0.65, 0.88, 1)",
        "贴图为六边形晶格；_Color 蓝通道压到 0.88，叠不出纯白",
    ),
    (
        "QING_Fleck_MirrorRing",
        None,   # 贴图不动
        None,
        "(0.80, 0.78, 1.0, 1)",
        "(0.58, 0.50, 0.88, 1)",
        "保留紫八边形贴图；_Color 压暗，避免落定时叠成白圈",
    ),
]

# ============================================================ 2. Effecter 收尾环
RING_LI = [
    """      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_ShieldRing</fleckDef>
        <initialDelayTicks>102</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.15~1.15</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
""",
    """      <li>
        <subEffecterClass>SubEffecter_SprayerTriggeredDelayed</subEffecterClass>
        <fleckDef>QING_Fleck_MirrorRing</fleckDef>
        <initialDelayTicks>102</initialDelayTicks>
        <burstCount>1</burstCount>
        <scale>1.10~1.35</scale>
        <positionOffset>(0, 0, 0.02)</positionOffset>
      </li>
""",
]

# ============================================================ 3. CFx 新块
CFX = {
    "QING_Fleck_SpeedLine": ("QING_Fleck_SpeedLine", 8, "QING_Accelerate_Impact"),
    "QING_Fleck_ShieldSpark": ("QING_Fleck_ShieldShard", 10, "QING_CrystalShield_Form"),
    "QING_Fleck_MirrorShard": ("QING_Fleck_MirrorShard", 10, "QING_SelfClone_Impact"),
}

CFX_TEMPLATE = """<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">
        <fleckDef>{fleck}</fleckDef>
        <fleckDef2>{fleck2}</fleckDef2>
        <intervalTicks>14</intervalTicks>
        <countPerBurst>1</countPerBurst>
        <radius>1.00</radius>
        <scaleRange>0.35~0.70</scaleRange>
        <speedRange>0.15~0.45</speedRange>
        <rotationRateRange>-90~90</rotationRateRange>
        <altitudeOffset>0.10</altitudeOffset>
        <finishFleckDef>{finish}</finishFleckDef>
        <finishCount>{count}</finishCount>
        <finishSpread>0.80</finishSpread>
        <endSoundDef>{sound}</endSoundDef>
        <endTicks>18</endTicks>
        <finishCameraShake>0</finishCameraShake>
      </li>"""

FLECK2 = {
    "QING_Fleck_SpeedLine": "QING_Fleck_StarDust",
    "QING_Fleck_ShieldSpark": "QING_Fleck_ShieldShard",
    "QING_Fleck_MirrorShard": "QING_Fleck_StarDust",
}


def patch_flecks():
    text = read(FL)
    sep = nl(text)
    for def_name, old_tex, new_tex, old_col, new_col, note in RING_PATCHES:
        i = text.index("<defName>%s</defName>" % def_name)
        s = text.rindex("<FleckDef", 0, i)
        e = text.index("</FleckDef>", i)
        blk = text[s:e]
        orig = blk
        if note in blk:
            print("SKIP: %s" % def_name)
            continue
        if old_tex:
            if blk.count(old_tex) != 1:
                raise SystemExit("ABORT: %s texPath 找不到或不唯一" % def_name)
            blk = blk.replace(old_tex, new_tex)
        if blk.count(old_col) != 1:
            raise SystemExit("ABORT: %s _Color 找不到或不唯一" % def_name)
        blk = blk.replace(old_col, new_col)
        # 在 _Color 那一行前面插一条压色说明（用文件自身的换行符）
        pos = blk.index(new_col)
        line_start = blk.rindex("\n", 0, pos) + 1
        indent = blk[line_start:pos]
        blk = blk[:line_start] + indent + "<!-- %s -->" % note + sep + blk[line_start:]
        if blk == orig:
            print("SKIP: %s" % def_name)
        else:
            text = text[:s] + blk + text[e:]
            print("OK  : %s" % def_name)
    write(FL, text)


def patch_effecters():
    text = read(EF)
    sep = nl(text)
    for li in RING_LI:
        target = li.replace("\n", sep)
        if target not in text:
            print("SKIP: 收尾环 li 已不存在")
            continue
        if text.count(target) != 1:
            raise SystemExit("ABORT: 收尾环 li 匹配到 %d 处" % text.count(target))
        text = text.replace(target, "", 1)
        print("OK  : 删除一处收尾圆环 li")
    write(EF, text)


def patch_cfx():
    text = read(AB)
    sep = nl(text)
    tag = '<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">'
    for fleck, (finish, count, sound) in CFX.items():
        anchor = "<fleckDef>%s</fleckDef>" % fleck
        i = text.index(anchor)
        s = text.rindex(tag, 0, i)
        e = text.index("</li>", i) + len("</li>")
        block = CFX_TEMPLATE.format(
            fleck=fleck, fleck2=FLECK2[fleck], finish=finish,
            count=count, sound=sound,
        )
        if sep == "\r\n":
            block = block.replace("\n", "\r\n")
        if text[s:e] == block:
            print("SKIP: %s" % fleck)
            continue
        text = text[:s] + block + text[e:]
        print("OK  : %s" % fleck)
    write(AB, text)


def main():
    patch_flecks()
    patch_effecters()
    patch_cfx()
    print("OK: 圆环收敛与压色完成")


if __name__ == "__main__":
    main()
