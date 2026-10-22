import os, sys
from PIL import Image

root = r"MoreTraits\Textures\QingEffects"
targets = ["QING_Leaf","QING_GreenMote","QING_NatureRing","QING_DNA","QING_StarDust",
           "QING_GeneRing","QING_Gear","QING_CraftSpark","QING_OverheatRing",
           "QING_HolyRing","QING_HolySpark","QING_DivineRise","QING_CraftRing"]

print(f"{'name':28s} {'size':10s} {'edge':>4s} {'alphaMax':>8s} {'nonzero%':>8s}")
for f in sorted(os.listdir(root)):
    if not f.lower().endswith(".png"):
        continue
    name = f[:-4]
    im = Image.open(os.path.join(root, f)).convert("RGBA")
    w, h = im.size
    px = im.load()
    edge = 0
    for x in range(w):
        edge = max(edge, px[x, 0][3], px[x, h - 1][3])
    for y in range(h):
        edge = max(edge, px[0, y][3], px[w - 1, y][3])
    amax = max(px[x, y][3] for x in range(0, w, 2) for y in range(0, h, 2))
    nz = sum(1 for x in range(0, w, 2) for y in range(0, h, 2) if px[x, y][3] > 8)
    tot = len(range(0, w, 2)) * len(range(0, h, 2))
    mark = "  <== 关注" if name in targets else ""
    print(f"{name:28s} {w}x{h:<7d} {edge:4d} {amax:8d} {100.0*nz/tot:7.1f}%{mark}")
