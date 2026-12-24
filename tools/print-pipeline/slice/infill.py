# -*- coding: utf-8 -*-
"""
infill.py —— 切片填充路径策略模块（替换 stl2src.py 里 raster_fill 那一层）
=========================================================================

接口（与《插件接口规格.md》一致）
---------------------------------
    generate(layer_loops, layer_segs, cfg, layer_index=0, total_layers=1)
        -> list[np.ndarray(k, 2)]      # 若干条待打印折线，顺序即打印顺序

五种策略
--------
    line        单向平行线：每条扫描线都从同一侧起刀（同向），段间由调用方抬刀/直连
    zigzag      之字形：= 现有 raster_fill 的逐段输出（同一条扫描线方向交替），**逐点等价**
    grid        网格：先按 angle 扫一遍，再按 angle+90 扫一遍（两遍分开，绝不在一条路径里
                90° 来回折返——浆料不能反复碾压）
    concentric  同心轮廓：对截面做"向内腐蚀"，取等距等值线（marching squares），天然支持
                带孔/多连通，且腐蚀到窄处会自动消失（退化保护）；最后一圈留下的核心残料
                用一遍单向直线补掉（gap fill，与 Slic3r/PrusaSlicer 同法）
    honeycomb   蜂窝：正六边形网格（每格单独一圈，相邻格留 gap=spacing，每条边只打一次），
                与区域求交、按 margin 内缩，再按"转角最小"串成尽量长的折线；核心残料同样补扫

工艺假设（选型依据）
--------------------
    * 三轴、喷嘴竖直向下；带宽 ~1.5 mm、层高 0.2 mm
    * spacing_mm 默认 1.2（≈ 带宽 80%，有搭接）
    * 只依赖 numpy + 标准库；无网络、无第三方包
    * 宽度 < 2*margin 的细分支不做填充（由周长环负责，再填就是同一处反复碾压）

cfg 键（HTML 界面产出一致的键）
-------------------------------
    type            str    "line"    策略名
    spacing_mm      float  1.2       相邻路径间距（有效值 = spacing_mm / density）
    angle_deg       float  0.0       第一层走向
    per_layer_deg   float  0.0       每层额外旋转（90 = 逐层交替；concentric 只影响补扫方向）
    margin_mm       float  0.65      路径离边界的内缩（≈ 带宽/2 - 0.1）
    density         float  1.0       线条密度系数（>1 更密）
    （额外可选，仅供自测/统计，不影响几何）
    bead_mm         float  1.5       带宽，覆盖率/残料补扫用
    connect_mm      float  2.0       段间直连阈值，抬刀次数估计用

坐标约定：mm、Z 向上、右手系；本模块只处理 XY，Z 由调用方按层号给。
"""

import math
import warnings

import numpy as np

__all__ = ["generate", "STRATEGIES", "DEFAULTS"]

#: UI / CLI 可枚举的策略名
STRATEGIES = ["line", "grid", "concentric", "honeycomb", "zigzag"]

#: cfg 默认值（与接口规格一致；改动会直接影响老用法）
DEFAULTS = {
    "type": "line",
    "spacing_mm": 1.2,
    "angle_deg": 0.0,
    "per_layer_deg": 0.0,
    "margin_mm": 0.65,
    "density": 1.0,
}

#: 兼容别名（老参数名/口头叫法）
_TYPE_ALIAS = {
    "lines": "line",
    "raster": "zigzag",
    "serpentine": "zigzag",
    "offset": "concentric",
    "contour": "concentric",
    "hex": "honeycomb",
    "hexagon": "honeycomb",
}

#: 仅在自测/统计里用到的额外默认值
EXTRA_DEFAULTS = {"bead_mm": 1.5, "connect_mm": 2.0}

#: 蜂窝六边形边长 = spacing * 本系数（1.0 = 边长与间距同量级；调小更密）
_HEX_SIDE = 1.0



# =====================================================================
# 0. 基础小工具
# =====================================================================
def _rot2(p, ang):
    """绕原点旋转 ang 弧度（p 可以是 (2,) 或 (k,2)）。"""
    c, s = math.cos(ang), math.sin(ang)
    p = np.asarray(p, dtype=float)
    if p.ndim == 1:
        return np.array([p[0] * c - p[1] * s, p[0] * s + p[1] * c])
    return np.column_stack([p[:, 0] * c - p[:, 1] * s,
                            p[:, 0] * s + p[:, 1] * c])


def _bounds(segs):
    """线段集合的 XY 包围盒 (xmin, ymin, xmax, ymax)。"""
    p = np.asarray(segs, dtype=float).reshape(-1, 2)
    return (float(p[:, 0].min()), float(p[:, 1].min()),
            float(p[:, 0].max()), float(p[:, 1].max()))


def _poly_area(p):
    """多边形有向面积（闭合环用；最后一点可与第一点重合）。"""
    p = np.asarray(p, dtype=float)
    if len(p) < 3:
        return 0.0
    x, y = p[:, 0], p[:, 1]
    return 0.5 * float(np.sum(x * np.roll(y, -1) - np.roll(x, -1) * y))


def _norm_cfg(cfg):
    """补齐默认值、归一化策略名、把密度换算成有效间距。"""
    c = dict(DEFAULTS)
    if cfg:
        for k in DEFAULTS:
            if k in cfg and cfg[k] is not None:
                c[k] = cfg[k]
        t = cfg.get("type", cfg.get("strategy"))
        if t is not None:
            c["type"] = t
    t = str(c.get("type", "line")).strip().lower()
    t = _TYPE_ALIAS.get(t, t)
    if t not in STRATEGIES:
        warnings.warn("infill: 未知策略 %r，回退到 zigzag" % (c.get("type"),))
        t = "zigzag"
    c["type"] = t
    c["spacing_mm"] = float(c["spacing_mm"])
    c["angle_deg"] = float(c["angle_deg"])
    c["per_layer_deg"] = float(c["per_layer_deg"])
    c["margin_mm"] = max(0.0, float(c["margin_mm"]))
    c["density"] = max(0.2, float(c["density"]))
    for k, v in EXTRA_DEFAULTS.items():
        c[k] = float(v)
        if cfg and cfg.get(k) is not None:
            c[k] = float(cfg[k])
    return c


def _as_segs(layer_segs, layer_loops):
    """取该层的边界线段；layer_segs 为空时退回用闭合轮廓拼（容错）。"""
    if layer_segs is not None:
        s = np.asarray(layer_segs, dtype=float)
        if s.size:
            s = s.reshape(-1, 2, 2)
            keep = np.linalg.norm(s[:, 1] - s[:, 0], axis=1) > 1e-12
            s = s[keep]
            if len(s):
                return s
    out = []
    for lp in (layer_loops or []):
        p = np.asarray(lp, dtype=float)
        if len(p) < 2:
            continue
        for i in range(len(p) - 1):
            if np.linalg.norm(p[i + 1] - p[i]) > 1e-12:
                out.append([p[i], p[i + 1]])
        if np.linalg.norm(p[0] - p[-1]) > 1e-12:
            out.append([p[-1], p[0]])
    if not out:
        return np.zeros((0, 2, 2))
    return np.asarray(out, dtype=float)


# =====================================================================
# 1. 光栅类（line / zigzag / grid）—— 与旧 raster_fill 同一套扫描线
# =====================================================================
def _scan_segments(segs, spacing, angle_deg, margin):
    """生成扫描线，返回"世界坐标"的 [(2,2) ndarray, ...]，按扫描顺序排列。

    逐行对应 stl2src.raster_fill 的几何：每条扫描线取与边界的偶奇交点，
    两侧各内缩 margin；扫描线间距 spacing；角度 angle_deg。
    """
    if len(segs) == 0 or spacing <= 0:
        return []
    ang = math.radians(angle_deg)
    S = _rot2(segs.reshape(-1, 2), -ang).reshape(-1, 2, 2)
    ymin, ymax = float(S[:, :, 1].min()), float(S[:, :, 1].max())
    if ymax - ymin <= spacing:
        # 比一条扫描线还薄：取中线（与旧实现一致，此时不内缩）
        ys = np.array([(ymin + ymax) / 2.0])
    else:
        n = int(math.floor((ymax - ymin) / spacing))
        k = np.arange(n + 1) + 0.5
        ys = ymin + k * spacing
        ys = ys[(ys > ymin) & (ys < ymax)]
    out = []
    y1 = S[:, 0, 1]
    y2 = S[:, 1, 1]
    for y in ys:
        m = (y1 > y) != (y2 > y)
        if not m.any():
            continue
        x1 = S[m, 0, 0]
        x2 = S[m, 1, 0]
        t = (y - y1[m]) / (y2[m] - y1[m])
        xs = np.sort(x1 + (x2 - x1) * t)
        for i in range(0, len(xs) - 1, 2):
            a, b = float(xs[i]), float(xs[i + 1])
            if b - a < 1e-6:
                continue
            if margin > 0:
                a += margin
                b -= margin
                if b - a < 1e-6:
                    continue
            out.append(_rot2(np.array([[a, y], [b, y]], dtype=float), ang))
    return out


def _zigzag(segs, spacing, angle_deg, margin):
    """之字形：扫描线方向逐条交替（= 旧 raster_fill 的输出，逐段一致）。"""
    out = []
    for i, s in enumerate(_scan_segments(segs, spacing, angle_deg, margin)):
        out.append(s[::-1] if (i % 2) else s)
    return out


def _line(segs, spacing, angle_deg, margin):
    """单向平行线：每条扫描线都从 a 端（旋转系里的 +x 侧）起刀。"""
    return _scan_segments(segs, spacing, angle_deg, margin)


def _grid(segs, spacing, angle_deg, margin):
    """网格：两个方向各扫一遍（两遍分开，第二遍整体排在后面）。"""
    a = _zigzag(segs, spacing, angle_deg, margin)
    b = _zigzag(segs, spacing, angle_deg + 90.0, margin)
    # 让第二遍从离第一遍终点更近的那一端开始（少一次空走；不改变"两遍"语义）
    if a and b:
        end = a[-1][-1]
        if (np.linalg.norm(b[0][0] - end) >
                np.linalg.norm(b[-1][-1] - end)):
            b = [s[::-1] for s in reversed(b)]
    return a + b


# =====================================================================
# 2. 区域判定 / 距离场（concentric 与 honeycomb 共用）
# =====================================================================
def _inside_points(P, segs):
    """偶奇规则判断点是否在截面内（P: (n,2) -> (n,) bool）。"""
    P = np.asarray(P, dtype=float).reshape(-1, 2)
    n = len(P)
    if n == 0 or len(segs) == 0:
        return np.zeros(n, dtype=bool)
    A = segs[:, 0]
    B = segs[:, 1]
    y1, y2 = A[:, 1], B[:, 1]
    x1, x2 = A[:, 0], B[:, 0]
    out = np.zeros(n, dtype=bool)
    chunk = max(256, int(2_000_000 // max(1, len(segs))))
    for i0 in range(0, n, chunk):
        p = P[i0:i0 + chunk]
        py = p[:, 1:2]
        m = (y1[None, :] > py) != (y2[None, :] > py)
        dy = np.where(m, y2[None, :] - y1[None, :], 1.0)
        t = (py - y1[None, :]) / dy
        xc = x1[None, :] + (x2[None, :] - x1[None, :]) * t
        out[i0:i0 + chunk] = ((xc < p[:, 0:1]) & m).sum(axis=1) % 2 == 1
    return out


def _min_dist_points(P, segs, chunk=64):
    """点集到线段集合的最短距离（无符号）。"""
    P = np.asarray(P, dtype=float).reshape(-1, 2)
    n = len(P)
    best = np.full(n, np.inf, dtype=float)
    if n == 0 or len(segs) == 0:
        return best
    A = segs[:, 0]
    AB = segs[:, 1] - segs[:, 0]
    L2 = np.einsum("ij,ij->i", AB, AB)
    L2 = np.where(L2 > 1e-18, L2, 1e-18)
    for i0 in range(0, len(segs), chunk):
        a = A[i0:i0 + chunk]
        ab = AB[i0:i0 + chunk]
        l2 = L2[i0:i0 + chunk]
        AP = P[:, None, :] - a[None, :, :]              # (n,c,2)
        t = np.einsum("nci,ci->nc", AP, ab) / l2[None, :]
        np.clip(t, 0.0, 1.0, out=t)
        dx = AP[:, :, 0] - t * ab[None, :, 0]
        dy = AP[:, :, 1] - t * ab[None, :, 1]
        d = np.sqrt(dx * dx + dy * dy)
        best = np.minimum(best, d.min(axis=1))
    return best


def _valid_points(P, segs, margin):
    """点是否在"向内缩 margin"后的区域里。"""
    P = np.asarray(P, dtype=float).reshape(-1, 2)
    if len(P) == 0:
        return np.zeros(0, dtype=bool)
    ok = _inside_points(P, segs)
    if margin > 0:
        ok &= _min_dist_points(P, segs) >= (margin - 1e-9)
    return ok


def _auto_cell(segs, spacing, budget=3.0e7):
    """选一个既够细又不炸内存的栅格边长。"""
    h = min(0.35, max(0.15, spacing / 4.0))
    xmin, ymin, xmax, ymax = _bounds(segs)
    for _ in range(8):
        nx = int(math.ceil((xmax - xmin + 4 * h) / h)) + 1
        ny = int(math.ceil((ymax - ymin + 4 * h) / h)) + 1
        if nx * ny * max(1, len(segs)) <= budget and nx * ny <= 2.0e6:
            break
        h *= 1.5
    return h


# ---------------------------------------------------------------------
# 边界简化：扫描/加密网格切出来的一层可能有上万个碎段，
# 直接建距离场会慢到没法用。这里先按端点把线段缝成环，再做 RDP 抽稀。
# 只给 concentric / honeycomb 用；line/zigzag/grid 仍用原始 segs，
# 保证 zigzag 与旧 raster_fill 逐点等价。
# ---------------------------------------------------------------------
def _rdp(p, tol):
    """Douglas-Peucker 折线简化（闭合环首尾相同也能用）。"""
    p = np.asarray(p, dtype=float)
    n = len(p)
    if n < 4 or tol <= 0:
        return p
    keep = np.zeros(n, dtype=bool)
    keep[0] = keep[-1] = True
    stack = [(0, n - 1)]
    while stack:
        i0, i1 = stack.pop()
        if i1 - i0 < 2:
            continue
        a, b = p[i0], p[i1]
        ab = b - a
        L = float(np.linalg.norm(ab))
        seg = p[i0 + 1:i1]
        if L < 1e-12:
            d = np.linalg.norm(seg - a, axis=1)
        else:
            t = ((seg - a) @ ab) / (L * L)
            d = np.linalg.norm(seg - (a + t[:, None] * ab), axis=1)
        k = int(np.argmax(d))
        if d[k] > tol:
            m = i0 + 1 + k
            keep[m] = True
            stack.append((i0, m))
            stack.append((m, i1))
    return p[keep]


def _simplify_boundary(segs, spacing):
    """段数很多时：缝环 + 抽稀，误差 <= min(0.05, spacing*0.05) mm。"""
    if len(segs) <= 300:
        return segs
    loops = _stitch_segments(segs, tol=1e-3)
    used = sum(max(0, len(lp) - 1) for lp in loops)
    if used < 0.85 * len(segs):        # 缝不起来（破面等）就不冒险
        return segs
    tol = min(0.05, 0.05 * spacing)
    out = []
    for lp in loops:
        s = _rdp(lp, tol)
        if len(s) < 2:
            continue
        for i in range(len(s) - 1):
            if np.linalg.norm(s[i + 1] - s[i]) > 1e-9:
                out.append([s[i], s[i + 1]])
    if not out:
        return segs
    return np.asarray(out, dtype=float)


def _sdf_grid(segs, h):
    """有符号距离场：内部为正（到边界距离），外部为负。"""
    xmin, ymin, xmax, ymax = _bounds(segs)
    xmin -= 2 * h
    ymin -= 2 * h
    xmax += 2 * h
    ymax += 2 * h
    nx = int(math.ceil((xmax - xmin) / h)) + 1
    ny = int(math.ceil((ymax - ymin) / h)) + 1
    xs = xmin + h * np.arange(nx)
    ys = ymin + h * np.arange(ny)
    XX, YY = np.meshgrid(xs, ys)
    P = np.column_stack([XX.ravel(), YY.ravel()])
    d = _min_dist_points(P, segs)
    ins = _inside_points(P, segs)
    phi = np.where(ins, d, -d).reshape(ny, nx)
    return xs, ys, phi


# =====================================================================
# 3. Marching Squares（等值线）—— concentric 的几何内核
# =====================================================================
_MS_TABLE = {
    1: (("B", "L"),),
    2: (("B", "R"),),
    3: (("L", "R"),),
    4: (("R", "T"),),
    5: (("B", "L"), ("R", "T")),      # 鞍点，按中心值再判
    6: (("B", "T"),),
    7: (("L", "T"),),
    8: (("L", "T"),),
    9: (("B", "T"),),
    10: (("B", "L"), ("R", "T")),     # 鞍点
    11: (("R", "T"),),
    12: (("L", "R"),),
    13: (("B", "R"),),
    14: (("B", "L"),),
}


def _edge_interp(fa, fb, va, vb):
    """线性插值出 fa/fb 的零交叉点（fa、fb 形状相同）。"""
    den = fa - fb
    t = np.divide(fa, den, out=np.full_like(fa, 0.5), where=(den != 0))
    # 只有"确实跨越 0"的边才会被 marching-squares 用到（t∈[0,1]）；
    # 不跨越的边算出来可能很离谱，夹一下避免 inf/NaN 流进拼接。
    np.clip(t, -1e3, 1e3, out=t)
    return va + (vb - va) * t


def _march_squares(phi, xs, ys, level):
    """在 phi == level 处抽等值线，返回 [(k,2) ndarray, ...]（多为闭合环）。"""
    f = phi - level
    ny, nx = f.shape
    if ny < 2 or nx < 2:
        return []
    ins = f > 0.0
    # 角点编号：0=左下、1=右下、2=右上、3=左上（与 _MS_TABLE 的 B/R/T/L 对应）
    f00 = f[:-1, :-1]
    f10 = f[:-1, 1:]
    f11 = f[1:, 1:]
    f01 = f[1:, :-1]
    case = (ins[:-1, :-1].astype(np.uint8)
            | (ins[:-1, 1:].astype(np.uint8) << 1)
            | (ins[1:, 1:].astype(np.uint8) << 2)
            | (ins[1:, :-1].astype(np.uint8) << 3))
    shape = f00.shape
    xa = np.broadcast_to(xs[:-1][None, :], shape)
    xb = np.broadcast_to(xs[1:][None, :], shape)
    ya = np.broadcast_to(ys[:-1][:, None], shape)
    yb = np.broadcast_to(ys[1:][:, None], shape)
    E = {
        # 下边：c00 -> c10（横轴插值）
        "B": np.stack([_edge_interp(f00, f10, xa, xb), ya], axis=-1),
        # 右边：c10 -> c11（纵轴插值）
        "R": np.stack([xb, _edge_interp(f10, f11, ya, yb)], axis=-1),
        # 上边：c01 -> c11（横轴插值）
        "T": np.stack([_edge_interp(f01, f11, xa, xb), yb], axis=-1),
        # 左边：c00 -> c01（纵轴插值）
        "L": np.stack([xa, _edge_interp(f00, f01, ya, yb)], axis=-1),
    }
    fc = 0.25 * (f00 + f10 + f11 + f01)
    center_in = fc > 0.0

    segs = []
    masks = {}
    for c, pairs in _MS_TABLE.items():
        masks[c] = (case == c)
    for c, pairs in _MS_TABLE.items():
        m = masks[c]
        if not m.any():
            continue
        if c == 5:
            # 对角两个在里面：中心在内 -> 连通（取另两条边），否则分开
            m1 = m & center_in
            m2 = m & (~center_in)
            if m1.any():
                segs.append(np.stack([E["B"][m1], E["R"][m1]], axis=1))
                segs.append(np.stack([E["T"][m1], E["L"][m1]], axis=1))
            if m2.any():
                segs.append(np.stack([E["B"][m2], E["L"][m2]], axis=1))
                segs.append(np.stack([E["R"][m2], E["T"][m2]], axis=1))
            continue
        if c == 10:
            m1 = m & center_in
            m2 = m & (~center_in)
            if m1.any():
                segs.append(np.stack([E["B"][m1], E["L"][m1]], axis=1))
                segs.append(np.stack([E["R"][m1], E["T"][m1]], axis=1))
            if m2.any():
                segs.append(np.stack([E["B"][m2], E["R"][m2]], axis=1))
                segs.append(np.stack([E["T"][m2], E["L"][m2]], axis=1))
            continue
        for (e1, e2) in pairs:
            segs.append(np.stack([E[e1][m], E[e2][m]], axis=1))
    if not segs:
        return []
    allseg = np.concatenate(segs, axis=0)
    # 丢掉零长短段（角点恰好落在等值面上时会出现）
    ln = np.linalg.norm(allseg[:, 1] - allseg[:, 0], axis=1)
    allseg = allseg[ln > 1e-12]
    if len(allseg) == 0:
        return []
    return _stitch_segments(allseg)


def _stitch_segments(segarr, tol=1e-6):
    """把首尾相接的线段拼成折线（等值线闭合环）。"""
    m = len(segarr)
    q = np.round(segarr / tol).astype(np.int64)
    ends = {}
    for i in range(m):
        ends.setdefault((int(q[i, 0, 0]), int(q[i, 0, 1])), []).append((i, 0))
        ends.setdefault((int(q[i, 1, 0]), int(q[i, 1, 1])), []).append((i, 1))
    used = np.zeros(m, dtype=bool)
    out = []
    for i0 in range(m):
        if used[i0]:
            continue
        used[i0] = True
        a0 = (int(q[i0, 0, 0]), int(q[i0, 0, 1]))
        pts = [segarr[i0, 0], segarr[i0, 1]]
        cur = (int(q[i0, 1, 0]), int(q[i0, 1, 1]))
        while True:
            nxt = None
            for (j, e) in ends.get(cur, []):
                if not used[j]:
                    nxt = (j, e)
                    break
            if nxt is None:
                break
            j, e = nxt
            used[j] = True
            pts.append(segarr[j, 1] if e == 0 else segarr[j, 0])
            cur = ((int(q[j, 1, 0]), int(q[j, 1, 1])) if e == 0
                   else (int(q[j, 0, 0]), int(q[j, 0, 1])))
            if cur == a0:
                break
        if len(pts) >= 3:
            out.append(np.asarray(pts, dtype=float))
    return out


# =====================================================================
# 4. concentric：等距向内偏移
# =====================================================================
def _path_segments(paths):
    """折线列表 -> (m,2,2) 线段数组。"""
    ps = [np.asarray(p, float) for p in paths if len(p) >= 2]
    if not ps:
        return np.zeros((0, 2, 2))
    return np.concatenate([np.stack([p[:-1], p[1:]], axis=1) for p in ps], axis=0)


def _sample_scalar(xs, ys, F, P):
    """双线性采样网格标量场（出界取边缘值）。"""
    P = np.asarray(P, dtype=float).reshape(-1, 2)
    nx, ny = len(xs), len(ys)
    if nx < 2 or ny < 2:
        return np.full(len(P), float(F[0, 0]))
    hx = (xs[-1] - xs[0]) / (nx - 1)
    hy = (ys[-1] - ys[0]) / (ny - 1)
    fx = np.clip((P[:, 0] - xs[0]) / hx, 0.0, nx - 1 - 1e-9)
    fy = np.clip((P[:, 1] - ys[0]) / hy, 0.0, ny - 1 - 1e-9)
    i0 = fx.astype(np.int64)
    j0 = fy.astype(np.int64)
    wx = fx - i0
    wy = fy - j0
    i1 = np.minimum(i0 + 1, nx - 1)
    j1 = np.minimum(j0 + 1, ny - 1)
    return (F[j0, i0] * (1 - wx) * (1 - wy) + F[j0, i1] * wx * (1 - wy)
            + F[j1, i0] * (1 - wx) * wy + F[j1, i1] * wx * wy)


def _residual_fill(segs, paths, spacing, margin, bead, angle_deg=0.0, field=None):
    """残料补扫（gap fill）：区域内"离已有路径超过 ~半带宽"的核心残料补一遍单向直线。

    只补 phi > margin 的核心残料——宽度小于 2*margin 的细分支由周长环负责，
    再往里塞一条会变成同一处反复碾压。这是 Slic3r/PrusaSlicer 的常规做法。
    """
    if not paths:
        return []
    # 算距离前先抽稀路径（0.05 mm 误差，对 0.675 的判定可以忽略），否则太慢
    pseg = _path_segments([_rdp(np.asarray(p, dtype=float), 0.05) for p in paths])
    if len(pseg) == 0:
        return []
    if field is None:
        field = _sdf_grid(segs, _auto_cell(segs, spacing))
    xs, ys, phi = field
    XX, YY = np.meshgrid(xs, ys)
    P0 = np.column_stack([XX.ravel(), YY.ravel()])
    dpath = _min_dist_points(P0, pseg).reshape(phi.shape)
    half = 0.45 * bead

    def valid(P):
        P = np.asarray(P, dtype=float).reshape(-1, 2)
        return ((_sample_scalar(xs, ys, phi, P) > margin)
                & (_sample_scalar(xs, ys, dpath, P) >= half))

    ang = math.radians(angle_deg)
    c, s = math.cos(ang), math.sin(ang)
    u = np.array([c, s])
    n = np.array([-s, c])
    xmin, ymin, xmax, ymax = _bounds(segs)
    corners = np.array([[xmin, ymin], [xmax, ymin], [xmax, ymax], [xmin, ymax]])
    su = corners @ u
    tv = corners @ n
    smin, smax = float(su.min()) - 1.0, float(su.max()) + 1.0
    tmin, tmax = float(tv.min()), float(tv.max())
    edges = []
    t = tmin + 0.5 * spacing
    while t < tmax:
        edges.append((u * smin + n * t, u * smax + n * t))
        t += spacing
    if not edges:
        return []
    clipped = _clip_edges(edges, valid, sample_step=max(0.2, spacing * 0.25))
    by_line = {}
    for i, pc in clipped:
        by_line.setdefault(i, []).append(pc)
    out = []
    for i in sorted(by_line):
        ps = by_line[i]
        if i % 2:                       # 蛇形，少空走
            ps = [p[::-1] for p in reversed(ps)]
        out.extend(ps)
    return out


def _concentric(segs, spacing, margin, bead=1.5, angle_deg=0.0):
    """从边界内缩 margin 起，每隔 spacing 取一条等距线，直到最深处；再补核心残料。"""
    h = _auto_cell(segs, spacing)
    field = _sdf_grid(segs, h)
    xs, ys, phi = field
    dmax = float(phi.max())
    if dmax <= margin + 1e-6:
        return []
    # 环最小面积阈值：小于 ~2 个栅格见方视为数值毛刺
    min_area = max(1e-6, 4.0 * h * h)
    rings = []
    level = margin
    nlev = 0
    while level < dmax - 1e-6 and nlev < 500:
        for lp in _march_squares(phi, xs, ys, level):
            if len(lp) < 4:
                continue
            if abs(_poly_area(lp)) < min_area:
                continue
            rings.append(lp)
        level += spacing
        nlev += 1
    out = _order_chains(rings)
    out = out + _residual_fill(segs, out, spacing, margin, bead, angle_deg, field)
    return out


# =====================================================================
# 5. honeycomb：正六边形网格 ∩ 区域
# =====================================================================
def _hex_edges(segs, s, gap):
    """铺一张正六边形（平顶）网格，返回它的所有边 [(a,b), ...]。

    边长为 s；相邻格子（平行边之间）留 gap。格子与格子是分开的，
    每条边只属于一个格子——所以每条边只打一次，不会重复碾压。
    """
    xmin, ymin, xmax, ymax = _bounds(segs)
    s2 = s + gap / math.sqrt(3.0)          # "领地"六边形边长（格子中心间距由它定）
    dx = 1.5 * s2
    dy = math.sqrt(3.0) * s2
    pad = 2.0 * s
    i0 = int(math.floor((xmin - pad) / dx))
    i1 = int(math.ceil((xmax + pad) / dx))
    j0 = int(math.floor((ymin - pad) / dy))
    j1 = int(math.ceil((ymax + pad) / dy))
    ang = np.deg2rad(np.arange(6) * 60.0)
    vx = s * np.cos(ang)
    vy = s * np.sin(ang)
    edges = []
    for i in range(i0, i1 + 1):
        cx = i * dx
        off = 0.5 * dy if (i % 2) else 0.0
        for j in range(j0, j1 + 1):
            cy = j * dy + off
            v = np.column_stack([cx + vx, cy + vy])
            for k in range(6):
                edges.append((v[k], v[(k + 1) % 6]))
    return edges


def _clip_edges(edges, valid_fn, sample_step=0.15):
    """把每条直线边裁到 valid_fn(点集) 为真的部分。

    返回 [(edge_index, (2,2) ndarray), ...]，按传入边的顺序。
    做法：沿边等距采样 -> 找连续有效段 -> 段两端各二分细化 12 次。
    """
    if not edges:
        return []
    A = np.asarray([e[0] for e in edges], dtype=float)
    B = np.asarray([e[1] for e in edges], dtype=float)
    L = np.linalg.norm(B - A, axis=1)
    step = max(1e-3, float(sample_step))
    K = max(2, int(math.ceil(float(L.max()) / step)))
    ts = np.linspace(0.0, 1.0, K + 1)
    P = (A[:, None, :] + ts[None, :, None] * (B - A)[:, None, :])
    ok = np.asarray(valid_fn(P.reshape(-1, 2)), dtype=bool).reshape(len(edges), K + 1)

    runs = []      # [edge_idx, t0, t1]
    jobs = []      # (edge_idx, t_lo, t_hi, mode, run_idx, which)
    for i in range(len(edges)):
        row = ok[i]
        if not row.any():
            continue
        idx = np.flatnonzero(row)
        splits = np.flatnonzero(np.diff(idx) > 1)
        starts = np.concatenate([[idx[0]], idx[splits + 1]])
        ends = np.concatenate([idx[splits], [idx[-1]]])
        for a_i, b_i in zip(starts, ends):
            ri = len(runs)
            runs.append([i, float(ts[a_i]), float(ts[b_i])])
            if a_i > 0:
                jobs.append((i, float(ts[a_i - 1]), float(ts[a_i]), 0, ri, 0))
            if b_i < K:
                jobs.append((i, float(ts[b_i]), float(ts[b_i + 1]), 1, ri, 1))

    if jobs:
        je = np.asarray([j[0] for j in jobs], dtype=np.int64)
        tlo = np.asarray([j[1] for j in jobs], dtype=float)
        thi = np.asarray([j[2] for j in jobs], dtype=float)
        mode = np.asarray([j[3] for j in jobs], dtype=int)
        for _ in range(12):
            tm = 0.5 * (tlo + thi)
            Pm = A[je] + tm[:, None] * (B[je] - A[je])
            vm = np.asarray(valid_fn(Pm), dtype=bool)
            lo_valid = (mode == 1)          # mode1: lo 有效、hi 无效
            tlo = np.where(lo_valid, np.where(vm, tm, tlo), np.where(vm, tlo, tm))
            thi = np.where(lo_valid, np.where(vm, thi, tm), np.where(vm, tm, thi))
        for (t_lo, t_hi, ri, wh) in zip(tlo, thi,
                                        [j[4] for j in jobs],
                                        [j[5] for j in jobs]):
            runs[ri][1 + wh] = 0.5 * (float(t_lo) + float(t_hi))
    out = []
    for i, t0, t1 in runs:
        if t1 - t0 <= 1e-9:
            continue
        a = A[i] + t0 * (B[i] - A[i])
        b = A[i] + t1 * (B[i] - A[i])
        if np.linalg.norm(b - a) > 1e-6:
            out.append((i, np.array([a, b], dtype=float)))
    return out


def _chain_pieces(pieces, tol=1e-6):
    """把小段按端点相接串成尽量长的折线；分叉处优先"直行"（转角最小）。"""
    if not pieces:
        return []
    n = len(pieces)
    P = [np.asarray(p, dtype=float) for p in pieces]

    def key(p):
        return (int(round(float(p[0]) / tol)), int(round(float(p[1]) / tol)))

    ends = {}
    for i, pc in enumerate(P):
        ends.setdefault(key(pc[0]), []).append((i, 0))
        ends.setdefault(key(pc[-1]), []).append((i, 1))
    used = np.zeros(n, dtype=bool)
    # 先从"自由端"（度为 1）开始，能把边界处的碎段先串起来
    order = sorted(range(n), key=lambda i: (min(len(ends[key(P[i][0])]),
                                                len(ends[key(P[i][1])])), i))
    out = []
    for i0 in order:
        if used[i0]:
            continue
        e0 = 0
        if len(ends[key(P[i0][0])]) > len(ends[key(P[i0][1])]):
            e0 = 1
        pts = [P[i0][0], P[i0][1]] if e0 == 0 else [P[i0][1], P[i0][0]]
        used[i0] = True
        start_key = key(pts[0])
        last_dir = pts[-1] - pts[-2]
        while True:
            cur = key(pts[-1])
            cands = [(j, e) for (j, e) in ends.get(cur, []) if not used[j]]
            if not cands:
                break
            best = cands[0]
            best_cos = -2.0
            nl = float(np.linalg.norm(last_dir)) + 1e-12
            for (j, e) in cands:
                q = P[j][1] if e == 0 else P[j][0]
                v = q - pts[-1]
                nv = float(np.linalg.norm(v)) + 1e-12
                cos = float(np.dot(v, last_dir)) / (nv * nl)
                if cos > best_cos:
                    best_cos = cos
                    best = (j, e)
            j, e = best
            used[j] = True
            q0, q1 = P[j][0], P[j][1]
            if e == 1:
                q0, q1 = q1, q0
            pts.append(q1)
            last_dir = q1 - pts[-2]
            if key(pts[-1]) == start_key:
                break
        out.append(np.asarray(pts, dtype=float))
    return out


def _order_chains(chains):
    """按空间邻近排序（大轮廓优先），闭环转到离上一个终点最近的顶点起刀。"""
    if not chains:
        return []
    chains = [np.asarray(c, dtype=float) for c in chains]
    rem = list(range(len(chains)))
    out = []
    cur = None
    while rem:
        if cur is None:
            idx = max(rem, key=lambda i: abs(_poly_area(chains[i])))
        else:
            best = None
            for i in rem:
                d = float(np.min(np.linalg.norm(chains[i] - cur, axis=1)))
                if best is None or d < best[0]:
                    best = (d, i)
            idx = best[1]
        ch = chains[idx]
        rem.remove(idx)
        if len(ch) >= 3 and np.linalg.norm(ch[0] - ch[-1]) < 1e-6:
            body = ch[:-1]
            k = int(np.argmin(np.linalg.norm(body - cur, axis=1))) if cur is not None else 0
            body = np.roll(body, -k, axis=0)
            ch = np.vstack([body, body[:1]])
        elif cur is not None:
            if np.linalg.norm(ch[-1] - cur) < np.linalg.norm(ch[0] - cur):
                ch = ch[::-1]
        out.append(ch)
        cur = ch[-1]
    return out


def _honeycomb(segs, spacing, margin, angle_deg, bead=1.5):
    """蜂窝：六边形网格与区域求交，串成尽量长的路径，再补核心残料。"""
    s = spacing * _HEX_SIDE
    gap = spacing
    ang = math.radians(angle_deg)
    rotated = abs(angle_deg) > 1e-12
    S = _rot2(segs.reshape(-1, 2), -ang).reshape(-1, 2, 2) if rotated else segs
    edges = _hex_edges(S, s, gap)
    pieces = [pc for _, pc in _clip_edges(edges,
                                          lambda P: _valid_points(P, S, margin))]
    chains = _order_chains(_chain_pieces(pieces))
    chains = chains + _residual_fill(S, chains, spacing, margin, bead, 0.0)
    if rotated:
        chains = [_rot2(c, ang) for c in chains]
    return chains


# =====================================================================
# 6. 对外接口
# =====================================================================
def generate(layer_loops, layer_segs, cfg=None, layer_index=0, total_layers=1):
    """生成某一层的填充折线。

    layer_loops : list[np.ndarray(k,2)]  该层闭合多边形（外环与孔都在里面）
    layer_segs  : np.ndarray(m,2,2)      该层原始切片线段（偶奇规则可直接扫）
    cfg         : dict                   见模块头 DEFAULTS
    layer_index : int                    当前层号（用于 per_layer_deg）
    total_layers: int                    总层数（保留参数，当前未用于几何）

    返回        : list[np.ndarray(k,2)]  若干条待打印折线（顺序即打印顺序）
    """
    c = _norm_cfg(cfg)
    segs = _as_segs(layer_segs, layer_loops)
    if len(segs) == 0:
        return []
    # 有效间距：density 只改间距，不改别的参数
    spacing = c["spacing_mm"] / c["density"]
    if spacing <= 1e-6:
        return []
    ang = c["angle_deg"] + c["per_layer_deg"] * float(layer_index)
    margin = c["margin_mm"]
    t = c["type"]
    if t == "zigzag":
        return _zigzag(segs, spacing, ang, margin)
    if t == "line":
        return _line(segs, spacing, ang, margin)
    if t == "grid":
        return _grid(segs, spacing, ang, margin)
    # 下面两个要建距离场/做裁剪，段数太多时先抽稀（误差 <= 0.05 mm）
    if t in ("concentric", "honeycomb"):
        segs = _simplify_boundary(segs, spacing)
    bead = c["bead_mm"]
    if t == "concentric":
        return _concentric(segs, spacing, margin, bead, ang)
    if t == "honeycomb":
        return _honeycomb(segs, spacing, margin, ang, bead)
    raise ValueError("infill: 未知策略 %r" % (t,))


# =====================================================================
# 7. 自测（python infill.py）
# =====================================================================
#  下面的 STL 读取 / 切片 / 缝合是 stl2src.py 对应函数的只读副本，
#  仅为让 __main__ 自测能独立跑（不依赖仓库路径，也不写任何文件）。
def _t_read_stl(path):
    import os
    import struct
    with open(path, "rb") as f:
        head = f.read(84)
        if len(head) < 84:
            raise ValueError("文件太短")
        n = struct.unpack("<I", head[80:84])[0]
        size = os.path.getsize(path)
        if n > 0 and size == 84 + n * 50:
            raw = f.read(n * 50)
            data = np.frombuffer(raw, dtype=np.uint8).reshape(n, 50)
            return data[:, 12:48].copy().view("<f4").reshape(n, 3, 3).astype(float)
    txt = open(path, "r", encoding="utf-8", errors="ignore").read()
    vs = []
    for line in txt.splitlines():
        s = line.strip().lower()
        if s.startswith("vertex"):
            p = s.split()
            if len(p) >= 4:
                vs.append([float(p[1]), float(p[2]), float(p[3])])
    arr = np.array(vs, float)
    if len(arr) % 3:
        raise ValueError("ASCII STL 顶点数不是 3 的倍数")
    return arr.reshape(-1, 3, 3)


def _t_slice_z(tri, z):
    d = tri[:, :, 2] - z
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


def _t_stitch(segs, tol=1e-4):
    if len(segs) == 0:
        return []
    q = np.round(segs / tol).astype(np.int64)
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
            pts.append(segs[j][1] if end == 0 else segs[j][0])
            cur = tuple(q[j][1] if end == 0 else q[j][0])
            if cur == tuple(q[i0][0]):
                break
        if len(pts) >= 4:
            loops.append(np.array(pts))
    return loops


# 旧 raster_fill 的逐行副本（仅用于"zigzag 是否等价"的对照）
def _t_ref_raster_fill(segs, spacing, angle_deg=0.0, margin=0.0):
    if len(segs) == 0 or spacing <= 0:
        return []
    ang = math.radians(angle_deg)
    S = _rot2(segs.reshape(-1, 2), -ang).reshape(-1, 2, 2)
    ymin, ymax = S[:, :, 1].min(), S[:, :, 1].max()
    if ymax - ymin <= spacing:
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
    res = []
    flip = False
    for seg in out:
        pts = seg[::-1] if flip else seg
        res.append(_rot2(pts, ang))
        flip = not flip
    return res


def _poly_to_segs(poly):
    p = np.asarray(poly, float)
    return np.stack([p[:-1], p[1:]], axis=1)


def _rect_hole_layer(w=30.0, h=20.0, hole=8.0):
    """合成测试层：w×h 矩形 + 居中 hole×hole 方孔（带孔）。"""
    outer = np.array([[0, 0], [w, 0], [w, h], [0, h], [0, 0]], float)
    hx = (w - hole) / 2.0
    hy = (h - hole) / 2.0
    inner = np.array([[hx, hy], [hx, hy + hole],
                      [hx + hole, hy + hole], [hx + hole, hy], [hx, hy]], float)
    segs = np.concatenate([_poly_to_segs(outer), _poly_to_segs(inner)], axis=0)
    return [outer, inner], segs


# ---------------------------------------------------------------------
# 自测：统计 / 输出
# ---------------------------------------------------------------------
def _walk_stats(polys, connect=2.0):
    """路径条数 / 总长 / 段间行进 / 抬刀次数（与 build_path 的 connect 规则一致）。"""
    length = 0.0
    travel = 0.0
    lifts = 0
    prev = None
    n = 0
    for pc in polys:
        pc = np.asarray(pc, dtype=float)
        if len(pc) < 2:
            continue
        n += 1
        length += float(np.sum(np.linalg.norm(np.diff(pc, axis=0), axis=1)))
        if prev is not None:
            d = float(np.linalg.norm(pc[0] - prev))
            travel += d
            if d > connect:
                lifts += 1
        prev = pc[-1]
    return {"pieces": n, "length": length, "travel": travel, "lifts": lifts}


def _stats(polys, segs, bead=1.5, cell=0.25, connect=2.0, extra=None):
    """路径条数 / 总长 / 覆盖率 / 孔洞误覆盖 / 抬刀次数估计。

    extra 传"周长环"时，顺带算 填充+周长 的端到端覆盖率（主流程 contour=1 一定打）。
    """
    polys = [np.asarray(p, dtype=float) for p in polys if len(p) >= 2]
    if len(segs) > 2000:
        segs = _simplify_boundary(segs, 1.2)     # 自测统计也抽稀，否则太慢
    st = _walk_stats(polys, connect)
    xmin, ymin, xmax, ymax = _bounds(segs)
    pad = bead + cell
    xs = np.arange(xmin - pad, xmax + pad, cell)
    ys = np.arange(ymin - pad, ymax + pad, cell)
    XX, YY = np.meshgrid(xs, ys)
    P = np.column_stack([XX.ravel(), YY.ravel()])
    ins = _inside_points(P, segs)
    n_in = int(ins.sum())
    d_fill = np.full(len(P), np.inf)
    sf = _path_segments([_rdp(p, 0.03) for p in polys])
    if len(sf):
        d_fill = _min_dist_points(P, sf)
    cov = d_fill <= bead / 2.0
    st["coverage"] = float((cov & ins).sum()) / max(1, n_in)
    st["area"] = float(n_in) * cell * cell
    st["coverage_extra"] = None
    if extra:
        se = _path_segments([_rdp(np.asarray(e, dtype=float), 0.05) for e in extra])
        if len(se):
            d2 = np.minimum(d_fill, _min_dist_points(P, se))
            st["coverage_extra"] = (float(((d2 <= bead / 2.0) & ins).sum())
                                    / max(1, n_in))
    # 孔洞：离边界比半个带宽还远的"外面"点，一个都不该被覆盖
    db = _min_dist_points(P, segs)
    hole = (~ins) & (db > bead / 2.0 + cell)
    st["hole_bad"] = float((cov & hole).sum()) * cell * cell
    return st


def _fmt_row(name, st):
    ce = st.get("coverage_extra")
    s2 = ("%6.2f%%" % (100.0 * ce)) if ce is not None else "   --  "
    return ("  %-11s %5d  %9.1f  %7.2f%%  %s  %8.3f  %5d  %9.1f"
            % (name, st["pieces"], st["length"], 100.0 * st["coverage"],
               s2, st["hole_bad"], st["lifts"], st["travel"]))


_TBL_HEAD = ("  策略         条数   总长(mm)  覆盖率   +周长    孔洞mm²   抬刀  行进mm\n"
             "  " + "-" * 72)


def _run_layer(tag, loops, segs, cfg, cell=0.25):
    print("\n" + tag)
    print("  segs=%d loops=%d" % (len(segs), len(loops)))
    print(_TBL_HEAD)
    for name in STRATEGIES:
        c = dict(cfg)
        c["type"] = name
        st = _stats(generate(loops, segs, c), segs,
                    bead=cfg.get("bead_mm", 1.5), cell=cell, extra=loops)
        print(_fmt_row(name, st))


def _check_zigzag(loops, segs, cfg, label):
    """zigzag 与旧 raster_fill 的逐点一致性（5 个角度 × 3 个 margin）。"""
    worst = 0.0
    for ang in (0.0, 17.0, 33.0, 45.0, 90.0):
        for margin in (0.0, 0.65, 1.0):
            c = dict(cfg)
            c["type"] = "zigzag"
            c["angle_deg"] = ang
            c["margin_mm"] = margin
            a = generate(loops, segs, c)
            b = _t_ref_raster_fill(segs, c["spacing_mm"], ang, margin)
            if len(a) != len(b):
                print("  !! %s angle=%.0f margin=%.2f 段数不同: %d vs %d"
                      % (label, ang, margin, len(a), len(b)))
                return None
            for pa, pb in zip(a, b):
                if pa.shape != pb.shape:
                    print("  !! %s 形状不同" % label)
                    return None
                worst = max(worst, float(np.max(np.abs(pa - pb))))
    return worst


def _find_bio_layers(tri, n_probe=12):
    """沿 Z 探几层，挑 loop 数最多（带孔/复杂）且最靠近高度中部的一层。"""
    zmin = float(tri[:, :, 2].min())
    zmax = float(tri[:, :, 2].max())
    zmid = 0.5 * (zmin + zmax)
    cands = []
    for i in range(n_probe):
        z = zmin + (i + 0.5) * (zmax - zmin) / n_probe
        segs = _t_slice_z(tri, z)
        loops = _t_stitch(segs)
        cands.append((len(loops), len(segs), z, i))
    best_loops = max(c[0] for c in cands)
    best = min([c for c in cands if c[0] == best_loops],
               key=lambda c: abs(c[2] - zmid))
    return (best[0], best[1]), best[2], best[3]


def _main():
    import os
    import time
    t0 = time.time()
    print("=" * 78)
    print("infill.py 自测   numpy %s   spacing=%.2f margin=%.2f bead=%.1f"
          % (np.__version__, DEFAULTS["spacing_mm"], DEFAULTS["margin_mm"],
             EXTRA_DEFAULTS["bead_mm"]))
    print("策略: %s" % ", ".join(STRATEGIES))
    print("=" * 78)
    cfg0 = dict(DEFAULTS)
    cfg0["bead_mm"] = EXTRA_DEFAULTS["bead_mm"]
    cfg0["connect_mm"] = EXTRA_DEFAULTS["connect_mm"]

    # ---------- [0] 边界情形 ----------
    print("\n[0] 边界/退化输入")
    print("  空层 -> %s" % (generate(None, np.zeros((0, 2, 2)), cfg0),))
    tiny = np.array([[0, 0], [0.4, 0], [0.4, 0.4], [0, 0.4], [0, 0]], float)
    tiny_segs = _poly_to_segs(tiny)
    small = np.array([[0, 0], [2, 0], [2, 2], [0, 2], [0, 0]], float)
    small_segs = _poly_to_segs(small)
    for nm in ("line", "concentric", "honeycomb"):
        c = dict(cfg0)
        c["type"] = nm
        print("  0.4x0.4mm 纸片层(宽 < 2*margin) %-11s -> %2d 条 | 2x2mm 小方块 -> %d 条"
              % (nm, len(generate([tiny], tiny_segs, c)),
                 len(generate([small], small_segs, c))))
    a = np.array([[0, 0], [8, 0], [8, 8], [0, 8], [0, 0]], float)
    b = a + np.array([12.0, 0.0])
    seg2 = np.concatenate([_poly_to_segs(a), _poly_to_segs(b)])
    for nm in ("line", "concentric", "honeycomb"):
        c = dict(cfg0)
        c["type"] = nm
        p = generate([a, b], seg2, c)
        st = _stats(p, seg2, cell=0.25)
        cross = 0
        for pc in p:
            for i in range(len(pc) - 1):
                if pc[i][0] < 8.6 and pc[i + 1][0] > 11.4:
                    cross += 1
        print("  双岛 8x8 两块(间隙4mm) %-11s -> %2d 条, 覆盖率 %.1f%%, 跨空隙段 %d"
              % (nm, st["pieces"], 100.0 * st["coverage"], cross))

    # ---------- 数据集 ----------
    here = os.path.dirname(os.path.abspath(__file__))
    loops, segs = _rect_hole_layer()
    data = [("[1] 合成层 30x20mm 矩形 + 居中 8x8 方孔（带孔）",
             loops, segs, 0.25)]
    plate = os.path.join(here, "plate_C0like.stl")
    tri_plate = None
    if os.path.exists(plate):
        tri_plate = _t_read_stl(plate)
        v = tri_plate.reshape(-1, 3)
        dz = 0.2
        nl = max(1, int(math.floor((v[:, 2].max() - v[:, 2].min()) / dz + 1e-9)))
        k = nl // 2
        z = v[:, 2].min() + (k + 0.5) * dz
        s = _t_slice_z(tri_plate, z)
        lp = _t_stitch(s)
        data.append(("[2] plate_C0like.stl  %.2fx%.2fx%.2f mm，%d 层，第 %d 层"
                     % (v[:, 0].max() - v[:, 0].min(), v[:, 1].max() - v[:, 1].min(),
                        v[:, 2].max() - v[:, 2].min(), nl, k), lp, s, 0.2))
    else:
        print("\n[2] 跳过 plate_C0like.stl（同目录不存在）")

    bio = None
    for cand in (r"D:\Users\stffs\file\sw\机械臂3d打印\喷头5.5\喷头3.18\其他辅助零件\bio.stl",
                 os.path.join(here, "bio.stl")):
        if os.path.exists(cand):
            bio = cand
            break
    tri_bio = None
    bio_info = None
    if bio:
        tri_bio = _t_read_stl(bio)
        v = tri_bio.reshape(-1, 3)
        dz = 0.2
        nl = max(1, int(math.floor((v[:, 2].max() - v[:, 2].min()) / dz + 1e-9)))
        (nloop, nseg), z, iprobe = _find_bio_layers(tri_bio)
        k = int(round((z - v[:, 2].min()) / dz - 0.5))
        s = _t_slice_z(tri_bio, z)
        lp = _t_stitch(s)
        bio_info = (v, nl, dz)
        data.append(("[3] bio.stl  %.2fx%.2fx%.2f mm，%d 面，%d 层，第 %d 层（探针 %d）"
                     % (v[:, 0].max() - v[:, 0].min(), v[:, 1].max() - v[:, 1].min(),
                        v[:, 2].max() - v[:, 2].min(), len(tri_bio), nl, k, iprobe),
                     lp, s, 0.3))
    else:
        print("\n[3] 跳过 bio.stl（不存在）")

    # ---------- 逐层表格 ----------
    # 孔洞内是否落点（比面积统计更严格：孔边 0.05mm 内不算）
    hole_segs = _poly_to_segs(loops[1])
    nbad = 0
    for name in STRATEGIES:
        c = dict(cfg0)
        c["type"] = name
        for pc in generate(loops, segs, c):
            P = np.asarray(pc, dtype=float)
            if len(P) == 0:
                continue
            d = _min_dist_points(P, hole_segs)
            nbad += int((_inside_points(P, hole_segs) & (d > 0.05)).sum())
    print("\n  方孔内部路径点合计: %d（应为 0，五种策略合计）" % nbad)

    for tag, lo, sg, cell in data:
        _run_layer(tag, lo, sg, cfg0, cell)

    # ---------- zigzag 一致性 ----------
    print("\n[4] zigzag vs 旧 raster_fill（5 角度 × 3 margin = 15 组，逐点比）")
    for (tag, lo, sg, cell) in data:
        label = tag.split("]")[1].strip().split("  ")[0]
        worst = _check_zigzag(lo, sg, cfg0, label)
        if worst is None:
            print("  %-12s 不一致（见上）" % label)
        else:
            print("  %-12s 最大偏差 %.3e  -> %s"
                  % (label, worst, "逐点一致 OK" if worst < 1e-12 else "有偏差"))

    # ---------- 单层耗时 ----------
    print("\n[5] 单层生成耗时（只算 generate，不含切片）")
    tag, lo, sg, cell = data[-1]
    print("  %s" % tag)
    for name in STRATEGIES:
        c = dict(cfg0)
        c["type"] = name
        n_rep = 3 if name in ("line", "grid", "zigzag") else 1
        t1 = time.time()
        for _ in range(n_rep):
            generate(lo, sg, c)
        dt = (time.time() - t1) / n_rep
        print("  %-11s %8.2f s/层" % (name, dt))

    # ---------- bio 整件（抽样） ----------
    if tri_bio is not None:
        v, nl, dz = bio_info
        step = max(1, nl // 3)
        idx = list(range(step // 2, nl, step))
        print("\n[6] bio 整件统计：%d 层中抽 %d 层（每 %d 层取 1）" % (nl, len(idx), step))
        print("    %-11s %6s %11s %11s %9s" % ("策略", "样本层", "样本总长mm", "折合整件mm", "抬刀/层"))
        tot = {}
        for kk in idx:
            zz = v[:, 2].min() + (kk + 0.5) * dz
            ss = _t_slice_z(tri_bio, zz)
            if not len(ss):
                continue
            ll = _t_stitch(ss)
            for nm in STRATEGIES:
                c = dict(cfg0)
                c["type"] = nm
                if nm in ("line", "grid", "zigzag"):
                    c["per_layer_deg"] = 90.0
                w = _walk_stats(generate(ll, ss, c, layer_index=kk, total_layers=nl))
                t = tot.setdefault(nm, {"length": 0.0, "lifts": 0, "n": 0})
                t["length"] += w["length"]
                t["lifts"] += w["lifts"]
                t["n"] += 1
        for nm in STRATEGIES:
            t = tot.get(nm)
            if not t or not t["n"]:
                continue
            scale = nl / float(t["n"])
            print("    %-11s %6d %11.1f %11.1f %9.1f"
                  % (nm, t["n"], t["length"], t["length"] * scale,
                     t["lifts"] / float(t["n"])))
        print("    （折合整件 = 样本均值 × 层数，仅作量级参考；grid/zigzag 逐层交替 90°）")

    print("\n自测完成，用时 %.1f s" % (time.time() - t0))


if __name__ == "__main__":
    _main()





