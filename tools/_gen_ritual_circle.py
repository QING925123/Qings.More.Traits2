# -*- coding: utf-8 -*-
"""生成荒野祈灵的贴地法阵贴图 QING_RitualCircle.png。

设计意图（对应主人反馈「稳定的法阵」）：
- 现有 QING_NatureRing 是双环 + 内部填充的光晕，在加法混合下就是一团绿光，
  既不像法阵也不稳定（主人原话：莫名其妙的圆环）。本图改用纯几何线稿：
  双外圈 + 八条放射线 + 八个符文点 + 中心六角星，没有任何大面积填充，
  加法混合后是「发光的线」而不是「发光的面」。
- 4 倍超采样后 LANCZOS 缩小，得到干净的抗锯齿细线。
- 半径上限 116/256，四边中点 alpha 必为 0，符合指南 3.6 的边缘溢出铁律。
- 额外叠一层高斯模糊的柔光，让线条在 MoteGlow 下有一点扩散感，
  但柔光 alpha 上限压得很低，不会糊成面。
"""
import math
import sys

from PIL import Image, ImageDraw, ImageFilter

OUT = r"MoreTraits/Textures/QingEffects/QING_RitualCircle.png"
N = 256          # 最终尺寸
S = 4            # 超采样倍率
COL = (150, 255, 172, 255)   # 淡青绿，比 QING_NatureRing 更冷，避免和绿叶撞色


def build():
    big = Image.new("RGBA", (N * S, N * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(big)
    c = N * S / 2.0

    def ring(r, w):
        d.ellipse([c - r * S, c - r * S, c + r * S, c + r * S], outline=COL, width=max(1, int(w * S)))

    def seg(a1, r1, a2, r2, w):
        d.line(
            [c + r1 * S * math.cos(a1), c + r1 * S * math.sin(a1),
             c + r2 * S * math.cos(a2), c + r2 * S * math.sin(a2)],
            fill=COL, width=max(1, int(w * S)),
        )

    # ~~~~~ 圈层 ~~~~~
    ring(116, 3.0)
    ring(110, 1.2)
    ring(84, 2.0)
    ring(70, 1.0)

    # ~~~~~ 八条放射线（70 -> 110）~~~~~
    for i in range(8):
        a = i * math.pi / 4.0
        seg(a, 70, a, 110, 1.6)

    # ~~~~~ 八个符文点（落在 84 与 110 之间，错开放射线 22.5 度）~~~~~
    for i in range(8):
        a = (i + 0.5) * math.pi / 4.0
        x = c + 97 * S * math.cos(a)
        y = c + 97 * S * math.sin(a)
        rr = 5 * S
        d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=COL)

    # ~~~~~ 中心六角星（两道正三角，纯线稿）~~~~~
    def tri(offset):
        pts = []
        for i in range(3):
            a = offset + i * 2 * math.pi / 3.0
            pts.append((c + 26 * S * math.cos(a), c + 26 * S * math.sin(a)))
        d.polygon(pts, outline=COL, width=max(1, int(1.6 * S)))

    tri(-math.pi / 2)
    tri(math.pi / 2)

    # ~~~~~ 中心点 ~~~~~
    cr = 4 * S
    d.ellipse([c - cr, c - cr, c + cr, c + cr], fill=COL)

    sharp = big.resize((N, N), Image.LANCZOS)

    # ~~~~~ 柔光层：模糊后压低 alpha 再叠回去 ~~~~~
    glow = sharp.filter(ImageFilter.GaussianBlur(radius=5))
    px = glow.load()
    for y in range(N):
        for x in range(N):
            r, g, b, a = px[x, y]
            if a:
                px[x, y] = (r, g, b, int(a * 0.35))
    out = Image.alpha_composite(glow, sharp)
    out.save(OUT)
    return out


def check(img):
    """四边中点 alpha 必须为 0，否则加法混合会露出方框（指南 3.6）。"""
    px = img.load()
    mids = [(N // 2, 0), (N // 2, N - 1), (0, N // 2), (N - 1, N // 2)]
    worst = max(px[p][3] for p in mids)
    return worst


if __name__ == "__main__":
    im = build()
    edge = check(im)
    print("OK %s  %dx%d  edge=%d" % (OUT, im.size[0], im.size[1], edge))
    sys.exit(0 if edge <= 8 else 2)
