# -*- coding: utf-8 -*-
"""
src2csv.py —— NX CAM(KRL) .src 轨迹 → Unity 数字孪生机械臂关节角 CSV 生成器
=========================================================================

用途
----
读 NX CAM Robotics 后处理出的 KUKA-KRL（.src / .txt），把其中 LIN 行的
X,Y,Z,A,B,C 位姿逐点做**逆运动学**，输出 `TrajectoryPlayer.cs` 能直接播放的 CSV：
    time_ms,A1,A2,A3,A4,A5,A6,x,y,z,e_total,layer

运动学不是用 DH 表近似，而是从 Unity 场景 `twinModel-roboticArm.unity` 的
Transform 层级 + `RobotArmController` 组件解出来的真实链（见 §1 常量）。

用法
----
    python src2csv.py --src "B0_05_100_0_5 - .txt" --out traj_B0.csv
    python src2csv.py --src x.src --out traj_x.csv --nx-out ..\output\nx_traj\nx_traj_x.csv
    python src2csv.py --src x.src --out traj_x.csv --nx-out nx.csv --nx-start 0 --nx-end 60
    python src2csv.py --src x.src --out y.csv --psi 120
    python src2csv.py --src x.src --out y.csv --psi auto
    python src2csv.py --src x.src --out y.csv --check-scene "twinModel-roboticArm.unity"
    python src2csv.py --src x.src --dry-run            # 只体检不写文件

参数
----
--src           源程序路径（GBK / UTF-8 / latin-1 自动识别）
--out           输出 CSV
--psi           工具绕喷出方向的滚转角(度)，默认 120；"auto" 自动挑
--base-offset   基底系→模型系平移 "x,y,z"，默认 -385.1972,-125.582425,-50
--vel           源程序无 $VEL.CP 时的兜底速度(mm/s)，默认 1.7
--check-scene   解析 Unity 场景，校验内置运动链常量是否仍与场景一致
--dry-run       不写 CSV
--nx-out        同时写 NX MCD 用的轨迹 CSV（NX 契约 v1：t_s,q1..q6；秒；度；
                零位=装配保存姿态(全 0)、轴方向已核对，所以 q 直接就是本脚本的 Q 列，不再做符号/零位变换）
--nx-start/--nx-end  只把 [start,end] 秒窗口写进 NX 文件（t_s 相对窗口起点归零；边界线性插值）

依赖：numpy。
"""

import argparse
import csv
import io
import math
import os
import re
import sys

import numpy as np

# =====================================================================
# 1. 运动链常量（从 twinModel-roboticArm.unity 解出，勿随意改；
#    用 --check-scene 校验）
#    坐标系：Unity 里 Links 物体 rot(-90°,0,0) scale 0.001，
#    故 Links 局部系 = mm、Z 向上、右手系。
# =====================================================================
NODE_T = [                      # nodeL(i+1) 相对 Link(i) 的局部平移 (mm)
    (0.0, 0.0, 219.7),
    (0.0, 25.0, 180.3),
    (0.0, 0.0, 560.0),
    (0.0, 205.0, 25.0),
    (48.0, 310.0, 0.0),
    (-48.0, 67.0, 0.0),
]
JOINT_AXIS = [                  # 各 Link 的本地旋转轴（RobotArmController.joints[]）
    (0.0, 0.0, 1.0),            # A1
    (1.0, 0.0, 0.0),            # A2
    (1.0, 0.0, 0.0),            # A3
    (0.0, 1.0, 0.0),            # A4
    (1.0, 0.0, 0.0),            # A5
    (0.0, 1.0, 0.0),            # A6
]
TOOLS_POS = (0.0, 23.0, 0.0)          # Tools 相对 Link6 的平移
TOOLS_RX_DEG = 90.0                   # Tools 的 Rx(90°)
NOZZLE_POS = (0.0, -68.0, -164.27)    # 喷嘴尖点(TCP) 相对 Tools

DEFAULT_BASE_OFFSET = (-385.1972, -125.582425, -50.0)   # 基底系里 Link0 原点
DEFAULT_PSI = 120.0
D2R = math.pi / 180.0


# =====================================================================
# 2. 基础几何
# =====================================================================
def rot_axis(axis, deg):
    a = np.asarray(axis, float)
    a = a / np.linalg.norm(a)
    K = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
    th = deg * D2R
    return np.eye(3) + math.sin(th) * K + (1 - math.cos(th)) * (K @ K)


def rot_x(deg):
    c, s = math.cos(deg * D2R), math.sin(deg * D2R)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])


def kuka_abc_to_R(abc):
    """KUKA A,B,C = Z-Y-X 欧拉角 → 旋转矩阵"""
    A, B, C = (v * D2R for v in abc)
    ca, sa = math.cos(A), math.sin(A)
    cb, sb = math.cos(B), math.sin(B)
    cc, sc = math.cos(C), math.sin(C)
    Rz = np.array([[ca, -sa, 0], [sa, ca, 0], [0, 0, 1]])
    Ry = np.array([[cb, 0, sb], [0, 1, 0], [-sb, 0, cb]])
    Rx = np.array([[1, 0, 0], [0, cc, -sc], [0, sc, cc]])
    return Rz @ Ry @ Rx


def H(R=None, p=None):
    m = np.eye(4)
    if R is not None:
        m[:3, :3] = R
    if p is not None:
        m[:3, 3] = p
    return m


# =====================================================================
# 3. 正运动学（模型 Links 局部系）
# =====================================================================
def fk_all(q):
    """返回 (喷嘴系 4x4, 各关节位置[6], 各关节轴方向[6])"""
    M = np.eye(4)
    jp, ja = [], []
    for i in range(6):
        M = M @ H(p=np.array(NODE_T[i], float))                  # nodeL(i+1)
        jp.append(M[:3, 3].copy())
        ax = np.asarray(JOINT_AXIS[i], float)
        ja.append(M[:3, :3] @ (ax / np.linalg.norm(ax)))
        M = M @ H(R=rot_axis(JOINT_AXIS[i], q[i]))               # Link 的关节旋转
    M = M @ H(R=rot_x(TOOLS_RX_DEG), p=np.array(TOOLS_POS, float))
    M = M @ H(p=np.array(NOZZLE_POS, float))
    return M, jp, ja


def tool_dir(q):
    """喷出方向 = 喷嘴系 -z（等价 Link6 的 +Y）"""
    M, _, _ = fk_all(q)
    return M[:3, :3] @ np.array([0.0, 0.0, -1.0])


# =====================================================================
# 4. 逆解（位置 3 + 姿态 3，解析几何雅可比，严格 LM，单位「每度」）
# =====================================================================
def so3_log(R):
    c = max(-1.0, min(1.0, (np.trace(R) - 1) / 2))
    th = math.acos(c)
    if th < 1e-12:
        return np.zeros(3)
    if abs(math.pi - th) < 1e-6:
        A = (R + np.eye(3)) / 2
        ax = np.sqrt(np.clip(np.diag(A), 0, None))
        n = np.linalg.norm(ax)
        return np.zeros(3) if n < 1e-12 else ax / n * th
    v = np.array([R[2, 1] - R[1, 2], R[0, 2] - R[2, 0], R[1, 0] - R[0, 1]])
    return v / (2 * math.sin(th)) * th


class IK:
    def __init__(self, w_ori=200.0):
        self.w_ori = w_ori          # mm/rad

    def _res(self, q, target, Rn):
        M, jp, ja = fk_all(q)
        p, R = M[:3, 3], M[:3, :3]
        ep = p - target
        eo = so3_log(R.T @ Rn)
        Jp = np.zeros((3, 6))
        Jr = np.zeros((3, 6))
        for i in range(6):
            Jp[:, i] = np.cross(ja[i], p - jp[i]) * D2R      # 关节以「度」为单位
            Jr[:, i] = -(R.T @ ja[i]) * D2R
        r = np.concatenate([ep, self.w_ori * eo])
        J = np.vstack([Jp, self.w_ori * Jr])
        return r, J, ep, eo

    def solve(self, target, Rn, q0, iters=40, max_step_deg=15.0,
              eps_p=1e-5, eps_o=1e-7, lam0=1e-3):
        q = np.array(q0, float)
        r, J, ep, eo = self._res(q, target, Rn)
        cost = float(r @ r)
        lam = lam0
        best_cost, best_q = cost, q.copy()
        step = np.zeros(6)
        for _ in range(iters):
            if not np.all(np.isfinite(r)):
                break
            if np.linalg.norm(ep) < eps_p and np.linalg.norm(eo) < eps_o:
                break
            A = J.T @ J
            g = J.T @ r
            ok = False
            for _try in range(5):
                try:
                    step = -np.linalg.solve(A + lam * np.eye(6), g)
                except np.linalg.LinAlgError:
                    step = -np.linalg.pinv(A + lam * np.eye(6)) @ g
                mx = np.max(np.abs(step))
                if mx > max_step_deg:
                    step *= max_step_deg / mx
                qn = q + step
                rn, Jn, epn, eon = self._res(qn, target, Rn)
                cn = float(rn @ rn)
                if np.isfinite(cn) and cn < cost:
                    q, r, J, cost = qn, rn, Jn, cn
                    lam = max(lam * 0.25, 1e-12)
                    ok = True
                    if cost < best_cost:
                        best_cost, best_q = cost, q.copy()
                    break
                lam = min(lam * 10.0, 1e10)
            if not ok:
                break
            if np.max(np.abs(step)) < 1e-11:
                break
        q = best_q
        _, _, ep, eo = self._res(q, target, Rn)
        return q, float(np.linalg.norm(ep)), float(np.linalg.norm(eo))


# =====================================================================
# 5. 姿态：KUKA A,B,C + 滚转 psi → 目标喷嘴系
#    约定：喷嘴系 -z = 喷出方向 = KUKA 工具 Z 轴
# =====================================================================
def nozzle_frame(abc, psi_deg):
    R = kuka_abc_to_R(abc)
    D = R[:, 2] / np.linalg.norm(R[:, 2])
    z = -D
    x0 = R[:, 0]
    x = x0 - (x0 @ z) * z
    n = np.linalg.norm(x)
    if n < 1e-9:
        tmp = np.array([1.0, 0.0, 0.0]) if abs(z[0]) < 0.9 else np.array([0.0, 1.0, 0.0])
        x = tmp - (tmp @ z) * z
        n = np.linalg.norm(x)
    x = x / n
    y = np.cross(z, x)
    c, s = math.cos(psi_deg * D2R), math.sin(psi_deg * D2R)
    return np.column_stack([c * x + s * y, -s * x + c * y, z])


# =====================================================================
# 6. 解析源程序
# =====================================================================
RE_LIN = re.compile(
    r'\{\s*X\s+(-?[\d.]+)\s*,\s*Y\s+(-?[\d.]+)\s*,\s*Z\s+(-?[\d.]+)\s*,\s*'
    r'A\s+(-?[\d.]+)\s*,\s*B\s+(-?[\d.]+)\s*,\s*C\s+(-?[\d.]+)')
RE_VEL = re.compile(r'\$VEL\.CP\s*=\s*([\d.]+)')


def parse_src(path):
    raw = io.open(path, 'rb').read()
    for enc in ('gbk', 'utf-8', 'latin-1'):
        try:
            txt = raw.decode(enc)
            break
        except UnicodeDecodeError:
            continue
    vel = None
    pts, vels, n_ptp = [], [], 0
    for ln in txt.splitlines():
        mv = RE_VEL.search(ln)
        if mv:
            vel = float(mv.group(1))
            continue
        s = ln.strip()
        if not s or s.startswith(';'):
            continue
        if s.startswith('LIN'):
            m = RE_LIN.search(s)
            if m:
                pts.append([float(x) for x in m.groups()])
                vels.append(vel)
        elif s.startswith('PTP'):
            n_ptp += 1
    return np.array(pts, float), vels, n_ptp


# =====================================================================
# 7. 场景链校验（可选）
# =====================================================================
def resolve_chain_from_scene(scene_path):
    HEAD = re.compile(r'^--- !u!(\d+) &(\d+)')
    blocks, cur = {}, None
    for line in io.open(scene_path, encoding='utf-8', errors='replace'):
        m = HEAD.match(line)
        if m:
            cur = m.group(2)
            blocks[cur] = {'class': m.group(1), 'lines': []}
            continue
        if cur is not None:
            blocks[cur]['lines'].append(line.rstrip('\n'))

    def field(b, key):
        for ln in b['lines']:
            s = ln.strip()
            if s.startswith(key + ':'):
                return s[len(key) + 1:].strip()
        return None

    def refid(s):
        if not s:
            return None
        m = re.search(r'fileID:\s*(-?\d+)', s)
        return None if (not m or m.group(1) == '0') else m.group(1)

    def comp(b, key, comps):
        line = field(b, key)
        if line is not None and line.startswith('{'):
            d = {}
            for p in line.strip('{} ').split(','):
                if ':' in p:
                    k, v = p.split(':', 1)
                    d[k.strip()] = v.strip()
            return [float(d[a]) for a in comps] if all(a in d for a in comps) else None
        out = []
        for a in comps:
            v = field(b, key + '.' + a)
            if v is None:
                return None
            out.append(float(v))
        return out

    go_name = {}
    for fid, b in blocks.items():
        if b['class'] == '1':
            go_name[fid] = field(b, 'm_Name')

    trans = {}
    for fid, b in blocks.items():
        if b['class'] != '4':
            continue
        if refid(field(b, 'm_PrefabInstance')):
            continue
        trans[fid] = {'pos': comp(b, 'm_LocalPosition', 'xyz'),
                      'rot': comp(b, 'm_LocalRotation', 'xyzw'),
                      'name': go_name.get(refid(field(b, 'm_GameObject')))}
    for fid, b in blocks.items():
        if b['class'] != '1001':
            continue
        props, curprop = {}, None
        for ln in b['lines']:
            s = ln.strip()
            if s.startswith('m_TransformParent:'):
                curprop = None
            elif s.startswith('propertyPath:'):
                curprop = s.split('propertyPath:', 1)[1].strip()
            elif s.startswith('value:') and curprop is not None:
                props[curprop] = s.split('value:', 1)[1].strip().strip('"')
                curprop = None
        pos = ([float(props['m_LocalPosition.' + a]) for a in 'xyz']
               if 'm_LocalPosition.x' in props else None)
        trans[fid] = {'pos': pos, 'rot': None, 'name': props.get('m_Name')}

    out = {}
    for fid, n in trans.items():
        if n.get('name') and n.get('pos') is not None:
            out[n['name']] = n
    return out


def check_scene(scene_path):
    print('\n=== 场景链校验 ===')
    ref = resolve_chain_from_scene(scene_path)
    checks = [('nodeL1', NODE_T[0]), ('nodeL2', NODE_T[1]), ('nodeL3', NODE_T[2]),
              ('nodeL4', NODE_T[3]), ('nodeL5', NODE_T[4]), ('nodeL6', NODE_T[5]),
              ('Tools', TOOLS_POS), ('Anchor_Fiber_Nozzle', NOZZLE_POS)]
    ok = True
    for name, want in checks:
        n = ref.get(name)
        if n is None:
            print('  %-20s 场景里没找到！' % name)
            ok = False
            continue
        d = float(np.linalg.norm(np.array(n['pos'], float) - np.array(want, float)))
        print('  %-20s %s 场景%s  内置%s  差 %.4f mm'
              % (name, 'OK ' if d < 1e-3 else 'DIFF', np.round(n['pos'], 3), want, d))
        ok &= d < 1e-3
    print('  → %s' % ('内置链与场景一致 ✓' if ok else '不一致 ✗：请更新 NODE_T / TOOLS_* / NOZZLE_POS'))
    return ok


# =====================================================================
# 8. 自动挑滚转角 psi
# =====================================================================
def pick_psi_auto(pts, base_off, ik, candidates=range(-180, 180, 15), sample=240):
    TGT = pts[:, :3] - np.asarray(base_off, float)
    idx = np.linspace(0, len(TGT) - 1, min(sample, len(TGT))).astype(int)
    rng = np.random.default_rng(4)
    rows = []
    for psi in candidates:
        seed = None
        for k in range(24):
            q0 = np.zeros(6) if k == 0 else rng.uniform(-170, 170, 6)
            q, pe, re = ik.solve(TGT[idx[0]], nozzle_frame(pts[0, 3:6], psi), q0, iters=90)
            if pe < 1e-5 and re < 1e-6:
                q = (q + 180) % 360 - 180
                if seed is None or np.abs(q).sum() < np.abs(seed).sum():
                    seed = q
        if seed is None:
            continue
        q = seed.copy()
        Q = [q]
        good = True
        for i in idx[1:]:
            q, pe, re = ik.solve(TGT[i], nozzle_frame(pts[i, 3:6], psi), q, iters=30)
            if pe > 5e-3 or re > 1e-5:
                good = False
                break
            Q.append(q)
        if not good or len(Q) < 3:
            continue
        Q = np.array(Q)
        rows.append((float(psi), float(np.abs(np.diff(Q, axis=0)).max()),
                     float(np.abs(Q[:, 4]).min()), float(np.abs(Q).sum(1).mean())))
    if not rows:
        return DEFAULT_PSI, []
    rows.sort(key=lambda r: (round(r[1], 2), -round(r[2], 2), r[3]))
    return rows[0][0], rows


def compute_extrude(pts, vels, base_vel=0.0017, z_tol=0.02, fast_ratio=3.0, d_tol=6.0):
    """判定每一段是否出料，返回长度 n 的 0/1 数组（第 i 位 = 从 i 走到 i+1 这一段）。

    非出料（空走）的三种情况：
      1) 抬刀/下刀：|ΔZ| > z_tol
      2) 快速段：该段 $VEL.CP > 打印速度 × fast_ratio（NX 与切片器都用 0.015 vs 0.0017）
      3) 长跨距：水平位移 > d_tol（没有速度信息的源程序靠这条兜底）
    """
    n = len(pts)
    if n < 2:
        return np.zeros(n, int)
    v = np.array([x if x else base_vel for x in vels], float)
    if len(v) < n:
        v = np.concatenate([v, np.full(n - len(v), base_vel)])
    dz = np.abs(np.diff(pts[:, 2]))
    dxy = np.linalg.norm(np.diff(pts[:, :2], axis=0), axis=1)
    fast = v[1:] > base_vel * fast_ratio
    ext_seg = (~(dz > z_tol)) & (~fast) & (~(dxy > d_tol))
    flag = np.ones(n, int)
    flag[:n - 1] = ext_seg.astype(int)
    flag[n - 1] = flag[n - 2]
    return flag


# =====================================================================
# 9. 主流程
# =====================================================================
def write_nx_csv(path, t_ms, Q, start_s=None, end_s=None):
    """写 NX MCD Runtime Behavior 用的轨迹 CSV（NX 契约 v1）。

    表头：t_s,q1,q2,q3,q4,q5,q6
      t_s   秒，相对窗口起点归零（原采样时刻，非均匀）
      q1..q6 关节角（度）。本管线的 Q 列就是"零位=装配保存姿态、方向已核对"的 NX 关节角，
             所以直接输出，不做任何符号/零位变换。
    窗口 [start_s, end_s]：缺省=全程；边界不在采样点上时用线性插值补一行。
    """
    t = np.asarray(t_ms, float) / 1000.0
    Q = np.asarray(Q, float)
    n = len(t)
    if n < 2:
        raise ValueError('write_nx_csv: 数据不足')
    t0, t1 = float(t[0]), float(t[-1])
    s = t0 if start_s is None else max(t0, float(start_s))
    e = t1 if end_s is None else min(t1, float(end_s))
    if e <= s:
        raise ValueError('NX 窗口无效: start=%s end=%s（数据范围 %.3f~%.3f 秒）' % (start_s, end_s, t0, t1))

    def at(tq):
        j = int(np.searchsorted(t, tq))
        if j <= 0:
            return Q[0].copy()
        if j >= n:
            return Q[-1].copy()
        span = t[j] - t[j - 1]
        u = 0.0 if span <= 0 else (tq - t[j - 1]) / span
        return Q[j - 1] + (Q[j] - Q[j - 1]) * u

    rows = [(s, at(s))]
    for i in range(n):
        if s < t[i] < e:
            rows.append((t[i], Q[i]))
    rows.append((e, at(e)))

    os.makedirs(os.path.dirname(os.path.abspath(path)) or '.', exist_ok=True)
    with io.open(path, 'w', encoding='utf-8', newline='') as f:
        f.write('t_s,q1,q2,q3,q4,q5,q6\n')
        for tg, qv in rows:
            f.write('%.6f,%.5f,%.5f,%.5f,%.5f,%.5f,%.5f\n' % ((tg - s,) + tuple(float(x) for x in qv)))
    print('\nNX 轨迹 : %s  (%d 行, 窗口 %.3f~%.3f s，t 归零到窗口起点)'
          % (path, len(rows), s, e))


def main():
    ap = argparse.ArgumentParser(description='KRL .src → 数字孪生机械臂关节角 CSV')
    ap.add_argument('--src', required=True)
    ap.add_argument('--out')
    ap.add_argument('--psi', default=str(DEFAULT_PSI))
    ap.add_argument('--base-offset', default=','.join(str(v) for v in DEFAULT_BASE_OFFSET))
    ap.add_argument('--vel', type=float, default=1.7)
    ap.add_argument('--check-scene', default=None)
    ap.add_argument('--dry-run', action='store_true')
    ap.add_argument('--range', default=None, help='只处理 a:b 范围内的 LIN 点（便于分段跑）')
    ap.add_argument('--seed-in', default=None, help='从 JSON 读首帧解（分段续跑用）')
    ap.add_argument('--seed-out', default=None, help='把末帧解写 JSON，供下一段接着跑')
    ap.add_argument('--append', action='store_true', help='追加写入（不写表头）')
    ap.add_argument('--nx-out', default=None, help='同时写 NX MCD 轨迹 CSV（t_s,q1..q6）')
    ap.add_argument('--nx-start', type=float, default=None, help='NX 输出窗口起点（秒；缺省=全程起点）')
    ap.add_argument('--nx-end', type=float, default=None, help='NX 输出窗口终点（秒；缺省=全程终点）')
    args = ap.parse_args()

    base_off = np.array([float(v) for v in args.base_offset.split(',')], float)

    if args.check_scene:
        check_scene(args.check_scene)

    pts, vels, n_ptp = parse_src(args.src)
    n = len(pts)
    if n < 2:
        sys.exit('源程序里没找到 LIN 点')
    print('\n源程序 : %s' % os.path.basename(args.src))
    print('LIN 点 : %d   （PTP %d 条被忽略：其关节值是 NX 假想机型值）' % (n, n_ptp))
    print('坐标   : X %.3f~%.3f  Y %.3f~%.3f  Z %.3f~%.3f' % (
        pts[:, 0].min(), pts[:, 0].max(), pts[:, 1].min(), pts[:, 1].max(),
        pts[:, 2].min(), pts[:, 2].max()))
    if args.range:
        a0, a1 = (int(v) for v in args.range.split(':'))
        print('分段   : 只处理第 %d~%d 点' % (a0, a1))
        pts = pts[a0:a1]
        vels = vels[a0:a1]
        n = len(pts)
    uniq_ori = len(np.unique(np.round(pts[:, 3:6], 4), axis=0))
    print('姿态   : A,B,C 唯一组合 %d 组（%s）'
          % (uniq_ori, '恒定' if uniq_ori == 1 else '逐点变化'))

    ik = IK()
    if str(args.psi).lower() == 'auto':
        print('\n[psi] 自动评估候选…')
        psi, table = pick_psi_auto(pts, base_off, ik)
        for r in table[:6]:
            print('   psi=%5.1f  最大跳变=%6.2f  min|q5|=%6.2f  |q|均值=%6.1f' % r)
        print('   → 选用 psi = %.1f' % psi)
    else:
        psi = float(args.psi)

    TGT = pts[:, :3] - base_off
    Rn0 = nozzle_frame(pts[0, 3:6], psi)

    # 首帧：多起点取 |q| 最小的解（或从 seed-in 续跑）
    import json as _json
    rng = np.random.default_rng(4)
    seed = None
    if args.seed_in and os.path.exists(args.seed_in):
        seed = np.array(_json.load(open(args.seed_in, encoding='utf-8'))['q'], float)
        print('续跑   : 用上一段末帧解 %s' % np.round(seed, 3))
    for k in range(60):
        q0 = np.zeros(6) if k == 0 else rng.uniform(-170, 170, 6)
        q, pe, re = ik.solve(TGT[0], Rn0, q0, iters=120)
        if pe < 1e-5 and re < 1e-6:
            q = (q + 180) % 360 - 180
            if seed is None or np.abs(q).sum() < np.abs(seed).sum():
                seed = q
    if seed is None:
        sys.exit('首帧无解：请检查 --base-offset 与 --psi')
    print('\n首帧解 q = %s' % np.round(seed, 3))

    # 逐帧跟踪
    Q = np.zeros((n, 6))
    Q[0] = seed
    q = seed.copy()
    bad = []
    for i in range(1, n):
        Rn = Rn0 if uniq_ori == 1 else nozzle_frame(pts[i, 3:6], psi)
        q, pe, re = ik.solve(TGT[i], Rn, q, iters=30)
        Q[i] = q
        if pe > 1e-3 or re > 1e-6:
            bad.append(i)
        if i % 10000 == 0:
            sys.stderr.write('  IK %d / %d  (%.0f%%)\n' % (i, n, 100.0 * i / n))
            sys.stderr.flush()
    print('IK 完成，残差超阈帧：%d' % len(bad))

    # 独立正解复核
    pk = np.zeros((n, 3))
    dk = np.zeros((n, 3))
    for i in range(n):
        M, _, _ = fk_all(Q[i])
        pk[i] = M[:3, 3]
        dk[i] = M[:3, :3] @ np.array([0.0, 0.0, -1.0])
    fk_pe = np.linalg.norm(pk - TGT, axis=1)
    R0 = kuka_abc_to_R(pts[0, 3:6])
    want_d = R0[:, 2] / np.linalg.norm(R0[:, 2])
    fk_de = np.degrees(np.arccos(np.clip(dk @ want_d, -1, 1)))
    jump = np.abs(np.diff(Q, axis=0))

    print('\n=== 复核 ===')
    print('正解位置误差 : 最大 %.3e mm，均值 %.2e mm' % (fk_pe.max(), fk_pe.mean()))
    print('喷出方向误差 : 最大 %.5f 度' % fk_de.max())
    for j, nm in enumerate(['A1', 'A2', 'A3', 'A4', 'A5', 'A6']):
        print('  %s : [%9.3f, %9.3f]  最大帧间跳变 %.3f 度'
              % (nm, Q[:, j].min(), Q[:, j].max(), jump[:, j].max()))
    print('  q5 离奇异 : 最小 |q5| = %.2f 度' % np.abs(Q[:, 4]).min())

    # 时间轴：按 $VEL.CP 分段，dt_ms = 段长(mm) / 速度(m/s)
    seg = np.linalg.norm(np.diff(pts[:, :3], axis=0), axis=1)
    vv = np.array([v if v else args.vel / 1000.0 for v in vels[1:]], float)
    vv = np.where(vv <= 0, args.vel / 1000.0, vv)
    t_ms = np.concatenate([[0.0], np.cumsum(seg / vv)])
    print('\n时间轴 : 总长 %.1f s，速度档位 %s mm/s'
          % (t_ms[-1] / 1000.0, sorted({round(v * 1000, 3) for v in vv})))

    # 信息列
    EXT = compute_extrude(pts, vels, args.vel / 1000.0)
    print('出料   : %d 段出料 / %d 段空走' % (int(EXT.sum()), int((EXT == 0).sum())))
    uniq_z = np.unique(np.round(pts[:, 2], 3))
    layer = np.searchsorted(uniq_z, np.round(pts[:, 2], 3))

    if args.dry_run:
        print('\n[dry-run] 未写文件')
        return
    if args.nx_out:
        write_nx_csv(args.nx_out, t_ms, Q, args.nx_start, args.nx_end)
    if not args.out:
        return
    os.makedirs(os.path.dirname(os.path.abspath(args.out)) or '.', exist_ok=True)
    mode = 'a' if args.append else 'w'
    with io.open(args.out, mode, encoding='utf-8', newline='') as f:
        w = csv.writer(f)
        if not args.append:
            w.writerow(['time_ms', 'A1', 'A2', 'A3', 'A4', 'A5', 'A6',
                        'x', 'y', 'z', 'extrude', 'e_total', 'layer'])
        for i in range(n):
            w.writerow(['%.1f' % t_ms[i]] + ['%.4f' % v for v in Q[i]] +
                       ['%.3f' % v for v in pts[i, :3]] + [str(int(EXT[i])), '0', str(int(layer[i]))])
    print('\n写出 : %s  (%.2f MB, %d 行)'
          % (args.out, os.path.getsize(args.out) / 1e6, n))
    if args.seed_out:
        _json.dump({'q': [float(v) for v in Q[-1]]}, open(args.seed_out, 'w', encoding='utf-8'))
        print('末帧解已存 : %s' % args.seed_out)


if __name__ == '__main__':
    main()
