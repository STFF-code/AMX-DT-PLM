# -*- coding: utf-8 -*-
"""
config_server.py —— 切片前的"摆位 / 选策略"本地小服务

流程（由 run.ps1 拉起）：
    1) 起一个只监听 127.0.0.1 的 HTTP 服务，端口随机
    2) 把 URL 写进 --urlfile，run.ps1 轮询到就打开浏览器
    3) 页面里摆好模型 / 选好支撑与填充，点"保存并切片"
       → POST /save → 写 --out 指定的临时配置 → 进程退出
       （run.ps1 只把这份配置用于本次切片，切片结束即删除）
    4) 点"取消"或超时 → 进程退出，不写文件

    工艺参数配置（跨零件复用）由页面的「参数配置」维护：
       GET  /profiles         列出已保存配置
       POST /profiles/save    {name, params} 保存/覆盖（name 留空 → 配置1、配置2…）
       POST /profiles/delete  {name} 删除
    配置保存在 --profiles 指定的 JSON（默认 tools/print-pipeline/profiles.json），
    只含工艺参数（层高/带宽/点距/填充/支撑/周长环），不含零件摆位 offset/rot。

接口总览：
    GET  /            页面
    GET  /model.json  三角面（已抽稀）、工作区、包围盒、默认值
    GET  /profiles    已保存的工艺参数配置
    POST /save        {offset, rot, fill, support, layer_height, bead, hatch, step, contour}
    POST /profiles/save, /profiles/delete
    POST /cancel      退出不保存

只依赖标准库 + numpy（读 STL 借 slice/stl2src.py 的 read_stl）。
"""
import argparse
import http.server
import json
import os
import socketserver
import sys
import tempfile
import threading
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', 'slice'))
from stl2src import read_stl, transform_tris            # noqa: E402

# 机器人可打印区（基底系 mm）——与 run.ps1 保持一致
WORK = {'x0': 5.0, 'x1': 92.0, 'y0': 48.0, 'y1': 142.0, 'z0': 0.0, 'z1': 130.0}
PLACE = {'x': 50.0, 'y': 95.0}

FILL_TYPES = ('line', 'zigzag', 'grid', 'concentric', 'honeycomb')
SUPPORT_ALGOS = ('tree', 'pillar')
MAX_PROFILE_NAME = 40
PROFILE_LOCK = threading.Lock()


def load_model(path, max_tris=4000):
    tri = read_stl(path)
    v = tri.reshape(-1, 3)
    bbox = [[float(v[:, 0].min()), float(v[:, 1].min()), float(v[:, 2].min())],
            [float(v[:, 0].max()), float(v[:, 1].max()), float(v[:, 2].max())]]
    n = len(tri)
    if n > max_tris:
        # 按面积取最大的 max_tris 个（保住大面/轮廓，细节略去）
        a = tri[:, 0]
        b = tri[:, 1]
        c = tri[:, 2]
        area = np.linalg.norm(np.cross(b - a, c - a), axis=1)
        idx = np.argsort(-area)[:max_tris]
        tri = tri[idx]
    # 发扁平数组：前端按 tris[i*3+k] 直接取数（嵌套点数组会让前端算出 NaN）
    return tri, bbox, n, [float(v) for v in tri.reshape(-1, 3).ravel()]


def auto_offset(bbox):
    """模型不在工作区里就返回一个把它居中到台面的 offset；否则给了也白给"""
    (x0, y0, z0), (x1, y1, z1) = bbox
    cx, cy = (x0 + x1) / 2.0, (y0 + y1) / 2.0
    return [round(PLACE['x'] - cx, 3), round(PLACE['y'] - cy, 3), round(-z0, 3)]


# ============================================================
# 工艺参数配置（profiles.json）——跨零件复用，不含摆位
# ============================================================
def default_profiles_path():
    return os.path.normpath(os.path.join(HERE, '..', 'profiles.json'))


def _num(obj, key, lo, hi, where=''):
    v = obj.get(key)
    if v is None:
        raise ValueError('缺少参数 %s%s' % (where, key))
    if isinstance(v, bool) or not isinstance(v, (int, float)):
        raise ValueError('参数 %s%s 必须是数字' % (where, key))
    v = float(v)
    if v != v or v in (float('inf'), float('-inf')):
        raise ValueError('参数 %s%s 不是有效数字' % (where, key))
    if v < lo or v > hi:
        raise ValueError('参数 %s%s 超出范围（%g ~ %g）' % (where, key, lo, hi))
    return v


def _bool(obj, key, where=''):
    v = obj.get(key)
    if isinstance(v, bool):
        return v
    if isinstance(v, int) and v in (0, 1):
        return bool(v)
    raise ValueError('参数 %s%s 必须是 true / false' % (where, key))


def normalize_profile(p):
    """把页面提交的参数收窄成标准结构；不合法时抛 ValueError。"""
    if not isinstance(p, dict):
        raise ValueError('params 必须是对象')
    fill = p.get('fill')
    support = p.get('support')
    if not isinstance(fill, dict):
        raise ValueError('缺少 fill 对象')
    if not isinstance(support, dict):
        raise ValueError('缺少 support 对象')

    layer_h = _num(p, 'layer_height', 0.02, 2.0)
    bead = _num(p, 'bead', 0.2, 10.0)
    step = _num(p, 'step', 0.1, 5.0)
    ftype = fill.get('type')
    if ftype not in FILL_TYPES:
        raise ValueError('未知填充类型：%r' % (ftype,))
    spacing = _num(fill, 'spacing_mm', 0.3, 5.0, 'fill.')
    angle = _num(fill, 'angle_deg', -180.0, 180.0, 'fill.')
    per = _num(fill, 'per_layer_deg', -180.0, 180.0, 'fill.')
    dens = _num(fill, 'density', 0.2, 3.0, 'fill.')
    algo = support.get('algorithm')
    if algo not in SUPPORT_ALGOS:
        raise ValueError('未知支撑算法：%r' % (algo,))
    enabled = _bool(support, 'enabled', 'support.')
    over = _num(support, 'overhang_deg', 10.0, 80.0, 'support.')
    sup_space = _num(support, 'spacing_mm', 1.0, 10.0, 'support.')
    foot = _num(support, 'foot_margin_mm', 0.1, 5.0, 'support.')
    contour = _bool(p, 'contour')

    # margin_mm 与界面/切片器的算法保持一致：始终由带宽推导
    margin = max(0.0, round(bead / 2.0 - 0.1, 3))
    return {
        'layer_height': layer_h,
        'bead': bead,
        'hatch': spacing,
        'step': step,
        'fill': {
            'type': ftype, 'spacing_mm': spacing, 'angle_deg': angle,
            'per_layer_deg': per, 'density': dens, 'margin_mm': margin,
        },
        'support': {
            'enabled': enabled, 'algorithm': algo, 'overhang_deg': over,
            'spacing_mm': sup_space, 'foot_margin_mm': foot,
        },
        'contour': contour,
    }


def normalize_profile_name(name):
    if name is None:
        name = ''
    if not isinstance(name, str):
        raise ValueError('配置名称必须是文字')
    name = name.strip()
    if len(name) > MAX_PROFILE_NAME:
        raise ValueError('配置名称最长 %d 个字' % MAX_PROFILE_NAME)
    if any(ord(c) < 32 or ord(c) == 127 for c in name):
        raise ValueError('配置名称不能包含控制字符')
    return name


def next_default_name(profiles):
    n = 1
    while ('配置%d' % n) in profiles:
        n += 1
    return '配置%d' % n


def load_profiles(path):
    """读取 profiles.json；不存在 → 空。文件损坏时抛 ValueError（绝不覆盖用户数据）。"""
    if not os.path.exists(path):
        return {}
    try:
        with open(path, 'r', encoding='utf-8') as f:
            data = json.load(f)
    except Exception as e:
        raise ValueError('配置文件无法解析（%s）' % e)
    if not isinstance(data, dict) or not isinstance(data.get('profiles'), dict):
        raise ValueError('配置文件格式不正确，应为 {"profiles": {...}}')
    return data['profiles']


def save_profiles(path, profiles):
    """原子写入 profiles.json，避免写到一半损坏。"""
    path = os.path.abspath(path)
    d = os.path.dirname(path)
    os.makedirs(d, exist_ok=True)
    fd, tmp = tempfile.mkstemp(prefix='.profiles-', suffix='.tmp', dir=d)
    try:
        with os.fdopen(fd, 'w', encoding='utf-8') as f:
            json.dump({'profiles': profiles}, f, ensure_ascii=False, indent=2)
            f.write('\n')
        os.replace(tmp, path)
    except Exception:
        try:
            os.unlink(tmp)
        except OSError:
            pass
        raise


def profiles_payload(profiles, **extra):
    out = {
        'ok': True,
        'profiles': [{'name': k, 'params': v} for k, v in profiles.items()],
        'next_name': next_default_name(profiles),
    }
    out.update(extra)
    return out


class Handler(http.server.BaseHTTPRequestHandler):
    stl_path = ''
    out_path = ''
    profiles_path = default_profiles_path()
    url_file = ''
    deadline = 0.0
    tri = None
    bbox = None
    n_tris = 0
    verts = None

    def log_message(self, fmt, *args):
        pass                                    # 静音，别把控制台刷满

    def _send(self, code, body, ctype='application/json; charset=utf-8'):
        if isinstance(body, str):
            body = body.encode('utf-8')
        self.send_response(code)
        self.send_header('Content-Type', ctype)
        self.send_header('Content-Length', str(len(body)))
        self.send_header('Cache-Control', 'no-store')
        self.end_headers()
        try:
            self.wfile.write(body)
        except Exception:
            pass

    def _send_json(self, code, obj):
        self._send(code, json.dumps(obj, ensure_ascii=False))

    def do_GET(self):
        path = self.path.split('?', 1)[0]
        if path in ('/', '/index.html'):
            p = os.path.join(HERE, 'index.html')
            if not os.path.exists(p):
                self._send(500, 'index.html 缺失', 'text/plain; charset=utf-8')
                return
            with open(p, 'rb') as f:
                self._send(200, f.read(), 'text/html; charset=utf-8')
            return
        if path == '/model.json':
            data = {
                'stl': os.path.basename(self.stl_path),
                'tris': self.verts,
                'n_original': self.n_tris,
                'n_preview': len(self.verts) // 9,
                'bbox': self.bbox,
                'work': WORK,
                'place': PLACE,
                'auto_offset': auto_offset(self.bbox),
            }
            self._send(200, json.dumps(data, separators=(',', ':')))
            return
        if path == '/profiles':
            try:
                with PROFILE_LOCK:
                    profs = load_profiles(self.profiles_path)
                self._send_json(200, profiles_payload(profs))
            except ValueError as e:
                self._send_json(500, {'ok': False, 'error': str(e)})
            return
        self._send(404, '{"error":"not found"}')

    @staticmethod
    def _save_profile(profs, body):
        name = normalize_profile_name(body.get('name'))
        params = normalize_profile(body.get('params'))
        if not name:
            name = next_default_name(profs)
        created = name not in profs
        old = profs.get(name)
        if isinstance(old, dict) and isinstance(old.get('note'), str):
            params = dict(params)
            params['note'] = old['note']       # 覆盖时保留备注（导出格式里的 note）
        profs[name] = params
        return {'name': name, 'created': created, 'overwritten': not created}

    @staticmethod
    def _delete_profile(profs, body):
        name = normalize_profile_name(body.get('name'))
        if not name:
            raise ValueError('缺少配置名称')
        if name not in profs:
            raise ValueError('配置不存在：%s' % name)
        del profs[name]
        return {'name': name}

    def do_POST(self):
        path = self.path.split('?', 1)[0]
        n = int(self.headers.get('Content-Length') or 0)
        raw = self.rfile.read(n) if n else b''
        if path in ('/profiles/save', '/profiles/delete'):
            try:
                try:
                    body = json.loads(raw.decode('utf-8'))
                except Exception as e:
                    raise ValueError('请求不是合法 JSON：%s' % e)
                if not isinstance(body, dict):
                    raise ValueError('请求体必须是 JSON 对象')
                with PROFILE_LOCK:
                    profs = load_profiles(self.profiles_path)
                    if path == '/profiles/save':
                        result = self._save_profile(profs, body)
                    else:
                        result = self._delete_profile(profs, body)
                    save_profiles(self.profiles_path, profs)
                self._send_json(200, profiles_payload(profs, **result))
            except ValueError as e:
                self._send_json(400, {'ok': False, 'error': str(e)})
            except Exception as e:
                self._send_json(500, {'ok': False, 'error': '保存配置失败：%s' % e})
            return
        if path == '/save':
            try:
                cfg = json.loads(raw.decode('utf-8'))
            except Exception as e:
                self._send(400, json.dumps({'ok': False, 'error': '配置不是合法 JSON：%s' % e}))
                return
            if not isinstance(cfg, dict):
                self._send(400, json.dumps({'ok': False, 'error': '配置必须是 JSON 对象'}, ensure_ascii=False))
                return
            cfg['stl'] = os.path.abspath(self.stl_path)
            os.makedirs(os.path.dirname(os.path.abspath(self.out_path)) or '.', exist_ok=True)
            with open(self.out_path, 'w', encoding='utf-8') as f:
                json.dump(cfg, f, ensure_ascii=False, indent=2)
            self._send(200, json.dumps({'ok': True, 'saved': os.path.abspath(self.out_path)},
                                       ensure_ascii=False))
            threading.Timer(0.3, lambda: os._exit(0)).start()
            return
        if path == '/cancel':
            self._send(200, '{"ok":true}')
            threading.Timer(0.3, lambda: os._exit(0)).start()
            return
        self._send(404, '{"error":"not found"}')


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--stl', required=True)
    ap.add_argument('--out', required=True, help='本次切片使用 config.json 临时路径')
    ap.add_argument('--profiles', default=default_profiles_path(),
                    help='工艺参数配置文件')
    ap.add_argument('--urlfile', default=None, help='访问地址供 run.ps1 读取')
    ap.add_argument('--timeout', type=float, default=1800.0, help='秒；超时自动退出且不保存')
    ap.add_argument('--port', type=int, default=0)
    ap.add_argument('--max-tris', type=int, default=4000, help='预览三角面上限')
    a = ap.parse_args()

    tri, bbox, n_tris, verts = load_model(a.stl, a.max_tris)
    Handler.stl_path = a.stl
    Handler.out_path = a.out
    Handler.profiles_path = os.path.abspath(a.profiles)
    Handler.url_file = a.urlfile
    Handler.tri = tri
    Handler.bbox = bbox
    Handler.n_tris = n_tris
    Handler.verts = verts
    Handler.deadline = time.time() + max(30.0, a.timeout)

    class Server(socketserver.ThreadingTCPServer):
        allow_reuse_address = True
        daemon_threads = True

    httpd = Server(('127.0.0.1', a.port), Handler)
    port = httpd.server_address[1]
    url = 'http://127.0.0.1:%d/' % port
    print('MODEL %s  三角面 %d（预览 %d）' % (os.path.basename(a.stl), n_tris, len(verts) // 3))
    print('PROFILES %s' % Handler.profiles_path)
    print('URL   %s' % url, flush=True)
    if a.urlfile:
        with open(a.urlfile, 'w', encoding='utf-8') as f:
            f.write(url)

    def watchdog():
        while time.time() < Handler.deadline:
            time.sleep(1.0)
        print('TIMEOUT 超时未保存，退出', flush=True)
        os._exit(2)

    threading.Thread(target=watchdog, daemon=True).start()
    try:
        httpd.serve_forever(poll_interval=0.2)
    except KeyboardInterrupt:
        pass


if __name__ == '__main__':
    main()
