# -*- coding: utf-8 -*-
"""
config_server.py —— 切片前的"摆位 / 选策略"本地小服务

流程（由 run.ps1 拉起）：
    1) 起一个只监听 127.0.0.1 的 HTTP 服务，随机端口
    2) 把 URL 写进 --urlfile，run.ps1 轮询到就打开浏览器
    3) 页面里摆好模型 / 选好支撑与填充，点"保存并切片"
       → POST /save → 写 config.json → 进程退出
    4) 点"取消"或超时 → 进程退出，不写文件

接口：
    GET  /            页面
    GET  /model.json  三角面（已抽稀）、工作区、包围盒、默认值
    POST /save        {offset, rot, fill, support, layer_height, bead, hatch, step}
    POST /cancel      退出不保存

只依赖标准库 + numpy（读 STL 借 slice/stl2src.py 的 read_stl）。
"""
import argparse
import http.server
import json
import os
import socketserver
import sys
import threading
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', 'slice'))
from stl2src import read_stl, transform_tris            # noqa: E402

# 机器人可打印区（基底系 mm）——与 run.ps1 保持一致
WORK = {'x0': 5.0, 'x1': 92.0, 'y0': 48.0, 'y1': 142.0, 'z0': 0.0, 'z1': 130.0}
PLACE = {'x': 50.0, 'y': 95.0}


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


class Handler(http.server.BaseHTTPRequestHandler):
    stl_path = ''
    out_path = ''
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

    def do_GET(self):
        if self.path in ('/', '/index.html'):
            p = os.path.join(HERE, 'index.html')
            if not os.path.exists(p):
                self._send(500, 'index.html 缺失', 'text/plain; charset=utf-8')
                return
            with open(p, 'rb') as f:
                self._send(200, f.read(), 'text/html; charset=utf-8')
            return
        if self.path.startswith('/model.json'):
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
        self._send(404, '{"error":"not found"}')

    def do_POST(self):
        n = int(self.headers.get('Content-Length') or 0)
        raw = self.rfile.read(n) if n else b''
        if self.path.startswith('/save'):
            try:
                cfg = json.loads(raw.decode('utf-8'))
            except Exception as e:
                self._send(400, json.dumps({'ok': False, 'error': '配置不是合法 JSON：%s' % e}))
                return
            cfg['stl'] = os.path.abspath(self.stl_path)
            os.makedirs(os.path.dirname(os.path.abspath(self.out_path)) or '.', exist_ok=True)
            with open(self.out_path, 'w', encoding='utf-8') as f:
                json.dump(cfg, f, ensure_ascii=False, indent=2)
            self._send(200, json.dumps({'ok': True, 'saved': os.path.abspath(self.out_path)},
                                       ensure_ascii=False))
            threading.Timer(0.3, lambda: os._exit(0)).start()
            return
        if self.path.startswith('/cancel'):
            self._send(200, '{"ok":true}')
            threading.Timer(0.3, lambda: os._exit(0)).start()
            return
        self._send(404, '{"error":"not found"}')


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--stl', required=True)
    ap.add_argument('--out', required=True, help='保存的 config.json 路径')
    ap.add_argument('--urlfile', default=None, help='把访问地址写在这里，供 run.ps1 读取')
    ap.add_argument('--timeout', type=float, default=1800.0, help='秒；超时自动退出且不保存')
    ap.add_argument('--port', type=int, default=0)
    ap.add_argument('--max-tris', type=int, default=4000, help='预览三角面上限')
    a = ap.parse_args()

    tri, bbox, n_tris, verts = load_model(a.stl, a.max_tris)
    Handler.stl_path = a.stl
    Handler.out_path = a.out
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
