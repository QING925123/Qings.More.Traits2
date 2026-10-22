# -*- coding: utf-8 -*-
"""把七个持续环的总寿命精确对齐前摇时长。

fleck 的寿命 = fadeInTime + solidTime + fadeOutTime。Effecter 在前摇结束时被
Cleanup，但它吐出去的 fleck 会自己走完寿命 —— 总寿命比前摇长，就会看到
「技能结束了，地上的法阵还亮着」。

各技能前摇（tick / 秒）与目标总寿命：

  荒野祈灵 3000 / 50 秒    RitualRing      fadeIn 1.5 + solid ? + fadeOut 3.0
  灵潜     3600 / 60 秒    DiveRipple      fadeIn 0.6 + solid ? + fadeOut 1.2
  灵视      600 / 10 秒    SightRing       fadeIn 0.3 + solid ? + fadeOut 0.9
  灵木之息  300 /  5 秒    SpiritWoodRing  fadeIn 0.3 + solid ? + fadeOut 0.8
  加速      180 /  3 秒    SpeedRing       fadeIn 0.3 + solid ? + fadeOut 0.8
  晶化护盾  120 /  2 秒    ShieldRing      fadeIn 0.2 + solid ? + fadeOut 0.8
  镜影      120 /  2 秒    MirrorRing      fadeIn 0.2 + solid ? + fadeOut 0.8
"""
import io
import re

FL = "MoreTraits/1.7/Defs/QingEffects/QING_FleckDefs.xml"

# defName -> 目标总寿命（秒）
TARGET = {
    "QING_Fleck_RitualRing": 50.0,     # 荒野祈灵 3000 tick
    "QING_Fleck_DiveRipple": 60.0,     # 灵潜 3600 tick
    "QING_Fleck_SightRing": 10.0,      # 灵视 600 tick
    "QING_Fleck_SpiritWoodRing": 5.0,  # 灵木之息 300 tick
    "QING_Fleck_SpeedRing": 3.0,       # 加速 180 tick
    "QING_Fleck_ShieldRing": 2.0,      # 晶化护盾 120 tick
    "QING_Fleck_MirrorRing": 2.0,      # 镜影 120 tick
}


def fleck_span(t, name):
    i = t.index("<defName>%s</defName>" % name)
    return t.rindex("<FleckDef", 0, i), t.index("</FleckDef>", i)


def main():
    with io.open(FL, "r", encoding="utf-8", newline="") as f:
        t = f.read()

    for name, total in TARGET.items():
        s, e = fleck_span(t, name)
        blk = t[s:e]
        fi = float(re.search(r"<fadeInTime>([^<]+)</fadeInTime>", blk).group(1))
        fo = float(re.search(r"<fadeOutTime>([^<]+)</fadeOutTime>", blk).group(1))
        cur = float(re.search(r"<solidTime>([^<]+)</solidTime>", blk).group(1))
        want = round(total - fi - fo, 2)
        if abs(cur - want) < 0.01:
            print("SKIP: %-30s solid=%.2f 已对齐（总 %.2f 秒）" % (name, cur, total))
            continue
        blk2 = re.sub(r"<solidTime>[^<]+</solidTime>",
                      "<solidTime>%.2f</solidTime>" % want, blk)
        t = t[:s] + blk2 + t[e:]
        print("OK  : %-30s solid %.2f -> %.2f（总寿命 %.2f 秒 = 前摇）"
              % (name, cur, want, total))

    with io.open(FL, "w", encoding="utf-8", newline="") as f:
        f.write(t)
    print("OK: 七个持续环寿命对齐完成")


if __name__ == "__main__":
    main()
