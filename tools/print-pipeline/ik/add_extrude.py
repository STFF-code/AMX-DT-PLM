# -*- coding: utf-8 -*-
"""
add_extrude.py —— 给已有 CSV 补 extrude(0/1) 列（不重跑逆解）

用法：
    python add_extrude.py --src 程序.src --csv traj.csv [--out 新csv] [--dry-run]

判定规则与 src2csv.compute_extrude 完全一致（同一份代码）。
"""
import argparse
import csv
import io
import os
import re
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from src2csv import compute_extrude, parse_src

ap = argparse.ArgumentParser()
ap.add_argument('--src', required=True)
ap.add_argument('--csv', required=True)
ap.add_argument('--out', default=None)
ap.add_argument('--vel', type=float, default=1.7, help='兜底打印速度 mm/s')
ap.add_argument('--z-tol', type=float, default=0.02)
ap.add_argument('--d-tol', type=float, default=6.0)
ap.add_argument('--fast-ratio', type=float, default=3.0)
ap.add_argument('--dry-run', action='store_true')
a = ap.parse_args()

pts, vels, n_ptp = parse_src(a.src)
EXT = compute_extrude(pts, vels, a.vel / 1000.0, a.z_tol, a.fast_ratio, a.d_tol)

rows = list(csv.DictReader(io.open(a.csv, encoding='utf-8', newline='')))
print('%s: src %d 点, csv %d 行' % (os.path.basename(a.csv), len(pts), len(rows)))
assert len(rows) == len(pts), '行数与源程序不一致'
# 校验 xyz 逐点一致
P = np.array([[float(d['x']), float(d['y']), float(d['z'])] for d in rows])
err = float(np.abs(P - pts[:, :3]).max())
print('  xyz 与 src 最大差 %.2e mm' % err)
assert err < 5e-3, 'CSV 与源程序不是同一批点'

L = np.linalg.norm(np.diff(pts, axis=0), axis=1)
print('  出料 %d 段 / 空走 %d 段' % (int(EXT.sum()), int((EXT == 0).sum())))
print('  出料长度 %.1f m / 空走长度 %.1f m' % (L[EXT[:-1] == 1].sum() / 1000, L[EXT[:-1] == 0].sum() / 1000))

# 空走的连续性检查：应当都是短段（抬刀/跳层）
nb = np.where(EXT[:-1] == 0)[0]
if len(nb):
    runs = []
    s = nb[0]
    prev = nb[0]
    for i in nb[1:]:
        if i != prev + 1:
            runs.append((s, prev)); s = i
        prev = i
    runs.append((s, prev))
    lens = [b - a + 1 for a, b in runs]
    print('  空走段 %d 处，单处最长 %d 点（中位 %d）' % (len(runs), max(lens), int(np.median(lens))))

if a.dry_run:
    print('[dry-run] 未写文件')
    sys.exit(0)

out = a.out or a.csv
cols = list(rows[0].keys())
pos = cols.index('z') + 1 if 'z' in cols else len(cols)
if 'extrude' in cols:
    newcols = cols
else:
    newcols = cols[:pos] + ['extrude'] + cols[pos:]
with io.open(out, 'w', encoding='utf-8', newline='') as f:
    w = csv.writer(f)
    w.writerow(newcols)
    for i, d in enumerate(rows):
        vals = []
        for c in newcols:
            if c == 'extrude':
                vals.append(str(int(EXT[i])))
            else:
                vals.append(d.get(c, ''))
        w.writerow(vals)
print('写出 %s (%.2f MB)' % (out, os.path.getsize(out) / 1e6))
