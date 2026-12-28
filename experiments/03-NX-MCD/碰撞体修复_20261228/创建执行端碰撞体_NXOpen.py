# -*- coding: utf-8 -*-
# ============================================================================
# 创建执行端各段碰撞体（NXOpen / NX 2512 验证通过）
# 用法 A（NX 界面）：打开 0复合材料打印机械臂.prt（总装为工作部件），工具→操作记录→播放本脚本。
# 用法 B（批处理）：设置环境变量 COL_ROOT=总装.prt 绝对路径、COL_OUT=日志txt路径（可选）。
# 说明：
#   1) 碰撞体几何必须给【装配上下文中的实体 Body】（Component.FindOccurrence），不能给 Component 本体。
#   2) 新建 builder 默认 CollisionShape=Box 且无尺寸，直接 Commit 报 Empty value encountered；
#      本脚本显式设为 MultiConvex + Automatic 并调用 CalculateMultiConvex()。
#   3) 幂等：已存在同名 COL_ 对象则跳过。
# ============================================================================
import os, sys, traceback
import NXOpen
import NXOpen.Mechatronics as M

TARGETS = [u'执行端第一段', u'执行端第二段', u'执行端第三段', u'执行端第四段', u'执行端第五段', u'执行端第六段', u'执行端第七段']
NAME_PREFIX = u'COL_'
SHAPE = u'MultiConvex'          # MultiConvex / Convex / Mesh
HIGHLIGHT_ON_COLLISION = True   # 碰撞时高亮（还需在首选项中启用高亮开关）
PAUSE_ONCE_COLLIDE = False      # 碰撞后自动暂停：先保持 False，确认无相邻件误碰后再按需开启
STICK_COLLISION = False
SAVE_AFTER_CREATE = True        # 预览时可改 False；批处理传 COL_SAVE=0 也可关闭
CALC_BY_SHAPE = {u'MultiConvex': u'CalculateMultiConvex', u'Convex': u'CalculateConvex', u'Mesh': u'CalculateMesh'}

LINES = []
def log(s):
    LINES.append(s if isinstance(s, str) else str(s))
def flush():
    out = os.environ.get('COL_OUT')
    if out:
        import codecs
        with codecs.open(out, 'w', 'utf-8') as f: f.write(u'\n'.join(LINES))

def main():
    sess = NXOpen.Session.GetSession()
    root = os.environ.get('COL_ROOT')
    if root:
        rr = sess.Parts.OpenDisplay(root)
        work = rr[0] if isinstance(rr, tuple) else rr
    else:
        work = sess.Parts.Work
    if work is None:
        raise RuntimeError(u'没有工作部件：请先打开总装 0复合材料打印机械臂.prt')
    log(u'工作部件: ' + str(work.FullPath))
    pm = work.PhysicsManager
    rc = work.ComponentAssembly.RootComponent
    children = list(rc.GetChildren())
    shape_enum = M.CollisionBodyBuilder.CollisionShapeTypes
    prop_enum = M.CollisionBodyBuilder.ShapePropertyTypes
    existing = set(str(o.Name) for o in list(pm.CollisionBodies))
    created = 0; skipped = 0; failed = 0
    for key in TARGETS:
        name = NAME_PREFIX + key
        matches = [c for c in children if str(c.DisplayName).startswith(key)]
        if len(matches) != 1:
            log(u'[失败] %s：总装直接子件中找到 %d 个匹配（期望 1）' % (key, len(matches))); failed += 1; continue
        comp = matches[0]
        if name in existing:
            log(u'[跳过] 已存在碰撞体 ' + name); skipped += 1; continue
        try:
            if comp.IsSuppressed: raise RuntimeError(u'组件已抑制')
            part = comp.Prototype
            solids = [b for b in list(part.Bodies) if b.IsSolidBody]
            if len(solids) != 1: raise RuntimeError(u'原型部件中实体数量=%d（期望 1）' % len(solids))
            proto_body = solids[0]
            occ = comp.FindOccurrence(proto_body)
            if occ is None or not occ.IsSolidBody: raise RuntimeError(u'无法取得装配上下文中的实体 occurrence')
            cb = pm.CollisionBodies.CreateCollisionBodyBuilder(M.CollisionBody.Null)
            cb.Name = name
            if not cb.Geometry.Add(occ): raise RuntimeError(u'Geometry.Add 返回 False')
            cb.CollisionShape = getattr(shape_enum, SHAPE)
            cb.CollisionProperties = prop_enum.Automatic
            cb.HighlightOnCollision = HIGHLIGHT_ON_COLLISION
            cb.PauseOnceCollide = PAUSE_ONCE_COLLIDE
            cb.StickCollision = STICK_COLLISION
            getattr(cb, CALC_BY_SHAPE[SHAPE])()
            res = cb.Commit()
            cb.Destroy()
            created += 1
            log(u'[已创建] %s  shape=%s  properties=Automatic  highlight=%s  pause=%s  faces=%d  occTag=%s' % (name, SHAPE, HIGHLIGHT_ON_COLLISION, PAUSE_ONCE_COLLIDE, len(list(occ.GetFaces())), str(occ.Tag)))
        except Exception as e:
            failed += 1
            log(u'[失败] %s : %s' % (name, str(e).split('\n')[0]))
            try: cb.Destroy()
            except Exception: pass
    log(u'小结：created=%d skipped=%d failed=%d' % (created, skipped, failed))
    save = SAVE_AFTER_CREATE and os.environ.get('COL_SAVE', '1') != '0'
    if save and created > 0:
        try:
            work.Save(NXOpen.BasePartSaveComponents.TrueValue, NXOpen.BasePartCloseAfterSave.FalseValue)
            log(u'[保存] 已保存工作部件，IsModified=' + str(work.IsModified))
        except Exception as e:
            log(u'[保存失败] ' + str(e))
    for o in list(pm.CollisionBodies):
        log(u'  · 碰撞体列表: ' + str(o.Name))

try:
    main()
except Exception:
    log(u'FATAL\n' + traceback.format_exc())
flush()
for _l in LINES:
    try: print(_l)
    except Exception: pass
