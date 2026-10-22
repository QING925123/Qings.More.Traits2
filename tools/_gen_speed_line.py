# -*- coding: utf-8 -*-
"""重画 QING_SpeedLine.png：从「三条水平横线」改成「竖直光矛」。

背景：1.7 的 FleckStatic.Draw 里 rotation = exactRotation，与飞行方向无关，
速度线的朝向只能靠 SubEffecterDef 的 <absoluteAngle>true</absoluteAngle> +
<rotation>90~90</rotation> 钉死。所以贴图本身必须按「竖直」来画，
由 XML 把它整体转到朝向。

构图：一条主光矛 + 两条细副矛，沿 y 轴两端 alpha 线性收束，
横向做 edge^2 衰减，最后叠一层高斯柔光。
"""
import os
import math
from PIL import Image, ImageDraw, ImageFilter

S = 4                      # 超采样倍数
N = 128                    # 成品边长
C = N * S
OUT = os.path.join("MoreTraits", "Textures", "QingEffects", "QING_SpeedLine.png")

CORE = (255, 255, 255)     # 主矛中心色（纯白，作硬核）
EDGE = (130, 208, 255)     # 副矛冷青色


def draw_spear(d, cx, y0, y1, w, color, strength=1.0, taper=0.28):
    """在超采样画布上画一根竖直光矛。cx/y0/y1/w 用「成品像素」为单位。"""
    cx, y0, y1, w = cx * S, y0 * S, y1 * S, w * S
    span = y1 - y0
    if span <= 0:
        return
    for yy in range(int(y0), int(y1)):
        t = (yy - y0) / span
        # 两端 taper 比例内线性收束，中段满强度
        fade = min(t / taper, (1.0 - t) / taper, 1.0)
        if fade <= 0.0:
            continue
        a = 255.0 * fade * strength
        for xx in range(int(cx - w), int(cx + w) + 1):
            edge = 1.0 - abs(xx - cx) / (w + 1.0)
            aa = int(a * edge * edge)          # 横向二次衰减，边缘更干净
            if aa <= 0:
                continue
            d.point((xx, yy), fill=color + (aa,))


def main():
    img = Image.new("RGBA", (C, C), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    # 主光矛：贯穿大半张图，最亮
    draw_spear(d, 64, 6, 122, 9.0, CORE, strength=1.0, taper=0.16)
    # 两条副矛：错开位置与长度，制造层次
    draw_spear(d, 44, 26, 104, 3.6, EDGE, strength=0.80, taper=0.26)
    draw_spear(d, 84, 38, 98, 3.6, EDGE, strength=0.70, taper=0.26)

    img = img.resize((N, N), Image.LANCZOS)

    # 柔光层：模糊后按 0.45 强度叠加
    glow = img.filter(ImageFilter.GaussianBlur(radius=2.0))
    a = glow.split()[3].point(lambda v: int(v * 0.45))
    glow.putalpha(a)
    out = Image.alpha_composite(img, glow)

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    out.save(OUT)

    # 边缘体检：四条边中点 alpha 必须为 0，否则加法混合下会出方框
    px = out.load()
    edges = [px[N // 2, 0][3], px[N // 2, N - 1][3], px[0, N // 2][3], px[N - 1, N // 2][3]]
    opaque = sum(1 for y in range(N) for x in range(N) if px[x, y][3] > 8) / (N * N) * 100
    print("OK %s  %dx%d  edge=%d  非透明占比=%.1f%%" % (OUT, N, N, max(edges), opaque))


if __name__ == "__main__":
    main()
