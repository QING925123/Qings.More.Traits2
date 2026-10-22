# -*- coding: utf-8 -*-
"""第二批次 ③：调三处 ContinuousFx。

ContinuousFx 是「跟身弥漫」的驱动器（无 orbit、无方向控制），
只负责低密度的环境粒子，有方向有节奏的部分交给 Effecter。
所以这里统一降密度、放大半径、删掉中心大环。
"""
import io

AB = "MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml"
TAG = '<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">'

BLOCKS = {
    # 加速
    "QING_Fleck_SpeedLine": """<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">
        <fleckDef>QING_Fleck_SpeedLine</fleckDef>
        <fleckDef2>QING_Fleck_StarDust</fleckDef2>
        <intervalTicks>14</intervalTicks>
        <countPerBurst>1</countPerBurst>
        <radius>1.00</radius>
        <scaleRange>0.35~0.70</scaleRange>
        <speedRange>0.15~0.45</speedRange>
        <rotationRateRange>-90~90</rotationRateRange>
        <altitudeOffset>0.10</altitudeOffset>
        <endFleckDef>QING_Fleck_SpeedRing</endFleckDef>
        <finishCount>12</finishCount>
        <finishSpread>0.80</finishSpread>
        <endSoundDef>QING_Accelerate_Impact</endSoundDef>
        <endTicks>18</endTicks>
        <endCount>9</endCount>
        <endScale>0.90</endScale>
      </li>""",
    # 晶化护盾
    "QING_Fleck_ShieldSpark": """<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">
        <fleckDef>QING_Fleck_ShieldSpark</fleckDef>
        <fleckDef2>QING_Fleck_ShieldShard</fleckDef2>
        <intervalTicks>14</intervalTicks>
        <countPerBurst>1</countPerBurst>
        <radius>1.00</radius>
        <scaleRange>0.35~0.70</scaleRange>
        <speedRange>0.15~0.45</speedRange>
        <rotationRateRange>-90~90</rotationRateRange>
        <altitudeOffset>0.10</altitudeOffset>
        <endFleckDef>QING_Fleck_ShieldRing</endFleckDef>
        <finishCount>12</finishCount>
        <finishSpread>0.80</finishSpread>
        <endSoundDef>QING_CrystalShield_Form</endSoundDef>
        <endTicks>18</endTicks>
        <endCount>9</endCount>
        <endScale>0.90</endScale>
      </li>""",
    # 镜影
    "QING_Fleck_MirrorShard": """<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">
        <fleckDef>QING_Fleck_MirrorShard</fleckDef>
        <fleckDef2>QING_Fleck_StarDust</fleckDef2>
        <intervalTicks>14</intervalTicks>
        <countPerBurst>1</countPerBurst>
        <radius>1.00</radius>
        <scaleRange>0.35~0.70</scaleRange>
        <speedRange>0.15~0.45</speedRange>
        <rotationRateRange>-90~90</rotationRateRange>
        <altitudeOffset>0.10</altitudeOffset>
        <endFleckDef>QING_Fleck_MirrorRing</endFleckDef>
        <finishCount>12</finishCount>
        <finishSpread>0.80</finishSpread>
        <endSoundDef>QING_SelfClone_Impact</endSoundDef>
        <endTicks>18</endTicks>
        <endCount>9</endCount>
        <endScale>0.90</endScale>
      </li>""",
}


def read(p):
    with io.open(p, "r", encoding="utf-8", newline="") as f:
        return f.read()


def write(p, s):
    with io.open(p, "w", encoding="utf-8", newline="") as f:
        f.write(s)


def span(text, fleck):
    """用 CFx 块里的 <fleckDef> 值定位整块 li。"""
    anchor = "<fleckDef>%s</fleckDef>" % fleck
    i = text.index(anchor)
    # 只接受真的在 ContinuousFx 块里的锚点
    start = text.rindex(TAG, 0, i)
    if text[start:i].count("</li>") != 0 or i - start > 400:
        raise SystemExit("ABORT: %s 的锚点不在预期的 CFx 块内" % fleck)
    end = text.index("</li>", i) + len("</li>")
    return start, end


def main():
    text = read(AB)
    crlf = "\r\n" in text
    for fleck, block in BLOCKS.items():
        if crlf:
            block = block.replace("\n", "\r\n")
        s, e = span(text, fleck)
        if text[s:e] == block:
            print("SKIP: %s" % fleck)
            continue
        old = text[s:e]
        # 校验：替换前后都必须含有各自专属的 endSoundDef，防止漏字段
        for key in ("endSoundDef", "endFleckDef"):
            if ("<%s>" % key) in old and ("<%s>" % key) not in block:
                raise SystemExit("ABORT: %s 的 %s 会丢失" % (fleck, key))
        text = text[:s] + block + text[e:]
        print("OK  : %s" % fleck)
    write(AB, text)
    print("OK: 3 处 ContinuousFx 调参完成（CRLF=%s）" % crlf)


if __name__ == "__main__":
    main()
