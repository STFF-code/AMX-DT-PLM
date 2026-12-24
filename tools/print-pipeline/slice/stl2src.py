# -*- coding: utf-8 -*-
"""
stl2src.py —— 零件模型(STL) → NX-CAM 风格 KRL 源程序(.src) → 关节角 CSV
=====================================================================

上游补全：`src2csv.py` 吃的是 NX 后处理出来的 LIN 点，本工具负责**凭空造出这批 LIN 点**。

流程
----
    STL 三角网格
      │ ① 按层高切片，得到每层的截面轮廓（可含多个轮廓/孔）
      │ ② 每层生成刀路：周长环(perimeter) + 光栅填充(serpentine raster)
      │ ③ 沿路径按 step 离散成 LIN 点；相邻刀路段之间做抬刀过渡
      ▼
    KRL .src（头部/初始化/PTP/$VEL.CP/#DEPOSITION/DATA_MOVE/尾部都与 NX 输出同构）
      │ ④ 交给 src2csv.py 做逆解
      ▼
    traj.csv（TrajectoryPlayer 可播）

用法
----
    # 只切片，出 .src
    python stl2src.py --stl part.stl --out part.src

    # 一条龙：切片 + 逆解
    python stl2src.py --stl part.stl --out part.src --csv traj_part.csv

    # 参数：层高 0.05、填充间距 1.0、点距 0.76、抬刀 1.0
    python stl2src.py --stl part.stl --out part.src \
        --layer-height 0.05 --hatch 1.0 --step 0.76 --retract 1.0

    # 把模型摆到基底系的指定位置/角度（默认 STL 坐标 = 基底坐标）
    python stl2src.py --stl part.stl --out part.src --offset 10.55,132.55,0 --rot-z 0

    # 只看结果不写文件（打印层数/轮廓数/点数的预览）
    python stl2src.py --stl part.stl --dry-run

依赖：numpy（STL 解析用标准库 struct）。
"""

import argparse
import math
import os
import struct
import sys
import time

import numpy as np

# 同目录的可选插件：填充策略 / 树状支撑（缺失时自动退化到内置 raster_fill）
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
try:
    import infill as _infill
except Exception:
    _infill = None
try:
    import supports as _supports
except Exception:
    _supports = None

# 与 NX 输出保持一致的默认值（源程序 C0/B0 里就是这么写的）
DEF_ABC = (-177.220, 0.210, -179.940)
DEF_PTP = (-5.720000, -45.560000, 113.960000, 0.460000, 16.640000, -3.380000)
DEF_SPEED = 0.0017      # m/s，打印速度
DEF_TRAVEL = 0.0150     # m/s，空走速度
DEF_CELL = '27.prt'
DEF_ROBOT = 'KUKA_KR10_R900_2'


# =====================================================================
# 1. STL 读取
# =====================================================================
def read_stl(path):
    """返回 (n,3,3) 三角面数组；自动识别 binary / ascii。"""
    with open(path, 'rb') as f:
        head = f.read(84)
        if len(head) < 84:
            raise ValueError('文件太短')
        n = struct.unpack('<I', head[80:84])[0]
        size = os.path.getsize(path)
        if n > 0 and size == 84 + n * 50:
            raw = f.read(n * 50)
            data = np.frombuffer(raw, dtype=np.uint8).reshape(n, 50)
            tri = data[:, 12:48].copy().view('<f4').reshape(n, 3, 3).astype(np.float64)
            return tri
    # 退化：按 ASCII 解析
    txt = open(path, 'r', encoding='utf-8', errors='ignore').read()
    vs = []
    for line in txt.splitlines():
        s = line.strip().lower()
        if s.startswith('vertex'):
            p = s.split()
            if len(p) >= 4:
                vs.append([float(p[1]), float(p[2]), float(p[3])])
    arr = np.array(vs, float)
    if len(arr) % 3:
        raise ValueError('ASCII STL 顶点数不是 3 的倍数')
    return arr.reshape(-1, 3, 3)


def transform_tris(tri, offset=(0, 0, 0), rot_z=0.0, rot_x=0.0, rot_y=0.0, scale=1.0):
    v = tri.reshape(-1, 3) * float(scale)
    def rx(a):
        c, s = math.cos(a), math.sin(a)
        return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
    def ry(a):
        c, s = math.cos(a), math.sin(a)
        return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    def rz(a):
        c, s = math.cos(a), math.sin(a)
        return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])
    R = rz(math.radians(rot_z)) @ ry(math.radians(rot_y)) @ rx(math.radians(rot_x))
    v = v @ R.T + np.asarray(offset, float)
    return v.reshape(-1, 3, 3)


# =====================================================================
# 2. 切片：三角面 × 平面 → 线段
# =====================================================================
def slice_z(tri, z):
    """返回 (m,2,2) 线段数组（XY 平面）。"""
    d = tri[:, :, 2] - z                     # (n,3)
    s = d > 0
    segs = []
    for i, j in ((0, 1), (1, 2), (2, 0)):
        mask = s[:, i] != s[:, j]
        if not mask.any():
            continue
        idx = np.where(mask)[0]
        di, dj = d[idx, i], d[idx, j]
        t = di / (di - dj)
        p = tri[idx, i, :2] + (tri[idx, j, :2] - tri[idx, i, :2]) * t[:, None]
        segs.append((idx, p))
    if not segs:
        return np.zeros((0, 2, 2))
    # 每个三角面最多 2 个交点 → 拼成线段
    per_tri = {}
    for idx, p in segs:
        for k in range(len(idx)):
            per_tri.setdefault(int(idx[k]), []).append(p[k])
    out = []
    for k, pts in per_tri.items():
        if len(pts) == 2:
            a, b = pts
            if (a[0] - b[0]) ** 2 + (a[1] - b[1]) ** 2 > 1e-12:
                out.append([a, b])
    return np.array(out) if out else np.zeros((0, 2, 2))


def stitch(segs, tol=1e-4):
    """把线段拼成闭合轮廓；返回 [ndarray(k,2), ...]"""
    if len(segs) == 0:
        return []
    q = np.round(segs / tol).astype(np.int64)      # 量化端点
    endmap = {}
    for i, (a, b) in enumerate(q):
        endmap.setdefault(tuple(a), []).append((i, 0))
        endmap.setdefault(tuple(b), []).append((i, 1))
    used = np.zeros(len(segs), bool)
    loops = []
    for i0 in range(len(segs)):
        if used[i0]:
            continue
        used[i0] = True
        pts = [segs[i0][0], segs[i0][1]]
        cur = tuple(q[i0][1])
        while True:
            nxt = None
            for (j, end) in endmap.get(cur, []):
                if not used[j]:
                    nxt = (j, end)
                    break
            if nxt is None:
                break
            j, end = nxt
            used[j] = True
            p = segs[j][1] if end == 0 else segs[j][0]
            pts.append(p)
            cur = tuple(q[j][1] if end == 0 else q[j][0])
            if cur == tuple(q[i0][0]):
                break
        if len(pts) >= 4:
            loops.append(np.array(pts))
    return loops


# =====================================================================
# 3. 填充：光栅（可指定角度）
# =====================================================================
def rot2(p, ang):
    c, s = math.cos(ang), math.sin(ang)
    return np.column_stack([p[:, 0] * c - p[:, 1] * s, p[:, 0] * s + p[:, 1] * c])


def raster_fill(segs, spacing, angle_deg=0.0, margin=0.0):
    """把线段集合当作闭合区域的边界，生成光栅（之字形）刀路点序列。

    返回 [(k,2) ndarray, ...]，每段是一条扫描线上的填充段（已按之字形排序）。
    """
    if len(segs) == 0 or spacing <= 0:
        return []
    ang = math.radians(angle_deg)
    S = rot2(segs.reshape(-1, 2), -ang).reshape(-1, 2, 2)
    ymin, ymax = S[:, :, 1].min(), S[:, :, 1].max()
    if ymax - ymin <= spacing:
        nline = 1
        ys = np.array([(ymin + ymax) / 2])
    else:
        n = int(math.floor((ymax - ymin) / spacing))
        k = np.arange(n + 1) + 0.5
        ys = ymin + k * spacing
        ys = ys[(ys > ymin) & (ys < ymax)]
    out = []
    for y in ys:
        y1 = S[:, 0, 1]
        y2 = S[:, 1, 1]
        m = (y1 > y) != (y2 > y)
        if not m.any():
            continue
        x1 = S[m, 0, 0]
        x2 = S[m, 1, 0]
        t = (y - y1[m]) / (y2[m] - y1[m])
        xs = np.sort(x1 + (x2 - x1) * t)
        for i in range(0, len(xs) - 1, 2):
            a, b = xs[i], xs[i + 1]
            if b - a < 1e-6:
                continue
            if margin > 0:
                a += margin
                b -= margin
                if b - a < 1e-6:
                    continue
            out.append(np.array([[a, y], [b, y]]))
    # 之字形：相邻扫描线反向，并让端点相近的方向先走
    res = []
    flip = False
    for seg in out:
        pts = seg[::-1] if flip else seg
        res.append(rot2(pts, ang))
        flip = not flip
    return res


# =====================================================================
# 4. 路径离散
# =====================================================================
def resample(poly, step):
    """按弧长等距重采样折线（避免保留原始密集顶点）"""
    p = np.asarray(poly, float)
    if len(p) < 2:
        return p.copy()
    seg = np.linalg.norm(np.diff(p, axis=0), axis=1)
    s = np.concatenate([[0.0], np.cumsum(seg)])
    L = float(s[-1])
    if L < 1e-9:
        return p[:1].copy()
    n = max(1, int(math.ceil(L / step)))
    targets = np.linspace(0.0, L, n + 1)
    return np.column_stack([np.interp(targets, s, p[:, 0]),
                            np.interp(targets, s, p[:, 1])])


# =====================================================================
# 5. 生成刀路点（3D：x,y,z 为喷嘴尖点）
# =====================================================================
class PathBuilder:
    def __init__(self):
        self.pts = []       # (x,y,z, is_print)

    def move_print(self, xy, z):
        self.pts.append((xy[0], xy[1], z, True))

    def move_travel(self, xy, z):
        self.pts.append((xy[0], xy[1], z, False))


def build_path(layers, sample_step, retract, z_of_layer, connect=2.0):
    """layers: [(loops, fills)]；返回 (N,4) [x,y,z,is_print]"""
    out = []
    for li, (loops, fills) in enumerate(layers):
        z = z_of_layer(li)
        # 本层所有刀路段（每段是 (k,2) 折线）
        pieces = []
        for lp in loops:
            pieces.append(resample(lp, sample_step))
        for f in fills:
            pieces.append(resample(f, sample_step))
        if not pieces:
            continue
        prev_end = None
        for pc in pieces:
            if prev_end is None:
                out.append([pc[0][0], pc[0][1], z, 1])
            else:
                d = np.linalg.norm(pc[0] - prev_end)
                if d > 1e-6 and d > connect:
                    # 距离远：抬刀空走
                    out.append([prev_end[0], prev_end[1], z + retract, 0])
                    out.append([pc[0][0], pc[0][1], z + retract, 0])
                    out.append([pc[0][0], pc[0][1], z, 0])
            for k in range(1, len(pc)):
                out.append([pc[k][0], pc[k][1], z, 1])
            prev_end = pc[-1]
    return np.array(out)


# =====================================================================
# 6. 生成 KRL
# =====================================================================
def fmt_lin(x, y, z, abc):
    return ('LIN {X %.3f,Y %.3f,Z %.3f,A %.3f,B %.3f,C %.3f,T 10.000000,'
            'E1 0.000,E2 0.000,E3 0.000,E4 0.000,E5 0.000,E6 0.000} C_DIS'
            % (x, y, z, abc[0], abc[1], abc[2]))


def emit_krl(name, pts, args, n_layers, n_loops):
    abc = tuple(args.abc)
    L = []
    A = L.append
    A('DEF %s()' % name)
    A(';* -------------------------------------')
    A(';* NX CAM Robotics 2212.7001 to Kuka-Krl')
    A(';* CREATED : %s by stl2src' % time.strftime('%d/%m/%Y %H:%M:%S'))
    A(';* CELL    : %s' % args.cell)
    A(';* ROBOT   : %s' % args.robot)
    A(';* -------------------------------------')
    A('decl int i')
    A('decl int j')
    A('decl int k')
    A(';FOLD INI')
    A('  ;FOLD BASISTECH INI')
    A('    GLOBAL INTERRUPT DECL 3 WHEN $STOPMESS==TRUE DO IR_STOPM ( )')
    A('    INTERRUPT ON 3')
    A('    BAS (#INITMOV,0 )')
    A('  ;ENDFOLD (BASISTECH INI)')
    A('  ;FOLD USER INI')
    A('  ;Make your modifications here')
    A('  ;ENDFOLD (USER INI)')
    A(';ENDFOLD (INI)')
    A(';DECL INT JobNumber')
    A(';* -------------------------------------')
    A('for i=1 to 14')
    A('$out[i]=false')
    A('endfor')
    A(';* -------------------------------------')
    A('$out[9]=true')
    A(';* -------------------------------------')
    A(';-- ToolPath (stl2src: %d 层, %d 轮廓)' % (n_layers, n_loops))
    A(';--   本程序由 stl2src.py 由三角网格切片生成，非 NX 原生产物')
    A('BAS(#BASE,1)')
    A('$IPO_MODE=#BASE')
    A('BAS(#TOOL,1)')
    A('PTP {A1 %.6f,A2 %.6f,A3 %.6f,A4 %.6f,A5 %.6f,A6 %.6f,'
      'E1 0.000,E2 0.000,E3 0.000,E4 0.000,E5 0.000,E6 0.000}' % DEF_PTP)
    A('$out[2]=true')
    A('$OV_PRO=100')
    A('$VEL.CP=%.4f' % args.speed)
    # 首点
    x, y, z, _ = pts[0]
    A(fmt_lin(x, y, z, abc))
    A(';# DEPOSITION HEIGHT=%.3f' % args.layer_height)
    A(';# DEPOSITION WIDTH=%.3f' % args.bead)
    A('$out[3]=false')
    A('$out[12]=false')
    A('$out[11]=true')
    A('DATA_MOVE(1, 1, 52, 50, %.4f, 2, 0.2)' % args.speed)
    A('for k=1 to 6')
    A('  $VEL_AXIS[k]=50')
    A('endfor')
    A('$APO.CDIS=0.2')
    cur_speed = args.speed
    for i in range(1, len(pts)):
        x, y, z, is_print = pts[i]
        want = args.speed if is_print else args.travel
        if abs(want - cur_speed) > 1e-9:
            A('$VEL.CP=%.4f' % want)
            cur_speed = want
        A(fmt_lin(x, y, z, abc))
    # 尾部
    A('$out[2]=false')
    A('$out[11]=false')
    A('$out[12]=true')
    A(fmt_lin(pts[-1][0], pts[-1][1], args.lift, abc))
    A(';* -------------------------------------')
    A('for j=1 to 14')
    A('$out[j]=false')
    A('endfor')
    A(';* -------------------------------------')
    A('$OV_PRO=10')
    A('END')
    return '\n'.join(L) + '\n'


# =====================================================================
# 7. 主流程
# =====================================================================
def main():
    ap = argparse.ArgumentParser(description='STL 零件 → KRL .src（NX 风格）→ 关节角 CSV')
    ap.add_argument('--stl', required=True)
    ap.add_argument('--out', default=None)
    ap.add_argument('--csv', default=None, help='顺带跑逆解出 CSV')
    ap.add_argument('--src2csv', default=None, help='src2csv.py 路径（默认同目录）')
    ap.add_argument('--name', default=None, help='KRL 程序名（默认由文件名生成）')
    ap.add_argument('--layer-height', type=float, default=0.05)
    ap.add_argument('--bead', type=float, default=1.5, help='沉积带宽（写进 #DEPOSITION WIDTH）')
    ap.add_argument('--hatch', type=float, default=1.0, help='填充扫描间距 mm')
    ap.add_argument('--angle', type=float, default=0.0, help='扫描方向 deg')
    ap.add_argument('--angle-per-layer', type=float, default=0.0, help='每层额外旋转 deg（如 90）')
    ap.add_argument('--connect', type=float, default=2.0, help='小于该距离的段间直连，不抬刀（mm）')
    ap.add_argument('--step', type=float, default=0.76, help='LIN 点距 mm（NX 参考值是 0.759）')
    ap.add_argument('--contour', type=int, default=1, help='是否加周长环：1 是 0 否')
    ap.add_argument('--retract', type=float, default=1.0, help='段间抬刀高度 mm')
    ap.add_argument('--lift', type=float, default=60.0, help='结束抬刀 Z')
    ap.add_argument('--speed', type=float, default=DEF_SPEED, help='打印速度 m/s')
    ap.add_argument('--travel', type=float, default=DEF_TRAVEL, help='空走速度 m/s')
    ap.add_argument('--abc', default=','.join(str(v) for v in DEF_ABC), help='工具姿态 A,B,C')
    ap.add_argument('--offset', default='0,0,0', help='模型平移 (基底系 mm)')
    ap.add_argument('--rot-z', type=float, default=0.0)
    ap.add_argument('--rot-x', type=float, default=0.0)
    ap.add_argument('--rot-y', type=float, default=0.0)
    ap.add_argument('--scale', type=float, default=1.0)
    ap.add_argument('--z-base', type=float, default=None,
                    help='零件底面所在 Z（默认取模型 Zmin）')
    ap.add_argument('--cell', default=DEF_CELL)
    ap.add_argument('--robot', default=DEF_ROBOT)
    ap.add_argument('--fill', default='zigzag',
                    choices=['zigzag', 'line', 'grid', 'concentric', 'honeycomb'],
                    help='填充策略：zigzag=原行为(默认)，line/grid/concentric/honeycomb 由 infill.py 提供')
    ap.add_argument('--fill-density', type=float, default=1.0, help='填充密度系数（>1 更密）')
    ap.add_argument('--support', action='store_true', help='生成支撑（树状，见 supports.py）')
    ap.add_argument('--support-algo', default='tree', choices=['tree', 'pillar'],
                    help='支撑算法：tree 树状 / pillar 竖直柱（对照）')
    ap.add_argument('--config', default=None,
                    help='JSON 配置（摆位/填充/支撑），UI 保存的那份；给了就以它为准')
    ap.add_argument('--dry-run', action='store_true')
    ap.add_argument('--info', action='store_true', help='只打印一行 JSON（尺寸/体积/包围盒），供脚本调用')
    args = ap.parse_args()
    args.abc = tuple(float(v) for v in args.abc.split(','))

    # ---- 可选：从 JSON 配置覆盖参数（UI 产出）
    sup_cfg = {}
    if args.config:
        import json
        with open(args.config, 'r', encoding='utf-8') as f:
            cf = json.load(f)
        if 'offset' in cf and cf['offset'] is not None:
            args.offset = ','.join(str(float(v)) for v in cf['offset'])
        if 'rot' in cf and cf['rot'] is not None:
            args.rot_x, args.rot_y, args.rot_z = (float(v) for v in cf['rot'])
        for k in ('layer_height', 'bead', 'hatch', 'step'):
            if cf.get(k) is not None:
                setattr(args, k, float(cf[k]))
        fc = cf.get('fill') or {}
        if fc.get('type'):
            args.fill = fc['type']
        if fc.get('spacing_mm') is not None:
            args.hatch = float(fc['spacing_mm'])
        if fc.get('angle_deg') is not None:
            args.angle = float(fc['angle_deg'])
        if fc.get('per_layer_deg') is not None:
            args.angle_per_layer = float(fc['per_layer_deg'])
        if fc.get('density') is not None:
            args.fill_density = float(fc['density'])
        if fc.get('margin_mm') is not None:
            args._fill_margin = float(fc['margin_mm'])
        if cf.get('contour') is not None:
            args.contour = 1 if cf['contour'] else 0
        sc = cf.get('support') or {}
        if sc:
            args.support = bool(sc.get('enabled', args.support))
            if sc.get('algorithm'):
                args.support_algo = sc['algorithm']
            sup_cfg = dict(sc)
        print('配置 : 来自 %s （填充 %s，支撑 %s）'
              % (os.path.basename(args.config), args.fill,
                 (args.support_algo if args.support else '关')))

    tri = read_stl(args.stl)
    off = tuple(float(v) for v in args.offset.split(','))
    tri = transform_tris(tri, off, args.rot_z, args.rot_x, args.rot_y, args.scale)
    v = tri.reshape(-1, 3)
    xmin, xmax = v[:, 0].min(), v[:, 0].max()
    ymin, ymax = v[:, 1].min(), v[:, 1].max()
    zmin, zmax = v[:, 2].min(), v[:, 2].max()
    if args.info:
        import json
        a0, b0, c0 = tri[:, 0], tri[:, 1], tri[:, 2]
        vol = abs(float(np.sum(np.einsum('ij,ij->i', a0, np.cross(b0, c0))))) / 6.0
        print(json.dumps({
            'stl': os.path.abspath(args.stl),
            'tris': int(len(tri)),
            'bbox': [[float(xmin), float(ymin), float(zmin)], [float(xmax), float(ymax), float(zmax)]],
            'size': [float(xmax - xmin), float(ymax - ymin), float(zmax - zmin)],
            'volume': vol,
        }, ensure_ascii=False))
        return

    print('模型 : %s  (%d 三角面)' % (os.path.basename(args.stl), len(tri)))
    print('包围盒: X %.3f~%.3f  Y %.3f~%.3f  Z %.3f~%.3f  (mm)'
          % (xmin, xmax, ymin, ymax, zmin, zmax))

    zb = zmin if args.z_base is None else args.z_base
    dz = args.layer_height
    nl = int(math.floor((zmax - zb) / dz + 1e-9))
    nl = max(1, nl)
    print('层数 : %d  （层高 %.3f，Z %.3f→%.3f）' % (nl, dz, zb, zmax))

    margin = float(getattr(args, '_fill_margin', max(0.0, args.bead / 2 - 0.1)))
    if args.fill != 'zigzag' and _infill is None:
        print('提示 : 找不到 infill.py，%s 不可用，退回 zigzag' % args.fill)
        args.fill = 'zigzag'

    layers = []
    n_loop_total = 0
    for k in range(nl):
        zs = zb + (k + 0.5) * dz                 # 取层中间切片
        segs = slice_z(tri, zs)
        loops = stitch(segs)
        n_loop_total += len(loops)
        fills = []
        if len(segs):
            ang = args.angle + args.angle_per_layer * k
            if _infill is not None:
                cfgf = {'type': args.fill, 'spacing_mm': args.hatch,
                        'angle_deg': args.angle, 'per_layer_deg': args.angle_per_layer,
                        'margin_mm': margin, 'density': args.fill_density,
                        'bead_mm': args.bead}
                fills = _infill.generate(loops, segs, cfgf, layer_index=k, total_layers=nl)
            else:
                fills = raster_fill(segs, args.hatch, ang, margin=margin)
        layers.append([loops if args.contour else [], fills])
    print('轮廓 : 共 %d 条（平均 %.1f 条/层）' % (n_loop_total, n_loop_total / max(1, nl)))
    print('填充 : %s（间距 %.2f mm，密度 %.2f）' % (args.fill, args.hatch, args.fill_density))

    # ---- 支撑（要等整份 layers 切完：它从悬垂往下长）
    if args.support:
        if _supports is None:
            print('提示 : 找不到 supports.py，跳过支撑')
        else:
            cfgS = dict(_supports.DEFAULTS)
            cfgS.update(sup_cfg)
            cfgS['enabled'] = True
            cfgS['algorithm'] = args.support_algo
            cfgS['bead_mm'] = args.bead
            cfgS['tris'] = tri                      # 用面法向判悬垂，比轮廓法准
            # supports 用「元组」识别 (loops, fills) 形式，这里传元组视图
            layers_view = [(it[0], it[1]) for it in layers]
            sup = _supports.build_layer_supports(layers_view, zb, dz, cfgS)
            n_sup = 0
            for i, item in enumerate(layers):
                if i < len(sup) and sup[i]:
                    item[1].extend(sup[i])
                    n_sup += len(sup[i])
            st = getattr(_supports, 'LAST_STATS', {}) or {}
            print('支撑 : %s 算法，%d 层有支撑，%d 段，合计 %.1f mm'
                  % (args.support_algo, sum(1 for s in sup if s), n_sup,
                     float(st.get('total_len', 0.0))))
            if n_sup:
                chk = _supports.check_clearance(layers_view, sup,
                                                cfgS.get('foot_margin_mm', 1.0))
                mc = chk.get('min_clearance')
                mc_s = ('%.2f' % float(mc)) if mc is not None else '—'
                print('       与零件最小间隙 %s mm，违规 %d 处，穿件 %d 处'
                      % (mc_s, int(chk.get('n_violation') or 0),
                         int(chk.get('n_inside') or 0)))
            else:
                print('       （本件没有需要支撑的悬垂，未生成支撑）')

    def z_of_layer(li):
        return zb + (li + 1) * dz + dz       # 层顶 + 沉积高度（与 C0 的 Z=0.1 起一致）

    pts = build_path(layers, args.step, args.retract, z_of_layer, args.connect)
    if len(pts) < 2:
        sys.exit('没生成任何刀路点：检查模型是否在切片范围内')
    n_print = int(np.sum(pts[:, 3] > 0.5))
    L = np.linalg.norm(np.diff(pts[:, :3], axis=0), axis=1)
    print('刀路 : %d 点（打印 %d / 空走 %d）' % (len(pts), n_print, len(pts) - n_print))
    print('长度 : 合计 %.1f mm，其中打印 %.1f mm'
          % (L.sum(), L[pts[1:, 3] > 0.5].sum()))

    name = args.name or re_safe(os.path.splitext(os.path.basename(args.stl))[0])
    if args.dry_run or not args.out:
        print('\n[dry-run] 未写文件')
        return
    txt = emit_krl(name, pts, args, nl, n_loop_total)
    os.makedirs(os.path.dirname(os.path.abspath(args.out)) or '.', exist_ok=True)
    open(args.out, 'w', encoding='gbk', errors='replace', newline='\r\n').write(txt)
    print('\n写出 : %s  (%.2f MB)' % (args.out, os.path.getsize(args.out) / 1e6))

    if args.csv:
        here = os.path.dirname(os.path.abspath(__file__))
        cand = [os.path.normpath(os.path.join(here, '..', 'ik', 'src2csv.py')),
                os.path.normpath(os.path.join(here, 'src2csv.py'))]
        s2c = args.src2csv or next((c for c in cand if os.path.exists(c)), cand[0])
        if not os.path.exists(s2c):
            sys.exit('找不到 src2csv.py：%s' % s2c)
        cmd = [sys.executable, s2c, '--src', args.out, '--out', args.csv]
        if abs(args.abc[0] - DEF_ABC[0]) > 1e-9 or abs(args.abc[1] - DEF_ABC[1]) > 1e-9:
            print('提示: src2csv 用源程序里的 A,B,C 作为姿态，已自动从 .src 读取')
        print('\n>>> 调用 src2csv 逆解 …')
        import subprocess
        rc = subprocess.call(cmd)
        sys.exit(rc)


def re_safe(s):
    """KRL 程序名只允许 ASCII 标识符；中文等替换成下划线，全空则给 PART"""
    out = ''.join(c if (c.isascii() and (c.isalnum() or c == '_')) else '_' for c in s)
    out = out.strip('_') or 'PART'
    if out[0].isdigit():
        out = 'P_' + out
    return out[:40]


if __name__ == '__main__':
    main()
