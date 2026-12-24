# -*- coding: utf-8 -*-
"""
stl_advise.py —— 零件摆放（朝向）顾问
====================================

对 6 个轴向朝向，给出**可决策**的指标：

  1. 高 / 层数              → 总时长
  2. 首层接触面积            → 粘不粘得住、稳不稳
  3. 悬垂总增加面积          → 每一层相对上一层"新长出来"的面积之和（真实悬垂）
  4. 最宽悬垂跨距            → 新增区域里最长的连续一段（mm）。超过 3~5 mm 就要小心
  5. 估计刀路长度            → 填充面积/间距 + 周长

用法
----
    python stl_advise.py part.stl
    python stl_advise.py part.stl --layer 0.2 --hatch 1.2 --cell 0.4
"""
import argparse
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from stl2src import read_stl, slice_z, stitch

RX = lambda d: np.array([[1, 0, 0], [0, math.cos(d), -math.sin(d)], [0, math.sin(d), math.cos(d)]])
RY = lambda d: np.array([[math.cos(d), 0, math.sin(d)], [0, 1, 0], [-math.sin(d), 0, math.cos(d)]])

CANDIDATES = [
    ('原样（导出时 +Z 朝上）', np.eye(3), '原样'),
    ('原 +X 朝上', RY(math.radians(-90)), '--rot-y -90'),
    ('原 -X 朝上', RY(math.radians(90)), '--rot-y 90'),
    ('原 +Y 朝上', RX(math.radians(90)), '--rot-x 90'),
    ('原 -Y 朝上', RX(math.radians(-90)), '--rot-x -90'),
    ('原 -Z 朝上（翻面）', RX(math.radians(180)), '--rot-x 180'),
]


def rasterize(segs, x0, y0, cell, nx, ny):
    grid = np.zeros((ny, nx), bool)
    if len(segs) == 0:
        return grid
    y1, y2 = segs[:, 0, 1], segs[:, 1, 1]
    x1, x2 = segs[:, 0, 0], segs[:, 1, 0]
    for j in range(ny):
        y = y0 + (j + 0.5) * cell
        m = (y1 > y) != (y2 > y)
        if not m.any():
            continue
        t = (y - y1[m]) / (y2[m] - y1[m])
        xs = np.sort(x1[m] + (x2[m] - x1[m]) * t)
        for i in range(0, len(xs) - 1, 2):
            c0 = int(math.ceil((xs[i] - x0) / cell - 0.5))
            c1 = int(math.floor((xs[i + 1] - x0) / cell - 0.5))
            if c1 >= c0:
                grid[j, max(0, c0):min(nx, c1 + 1)] = True
    return grid


def max_run(mask):
    """二值图里最长的连续 True 段（按行和按列各算一次，取大者，单位：格）"""
    best = 0
    for arr in (mask, mask.T):
        if not arr.any():
            continue
        # 用差分找 run 长度
        d = np.diff(np.pad(arr.astype(np.int8), ((0, 0), (1, 1))), axis=1)
        for j in range(arr.shape[0]):
            starts = np.where(d[j] == 1)[0]
            ends = np.where(d[j] == -1)[0]
            if len(starts):
                best = max(best, int((ends - starts).max()))
    return best


def analyze(tri, R, dz, hatch, cell):
    t = tri @ R.T
    v = t.reshape(-1, 3)
    mn, mx = v.min(0), v.max(0)
    H = mx[2] - mn[2]
    nl = max(1, int(round(H / dz)))
    nx = int(np.ceil((mx[0] - mn[0]) / cell)) + 3
    ny = int(np.ceil((mx[1] - mn[1]) / cell)) + 3
    prev = None
    area0 = 0.0
    unsup = 0.0
    worst_layer = -1
    worst_layer_area = 0.0
    span = 0.0
    L = 0.0
    per_layer = []
    for k in range(nl):
        z = mn[2] + (k + 0.5) * dz
        segs = slice_z(t, z)
        loops = stitch(segs)
        cur = rasterize(segs, mn[0] - cell, mn[1] - cell, cell, nx, ny)
        a = cur.sum() * cell * cell
        if k == 0:
            area0 = a
        else:
            new = cur & ~prev
            na = new.sum() * cell * cell
            unsup += na
            if na > worst_layer_area:
                worst_layer_area, worst_layer = na, k
            mr = max_run(new) * cell
            span = max(span, mr)
            per_layer.append((k, float(z), na, mr))
        perim = float(sum(np.linalg.norm(np.diff(l, axis=0), axis=1).sum() for l in loops)) if loops else 0.0
        L += a / max(hatch, 1e-6) + perim
        prev = cur
    return dict(H=H, nl=nl, area0=area0, unsup=unsup, worst_layer=worst_layer,
                worst_area=worst_layer_area, span=span, L=L, per_layer=per_layer)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('stl')
    ap.add_argument('--layer', type=float, default=0.2)
    ap.add_argument('--hatch', type=float, default=1.2)
    ap.add_argument('--cell', type=float, default=0.4)
    ap.add_argument('--detail', action='store_true', help='打印最坏几层明细')
    ap.add_argument('--pick', default=None, help='指定朝向（原样 / rot-x-90 等）')
    args = ap.parse_args()

    tri = read_stl(args.stl)
    v = tri.reshape(-1, 3)
    a, b, c = tri[:, 0], tri[:, 1], tri[:, 2]
    vol = abs(np.sum(np.einsum('ij,ij->i', a, np.cross(b, c)))) / 6.0
    area = 0.5 * np.linalg.norm(np.cross(b - a, c - a), axis=1).sum()
    print('零件 : %s' % os.path.basename(args.stl))
    print('三角面 %d ；包围盒 X %.2f~%.2f  Y %.2f~%.2f  Z %.2f~%.2f'
          % (len(tri), v[:, 0].min(), v[:, 0].max(), v[:, 1].min(), v[:, 1].max(),
             v[:, 2].min(), v[:, 2].max()))
    print('体积 %.1f mm³（≈%.1f g @1.0g/cm³）；表面积 %.0f mm²' % (vol, vol / 1000.0, area))
    print('\n参数：层高 %.2f mm，填充间距 %.2f mm，栅格 %.2f mm' % (args.layer, args.hatch, args.cell))
    print('\n%-22s %7s %6s %9s %9s %9s %8s %7s'
          % ('朝向', '高mm', '层数', '首层mm²', '悬垂mm²', '最坏层mm²', '跨距mm', '刀路m'))
    rows = []
    for nm, R, arg in CANDIDATES:
        r = analyze(tri, R, args.layer, args.hatch, args.cell)
        rows.append((nm, arg, r))
        print('%-22s %7.2f %6d %9.1f %9.1f %9.1f %8.2f %7.1f   %s'
              % (nm, r['H'], r['nl'], r['area0'], r['unsup'], r['worst_area'],
                 r['span'], r['L'] / 1000, arg))
    rows.sort(key=lambda x: (round(x[2]['span'], 1), x[2]['worst_area']))
    print('\n→ 悬垂跨距最小：%s' % rows[0][0])
    print('  复现该朝向：--%s' % rows[0][1].lstrip('-'))


if __name__ == '__main__':
    main()
