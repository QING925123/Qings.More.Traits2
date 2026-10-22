# -*- coding: utf-8 -*-
"""第二批次追加：重画两张「地面锚」贴图，让三个技能不再都是白圈。

背景：三个技能的地面元素原本都是圆环（SpeedRing / ShieldRing / MirrorRing），
减法之后虽然只留一个，但跨技能看依然同质。这里把加速与晶化护盾的地面图案
换成各自独有的几何线稿，镜影保留现有紫八边形那张。

产出：
  QING_SpeedField.png     —— 加速：中心圆 + 8 条向外渐隐的射线 + 外圈
  QING_CrystalLattice.png —— 晶化护盾：三层六边形 + 6 条辐条 + 顶点节点

两张都是纯线稿（无大面积填充），加法混合下是「发光的线」而不是「发光的面」，
而且半径上限压在 112/256，四边中点 alpha 必为 0，不会露方框。
"""
import math
import os
import sys

from PIL import Image, ImageDraw, ImageFilter

S = 4                 # 超采样倍率
N = 256               # 成品边长
OUT_DIR = os.path.join("MoreTraits", "Textures", "QingEffects")


def new_canvas():
    img = Image.new("RGBA", (N * S, N * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    return img, d, N * S / 2.0


def finish(img, path, glow_radius=4.0, glow_alpha=0.35):
    out = img.resize((N, N), Image.LANCZOS)
    glow = out.filter(ImageFilter.GaussianBlur(radius=glow_radius))
    a = glow.split()[3].point(lambda v: int(v * glow_alpha))
    glow.putalpha(a)
    out = Image.alpha_composite(glow, out)
    os.makedirs(OUT_DIR, exist_ok=True)
    out.save(path)

    px = out.load()
    edges = [px[N // 2, 0][3], px[N // 2, N - 1][3], px[0, N // 2][3], px[N - 1, N // 2][3]]
    return max(edges)


def gen_speed_field(path):
    """加速：径向射线场。方向感来自 8 条外扩渐隐的射线。"""
    img, d, c = new_canvas()
    col = (110, 205, 255)

    def ring(r, w, color=col):
        d.ellipse([c - r * S, c - r * S, c + r * S, c + r * S],
                  outline=color, width=max(1, int(w * S)))

    def ray(angle, r0, r1, w, color):
        """分段绘制，让 alpha 沿半径线性衰减（PIL 画线不支持渐变）。"""
        steps = 40
        for i in range(steps):
            t0 = i / steps
            t1 = (i + 1) / steps
            ra = r0 + (r1 - r0) * t0
            rb = r0 + (r1 - r0) * t1
            a = int(255 * (1.0 - 0.82 * t0))
            d.line([c + ra * S * math.cos(angle), c + ra * S * math.sin(angle),
                    c + rb * S * math.cos(angle), c + rb * S * math.sin(angle)],
                   fill=color + (a,), width=max(1, int(w * S)))

    # 中心两圈
    ring(16, 2.4)
    ring(26, 1.1)
    # 八条向外渐隐的射线
    for i in range(8):
        ray(i * math.pi / 4.0 + math.pi / 8.0, 32, 106, 3.4, col)
    # 外圈细线（收边，让视线有个落点）
    ring(110, 1.2)

    edge = finish(img, path, glow_radius=4.0, glow_alpha=0.32)
    print("OK %s  edge=%d" % (path, edge))
    return edge


def gen_crystal_lattice(path):
    """晶化护盾：三层六边形 + 六条辐条 + 顶点节点。"""
    img, d, c = new_canvas()
    col = (150, 212, 255)

    def hexagon(r, w, color=col):
        pts = []
        for i in range(6):
            a = -math.pi / 2 + i * math.pi / 3.0     # 尖朝上
            pts.append((c + r * S * math.cos(a), c + r * S * math.sin(a)))
        d.polygon(pts, outline=color, width=max(1, int(w * S)))

    def spoke(angle, r0, r1, w, color):
        d.line([c + r0 * S * math.cos(angle), c + r0 * S * math.sin(angle),
                c + r1 * S * math.cos(angle), c + r1 * S * math.sin(angle)],
               fill=color, width=max(1, int(w * S)))

    hexagon(108, 2.6)
    hexagon(72, 1.4)
    hexagon(34, 1.4)

    # 六条辐条：内六边形顶点 → 外六边形顶点
    for i in range(6):
        a = -math.pi / 2 + i * math.pi / 3.0
        spoke(a, 34, 108, 1.6, col)

    # 六个顶点节点（落在中、外两层之间）
    for i in range(6):
        a = -math.pi / 2 + i * math.pi / 3.0
        x = c + 90 * S * math.cos(a)
        y = c + 90 * S * math.sin(a)
        rr = 5 * S
        d.ellipse([x - rr, y - rr, x + rr, y + rr], fill=col)

    # 中心点
    cr = 6 * S
    d.ellipse([c - cr, c - cr, c + cr, c + cr], fill=col)

    edge = finish(img, path, glow_radius=3.5, glow_alpha=0.30)
    print("OK %s  edge=%d" % (path, edge))
    return edge


if __name__ == "__main__":
    e1 = gen_speed_field(os.path.join(OUT_DIR, "QING_SpeedField.png"))
    e2 = gen_crystal_lattice(os.path.join(OUT_DIR, "QING_CrystalLattice.png"))
    sys.exit(0 if max(e1, e2) <= 8 else 2)
