# -*- coding: utf-8 -*-
"""修复「加法混合类 shader 出现方块」的贴图。

根因诊断（不是 edge 判据能抓到的）：
  `MoteGlow` / `AdditiveChangeHue` / `MoteCircularSparks` 都是**加法**混合，
  屏幕颜色 = 贴图 RGB * alpha 直接累加上去。这类贴图只要**整张画布**有一层极淡的
  非零 alpha（本项目这批图在绘制时铺了满画布的柔光层），加法累加后就是一个可见的
  方块；边缘因为 alpha 从 1 渐变到 0，看起来还是"锯齿/波浪"边。

  指南 §3.6 的 `edge > 8` 判据只测了最外一行像素（这些图 edge 只有 5~7，看起来"合格"），
  但真正的问题在**非透明像素占比**：正常的光斑图应该在 30%~80%，这批图高达 95%~100%。

修法（两步，都不动 RGB）：
  1. alpha < CUT 的极淡像素直接归零 —— 清掉铺满画布的柔光底
  2. 径向遮罩：d > HOLD 的部分线性收束到 0 —— 保险，防止柔光顶到画布边
  RGB 完全不动，所以环的颜色、形状、柔光质感都不变，只是背景真的变透明。

只处理**被加法 shader 引用**的贴图。走 `Mote`（普通 alpha 混合）的图不动 ——
普通混合下 alpha 很低的像素本来就几乎看不见，不会有方块。
"""
import io
import os
import shutil
from PIL import Image

CUT = 20      # alpha 低于这个值直接归零
HOLD = 0.90   # 半径比超过这个值开始收束
BACKUP = "tools/_backup/textures-before-alpha-cut"

TARGETS = [
    # 贴图名, 被哪个 shader 用, 保护半径（最外圈柔光的外缘 / R）
    ("QING_MindRing",   "AdditiveChangeHue", 0.90),
    ("QING_MindCalm",   "MoteCircularSparks", 0.90),
    ("QING_CalmRing",   "MoteGlow", 0.90),
    ("QING_DataGrid",   "MoteGlow", 0.90),
    ("QING_EyeSigil",   "MoteGlow", 0.92),
    ("QING_HolySpark",  "MoteGlow", 0.90),
]


def fix(path, hold):
    im = Image.open(path).convert("RGBA")
    w, h = im.size
    px = im.load()
    cx, cy = (w - 1) / 2.0, (h - 1) / 2.0
    r = min(cx, cy)
    before = sum(1 for y in range(h) for x in range(w) if px[x, y][3] > 0)

    for y in range(h):
        for x in range(w):
            rr, gg, bb, aa = px[x, y]
            if aa == 0:
                continue
            d = ((x - cx) ** 2 + (y - cy) ** 2) ** 0.5 / r
            na = aa
            if na < CUT:
                na = 0
            elif d > hold:
                # 从该图自己的保护半径开始线性收束到画布边缘
                over = (d - hold) / max(1e-6, (1.0 - hold))
                na = int(na * max(0.0, 1.0 - over))
            px[x, y] = (rr, gg, bb, na)

    after = sum(1 for y in range(h) for x in range(w) if px[x, y][3] > 0)
    return im, before * 100.0 / (w * h), after * 100.0 / (w * h)


def main():
    os.makedirs(BACKUP, exist_ok=True)
    print("%-18s %-20s %8s %8s" % ("贴图", "shader", "改前", "改后"))
    for name, shader, hold in TARGETS:
        p = "MoreTraits/Textures/QingEffects/%s.png" % name
        if not os.path.isfile(p):
            print("  跳过 %s（不存在）" % name)
            continue
        bp = os.path.join(BACKUP, os.path.basename(p))
        if not os.path.isfile(bp):
            shutil.copy2(p, bp)
        im, b, a = fix(p, hold)
        im.save(p)
        print("%-18s %-20s %7.1f%% %7.1f%%" % (name, shader, b, a))
    print("\n原图已备份到 %s" % BACKUP)


if __name__ == "__main__":
    main()
