# -*- coding: utf-8 -*-
# tools/nx/nx_mcd_export.py —— 枚举 MCD 对象（只读）+ 导出信号表（NX Journal，Python）
# 用法：NX 打开 cad/nx-parts/0复合材料打印机械臂.prt → 机电概念设计 → 工具 → Journal → 播放 → Python → 选本文件
# 说明 v2：v1 把 PhysicsManager 的集合当成方法调用（coll()），报 "object is not callable"；
#           实际它们是**属性**，应直接迭代：for o in pm.RigidBodies
import csv
import os
import traceback

import NXOpen

OUT_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), "nx-mcd", "exports")
OUT_TXT = os.path.join(OUT_DIR, "mcd_objects.txt")
OUT_CSV = os.path.join(OUT_DIR, "mcd_objects.csv")
OUT_SIG = os.path.join(OUT_DIR, "signals.csv")

lines = []
rows = []


def log(s):
    lines.append(str(s))


COLLS = [
    "RigidBodies", "CollisionBodies", "HingeJoints", "SlidingJoints", "CylindricalJoints", "AngularLimitJoints",
    "LinearLimitJoints", "FixedJoints", "BallJoints", "ScrewJoints", "RackPinions", "PlanarJoints",
    "PointOnCurveJoints", "CurveOnCurveJoints", "PathConstraintJoints", "SpeedControls", "PositionControls",
    "PositionSensors", "VelocitySensors", "DistanceSensors", "CollisionSensors", "Accelerometers", "Inclinometers",
    "ForceTorqueControls", "Gears", "SpringDampers", "Signals", "SignalConnections", "SignalMappingConnections",
    "SignalAdapters", "ExternalConnections", "ExternalSignalConfigurations", "SHMSignalConnections",
    "MCDSignalServerConfigurations", "RuntimeBehaviors", "RuntimeButtons", "RuntimeFormulas", "RuntimeNCs",
    "MotionProfiles", "Cams", "TransportSurfaces", "ReadWriteDevices", "SymbolTables", "TagForms", "TagTables",
    "Tracers", "VirtualAxis", "Measures", "Observers", "LimitSwitchs", "GenericSensors",
]


def attr(o, name):
    try:
        v = getattr(o, name)
        if v is None:
            return ""
        return str(v)
    except Exception:
        return ""


try:
    os.makedirs(OUT_DIR, exist_ok=True)
except Exception:
    pass

try:
    sess = NXOpen.Session.GetSession()
    work = sess.Parts.Work
    log("work part : %s" % str(getattr(work, "FullPath", "?")))
    pm = work.PhysicsManager
    log("PhysicsManager: OK")

    dumped_attrs = set()
    for cname in COLLS:
        try:
            coll = getattr(pm, cname, None)
            if coll is None:
                continue
            try:
                items = list(coll)
            except Exception as e:
                log("[ERR iter] %s : %r" % (cname, e))
                continue
            log("[%s] %d" % (cname, len(items)))
            for o in items:
                nm = attr(o, "Name")
                ext = attr(o, "ExternalSignalName")
                disp = attr(o, "DisplayName")
                typ = type(o).__name__
                rows.append((cname, typ, nm, ext, disp))
                log("      %s | %s%s%s" % (nm, typ, (" | ext=" + ext) if ext else "", (" | disp=" + disp) if disp else ""))
                if cname not in dumped_attrs and type(o).__name__ not in dumped_attrs:
                    dumped_attrs.add(type(o).__name__)
                    names = [n for n in dir(o) if not n.startswith("_")]
                    log("      [attrs] " + ", ".join(names[:70]))
        except Exception as e:
            log("[ERR] %s : %r" % (cname, e))

    # 信号导出（v1 已验证：10 个参数可用）
    try:
        pm.ExportSignalsToCsv(OUT_SIG, [], [], [], [], [], [], [], [], True, True)
        log("ExportSignalsToCsv: OK -> %s" % OUT_SIG)
    except Exception as e:
        log("ExportSignalsToCsv: ERR %r" % (e,))
except Exception:
    log("FATAL:\n" + traceback.format_exc())

try:
    with open(OUT_TXT, "w", encoding="utf-8") as f:
        f.write("\n".join(lines))
except Exception:
    pass

try:
    with open(OUT_CSV, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["collection", "type", "name", "external_signal_name", "display_name"])
        for r in rows:
            w.writerow(r)
except Exception:
    pass

try:
    print("\n".join(lines[:25]))
except Exception:
    pass
