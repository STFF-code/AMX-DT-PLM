# -*- coding: utf-8 -*-
"""把几个高度的截面画成 PNG，直观看零件形状与朝向。"""
import os, sys, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from stl2src import read_stl, slice_z, stitch, transform_tris

STL = sys.argv[1] if len(sys.argv)>1 else ''
OUT = sys.argv[2] if len(sys.argv)>2 else 'slices.png'
tri = read_stl(STL)
import argparse
_ap = argparse.ArgumentParser(); _ap.add_argument('stl'); _ap.add_argument('out'); _ap.add_argument('--rot-x', type=float, default=0.0); _ap.add_argument('--rot-y', type=float, default=0.0); _ap.add_argument('--title', default=''); _a = _ap.parse_args()
tri = transform_tris(tri, (0,0,0), 0.0, _a.rot_x, _a.rot_y, 1.0)
v = tri.reshape(-1, 3)
mn, mx = v.min(0), v.max(0)

N = 8
zs = np.linspace(mn[2] + 0.01, mx[2] - 0.01, N)
W, H = 1150, 640
img = Image.new('RGB', (W, H), 'white')
dr = ImageDraw.Draw(img)
def font(sz):
    for p in ('C:/Windows/Fonts/msyh.ttc', 'C:/Windows/Fonts/simhei.ttf'):
        try: return ImageFont.truetype(p, sz)
        except Exception: pass
    return ImageFont.load_default()
f = font(12); fb = font(16)

dr.text((14, 10), '零件截面（%s）  包围盒 X %.1f~%.1f  Y %.1f~%.1f  Z %.1f~%.1f'
        % (STL.split('\\')[-1], mn[0], mx[0], mn[1], mx[1], mn[2], mx[2]), font=fb, fill=(20, 20, 20))

pad = 40
cw, ch = (W - pad * 2) // 4, (H - 90) // 2
sc = min((cw - 20) / (mx[0] - mn[0]), (ch - 30) / (mx[1] - mn[1]))

for i, z in enumerate(zs):
    r, c = divmod(i, 4)
    x0 = pad + c * cw
    y0 = 60 + r * ch
    dr.rectangle([x0, y0, x0 + cw - 6, y0 + ch - 6], outline=(210, 210, 215))
    loops = stitch(slice_z(tri, z))
    area = 0.0
    for l in loops:
        area += abs(np.sum(l[:, 0] * np.roll(l[:, 1], -1) - np.roll(l[:, 0], -1) * l[:, 1])) / 2
    dr.text((x0 + 6, y0 + 4), 'z = %.2f   轮廓 %d   面积 %.0f mm²' % (z, len(loops), area), font=f, fill=(60, 60, 60))

    def S(p):
        return (x0 + 10 + (p[0] - mn[0]) * sc, y0 + ch - 14 - (p[1] - mn[1]) * sc)
    for l in loops:
        pts = [S(p) for p in l]
        if len(pts) > 1:
            dr.line(pts + [pts[0]], fill=(40, 70, 120), width=2)
    # 零件包围盒参考框
    a, b = S([mn[0], mn[1]]), S([mx[0], mx[1]])
    dr.rectangle([a[0], b[1], b[0], a[1]], outline=(225, 225, 230))

img.save(OUT)
print('写出', OUT)
