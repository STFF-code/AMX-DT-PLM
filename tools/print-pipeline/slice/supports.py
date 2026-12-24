# -*- coding: utf-8 -*-
"""
supports.py — 树状支撑（tree support）生成模块
================================================================
切片流水线插件：吃「逐层轮廓」，吐「每层要打印的支撑折线」。

契约（与 `插件接口规格.md` §2 一致）::

    build_layer_supports(layers, zb, dz, cfg) -> list[list[np.ndarray(k,2)]]
    ALGORITHMS = ["tree", "pillar"]
    DEFAULTS   = {...}

`layers` 的元素既可以是 `list[np.ndarray(k,2)]`（纯轮廓），也可以直接是
stl2src 主循环里的 `(loops, fills)` 元组（只取 loops）。

算法（详见同目录《支撑算法_报告.md》）
--------------------------------------
「节点云 + 面积累积 + 邻近合流 + 碰撞感知下降」，与 CuraEngine TreeSupport /
PrusaSlicer Organic Supports 同族（思想来自 Dumas et al. 2014 的 steady
scaffolding）：

1. **悬垂采样**：逐层算「比前 n 层多出来的面积」——
   `需支撑 = 本层材料 ∧ 不在 expand(前 n_band 层材料, n_band·dz·cot θ) 内`，
   等价于「面与水平面夹角 < θ 的朝下面」。给了 `cfg["tris"]` 时直接用面法向
   判据 `nz < -cos θ`（两条路可交叉验证）。连通悬垂区面积 < `min_area_mm2`
   直接忽略。
2. **尖点（tip）**：悬垂区按 `spacing_mm` 取点，每点带面积权重；同组
   （`group_mm` 分块）共享一个目标点 = 该块面积形心。尖点出生时先做一次
   间隙校正（贴柱子太近会被推开，推出去后若不在悬垂区正下方就丢弃）。
3. **向下生长**：每层向下走一步，水平位移 ≤ `dz·tan(max_angle_deg)`，
   朝目标点靠拢 → 上层仍贴着悬垂面，越往下越收拢。
4. **合流**：两节点距离 < `merge_dist_mm` 就合并（面积相加、形心重建、
   位置取面积加权中心，跳跃量有上限）。半径 r = √(A/π) 从 `tip_radius_mm`
   长到 `branch_radius_mm` 封顶 → 越往下越粗越少，这就是「树」。
5. **落地**：落到基板（k=0）或撞进下层零件材料（= 落到零件顶面）即止；
   每层都要求支撑中心离零件轮廓 ≥ `foot_margin_mm + r (+safety_mm)`，
   不足则沿法向推开；推不动就**整枝丢弃**——宁可少支撑，不留悬空支撑。
6. **输出**：每个节点在该层印一小段（细枝 1 条短划线，粗干多条平行线，
   方向逐层 0°/90° 交替），等价于普通填充路径，可直接并进 fills。

`overhang_deg` 采用通行 slicer 语义：**面与水平面的夹角小于它就需要支撑**
（等价于面法向与「竖直向下」方向的夹角小于它）。默认 45°。

依赖：仅 numpy + 标准库。自测见文件末尾 `__main__`。
"""

from __future__ import annotations

import math

import numpy as np

__all__ = ["build_layer_supports", "ALGORITHMS", "DEFAULTS",
           "check_clearance", "summarize", "overhang_report", "LAST_STATS"]

ALGORITHMS = ["tree", "pillar"]

DEFAULTS = {
    # ---- 契约参数（插件接口规格.md §2）----
    "enabled": False,            # 总开关
    "algorithm": "tree",         # tree 树状 / pillar 竖直柱（对照）
    "overhang_deg": 45.0,        # 悬垂阈值（面与水平面夹角 < 它 → 判悬垂）
    "min_area_mm2": 4.0,         # 悬垂连通区小于此面积 → 忽略
    "spacing_mm": 3.0,           # 顶部支撑点间距
    "tip_radius_mm": 0.35,       # 接触件处半径
    "branch_radius_mm": 0.6,     # 主干半径（半径上限）
    "merge_dist_mm": 2.5,        # 两枝间距小于它 → 合流
    "max_angle_deg": 30.0,       # 枝相对竖直方向的最大倾角
    "foot_margin_mm": 1.0,       # 支撑离零件边界的最小间隙
    # ---- 可选扩展（都有默认值，主线程可以不管）----
    "bead_mm": 1.5,              # 挤出带宽（只影响粗干的多条平行线间距）
    "cell_mm": None,             # 栅格分辨率，None=自动（min(0.5,max(0.25,dz))）
    "group_mm": None,            # 同组目标点分块尺度，None=自动 max(8,2.5·spacing)
    "safety_mm": 0.25,           # 生长时额外余量（补偿栅格量化误差）
    "allow_land_on_model": True,  # 允许落到下层零件表面（否则只认基板）
    "tris": None,                # (n,3,3) 三角面：给了就用面法向判悬垂
    "verbose": False,
}

# 最近一次 build_layer_supports 的统计（自测 / 主线日志用）
LAST_STATS = {}

_INF = 1e18


# =====================================================================
# 0. 配置
# =====================================================================
def _norm_cfg(cfg):
    c = dict(DEFAULTS)
    if cfg:
        for k, v in dict(cfg).items():
            if k in ("tris", "cell_mm", "group_mm") and v is None:
                continue
            if v is None:
                continue
            c[k] = v
    c["algorithm"] = str(c.get("algorithm", "tree")).lower()
    if c["algorithm"] not in ALGORITHMS:
        c["algorithm"] = "tree"
    c["enabled"] = bool(c.get("enabled", False))
    for k in ("overhang_deg", "min_area_mm2", "spacing_mm", "tip_radius_mm",
              "branch_radius_mm", "merge_dist_mm", "max_angle_deg",
              "foot_margin_mm", "bead_mm", "safety_mm"):
        c[k] = float(c[k])
    c["overhang_deg"] = min(max(c["overhang_deg"], 1.0), 89.0)
    c["tip_radius_mm"] = max(c["tip_radius_mm"], 0.05)
    c["branch_radius_mm"] = max(c["branch_radius_mm"], c["tip_radius_mm"])
    c["spacing_mm"] = max(c["spacing_mm"], 2.0 * c["tip_radius_mm"] + 0.1)
    c["merge_dist_mm"] = max(c["merge_dist_mm"], 2.0 * c["tip_radius_mm"] + 0.1)
    c["max_angle_deg"] = min(max(c["max_angle_deg"], 0.0), 80.0)
    c["foot_margin_mm"] = max(c["foot_margin_mm"], 0.0)
    c["safety_mm"] = max(c["safety_mm"], 0.0)
    return c


# =====================================================================
# 1. 基础几何（只依赖 numpy）
# =====================================================================
def _as_loops(item):
    """一层的东西（list[np.ndarray] 或 (loops, fills) 元组）→ 轮廓列表。"""
    if item is None:
        return []
    if isinstance(item, tuple):
        item = item[0] if item else []
    if isinstance(item, np.ndarray):        # 万一只给了一条轮廓
        item = [item]
    out = []
    for lp in item:
        p = np.asarray(lp, float)
        if p.ndim != 2 or p.shape[1] < 2 or len(p) < 3:
            continue
        p = p[:, :2]
        if not np.all(np.isfinite(p)):
            p = p[np.all(np.isfinite(p), axis=1)]
            if len(p) < 3:
                continue
        out.append(p)
    return out


def _loops_to_edges(loops):
    """轮廓 → (m,2,2) 边数组（自动闭合、丢零长边）。"""
    chunks = []
    for p in loops:
        q = p
        if np.linalg.norm(q[-1] - q[0]) > 1e-9:
            q = np.vstack([q, q[:1]])
        e = np.stack([q[:-1], q[1:]], axis=1)
        L = np.linalg.norm(e[:, 1] - e[:, 0], axis=1)
        e = e[L > 1e-12]
        if len(e):
            chunks.append(e)
    if not chunks:
        return np.zeros((0, 2, 2))
    return np.concatenate(chunks, axis=0)


def _chunks(n, size):
    return [(s, min(s + size, n)) for s in range(0, n, size)]


def dist_to_edges(pts, edges, chunk=32):
    """点到线段集合的最小距离 (mm)。pts:(n,2) edges:(m,2,2) → (n,)"""
    P = np.asarray(pts, float).reshape(-1, 2)
    n = len(P)
    out = np.full(n, _INF, dtype=float)
    if len(edges) == 0 or n == 0:
        return out
    A = edges[:, 0, :]
    AB = edges[:, 1, :] - A
    L2 = np.maximum(np.einsum('ij,ij->i', AB, AB), 1e-18)
    for s, t in _chunks(n, chunk):
        Q = P[s:t][:, None, :] - A[None, :, :]
        tt = np.einsum('cmk,mk->cm', Q, AB) / L2[None, :]
        np.clip(tt, 0.0, 1.0, out=tt)
        D = Q - AB[None, :, :] * tt[:, :, None]
        out[s:t] = np.sqrt(np.einsum('cmk,cmk->cm', D, D)).min(axis=1)
    return out


def inside_edges(pts, edges, chunk=64):
    """偶奇规则判点是否在材料内（所有轮廓当一组，孔自动算外）。"""
    P = np.asarray(pts, float).reshape(-1, 2)
    n = len(P)
    res = np.zeros(n, bool)
    if len(edges) == 0 or n == 0:
        return res
    y1 = edges[None, :, 0, 1]
    y2 = edges[None, :, 1, 1]
    x1 = edges[None, :, 0, 0]
    x2 = edges[None, :, 1, 0]
    dy = y2 - y1
    dy = np.where(np.abs(dy) < 1e-15, 1e-15, dy)
    for s, t in _chunks(n, chunk):
        x = P[s:t, 0][:, None]
        y = P[s:t, 1][:, None]
        cond = (y1 > y) != (y2 > y)
        xi = x1 + (y - y1) * (x2 - x1) / dy
        res[s:t] = (np.count_nonzero(cond & (x < xi), axis=1) & 1).astype(bool)
    return res


def closest_point_on_edges(p, edges):
    """单点到线段集合的最近点。"""
    p = np.asarray(p, float).reshape(2)
    if len(edges) == 0:
        return p.copy()
    A = edges[:, 0, :]
    AB = edges[:, 1, :] - A
    L2 = np.maximum(np.einsum('ij,ij->i', AB, AB), 1e-18)
    t = np.clip(np.einsum('mk,mk->m', p[None, :] - A, AB) / L2, 0.0, 1.0)
    Q = A + AB * t[:, None]
    d = np.einsum('mk,mk->m', p[None, :] - Q, p[None, :] - Q)
    return Q[int(np.argmin(d))]


def _clamp_len(v, maxlen):
    v = np.asarray(v, float)
    n = float(np.linalg.norm(v))
    if n <= maxlen or n < 1e-12:
        return v
    return v * (maxlen / n)


# =====================================================================
# 2. 栅格（只用于悬垂检测）
# =====================================================================
class _Grid:
    __slots__ = ("x0", "y0", "cell", "nx", "ny")

    def __init__(self, x0, y0, cell, nx, ny):
        self.x0, self.y0, self.cell = float(x0), float(y0), float(cell)
        self.nx, self.ny = int(nx), int(ny)

    def xy(self, rows, cols):
        return np.column_stack([self.x0 + (np.asarray(cols) + 0.5) * self.cell,
                                self.y0 + (np.asarray(rows) + 0.5) * self.cell])

    def cell_of(self, p):
        i = int(math.floor((p[1] - self.y0) / self.cell))
        j = int(math.floor((p[0] - self.x0) / self.cell))
        return i, j

    def has(self, mask, p):
        i, j = self.cell_of(p)
        return (0 <= i < self.ny and 0 <= j < self.nx and bool(mask[i, j]))


def _make_grid(edges_all, pad, cell):
    pts = [e.reshape(-1, 2) for e in edges_all if len(e)]
    if not pts:
        return None
    pts = np.concatenate(pts, axis=0)
    if len(pts) == 0:
        return None
    x0, y0 = float(pts[:, 0].min()) - pad, float(pts[:, 1].min()) - pad
    x1, y1 = float(pts[:, 0].max()) + pad, float(pts[:, 1].max()) + pad
    nx = max(int(math.ceil((x1 - x0) / cell)), 1)
    ny = max(int(math.ceil((y1 - y0) / cell)), 1)
    return _Grid(x0, y0, cell, nx, ny)


def _raster_fill(edges, g):
    """偶奇扫描线：cell 中心在材料内 → True。返回 (ny,nx) bool。"""
    m = np.zeros((g.ny, g.nx), bool)
    if len(edges) == 0:
        return m
    ys = g.y0 + (np.arange(g.ny) + 0.5) * g.cell
    y1 = edges[:, 0, 1][None, :]
    y2 = edges[:, 1, 1][None, :]
    x1 = edges[:, 0, 0][None, :]
    x2 = edges[:, 1, 0][None, :]
    yc = ys[:, None]
    cross = (y1 > yc) != (y2 > yc)
    dy = y2 - y1
    dy = np.where(np.abs(dy) < 1e-15, 1e-15, dy)
    xi = x1 + (yc - y1) * (x2 - x1) / dy
    inv = 1.0 / g.cell
    for r in np.nonzero(cross.any(axis=1))[0]:
        xs = np.sort(xi[r][cross[r]])
        for t in range(0, len(xs) - 1, 2):
            i0 = max(int(math.ceil((xs[t] - g.x0) * inv - 0.5)), 0)
            i1 = min(int(math.floor((xs[t + 1] - g.x0) * inv - 0.5)), g.nx - 1)
            if i1 >= i0:
                m[r, i0:i1 + 1] = True
    return m


def _dilate(mask, cells):
    """8 邻域膨胀 cells 次。"""
    d = mask.copy()
    for _ in range(max(0, int(cells))):
        t = d.copy()
        t[1:, :] |= d[:-1, :]
        t[:-1, :] |= d[1:, :]
        u = t.copy()
        u[:, 1:] |= t[:, :-1]
        u[:, :-1] |= t[:, 1:]
        u[1:, 1:] |= t[:-1, :-1]
        u[1:, :-1] |= t[:-1, 1:]
        u[:-1, 1:] |= t[1:, :-1]
        u[:-1, :-1] |= t[1:, 1:]
        d = u
    return d


def _mask_patches(cells):
    """栅格 8 连通分量。cells:(m,2)[row,col] → [idx array, ...]"""
    if len(cells) == 0:
        return []
    index = {(int(r), int(c)): i for i, (r, c) in enumerate(cells)}
    unseen = set(index.keys())
    out = []
    while unseen:
        start = unseen.pop()
        comp = [index[start]]
        stack = [start]
        while stack:
            r, c = stack.pop()
            for dr in (-1, 0, 1):
                for dc in (-1, 0, 1):
                    if dr == 0 and dc == 0:
                        continue
                    key = (r + dr, c + dc)
                    if key in unseen:
                        unseen.discard(key)
                        comp.append(index[key])
                        stack.append(key)
        out.append(np.asarray(comp, int))
    return out


# =====================================================================
# 3. 悬垂检测
# =====================================================================
def _contour_overhang_masks(edges_all, g, dz, cfg):
    """轮廓法：本层材料 ∧ ∉ expand(前 n_band 层材料, n_band·dz·cot θ)。

    逐层直接比会出问题：斜悬垂每层只「探出」dz·cotθ（45° 时只有 0.2 mm），
    比栅格 cell 还细，量化噪声会把它吃掉。所以按 n_band 层累积比较，
    让累积探出量 ≥ 2·cell，栅格才看得见；膨胀量同步放大到 n_band·allow。
    """
    th = math.radians(cfg["overhang_deg"])
    allow = dz / max(math.tan(th), 1e-6)          # 每层允许的水平探出量
    n_band = max(1, int(math.ceil(2.0 * g.cell / max(allow, 1e-9))))
    rad = max(1, int(round(n_band * allow / g.cell)))
    mats = [_raster_fill(e, g) for e in edges_all]
    masks = []
    for k in range(len(mats)):
        if k < n_band:
            masks.append(np.zeros((g.ny, g.nx), bool))
            continue
        # ① 累积比较（保证阈值在任意 dz 下都对）
        # ② 再抠掉本层紧邻上一层就已有的材料——真正的悬垂一定在 M_{k-1} 之外，
        #    否则「比 k-n_band 层新」会把实心体内部也当成悬垂（曾多算 3 倍）
        masks.append(mats[k] & ~_dilate(mats[k - n_band], rad) & ~mats[k - 1])
    return masks, mats, n_band, allow


def _tri_overhang_masks(tris, g, zb, dz, nl, cfg):
    """面法向法：nz < -cos θ 的三角面把投影面积摊到栅格单元上。"""
    tri = np.asarray(tris, float)
    if tri.ndim != 3 or tri.shape[1:] != (3, 3):
        raise ValueError('cfg["tris"] 必须是 (n,3,3)')
    n = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
    a2 = np.linalg.norm(n, axis=1)
    area = 0.5 * a2
    nz = n[:, 2] / np.maximum(a2, 1e-12)
    sel = (nz < -math.cos(math.radians(cfg["overhang_deg"]))) & (area > 1e-12)
    idx = np.nonzero(sel)[0]
    area_cell = np.zeros((nl, g.ny, g.nx))
    if len(idx) == 0:
        return [m > 0 for m in area_cell], area_cell
    zc = tri.mean(axis=1)[:, 2]
    kk = np.floor((zc[idx] - zb) / dz).astype(np.int64)
    proj = area[idx] * np.abs(nz[idx])
    inv = 1.0 / g.cell
    for nn, i in enumerate(idx):
        k = int(kk[nn])
        if k < 1 or k >= nl:
            continue
        t = tri[i][:, :2]
        c0 = max(int(math.floor((t[:, 0].min() - g.x0) * inv)), 0)
        c1 = min(int(math.ceil((t[:, 0].max() - g.x0) * inv)), g.nx - 1)
        r0 = max(int(math.floor((t[:, 1].min() - g.y0) * inv)), 0)
        r1 = min(int(math.ceil((t[:, 1].max() - g.y0) * inv)), g.ny - 1)
        if c1 < c0 or r1 < r0:
            continue
        cols, rows = np.meshgrid(np.arange(c0, c1 + 1), np.arange(r0, r1 + 1))
        px = g.x0 + (cols + 0.5) * g.cell
        py = g.y0 + (rows + 0.5) * g.cell
        x1, y1 = t[1] - t[0]
        x2, y2 = t[2] - t[0]
        den = x1 * y2 - x2 * y1
        if abs(den) < 1e-12:
            continue
        u = ((px - t[0, 0]) * y2 - (py - t[0, 1]) * x2) / den
        v = (x1 * (py - t[0, 1]) - y1 * (px - t[0, 0])) / den
        hit = (u >= -1e-9) & (v >= -1e-9) & (u + v <= 1 + 1e-9)
        cnt = int(hit.sum())
        if cnt <= 0:
            continue
        area_cell[k][rows[hit], cols[hit]] += proj[nn] / cnt
    return [a > 1e-9 for a in area_cell], area_cell


def _tips_from_mask(mask, g, cfg, area_cell=None):
    """一层悬垂栅格 → 尖点列表 [{p, W, tgt}, ...]"""
    cells = np.argwhere(mask)
    if len(cells) == 0:
        return []
    cell_area = g.cell * g.cell
    xy = g.xy(cells[:, 0], cells[:, 1])
    if area_cell is not None:
        wts = np.asarray(area_cell)[cells[:, 0], cells[:, 1]]
        wts = np.maximum(wts, 1e-9)
    else:
        wts = np.full(len(cells), cell_area)
    spacing = cfg["spacing_mm"]
    group = cfg["group_mm"] if cfg["group_mm"] else max(8.0, 2.5 * spacing)
    min_area = cfg["min_area_mm2"]
    tips = []
    for pid in _mask_patches(cells):
        W = wts[pid]
        if float(W.sum()) < min_area:
            continue
        P = xy[pid]
        bj = np.floor((P[:, 0] - g.x0) / group).astype(np.int64)
        bk = np.floor((P[:, 1] - g.y0) / group).astype(np.int64)
        bkey = bj * 100003 + bk
        tgt_map = {}
        for key in np.unique(bkey):
            m = bkey == key
            tgt_map[int(key)] = (P[m] * W[m, None]).sum(axis=0) / max(float(W[m].sum()), 1e-12)
        sj = np.floor((P[:, 0] - g.x0) / spacing).astype(np.int64)
        sk = np.floor((P[:, 1] - g.y0) / spacing).astype(np.int64)
        skey = sj * 100003 + sk
        for key in np.unique(skey):
            m = skey == key
            w = float(W[m].sum())
            p = (P[m] * W[m, None]).sum(axis=0) / max(w, 1e-12)
            gp = int(bkey[np.nonzero(m)[0][0]])
            tips.append({"p": np.asarray(p, float), "W": w,
                         "tgt": np.asarray(tgt_map[gp], float)})
    return tips


# =====================================================================
# 4. 生长
# =====================================================================
def _radius(nd, cfg):
    r = math.sqrt(max(nd["A"], 1e-12) / math.pi)
    return float(min(max(r, cfg["tip_radius_mm"]), cfg["branch_radius_mm"]))


def _stroke(nd, k, p, r):
    nd["track"].append((int(k), np.asarray(p, float).copy(), float(r)))


def _finish(tracks, nd):
    if nd["track"]:
        tracks.append({"serial": nd["serial"], "track": nd["track"], "mode": nd["mode"]})


def _merge_pairs(nodes, k, cfg, jump_cap, st):
    """成对合流（每层每节点最多一次）。返回存活节点列表。

    被并掉的枝先挂到存活节点的 `absorbed` 上，等存活节点本层校验通过后
    再落笔（避免「合流点恰好不合法」时留下一段穿件路径）。
    """
    m = len(nodes)
    if m < 2:
        return nodes
    P = np.array([nd["p"] for nd in nodes])
    d = np.linalg.norm(P[:, None, :] - P[None, :, :], axis=2)
    thr = cfg["merge_dist_mm"]
    cand = [(float(d[i, j]), i, j) for i in range(m) for j in range(i + 1, m) if d[i, j] < thr]
    if not cand:
        return nodes
    cand.sort()
    used = [False] * m
    dead = set()
    for _, i, j in cand:
        if used[i] or used[j]:
            continue
        used[i] = used[j] = True
        a, b = nodes[i], nodes[j]
        if (a["A"], -a["serial"]) >= (b["A"], -b["serial"]):
            keep, gone, gi = a, b, j
        else:
            keep, gone, gi = b, a, i
        A = a["A"] + b["A"]
        newp = (a["p"] * a["A"] + b["p"] * b["A"]) / max(A, 1e-12)
        if keep["prev"] is not None:
            newp = keep["prev"] + _clamp_len(newp - keep["prev"], jump_cap)
        keep["A"] = A
        keep["W"] = a["W"] + b["W"]
        keep["p"] = newp
        keep["tgt"] = (a["tgt"] * a["A"] + b["tgt"] * b["A"]) / max(A, 1e-12)
        keep.setdefault("absorbed", []).append((gone, newp))
        keep["sub"] = keep.get("sub", 1) + gone.get("sub", 1)
        dead.add(gi)
        st["merged"] += 1
    return [nd for t, nd in enumerate(nodes) if t not in dead]


def _validate(p, edges, need, max_push):
    """本层合法性 → (状态, 新位置)。状态：ok/push/land/squeeze"""
    if len(edges) == 0:
        return "ok", p
    if inside_edges(p[None, :], edges)[0]:
        return "land", p
    d = float(dist_to_edges(p[None, :], edges)[0])
    if d >= need:
        return "ok", p
    q = closest_point_on_edges(p, edges)
    v = p - q
    nv = float(np.linalg.norm(v))
    if nv < 1e-9:
        return "squeeze", p
    u = v / nv
    step = need - d
    if step <= max_push:
        p2 = p + u * step
        if float(dist_to_edges(p2[None, :], edges)[0]) >= need - 1e-6:
            return "push", p2
    p3 = p + u * max_push
    if float(dist_to_edges(p3[None, :], edges)[0]) >= need:
        return "push", p3
    return "squeeze", p


def _pair_targets(nodes, k, max_shift, cfg):
    """本层有效目标点：互最近邻的节点两两朝中点靠拢（这才真的会合流）。

    只吸引到「角度允许在两节点之间闭合」的距离内：
    `reach = 2·max_shift·k`（每层每节点最多横移 max_shift，闭合速度是两倍）。
    没有互选近邻的节点退回自己的 `tgt`（所在悬垂块形心）。
    """
    n = len(nodes)
    if n < 2:
        for nd in nodes:
            nd["tgt_eff"] = nd["tgt"]
        return
    P = np.array([nd["p"] for nd in nodes])
    D = np.linalg.norm(P[:, None, :] - P[None, :, :], axis=2)
    np.fill_diagonal(D, np.inf)
    nn = np.argmin(D, axis=1)
    reach = 2.0 * max_shift * max(k, 1)
    lim = min(reach, max(3.0 * cfg["merge_dist_mm"],
                         1.5 * (cfg["group_mm"] or 8.0)))
    for i, nd in enumerate(nodes):
        j = int(nn[i])
        if int(nn[j]) == i and D[i, j] <= lim:
            nd["tgt_eff"] = 0.5 * (P[i] + P[j])
        else:
            nd["tgt_eff"] = nd["tgt"]


def _grow(edges_all, masks, tips_by_layer, nl, dz, cfg, g):
    """树 / 柱统一主循环 → (tracks, stats)"""
    is_tree = cfg["algorithm"] == "tree"
    max_shift = dz * math.tan(math.radians(cfg["max_angle_deg"]))
    max_push = max(0.6 * cfg["merge_dist_mm"], 4.0 * max_shift)
    max_push_birth = max(2.0 * cfg["merge_dist_mm"], cfg["foot_margin_mm"] + 2 * cfg["branch_radius_mm"] + 1.0)
    jump_cap = 0.5 * cfg["merge_dist_mm"] + max_shift
    foot = cfg["foot_margin_mm"]
    safety = cfg["safety_mm"] if is_tree else 0.0
    allow_land = bool(cfg["allow_land_on_model"])
    A0 = math.pi * cfg["tip_radius_mm"] ** 2

    tracks = []
    active = []
    st = {"born": 0, "merged": 0, "landed": 0, "grounded": 0,
          "squeezed": 0, "dropped": 0, "pushed": 0, "tip_off_overhang": 0,
          "tip_dead": 0, "orphaned_tips": 0, "tip_area_rejected": 0.0}

    for k in range(nl - 1, -1, -1):
        E = edges_all[k]

        # ---- 1) 已有节点向本层推进（朝目标收拢，角度受限）
        if active:
            if is_tree:
                _pair_targets(active, k, max_shift, cfg)
                T = np.array([nd["tgt_eff"] for nd in active])
                t_in = inside_edges(T, E) if len(E) else np.zeros(len(active), bool)
                for nd, bad in zip(active, t_in):
                    nd["prev"] = nd["p"].copy()
                    if not bad:
                        nd["p"] = nd["p"] + _clamp_len(nd["tgt_eff"] - nd["p"], max_shift)
            else:
                for nd in active:
                    nd["prev"] = nd["p"].copy()

        # ---- 2) 本层新尖点（来自 k+1 层的悬垂）
        for t in tips_by_layer.get(k, ()):
            need = foot + cfg["tip_radius_mm"] + safety
            p, ok = t["p"], True
            if is_tree and len(E):
                # 出生就贴着下层零件 → 先推开一次（没有「上一位置」约束，可以推多一点）
                status, p2 = _validate(p, E, need, max_push_birth)
                if status in ("land", "squeeze"):
                    ok = False
                    st["tip_dead"] += 1
                else:
                    p = p2
                if ok and len(masks) > k + 1 and not g.has(masks[k + 1], p):
                    ok = False
                    st["tip_off_overhang"] += 1
            if not ok:
                st["tip_area_rejected"] += float(t["W"])
                continue
            nd = {"p": np.asarray(p, float), "prev": None,
                  "tgt": np.asarray(t["tgt"], float), "A": A0, "W": float(t["W"]),
                  "track": [], "serial": len(tracks) + len(active) + st["born"],
                  "mode": "tip", "sub": 1}
            active.append(nd)
            st["born"] += 1

        # ---- 3) 合流
        active = _merge_pairs(active, k, cfg, jump_cap, st)

        # ---- 4) 本层校验 + 记录
        keep = []
        for nd in active:
            r = _radius(nd, cfg)
            need = foot + r + safety
            absorbed = nd.pop("absorbed", None) or []
            if not is_tree:                     # 柱：不侧移，挤到就废
                if len(E) and inside_edges(nd["p"][None, :], E)[0]:
                    for gone, pos in absorbed:
                        _finish(tracks, gone)
                    if allow_land:
                        st["landed"] += 1
                        _finish(tracks, nd)
                    else:
                        st["dropped"] += 1
                        st["orphaned_tips"] += nd.get("sub", 1)
                    continue
                if len(E) and float(dist_to_edges(nd["p"][None, :], E)[0]) < need:
                    for gone, pos in absorbed:
                        _finish(tracks, gone)
                    st["dropped"] += 1
                    st["orphaned_tips"] += nd.get("sub", 1)
                    continue
                for gone, _pos in absorbed:
                    _stroke(gone, k, nd["p"], _radius(gone, cfg))
                    _finish(tracks, gone)
            else:
                status, p = _validate(nd["p"], E, need, max_push)
                if status in ("land", "squeeze"):
                    for gone, pos in absorbed:
                        _finish(tracks, gone)
                    if status == "land" and allow_land:
                        st["landed"] += 1
                        _finish(tracks, nd)      # 落到零件顶面：本层不再画
                    else:
                        st["dropped"] += 1
                        st["orphaned_tips"] += nd.get("sub", 1)
                        if status == "squeeze":
                            st["squeezed"] += 1
                    continue
                if status == "push":
                    st["pushed"] += 1
                nd["p"] = p
                for gone, _pos in absorbed:
                    # 合流后是一坨，统一画在校验通过的中心上
                    _stroke(gone, k, nd["p"], _radius(gone, cfg))
                    _finish(tracks, gone)
            _stroke(nd, k, nd["p"], r)
            if k == 0:
                st["grounded"] += 1
                _finish(tracks, nd)
            else:
                keep.append(nd)
        active = keep

    for nd in active:
        _finish(tracks, nd)
    return tracks, st


# =====================================================================
# 5. 输出：每个节点在每层的一小段路径
# =====================================================================
def _disc_paths(p, r, k, bead):
    """半径 r 的小截面 → 1 条（细枝）或多条（粗干）平行短划线，逐层 0/90° 交替。"""
    p = np.asarray(p, float)
    ang = 0.0 if (k % 2 == 0) else math.pi * 0.5
    u = np.array([math.cos(ang), math.sin(ang)])
    v = np.array([-math.sin(ang), math.cos(ang)])
    r = float(max(r, 1e-3))
    if r <= 0.75:
        return [np.array([p - u * r, p + u * r])]
    step = max(0.8 * float(bead), 0.8)
    n = max(1, int(math.floor(2.0 * r / step)))
    offs = (np.arange(n) - (n - 1) / 2.0) * step
    out = []
    for o in offs:
        half = math.sqrt(max(r * r - o * o, 0.0))
        if half < 0.25:
            continue
        base = p + v * o
        out.append(np.array([base - u * half, base + u * half]))
    return out or [np.array([p - u * r, p + u * r])]


def _emit(tracks, nl, cfg):
    res = [[] for _ in range(nl)]
    for tr in sorted(tracks, key=lambda t: t["serial"]):
        for k, p, r in tr["track"]:
            if 0 <= k < nl:
                for seg in _disc_paths(p, r, k, cfg["bead_mm"]):
                    res[k].append(np.asarray(seg, float))
    return res


# =====================================================================
# 6. 对外主函数
# =====================================================================
def build_layer_supports(layers, zb, dz, cfg):
    """逐层树状支撑。

    参数
    ----
    layers : list[list[np.ndarray(k,2)]]  每层轮廓（也接受 (loops, fills) 元组）
    zb     : 零件底面 Z (mm)
    dz     : 层高 (mm)
    cfg    : dict（见 DEFAULTS）

    返回
    ----
    list[list[np.ndarray(k,2)]]：与 layers 等长，第 i 项是该层要打印的支撑折线
    """
    nl = len(layers)
    cf = _norm_cfg(cfg)
    global LAST_STATS
    LAST_STATS = {"enabled": cf["enabled"], "algorithm": cf["algorithm"],
                  "layers": nl, "dz": float(dz), "zb": float(zb)}
    if nl == 0:
        return []
    if not cf["enabled"]:
        LAST_STATS.update(branches=0, strokes=0, total_len=0.0, stats={})
        return [[] for _ in range(nl)]

    dz = float(dz)
    if dz <= 0:
        raise ValueError("dz 必须 > 0")
    edges_all = [_loops_to_edges(_as_loops(x)) for x in layers]

    # ---- 栅格
    cell = float(cf["cell_mm"]) if cf["cell_mm"] else min(0.5, max(0.25, dz))
    pad = max(1.5, cf["foot_margin_mm"] + cf["branch_radius_mm"] + 1.0)
    g = _make_grid(edges_all, pad, cell)
    if g is None:
        LAST_STATS.update(branches=0, strokes=0, total_len=0.0, stats={})
        return [[] for _ in range(nl)]

    # ---- 悬垂
    if cf["tris"] is not None:
        masks, area_cell = _tri_overhang_masks(cf["tris"], g, zb, dz, nl, cf)
        n_band, allow, src = 1, dz, "mesh-normal"
    else:
        masks, _mats, n_band, allow = _contour_overhang_masks(edges_all, g, dz, cf)
        area_cell, src = None, "contour"

    tips_by_layer, oh_area = {}, []
    for k in range(nl):
        ac = area_cell[k] if area_cell is not None else None
        tips = _tips_from_mask(masks[k], g, cf, ac) if k >= max(n_band, 2) else []
        if tips:
            tips_by_layer[k - 1] = tips          # 支撑长在悬垂下面那一层
        oh_area.append(float(masks[k].sum()) * g.cell * g.cell)

    tracks, st = _grow(edges_all, masks, tips_by_layer, nl, dz, cf, g)
    res = _emit(tracks, nl, cf)

    per_layer = [len(r) for r in res]
    tot_len = float(sum(np.linalg.norm(np.asarray(s)[-1] - np.asarray(s)[0])
                        for r in res for s in r))
    branch_list = [t for t in tracks if len(t["track"]) >= 2]
    LAST_STATS.update(
        branches=len(branch_list), tracks=len(tracks), strokes=int(sum(per_layer)),
        total_len=tot_len, stats=st, overhang_area=oh_area, n_band=n_band,
        allowance_mm=allow, cell_mm=g.cell, grid=[g.nx, g.ny], src=src,
        max_strokes_per_layer=int(max(per_layer) if per_layer else 0),
        layers_with_support=int(sum(1 for v in per_layer if v)),
        tip_layers=sorted(tips_by_layer.keys()), per_layer_strokes=per_layer,
    )
    if cf["verbose"]:
        print("[supports] %s/%s 枝=%d 笔画=%d 总长=%.1fmm 悬垂=%.1fmm2"
              % (cf["algorithm"], src, len(branch_list), sum(per_layer), tot_len,
                 float(np.sum(oh_area))))
    return res


# =====================================================================
# 7. 校验 / 统计
# =====================================================================
def check_clearance(layers, supports, foot_margin_mm=1.0, sample_mid=True):
    """逐层检查支撑路径上的点到**该层零件轮廓**的最小距离 / 是否穿件。"""
    nl = len(supports)
    min_d = _INF
    n_viol = n_inside = n_pts = 0
    viol = []
    for k in range(nl):
        segs = supports[k]
        if not segs:
            continue
        edges = _loops_to_edges(_as_loops(layers[k]))
        pts = []
        for s in segs:
            s = np.asarray(s, float)
            pts.append(s)
            if sample_mid and len(s) >= 2:
                pts.append(0.5 * (s[0] + s[-1]))
                if len(s) > 2:
                    pts.append(s[1:-1])
        P = np.concatenate([np.asarray(p, float).reshape(-1, 2) for p in pts], axis=0)
        n_pts += len(P)
        if len(edges) == 0:
            continue
        d = dist_to_edges(P, edges)
        ins = inside_edges(P, edges)
        min_d = min(min_d, float(np.min(d)))
        n_inside += int(np.count_nonzero(ins))
        bad = (d < foot_margin_mm) | ins
        if bad.any():
            n_viol += int(np.count_nonzero(bad))
            viol.append({"layer": k, "n": int(np.count_nonzero(bad)),
                         "min_d": round(float(np.min(d[bad])), 3)})
    return {"min_clearance": (None if min_d >= _INF else round(min_d, 4)),
            "n_violation": n_viol, "n_inside": n_inside, "n_points": n_pts,
            "viol_layers": viol[:10], "layers": nl}


def summarize(layers, supports):
    """统计：层数 / 有支撑层 / 笔画数 / 总长 / 单层最多（不碰零件几何）。"""
    per_layer = [len(s) for s in supports]
    tot = 0.0
    nseg = 0
    for s in supports:
        for seg in s:
            seg = np.asarray(seg, float)
            tot += float(np.linalg.norm(seg[-1] - seg[0]))
            nseg += 1
    return {"layers": len(supports),
            "layers_with_support": int(sum(1 for v in per_layer if v)),
            "strokes": int(nseg), "path_len_mm": round(tot, 2),
            "max_per_layer": int(max(per_layer) if per_layer else 0),
            "per_layer": per_layer}


def overhang_report(layers, zb, dz, cfg):
    """只跑悬垂检测，返回逐层悬垂面积（mm2）。"""
    cf = _norm_cfg(dict(cfg or {}))
    cf["enabled"] = True
    edges_all = [_loops_to_edges(_as_loops(x)) for x in layers]
    cell = float(cf["cell_mm"]) if cf["cell_mm"] else min(0.5, max(0.25, float(dz)))
    g = _make_grid(edges_all, 2.0, cell)
    if g is None:
        return []
    if cf["tris"] is not None:
        masks, _ = _tri_overhang_masks(cf["tris"], g, zb, float(dz), len(layers), cf)
    else:
        masks, _m, _nb, _al = _contour_overhang_masks(edges_all, g, float(dz), cf)
    return [round(float(m.sum()) * g.cell * g.cell, 2) for m in masks]


# =====================================================================
# 8. 自测
# =====================================================================
def _load_stl_helpers():
    """借 stl2src 的 read_stl/slice_z/stitch（只读引用，不修改它）。"""
    import os
    import sys
    cands = [os.environ.get("STL2SRC_DIR"),
             r"D:\Users\stffs\file\复合材料打印机械臂数据仓库PLM\tools\print-pipeline\slice"]
    for c in cands:
        if c and os.path.isdir(c) and os.path.exists(os.path.join(c, "stl2src.py")):
            if c not in sys.path:
                sys.path.insert(0, c)
            import stl2src
            return stl2src
    raise SystemExit("找不到 stl2src.py（用环境变量 STL2SRC_DIR 指定其目录）")


def _slice_model(stl2src, path=None, dz=0.2, rot=(0, 0, 0), tris=None):
    if tris is None:
        tris = stl2src.read_stl(path)
        tris = stl2src.transform_tris(tris, (0, 0, 0), rot[2], rot[0], rot[1], 1.0)
    v = tris.reshape(-1, 3)
    zb = float(v[:, 2].min())
    zmax = float(v[:, 2].max())
    nl = max(1, int(math.floor((zmax - zb) / dz + 1e-9)))
    loops = [stl2src.stitch(stl2src.slice_z(tris, zb + (k + 0.5) * dz)) for k in range(nl)]
    return tris, loops, zb, nl


def _ring(r, z, n):
    a = np.linspace(0.0, 2.0 * math.pi, n, endpoint=False)
    return np.column_stack([r * np.cos(a), r * np.sin(a), np.full(n, z)])


def _mushroom(n=72):
    """合成件：φ40×1.6 帽 + φ12×12 柱（帽檐外伸 4 mm，经典悬垂）。"""
    R_cap, R_stem, h_stem, h_cap = 20.0, 6.0, 12.0, 1.6
    tri = []

    def band(r0, r1, z0, z1):
        A, B = _ring(r0, z0, n), _ring(r1, z1, n)
        for i in range(n):
            j = (i + 1) % n
            tri.append([A[i], A[j], B[i]])
            tri.append([A[j], B[j], B[i]])

    def disk(r, z, up):
        c = np.array([0.0, 0.0, z])
        b = _ring(r, z, n)
        for i in range(n):
            j = (i + 1) % n
            tri.append([c, b[i], b[j]] if up else [c, b[j], b[i]])

    def annulus(r0, r1, z, up):
        A, B = _ring(r0, z, n), _ring(r1, z, n)
        for i in range(n):
            j = (i + 1) % n
            tri.append([A[i], B[i], B[j]] if up else [A[i], B[j], B[i]])
            tri.append([A[i], B[j], A[j]] if up else [A[i], A[j], B[j]])

    annulus(R_stem, R_cap, h_stem, up=False)   # 帽底（悬垂）
    band(R_cap, R_cap, h_stem, h_stem + h_cap)  # 帽侧
    disk(R_cap, h_stem + h_cap, up=True)        # 帽顶
    band(R_stem, R_stem, 0.0, h_stem)           # 柱侧
    disk(R_stem, 0.0, up=False)                 # 柱底
    return np.asarray(tri, float)


def _fmt_profile(per, width=96):
    """把「每层笔画数」压成一行行（只列非空层，k:n 形式）。"""
    items = ["%d:%d" % (k, v) for k, v in enumerate(per) if v]
    if not items:
        return "（所有层都没有支撑）"
    lines, cur = [], ""
    for it in items:
        if len(cur) + len(it) + 2 > width:
            lines.append(cur.rstrip())
            cur = ""
        cur += it + ", "
    if cur:
        lines.append(cur.rstrip(", "))
    return "\n              ".join(lines)


def _case(name, tris, loops, zb, nl, dz, cfg_list, do_check=True):
    """跑一组配置，打印一行结果；返回 {tag: (summary, stats, check)}"""
    import time
    print("\n" + "=" * 78)
    print("### %s   层数=%d  dz=%.3f  zb=%.3f  尺寸=%.1f×%.1f×%.1f"
          % (name, nl, dz, zb,
             *(np.ptp(tris.reshape(-1, 3), axis=0)[[0, 1, 2]])))
    out = {}
    for tag, cfg in cfg_list:
        cfg = dict(cfg)
        cfg["enabled"] = True
        t0 = time.time()
        sup = build_layer_supports(loops, zb, dz, cfg)
        dt = time.time() - t0
        sm = summarize(loops, sup)
        st = LAST_STATS.get("stats", {})
        oh = float(np.sum(LAST_STATS.get("overhang_area", [0])))
        print("  [%-6s] %5.2fs 笔画=%6d 枝=%5d 总长=%9.1fmm 单层最多=%4d 有支撑层=%3d"
              % (tag, dt, sm["strokes"], LAST_STATS.get("branches", 0),
                 sm["path_len_mm"], sm["max_per_layer"], sm["layers_with_support"]))
        print("           悬垂=%.1fmm2 尖点=%d 合流=%d 落基板=%d 落零件=%d 推开=%d 丢弃=%d(悬空尖点%d) 尖点被拒=%d(%.1fmm2)"
              % (oh, st.get("born", 0), st.get("merged", 0), st.get("grounded", 0),
                 st.get("landed", 0), st.get("pushed", 0), st.get("dropped", 0),
                 st.get("orphaned_tips", 0),
                 st.get("tip_off_overhang", 0) + st.get("tip_dead", 0),
                 st.get("tip_area_rejected", 0.0)))
        print("           每层笔画数: " + _fmt_profile(sm["per_layer"]))
        ck = {}
        if do_check and sm["strokes"]:
            t1 = time.time()
            ck = check_clearance(loops, sup, foot_margin_mm=cfg.get("foot_margin_mm", 1.0))
            print("           重叠检查: 采样点=%d 最小间隙=%s mm 违规=%d 穿件=%d (%.1fs)"
                  % (ck["n_points"], ck["min_clearance"], ck["n_violation"],
                     ck["n_inside"], time.time() - t1))
            if ck["n_violation"]:
                print("           !!! 违规层:", ck["viol_layers"])
        out[tag] = {"summary": sm, "stats": dict(LAST_STATS.get("stats", {})),
                    "check": ck, "time": round(dt, 2),
                    "overhang_mm2": round(oh, 2), "branches":
                    LAST_STATS.get("branches", 0)}
    return out


def main(argv=None):
    import argparse
    import os
    import sys
    import time

    try:                                   # 老式 GBK 控制台也不至于因字符崩掉
        sys.stdout.reconfigure(errors="replace")
    except Exception:
        pass

    ap = argparse.ArgumentParser(description="supports.py 自测 / 单件跑")
    ap.add_argument("--stl", default=None, help="只跑这一个 STL")
    ap.add_argument("--layer-height", type=float, default=0.2)
    ap.add_argument("--rot-x", type=float, default=0.0)
    ap.add_argument("--rot-y", type=float, default=0.0)
    ap.add_argument("--rot-z", type=float, default=0.0)
    ap.add_argument("--algorithm", default="tree")
    ap.add_argument("--overhang", type=float, default=45.0)
    ap.add_argument("--spacing", type=float, default=3.0)
    ap.add_argument("--merge", type=float, default=2.5)
    ap.add_argument("--max-angle", type=float, default=30.0)
    ap.add_argument("--margin", type=float, default=1.0)
    ap.add_argument("--min-area", type=float, default=4.0)
    ap.add_argument("--mesh-overhang", action="store_true",
                    help="用三角面法向判悬垂（等价两法对照）")
    ap.add_argument("--no-check", action="store_true")
    ap.add_argument("--per-layer", action="store_true", help="打印每层笔画数")
    args = ap.parse_args(argv)

    stl2src = _load_stl_helpers()
    base = {"overhang_deg": args.overhang, "spacing_mm": args.spacing,
            "merge_dist_mm": args.merge, "max_angle_deg": args.max_angle,
            "foot_margin_mm": args.margin, "min_area_mm2": args.min_area}

    here = os.path.dirname(os.path.abspath(__file__))
    plate = os.path.join(here, "plate_C0like.stl")
    bio = r"D:\Users\stffs\file\sw\机械臂3d打印\喷头5.5\喷头3.18\其他辅助零件\bio.stl"

    if args.stl:
        tris, loops, zb, nl = _slice_model(stl2src, args.stl, args.layer_height,
                                           (args.rot_x, args.rot_y, args.rot_z))
        cfg = dict(base, algorithm=args.algorithm)
        if args.mesh_overhang:
            cfg["tris"] = tris
        res = _case(os.path.basename(args.stl), tris, loops, zb, nl,
                    args.layer_height, [(args.algorithm, cfg)], not args.no_check)
        if args.per_layer:
            print("\n每层笔画数:", res[args.algorithm]["summary"]["per_layer"])
        return

    print("=" * 78)
    print("supports.py 自测  %s" % time.strftime("%Y-%m-%d %H:%M:%S"))
    print("python %s | numpy %s" % (__import__("sys").version.split()[0], np.__version__))

    cases = []
    if os.path.exists(plate):
        tris, loops, zb, nl = _slice_model(stl2src, plate, 0.2)
        cases.append(("plate_C0like.stl（78.9×4.9×2 薄板，应无悬垂）",
                      tris, loops, zb, nl, 0.2))
    if os.path.exists(bio):
        tris, loops, zb, nl = _slice_model(stl2src, bio, 0.2)
        cases.append(("bio.stl 原样（42×33×10 竖直棱柱，应无悬垂）",
                      tris, loops, zb, nl, 0.2))
        tris2, loops2, zb2, nl2 = _slice_model(stl2src, bio, 0.2, rot=(90, 0, 0))
        cases.append(("bio.stl 侧卧 rot-x 90（真悬垂，压力测试）",
                      tris2, loops2, zb2, nl2, 0.2))
    tris3 = _mushroom()
    cases.append(("synthetic mushroom（φ40 帽 + φ12 柱）",
                  *_slice_model(stl2src, dz=0.2, tris=tris3), 0.2))

    t_all = time.time()
    for name, tris, loops, zb, nl, dz in cases:
        cfgs = [("tree", dict(base, algorithm="tree", tris=None)),
                ("pillar", dict(base, algorithm="pillar", tris=None))]
        _case(name, tris, loops, zb, nl, dz, cfgs, not args.no_check)
        # 面法向法对照（只跑 tree）
        _case(name + " [面法向悬垂判据]", tris, loops, zb, nl, dz,
              [("tree", dict(base, algorithm="tree", tris=tris))], False)
    print("\n自测结束，总耗时 %.1fs" % (time.time() - t_all))


if __name__ == "__main__":
    main()
