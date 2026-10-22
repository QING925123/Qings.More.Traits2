# -*- coding: utf-8 -*-
"""补刀：清掉三个环残留的 shaderParameters，并把荒野法阵的绿通道压下来。

上一版 `_apply_fx_batch3_steady.py` 想用 `re.escape(sep)` 匹配换行符，
但 `re.escape("\\n")` 转义出来的是「反斜杠 + 换行」，匹配不到真正的换行，
所以 SpeedRing / ShieldRing / MirrorRing 三块的 `<shaderParameters>` 没删掉。
它们现在挂在 `shaderType MoteGlow` 下面已经不生效（MoteGlow 不读这些 uniform），
但留着会误导后来人以为还在用脉冲，一并清干净。

另外 `QING_Fleck_RitualRing` 的 color 绿通道是满值 1.0，46 秒常亮会偏亮，
压到 0.72。
"""
import io
import re

FL = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"

# 需要清 shaderParameters 的三块
STRIP = ["QING_Fleck_SpeedRing", "QING_Fleck_ShieldRing", "QING_Fleck_MirrorRing"]


def fleck_span(t, name):
    i = t.index("<defName>%s</defName>" % name)
    return t.rindex("<FleckDef", 0, i), t.index("</FleckDef>", i)


def main():
    with io.open(FL, "r", encoding="utf-8", newline="") as f:
        t = f.read()
    sep = "\r\n" if "\r\n" in t else "\n"

    for name in STRIP:
        s, e = fleck_span(t, name)
        blk = t[s:e]
        if "<shaderParameters>" not in blk:
            print("SKIP: %s 已无 shaderParameters" % name)
            continue
        blk2 = re.sub(r"[ \t]*<shaderParameters>.*?</shaderParameters>[ \t]*", "",
                      blk, flags=re.S)
        t = t[:s] + blk2 + t[e:]
        print("OK  : %-30s 清掉 shaderParameters" % name)

    # 荒野法阵压色：绿通道 1.0 -> 0.72，整体再暗一档
    old = "<color>(0.62, 1.0, 0.72, 1)</color>"
    new = "<color>(0.44, 0.72, 0.52, 1)</color>"
    if old in t:
        t = t.replace(old, new)
        print("OK  : RitualRing 压色 -> (0.44, 0.72, 0.52, 1)")

    with io.open(FL, "w", encoding="utf-8", newline="") as f:
        f.write(t)

    # 复查：7 个持续环都应是 Graphic_Fleck + MoteGlow，且无 shaderParameters
    rings = ["QING_Fleck_RitualRing", "QING_Fleck_SpeedRing", "QING_Fleck_ShieldRing",
             "QING_Fleck_MirrorRing", "QING_Fleck_SpiritWoodRing",
             "QING_Fleck_DiveRipple", "QING_Fleck_SightRing"]
    for name in rings:
        s, e = fleck_span(t, name)
        blk = t[s:e]
        ok_gc = "<graphicClass>Graphic_Fleck</graphicClass>" in blk
        ok_sh = "<shaderType>MoteGlow</shaderType>" in blk
        has_sp = "<shaderParameters>" in blk
        col = re.search(r"<color>\(([^)]*)\)</color>", blk)
        print("%-30s class=%s shader=%s 残留sp=%s color=%s"
              % (name, "OK" if ok_gc else "!!", "OK" if ok_sh else "!!",
                 "有" if has_sp else "无", col.group(1) if col else "NONE"))


if __name__ == "__main__":
    main()
