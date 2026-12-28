# -*- coding: utf-8 -*-
# =====================================================================================
# tools/nx/nx_mcd_export.py  --  NX MCD export v3 (2026-12-28)
#
# What changed vs the 2026-12-24/27 v2:
#   v2 only wrote the object inventory (collection,type,name,external_signal_name,display_name)
#   plus signals.csv; no properties, no file fingerprint, no contract check, no runtime source.
#   v3 adds (all read-only; nothing is modified in the part):
#     - mcd_objects.csv     same 5 columns as before (kept for compatibility)
#     - mcd_objects.txt     human-readable: counts for every collection + per-object non-empty props
#     - mcd_properties.json structured dump: every collection/object + best-effort property values
#     - signals.csv         via PhysicsManager.ExportSignalsToCsv (same 10-arg call as v2, verified v1)
#     - runtime_behavior_source.cs.txt   best-effort extraction of the embedded RuntimeBehavior
#                           C# source from the saved .prt (same bytes-based method used 2026-12-27/28)
#     - manifest.json       run summary: time, script sha256, part path/size/mtime/sha256,
#                           collection counts, errors, v3 signal contract check (present/missing)
#
# Target data model: MCD refactor v3 (PlcMode=true read-only mirror of the real PLC):
#   required signals (PLC inputs): plc_m10 plc_m12 plc_m14 plc_m16 plc_m18 plc_m19 plc_m22
#                                  plc_hz_drive plc_hz_feed
#   local arm-demo signals (NOT mapped) : btn_motion btn_stop btn_reset
#   required controls : POS_J1..POS_J6, SPD_DRIVE, SPD_FEED
#   obsolete (expected absent/unmapped) : btn_feed, plc_hz_spool (optional), SPD_SPOOL (optional)
#
# Usage:  NX open cad/nx-parts/0复合材料打印机械臂.prt -> Mechatronics Concept Designer
#         -> Tools -> Journal -> Play -> Python -> select this file
#         (save the .prt first; the embedded-source extraction reads the saved file bytes)
# Output: <repo>/nx-mcd/exports/  (repo root = three levels above this script)
# =====================================================================================
from __future__ import division

import csv
import hashlib
import io
import json
import os
import time
import traceback

try:
    import NXOpen
except Exception:
    NXOpen = None


SCHEMA = "amx-mcd-export-v3"
SCRIPT_VERSION = "v3-2026-12-28"
SCRIPT_PATH = os.path.abspath(globals().get("__file__", "nx_mcd_export.py"))
OUT_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(SCRIPT_PATH))), "nx-mcd", "exports")
OUT_TXT = os.path.join(OUT_DIR, "mcd_objects.txt")
OUT_CSV = os.path.join(OUT_DIR, "mcd_objects.csv")
OUT_SIG = os.path.join(OUT_DIR, "signals.csv")
OUT_JSON = os.path.join(OUT_DIR, "mcd_properties.json")
OUT_MANIFEST = os.path.join(OUT_DIR, "manifest.json")
OUT_RT = os.path.join(OUT_DIR, "runtime_behavior_source.cs.txt")

# Every PhysicsManager collection we know / care about (same list as v2, unchanged).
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

# Generic NXObject attributes that are noise / risky to touch in a dump.
SKIP_PROPS = set([
    "OwningPart", "OwningComponent", "Prototype", "Attributes", "AttributeInformation", "AttributeType",
    "Tag", "NameLocation", "ObjectFont", "ObjectWidth", "LineFont", "Layer", "Blank", "Color",
    "Highlight", "Unhighlight", "RedisplayObject", "Print", "IsBlanked", "IsOccurrence",
    "CreateAttributeIterator", "FindObject", "GetAttributeTitlesByType", "GetUserAttributeCount",
    "GetUserAttributes", "GetUserAttributesAsStrings", "DeleteAllAttributesByType",
])

# v3 contract: what should exist after the 2026-12-28 refactor.
EXPECTED = {
    "required_signals_plc": ["plc_m10", "plc_m12", "plc_m14", "plc_m16", "plc_m18", "plc_m19", "plc_m22",
                             "plc_hz_drive", "plc_hz_feed"],
    "expected_local_signals": ["btn_motion", "btn_stop", "btn_reset"],
    "optional_spool": ["SPD_SPOOL", "plc_hz_spool"],
    "obsolete_should_be_absent_or_unmapped": ["btn_feed"],
    "required_position_controls": ["POS_J1", "POS_J2", "POS_J3", "POS_J4", "POS_J5", "POS_J6"],
    "required_speed_controls": ["SPD_DRIVE", "SPD_FEED"],
    "expected_behavior_objects": ["RuntimeCode(1)"],
}

RESULT = {
    "schema": SCHEMA,
    "script_version": SCRIPT_VERSION,
    "script_path": SCRIPT_PATH,
    "exported_at": time.strftime("%Y-%m-%dT%H:%M:%S%z"),
    "work_part": "",
    "part_file": {"path": "", "size": None, "mtime": None, "sha256": None},
    "script_sha256": None,
    "collections": {},
    "contract": {},
    "runtime_source": {"extracted": False, "chars": 0, "file": "runtime_behavior_source.cs.txt"},
    "errors": [],
    "warnings": [],
    "signals_csv_ok": False,
}
LINES = []
OBJ_ROWS = []
OBJ_JSON = []


def log(s):
    LINES.append(str(s))


def sha256_file(path):
    try:
        h = hashlib.sha256()
        with open(path, "rb") as fh:
            while True:
                chunk = fh.read(1024 * 1024)
                if not chunk:
                    break
                h.update(chunk)
        return h.hexdigest()
    except Exception as e:
        return "ERR:" + repr(e)


def jsonable(v, depth=0):
    """Convert an arbitrary NXOpen property value into something JSON-friendly."""
    if v is None or isinstance(v, bool) or isinstance(v, int):
        return v
    if isinstance(v, float):
        try:
            if v != v or v in (float("inf"), float("-inf")):
                return str(v)
        except Exception:
            pass
        return v
    if isinstance(v, str):
        return v if len(v) <= 2000 else v[:2000] + "...<truncated>"
    # UNICODE in py2
    try:
        if isinstance(v, unicode):  # noqa: F821
            s = unicode(v)  # noqa: F821
            return s if len(s) <= 2000 else s[:2000] + "...<truncated>"
    except Exception:
        pass
    if depth >= 3:
        return "<" + type(v).__name__ + ">"
    # vector-like (x/y/z or X/Y/Z)
    for ax in (("x", "y", "z"), ("X", "Y", "Z")):
        try:
            if all(hasattr(v, a) for a in ax):
                vals = []
                for a in ax:
                    x = getattr(v, a)
                    vals.append(round(float(x), 9) if isinstance(x, (int, float)) else str(x))
                return {"__vec__": vals}
        except Exception:
            pass
    # NXObject references -> show class + name
    try:
        nm = getattr(v, "Name", None)
        if nm is not None and isinstance(nm, (str,) + ((unicode,) if str is bytes else ())):  # noqa: F821
            return {"__ref__": type(v).__name__, "name": str(nm)}
    except Exception:
        pass
    if isinstance(v, (list, tuple)):
        out = []
        for item in list(v)[:80]:
            out.append(jsonable(item, depth + 1))
        if len(v) > 80:
            out.append("...<%d more>" % (len(v) - 80))
        return out
    try:
        s = str(v)
        return s if len(s) <= 400 else s[:400] + "...<truncated>"
    except Exception:
        return "<" + type(v).__name__ + ">"


def dump_props(o):
    """Best-effort property dump of an MCD object (read-only; errors are swallowed per-property)."""
    props = {}
    try:
        names = [n for n in dir(o) if not n.startswith("_")]
    except Exception:
        return props
    for n in names:
        if n in SKIP_PROPS:
            continue
        try:
            if callable(getattr(o, n)):
                continue
        except Exception:
            continue
        try:
            v = getattr(o, n)
        except Exception:
            continue
        if v is None:
            continue
        if isinstance(v, (bool, int, float, str)):
            if isinstance(v, str) and v == "":
                continue
            props[n] = jsonable(v)
        else:
            # skip huge/complex generic internals; keep vectors, refs with names, short lists
            try:
                j = jsonable(v)
            except Exception:
                continue
            if isinstance(j, (dict, list)) or (isinstance(j, str) and len(j) <= 120):
                props[n] = j
    return props


def extract_runtime_source(part_path):
    """Pull the embedded RuntimeBehavior C# source out of the saved .prt bytes (best effort)."""
    try:
        if not part_path or not os.path.isfile(part_path):
            return None, "part file not found"
        with open(part_path, "rb") as fh:
            raw = fh.read()
        pos = raw.find(b"public class UserBehavior")
        if pos < 0:
            return None, "marker 'public class UserBehavior' not found in .prt"
        look = max(0, pos - 8000)
        hm = raw.rfind(b"// =====", look, pos)
        start = hm if hm >= 0 else max(0, pos - 100)
        text = raw[start:start + 80000].decode("utf-8", errors="replace")
        out = []
        for ch in text:
            o = ord(ch)
            if o in (9, 10, 13) or 32 <= o <= 126 or 0x4E00 <= o <= 0x9FFF or 0x3000 <= o <= 0x303F or 0xFF00 <= o <= 0xFFEF:
                out.append(ch)
            else:
                break
        code = "".join(out).replace("\r", "")
        k = code.rfind("}")
        if k > 0:
            code = code[:k + 1] + "\n"
        if "using System" not in code or "public class UserBehavior" not in code or len(code) < 80:
            return None, "extracted text too short / no using System"
        return code, None
    except Exception as e:
        return None, repr(e)


def main():
    # script own fingerprint
    try:
        RESULT["script_sha256"] = sha256_file(SCRIPT_PATH)
    except Exception:
        pass
    try:
        os.makedirs(OUT_DIR)
    except Exception:
        pass

    if NXOpen is None:
        RESULT["errors"].append("NXOpen import failed (run this inside NX Journal: Tools -> Journal -> Play -> Python)")
        return

    try:
        sess = NXOpen.Session.GetSession()
        work = sess.Parts.Work
        wp = ""
        try:
            wp = str(getattr(work, "FullPath", "") or "")
        except Exception:
            wp = ""
        RESULT["work_part"] = wp
        log("work part : %s" % wp)
        log("script    : %s (%s)" % (SCRIPT_PATH, SCRIPT_VERSION))
        log("exported  : %s" % RESULT["exported_at"])
        log("PhysicsManager: OK")
        pm = work.PhysicsManager

        # ---- part file fingerprint ----
        if wp and os.path.isfile(wp):
            try:
                st = os.stat(wp)
                RESULT["part_file"] = {"path": wp, "size": st.st_size, "mtime": time.strftime("%Y-%m-%dT%H:%M:%S", time.localtime(st.st_mtime)), "sha256": sha256_file(wp)}
            except Exception as e:
                RESULT["part_file"] = {"path": wp, "size": None, "mtime": None, "sha256": "ERR:" + repr(e)}
        else:
            RESULT["part_file"] = {"path": wp, "size": None, "mtime": None, "sha256": None}
            RESULT["warnings"].append("work part FullPath not found on disk: %r" % wp)
        log("part sha256 : %s" % RESULT["part_file"].get("sha256"))

        # ---- collections ----
        for cname in COLLS:
            ce = {"count": 0, "objects": []}
            try:
                coll = getattr(pm, cname, None)
                if coll is None:
                    RESULT["collections"][cname] = ce
                    continue
                try:
                    items = list(coll)
                except Exception as e:
                    RESULT["errors"].append("iter %s: %r" % (cname, e))
                    log("[ERR iter] %s : %r" % (cname, e))
                    RESULT["collections"][cname] = ce
                    continue
                ce["count"] = len(items)
                if cname != "Measures":
                    log("[%s] %d" % (cname, len(items)))
                for o in items:
                    typ = type(o).__name__
                    try:
                        nm = o.Name if hasattr(o, "Name") else ""
                    except Exception:
                        nm = ""
                    try:
                        ext = o.ExternalSignalName if hasattr(o, "ExternalSignalName") else ""
                    except Exception:
                        ext = ""
                    try:
                        disp = o.DisplayName if hasattr(o, "DisplayName") else ""
                    except Exception:
                        disp = ""
                    nm = "" if nm is None else str(nm)
                    ext = "" if ext is None else str(ext)
                    disp = "" if disp is None else str(disp)
                    if cname != "Measures":
                        OBJ_ROWS.append((cname, typ, nm, ext, disp))
                    if cname == "Measures":
                        continue  # duplicates of the real objects; keep count only
                    props = dump_props(o)
                    objd = {"collection": cname, "type": typ, "name": nm, "external_signal_name": ext, "display_name": disp, "props": props}
                    ce["objects"].append(objd)
                    OBJ_JSON.append(objd)
                    ps = " ".join(["%s=%s" % (k, v) for k, v in sorted(props.items()) if k not in ("Name", "JournalIdentifier")])
                    log("      %s | %s%s%s%s" % (nm, typ, (" | ext=" + ext) if ext else "", (" | disp=" + disp) if disp else "", (" | " + ps[:300]) if ps else ""))
                RESULT["collections"][cname] = ce
            except Exception as e:
                RESULT["errors"].append("collection %s: %r" % (cname, e))
                log("[ERR] %s : %r" % (cname, e))

        # ---- signals.csv via the same proven 10-arg call as v2 ----
        try:
            pm.ExportSignalsToCsv(OUT_SIG, [], [], [], [], [], [], [], [], True, True)
            RESULT["signals_csv_ok"] = True
            log("ExportSignalsToCsv: OK -> %s" % OUT_SIG)
        except Exception as e:
            RESULT["errors"].append("ExportSignalsToCsv: %r" % (e,))
            log("ExportSignalsToCsv: ERR %r" % (e,))

        # ---- contract check (v3) ----
        names_by_coll = {}
        for c, ce in RESULT["collections"].items():
            names_by_coll[c] = set()
            for od in ce["objects"]:
                if od["name"]:
                    names_by_coll[c].add(od["name"])
        sig_names = names_by_coll.get("Signals", set())
        pc = names_by_coll.get("PositionControls", set())
        sc = names_by_coll.get("SpeedControls", set())
        ct = {
            "required_signals_plc_missing": sorted([x for x in EXPECTED["required_signals_plc"] if x not in sig_names]),
            "expected_local_signals_missing": sorted([x for x in EXPECTED["expected_local_signals"] if x not in sig_names]),
            "optional_spool_present": sorted([x for x in EXPECTED["optional_spool"] if x in sig_names or x in sc]),
            "obsolete_signals_present": sorted([x for x in EXPECTED["obsolete_should_be_absent_or_unmapped"] if x in sig_names]),
            "required_position_controls_missing": sorted([x for x in EXPECTED["required_position_controls"] if x not in pc]),
            "required_speed_controls_missing": sorted([x for x in EXPECTED["required_speed_controls"] if x not in sc]),
            "signals_all": sorted(list(sig_names)),
            "mapping_connections": sorted(list(names_by_coll.get("SignalMappingConnections", set()))),
            "runtime_behaviors": sorted(list(names_by_coll.get("RuntimeBehaviors", set()))),
            "collision_bodies": sorted(list(names_by_coll.get("CollisionBodies", set()))),
            "collision_sensors": sorted(list(names_by_coll.get("CollisionSensors", set()))),
            "sensor_collections_counts": {k: RESULT["collections"].get(k, {}).get("count", 0) for k in ("PositionSensors", "VelocitySensors", "DistanceSensors", "CollisionSensors", "AngularLimitJoints", "LinearLimitJoints")},
        }
        RESULT["contract"] = ct
        log("---- contract check ----")
        log("signals present: " + ", ".join(ct["signals_all"]))
        log("required plc signals missing: " + (", ".join(ct["required_signals_plc_missing"]) or "(none)"))
        log("local signals missing: " + (", ".join(ct["expected_local_signals_missing"]) or "(none)"))
        log("obsolete signals present: " + (", ".join(ct["obsolete_signals_present"]) or "(none)"))
        log("mapping connections: " + ", ".join(ct["mapping_connections"]))

        # ---- runtime behavior source extraction (bytes-based best effort) ----
        code, err = extract_runtime_source(wp)
        if code:
            RESULT["runtime_source"] = {"extracted": True, "chars": len(code), "file": "runtime_behavior_source.cs.txt"}
            try:
                with io.open(OUT_RT, "w", encoding="utf-8", newline="") as f:
                    f.write(code)
            except Exception as e:
                RESULT["errors"].append("write runtime source: %r" % (e,))
                RESULT["runtime_source"]["extracted"] = False
            log("runtime source extracted: %d chars -> %s" % (len(code), OUT_RT))
        else:
            RESULT["runtime_source"] = {"extracted": False, "chars": 0, "file": "", "reason": err}
            RESULT["warnings"].append("runtime source not extracted: %s" % err)
            log("runtime source NOT extracted: %s" % err)

    except Exception:
        tb = traceback.format_exc()
        RESULT["errors"].append("FATAL: " + tb)
        log("FATAL:\n" + tb)


def write_outputs():
    # txt
    try:
        with io.open(OUT_TXT, "w", encoding="utf-8", newline="") as f:
            f.write("\n".join(LINES) + "\n")
    except Exception:
        pass
    # csv (keep v2 column layout + BOM so Excel opens Chinese well)
    try:
        with io.open(OUT_CSV, "w", encoding="utf-8-sig", newline="") as f:
            w = csv.writer(f)
            w.writerow(["collection", "type", "name", "external_signal_name", "display_name"])
            for r in OBJ_ROWS:
                w.writerow(r)
    except Exception:
        pass
    # json properties
    try:
        with io.open(OUT_JSON, "w", encoding="utf-8", newline="") as f:
            f.write(json.dumps(RESULT, ensure_ascii=False, indent=1))
    except Exception:
        pass
    # manifest (subset + counts; keep small & readable)
    try:
        man = {
            "schema": SCHEMA, "script_version": SCRIPT_VERSION, "script_sha256": RESULT.get("script_sha256"),
            "exported_at": RESULT["exported_at"], "work_part": RESULT["work_part"], "part_file": RESULT["part_file"],
            "counts": {k: v.get("count", 0) for k, v in RESULT["collections"].items()},
            "contract": RESULT["contract"], "runtime_source": RESULT["runtime_source"],
            "signals_csv_ok": RESULT["signals_csv_ok"], "errors": RESULT["errors"], "warnings": RESULT["warnings"],
        }
        with io.open(OUT_MANIFEST, "w", encoding="utf-8", newline="") as f:
            f.write(json.dumps(man, ensure_ascii=False, indent=1))
    except Exception:
        pass


try:
    main()
except Exception:
    RESULT["errors"].append("FATAL-OUTER: " + traceback.format_exc())
    LINES.append("FATAL-OUTER:\n" + traceback.format_exc())
write_outputs()

# console summary (NX listing window)
try:
    for ln in LINES[:30]:
        print(ln)
    print("... %d lines total; errors=%d warnings=%d" % (len(LINES), len(RESULT["errors"]), len(RESULT["warnings"])))
    print("outputs -> " + OUT_DIR)
except Exception:
    pass
