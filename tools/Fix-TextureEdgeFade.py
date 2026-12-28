# -*- coding: utf-8 -*-
"""Fix-TextureEdgeFade.py —— 给圆形/环形特效贴图补「透明边距」。

背景（详见 `1.7特效华丽化指南.md` §3.6）：
    这批贴图是程序化生成的，紫色圆盘一直画到画布边缘（四条边中点 alpha 还有 13~105），
    被 256x256 的方框硬切。`MoteGlow` 是加法混合，quad 范围内任何非零 RGB 都会被叠出来，
    于是玩家会看到「特效外面套着一个方框」。

做法（径向遮罩 + 边缘预乘）：
    R = min(w, h) / 2                    内切圆半径
    d < INNER*R        原样保留
    INNER*R <= d < R   alpha 线性收束到 0，RGB 乘同一系数（预乘）
    d >= R             (0, 0, 0, 0)
    RGB 必须跟 alpha 一起压暗 —— 加法混合只看 RGB 不看 alpha。

幂等性：
    若 `tools/_backup/textures-before-edge-fade/<文件名>` 存在，则**从备份的原始图**重新处理；
    否则先备份当前图再处理。重复运行不会二次衰减。

用法：
    python tools/Fix-TextureEdgeFade.py --dry-run
    python tools/Fix-TextureEdgeFade.py
"""
import argparse
import math
import os
import shutil
import sys

from PIL import Image

TEXTURE_DIR = r"MoreTraits/Textures/QingEffects"
BACKUP_DIR = r"tools/_backup/textures-before-edge-fade"
INNER = 0.75  # 开始收束的半径比例
EDGE_WARN = 8  # 边缘 alpha 超过这个值就认为有裁切

# ---------------------------------------------------------------- 处理名单
# 只处理「圆/环形」。不处理的几类，理由写在下面：
#   * meta 图标（EyeSigil / DNA / Crosshair / BloodDrop / Leaf / Gear）：
#     走 shaderType=Mote（alpha 混合）+ altitudeLayer=MetaOverlays，图标本就该占满画布。
#   * 非圆形图案（SpeedLine / DataGrid）：速度线、数据网格天生是矩形。
#   * 小火花（HolySpark / EMPSpark / CraftSpark / ShieldSpark / PainCrack）：
#     drawSize 仅 0.3~0.5 格，裁切不可见；且 MoteCircularSparks 会随机旋转。
TARGETS = [
    # ---- 圆环 / 脉冲环 ----
    "QING_MirrorRing.png",
    "QING_SightRing.png",
    "QING_SacrificeRing.png",
    "QING_DecayRing.png",
    "QING_ClockRing.png",
    "QING_OverheatRing.png",
    "QING_BloodRing.png",
    "QING_PawRing.png",
    "QING_PainRing.png",
    "QING_GeneRing.png",
    "QING_SpiritWoodRing.png",
    "QING_WildRing.png",
    "QING_CraftRing.png",
    "QING_ChewRing.png",
    "QING_NatureRing.png",
    "QING_HeartPulse.png",
    "QING_SpeedRing.png",
    "QING_ShieldRing.png",
    # ---- 上一轮已处理的（一并纳入，用于幂等复核）----
    "QING_PortalRing.png",
    "QING_DiveRipple.png",
    "QING_PortalSwirl.png",
]


def edge_max_alpha(im):
    """返回四条边上的最大 alpha。注意是「四条边的中点区域」，不是四角。"""
    w, h = im.size
    px = im.load()
    edge = 0
    for x in range(w):
        edge = max(edge, px[x, 0][3], px[x, h - 1][3])
    for y in range(h):
        edge = max(edge, px[0, y][3], px[w - 1, y][3])
    return edge


def apply_fade(im):
    """原地施加径向遮罩，返回被改动的像素数。"""
    w, h = im.size
    px = im.load()
    cx, cy = (w - 1) / 2.0, (h - 1) / 2.0
    R = min(w, h) / 2.0
    inner = INNER * R
    span = R - inner
    changed = 0
    for y in range(h):
        for x in range(w):
            d = math.hypot(x - cx, y - cy)
            if d >= R:
                px[x, y] = (0, 0, 0, 0)
                changed += 1
                continue
            if d <= inner:
                continue
            k = 1.0 - (d - inner) / span
            r, g, b, a = px[x, y]
            if a == 0:
                px[x, y] = (0, 0, 0, 0)
                continue
            px[x, y] = (int(round(r * k)), int(round(g * k)), int(round(b * k)),
                        int(round(a * k)))
            changed += 1
    return changed


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dry-run", action="store_true", help="只报告，不写盘")
    args = ap.parse_args()

    if not os.path.isdir(TEXTURE_DIR):
        print("找不到贴图目录：%s" % TEXTURE_DIR)
        return 1

    os.makedirs(BACKUP_DIR, exist_ok=True)

    total = 0
    for fn in TARGETS:
        folder = "Rings" if fn.endswith("Ring.png") else "Special" if fn == "QING_PortalSwirl.png" else "Waves"
        live = os.path.join(TEXTURE_DIR, folder, fn)
        bak = os.path.join(BACKUP_DIR, fn)
        if not os.path.exists(live) and not os.path.exists(bak):
            print("MISS  %s" % fn)
            continue

        # 优先从备份读原始图，保证幂等
        src = bak if os.path.exists(bak) else live
        im = Image.open(src).convert("RGBA")
        before = edge_max_alpha(im)
        work = im.copy()
        changed = apply_fade(work)
        after = edge_max_alpha(work)

        flag = "OK  " if after <= EDGE_WARN else "FAIL"
        print("%s %-26s %dx%d  edge %3d -> %3d  changed=%5d%s"
              % (flag, fn, im.size[0], im.size[1], before, after, changed,
                 "  (dry-run)" if args.dry_run else ""))

        if args.dry_run:
            continue

        if src == live:  # 当前图还没备份过 -> 先存原始档
            shutil.copy2(live, bak)
        work.save(live, "PNG", optimize=True)
        total += 1

    if args.dry_run:
        print("\n[dry-run] 未写盘。去掉 --dry-run 正式执行。")
    else:
        print("\n已处理 %d 张，备份目录：%s" % (total, BACKUP_DIR))
    return 0


if __name__ == "__main__":
    sys.exit(main())
