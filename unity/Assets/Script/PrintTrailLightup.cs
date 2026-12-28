using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif


public interface ITrailClock
{
    float CurrentTimeS { get; }
}


/// <summary>出料状态接口：TrajectoryPlayer 实现，供本脚本判断当前是否记录轨迹。</summary>
public interface ITrailExtrude
{
    bool CurrentExtrude { get; }
}

/// <summary>
/// 喷嘴沉积轨迹可视化：两种数据源——
///   NozzleMotion：按喷嘴尖端实际轨迹实时记录（当前主用法；受 ITrailExtrude 出料门控）
///   CsvPath：按 CSV 的 time 预生成并按时间轴逐步显示
/// 轨迹按块生成管状网格（Tube）或线带（Ribbon）；本类同时提供 ClearTrail/RecomputeThickness 等维护接口。
/// </summary>

public class PrintTrailLightup : MonoBehaviour
{
    public enum Mode
    {
        NozzleMotion = 0,
        CsvPath = 1
    }

    public enum RenderGeometry
    {
        Tube = 0,
        Ribbon = 1
    }

    [Header("NozzleMotion跟喷嘴实际位置；CsvPath按CSV的time点亮")]
    public Mode mode = Mode.NozzleMotion;

    [Header("喷嘴尖端")]
    public Transform nozzleTip;

    [Header("NozzleMotion采样间距")]
    public float minStepMeter = 0.0003f;

    [Header("NozzleMotion喷嘴被摆到打印起点之后才开始记录")]
    public float startJumpMeter = 0.001f;
    public float startFallbackS = 0.5f;

    [Header("NozzleMotion喷嘴移回起点时自动清空")]
    public bool clearWhenBackToStart = true;
    public float backToStartTolerance = 0.002f;

    [Header("CsvPath数据源")]
    public TextAsset csvAsset;
    public string csvFileName = "";

    [Header("CsvPath坐标转换")]
    public float csvUnitScale = 0.001f;           // mm → m
    public bool csvMapZUpToYUp = true;            // printer_bed(Z上) → Unity(Y上)
    public Vector3 csvWorldOrigin = Vector3.zero; // CSV 的 (0,0,0) 在世界里的位置
   
    public Vector3 csvAxisSign = new Vector3(1f, 1f, 1f);

    [Header("CsvPath时间源")]
    public MonoBehaviour clockSource;
    public bool selfClock = false;
    public float timeOffsetS = 0f;
    public float playSpeed = 1f;

    [Header("外观")]
    public Color lineColor = new Color(1f, 0.62f, 0.16f, 1f);
    public bool alternateChunkColors = false;
    public int chunkSize = 2000;

    [Header("Tube真圆管；Ribbon为LineRenderer 纸条")]
    public RenderGeometry geometry = RenderGeometry.Tube;

    [Header("生成管块父节点")]
    public Transform trailRoot;
    public string trailRootName = "TrailTub";

    [Header("圆柱直径")]
    public bool autoDiameterFromPitch = true;
    [Range(0.2f, 4f)]
    public float diameterPitchFactor = 1f;

    [Range(0.01f, 3f)]
    public float tubeDiameterMm = 0.15f;
    [Range(3, 16)]
    public int tubeSides = 10;
    public bool tubeCaps = true;

    [Header("平滑与细分")]
    [Range(0f, 1f)]
    public float smooth = 1f;
    [Tooltip("弧长细分步长")]
    public float resampleMeter = 0.0002f;
    [Tooltip("整条路径的细分上限")]
    public int maxRings = 120000;

    [Header("材质")]
    public bool litTube = true;
    [Range(0f, 2f)]
    public float emissionStrength = 0.25f;
    [Tooltip("Ribbon模式的线宽")]
    public float lineWidthMeter = 0.0015f;

    [Header("CsvPath抽稀")]
    public float csvDecimateMeter = 0f;

    [Header("断段：segment变化断开")]
    public bool breakOnSegmentChange = true;

    [Header("断段：两点距离超过也断开")]
    public float jumpThresholdMeter = 0f;

    [Header("出料")]
    public bool useExtrudeColumn = true;
   
    public bool requireExtrudeInRealtime = true;

    bool _needBreakOnAppend;

    [Header("避免 Z-fighting")]
    public float surfaceOffsetMeter = 0f;

    [Header("日志")]
    public bool verboseLog = true;

    // ---- 内部状态 ----
    class Chunk
    {
        public GameObject go;
        public LineRenderer lr;      // Ribbon 模式
        public MeshFilter mf;        // Tube 模式
        public MeshRenderer mr;
        public Mesh mesh;
        public Material mat;
        public int startIdx;
        public int count;
        public float startTime;
        public float endTime;
        public int shown;
        public float shownF = -1f;
        public bool frozen;          // Tube：已完整构建，不再重建
    }

    readonly List<Vector3> points = new List<Vector3>();
    readonly List<float> times = new List<float>();
    readonly List<int> breaks = new List<int>();
    readonly List<Chunk> chunks = new List<Chunk>();

    Material sharedMat;
    float selfTime;
    bool paused;
    bool ready;
    bool clockWarned;
    bool noClockWarned;
    FieldInfo cachedField;
    PropertyInfo cachedProp;
    int lastGlobalIndex = -1;
    bool _recStarted;        // 是否已开始记录（Play 后先认位）
    bool _anchorSet;         // 是否已经记下初始位置
    Vector3 _anchorPos;      // Play 时喷嘴的初始位置（摆放姿态）
    float _anchorTime;

    float pitchMeter = 0f;           // 自动测得的相邻道次间距
    float ringStep = 0.0002f;        // 实际使用的细分步长

    static readonly Color[] LayerPalette = new Color[]
    {
        new Color(1f, 0.62f, 0.16f),
        new Color(0.35f, 0.80f, 1.00f),
        new Color(0.65f, 1.00f, 0.45f),
        new Color(1.00f, 0.45f, 0.70f),
        new Color(0.80f, 0.70f, 1.00f),
        new Color(1.00f, 0.90f, 0.35f),
    };

    // ============================================================
    // 生命周期
    // ============================================================
    void Start()
    {
        sharedMat = CreateMaterial(lineColor, litTube, emissionStrength, out string shaderName);
        if (verboseLog)
            Debug.Log("[PrintTrailLightup] 着色器：" + shaderName + "｜几何：" + geometry + "｜模式：" + mode);

        AutoFindClockSourceIfNeeded();

        if (mode == Mode.CsvPath) BuildFromCsv();
        else
        {
            ready = true;
            if (geometry == RenderGeometry.Tube && autoDiameterFromPitch && verboseLog)
            {
                Debug.Log(string.Format(
                    "[PrintTrailLightup] 实时录制模式拿不到完整路径，自动栅距不生效，先用 tubeDiameterMm = {0:F2} mm 的固定直径；" +
                    "录完可右键组件 →「按当前已录路径重算粗细并重建」一次校正，或改用 CsvPath 模式自动取。",
                    tubeDiameterMm));
            }
        }

        if (nozzleTip == null && verboseLog)
            Debug.LogWarning("[PrintTrailLightup] 没拖 nozzletip：NozzleMotion 模式必须拖（tools/通用件-钢喷嘴/喷嘴尖端）。");
    }

    void Update()
    {
        if (!ready) return;
        if (mode == Mode.NozzleMotion) UpdateNozzleMotion();
        else UpdateCsvPath();
    }

    // ============================================================
    // 模式 A：跟着喷嘴实际位置记录
    // ============================================================
    void UpdateNozzleMotion()
    {
        if (nozzleTip == null) return;

        Vector3 p = nozzleTip.position + new Vector3(0f, surfaceOffsetMeter, 0f);

        //等摆到打印起点再开始记录。
     
        if (!_recStarted)
        {
            if (!_anchorSet)
            {
                _anchorPos = p;          
                _anchorTime = Time.time;
                _anchorSet = true;
                return;
            }
            float moved = (p - _anchorPos).magnitude;
            if (moved <= startJumpMeter && (Time.time - _anchorTime) < startFallbackS) return;

            _recStarted = true;
            if (verboseLog)
                Debug.Log(string.Format("[PrintTrailLightup] 喷嘴已到打印起点（位移 {0:F1} mm / {1:F2} s），开始记录轨迹。",
                    moved * 1000f, Time.time - _anchorTime));
        }

        if (clearWhenBackToStart && points.Count > 10)
        {
            Vector3 start = points[0];
            float toStart = (p - start).magnitude;
            float tail = (points[points.Count - 1] - start).magnitude;
            if (toStart < backToStartTolerance && tail > backToStartTolerance * 5f)
            {
                if (verboseLog) Debug.Log("[PrintTrailLightup] 检测到喷嘴回到起点，清空轨迹重画。");
                ClearTrail();
            }
        }

        // 出料状
        if (requireExtrudeInRealtime && ExtrudingNowLike() == false)
        {
            _needBreakOnAppend = true;   // 下次恢复出料时开一段新的
            return;
        }

        if (points.Count > 0)
        {
            Vector3 last = points[points.Count - 1];
            if ((p - last).sqrMagnitude < minStepMeter * minStepMeter) return;
        }

        AppendPoint(p, Time.time);
    }

    void AppendPoint(Vector3 p, float t)
    {
        points.Add(p);
        times.Add(t);
        int idx = points.Count - 1;

        int effChunk = (geometry == RenderGeometry.Tube) ? Mathf.Clamp(chunkSize, 64, 400) : chunkSize;
        bool forceBreak = _needBreakOnAppend && chunks.Count > 0;
        _needBreakOnAppend = false;
        if (chunks.Count == 0 || chunks[chunks.Count - 1].count >= effChunk || forceBreak)
        {
            int start = idx;
            if (idx > 0 && !forceBreak) start = idx - 1;
            Chunk nc = CreateChunk(start, t, t);
            chunks.Add(nc);
        }

        Chunk c = chunks[chunks.Count - 1];
        c.count = idx - c.startIdx + 1;
        c.endTime = t;

        if (c.count <= 0) return;

        if (c.lr != null)
        {
            c.lr.enabled = true;
            c.lr.positionCount = c.count;
            for (int k = c.shown; k < c.count; k++) c.lr.SetPosition(k, points[c.startIdx + k]);
            c.shown = c.count;
        }
        else
        {
            c.mr.enabled = true;
            c.frozen = false;
            BuildTubeForChunk(c, c.count, false, Vector3.zero);
            c.shown = c.count;
        }
    }

    // ============================================================
    // 模式 B：读 CSV
    // ============================================================
    void BuildFromCsv()
    {
        string text = ReadCsvText();
        if (text == null) return;

        List<CsvPoint> raw = ParseCsv(text, out string info);
        if (raw == null || raw.Count < 2)
        {
            Debug.LogError("[PrintTrailLightup] CSV 有效点不足 2 个，无法画线。" + info);
            return;
        }

        raw.Sort(delegate (CsvPoint a, CsvPoint b) { return a.timeS.CompareTo(b.timeS); });

        points.Clear();
        times.Clear();
        breaks.Clear();
        breaks.Add(0);

        float minStep = Mathf.Max(0f, csvDecimateMeter);
        int segCount = 1;
        int skipped = 0;
        int skippedNoExtrude = 0;
        bool pendBreak = false;
        for (int i = 0; i < raw.Count; i++)
        {
            CsvPoint r = raw[i];

           
            if (useExtrudeColumn && r.hasExtrude && r.extrude == 0)
            {
                pendBreak = true;
                skippedNoExtrude++;
                continue;
            }

            bool brk = false;
            if (points.Count > 0)
            {
                CsvPoint prev = raw[i - 1];
                if (breakOnSegmentChange && r.hasSegment && prev.hasSegment && r.segment != prev.segment) brk = true;
                if (jumpThresholdMeter > 0f && (r.pos - points[points.Count - 1]).magnitude > jumpThresholdMeter) brk = true;
            }
            if (pendBreak && points.Count > 0) { brk = true; pendBreak = false; }

            Vector3 w = ConvertCsvToWorld(r.pos);

            // 抽稀（默认关闭）
            if (!brk && points.Count > 0 && minStep > 0f &&
                (w - points[points.Count - 1]).sqrMagnitude < minStep * minStep)
            {
                skipped++;
                continue;
            }

            if (brk) { breaks.Add(points.Count); segCount++; }
            points.Add(w);
            times.Add(r.timeS);
        }

        pitchMeter = EstimatePitch(points);
        ringStep = ComputeRingStep(points);

        BuildChunksFromPoints();
        ready = true;

        if (verboseLog)
        {
            string extra = (geometry == RenderGeometry.Tube)
                ? string.Format("｜栅距 {0:F1} µm｜管半径 {1:F1} µm｜细分步长 {2:F0} µm",
                    pitchMeter * 1e6f, CurrentRadiusMeter() * 1e6f, ringStep * 1e6f)
                : "";
            Debug.Log(string.Format(
                "[PrintTrailLightup] CSV 载入：{0} 点（抽稀掉 {1}，空走丢弃 {2}）| {3} 段 | 时间 {4:F2}–{5:F2}s | 块 {6} | {7}{8}",
                points.Count, skipped, skippedNoExtrude, segCount,
                times[0], times[times.Count - 1], chunks.Count, info, extra));
        }
    }

    void BuildChunksFromPoints()
    {
        int eff = chunkSize;
        if (geometry == RenderGeometry.Tube) eff = Mathf.Clamp(chunkSize, 64, 800); 

        for (int b = 0; b < breaks.Count; b++)
        {
            int segStart = breaks[b];
            int segEnd = (b + 1 < breaks.Count) ? breaks[b + 1] : points.Count;
            if (segEnd - segStart < 2) continue;
            for (int s = segStart; s < segEnd; s += eff)
            {
                int e = Mathf.Min(segEnd, s + eff);
                if (e - s < 2) break;
                Chunk c = CreateChunk(s, times[s], times[e - 1]);
                c.count = e - s;
                if (c.lr != null)
                {
                    c.lr.positionCount = 0;
                    c.lr.enabled = false;
                }
                else
                {
                    c.mr.enabled = false;
                }
                c.shown = 0;
                c.frozen = false;
                chunks.Add(c);
            }
        }
    }

    Vector3 ConvertCsvToWorld(Vector3 csv)
    {
        Vector3 v = csvMapZUpToYUp ? new Vector3(csv.x, csv.z, csv.y) : csv;
        v = Vector3.Scale(v, csvAxisSign);
        return csvWorldOrigin + v * csvUnitScale + new Vector3(0f, surfaceOffsetMeter, 0f);
    }

    void UpdateCsvPath()
    {
        float t = ReadClock() + timeOffsetS;

        int i = IndexAtTime(t);
        if (i < 0) { HideAll(); return; }

        for (int k = 0; k < chunks.Count; k++)
        {
            Chunk c = chunks[k];
            if (t < c.startTime) { Hide(c); continue; }
            if (t >= c.endTime) { RevealFull(c); continue; }

            int local = 1;
            while (local < c.count && c.startIdx + local < times.Count && times[c.startIdx + local] <= t) local++;
            RevealPartial(c, local, t);
        }
        lastGlobalIndex = i;
    }

    void RevealFull(Chunk c)
    {
        if (c.lr != null)
        {
            if (c.shown == c.count) { c.lr.enabled = true; return; }
            c.lr.enabled = true;
            c.lr.positionCount = c.count;
            for (int k = 0; k < c.count; k++) c.lr.SetPosition(k, points[c.startIdx + k]);
            c.shown = c.count;
            return;
        }

        if (c.frozen && c.mesh != null && c.mesh.vertexCount > 0) { c.mr.enabled = true; return; }
        if (c.count >= 2)
        {
            BuildTubeForChunk(c, c.count, false, Vector3.zero);
            c.frozen = true;
            c.shown = c.count;
            c.shownF = 1f;
        }
        c.mr.enabled = true;
    }

    void RevealPartial(Chunk c, int localCount, float t)
    {
        if (localCount < 1) localCount = 1;
        if (localCount > c.count) localCount = c.count;

        if (c.lr != null)
        {
            c.lr.enabled = true;
            if (c.shown != localCount)
            {
                c.lr.positionCount = localCount;
                for (int k = 0; k < localCount; k++) c.lr.SetPosition(k, points[c.startIdx + k]);
                c.shown = localCount;
            }
            int gi0 = c.startIdx + localCount - 1;
            int next0 = gi0 + 1;
            if (next0 < c.startIdx + c.count && next0 < times.Count)
            {
                float t0 = times[gi0];
                float t1 = times[next0];
                float f0 = (t1 > t0) ? Mathf.Clamp01((t - t0) / (t1 - t0)) : 1f;
                Vector3 a = points[gi0];
                Vector3 b = points[next0];
                c.lr.SetPosition(localCount - 1, new Vector3(
                    a.x + (b.x - a.x) * f0, a.y + (b.y - a.y) * f0, a.z + (b.z - a.z) * f0));
            }
            return;
        }

        // ---- Tube：把"当前时刻"的插值点作为管头，重建当前块
        if (localCount < 2) { c.mr.enabled = false; return; }

        Vector3 head = Vector3.zero;
        bool hasHead = false;
        float f = 0f;
        int gi = c.startIdx + localCount - 1;
        int next = gi + 1;
        if (next < c.startIdx + c.count && next < times.Count)
        {
            float t0 = times[gi];
            float t1 = times[next];
            f = (t1 > t0) ? Mathf.Clamp01((t - t0) / (t1 - t0)) : 1f;
            head = Vector3.Lerp(points[gi], points[next], f);
            hasHead = true;
        }

        if (c.shown == localCount && Mathf.Abs(f - c.shownF) < 0.12f)
        {
            c.mr.enabled = true;
            return;
        }

        c.shown = localCount;
        c.shownF = f;
        c.frozen = false;
        BuildTubeForChunk(c, localCount, hasHead, head);
        c.mr.enabled = true;
    }

    void Hide(Chunk c)
    {
        if (c.lr != null)
        {
            if (c.lr.enabled) c.lr.enabled = false;
            if (c.shown != 0) { c.lr.positionCount = 0; c.shown = 0; }
            return;
        }
        if (c.mr != null && c.mr.enabled) c.mr.enabled = false;
        if (!c.frozen) { c.shown = 0; c.shownF = -1f; }
    }

    void HideAll()
    {
        for (int k = 0; k < chunks.Count; k++) Hide(chunks[k]);
    }

    // ============================================================
    // 时间：接口优先 → 反射字段/属性 → 自走
    // ============================================================
    float ReadClock()
    {
        if (clockSource != null)
        {
            float t;
            if (TryReadClock(clockSource, out t)) return t;
            if (verboseLog && !clockWarned)
            {
                clockWarned = true;
                Debug.LogWarning("[PrintTrailLightup] 拖了 clockSource 但读不到时间。请在你的播放脚本里加一行：" +
                    "\n    public float currentTime;      // 或用属性：public float CurrentTimeS => currentTime;（实现 ITrailClock）" +
                    "\n暂时改用自己的时钟。");
            }
        }

        if (selfClock)
        {
            if (Input.GetKeyDown(KeyCode.Space)) paused = !paused;
            if (Input.GetKeyDown(KeyCode.Alpha1)) playSpeed = 0.5f;
            if (Input.GetKeyDown(KeyCode.Alpha2)) playSpeed = 1f;
            if (Input.GetKeyDown(KeyCode.Alpha3)) playSpeed = 2f;
            if (Input.GetKeyDown(KeyCode.Alpha4)) playSpeed = 4f;
            if (Input.GetKeyDown(KeyCode.R)) selfTime = 0f;
            if (!paused) selfTime += Time.deltaTime * Mathf.Max(0.01f, playSpeed);
            return selfTime;
        }

        if (verboseLog && !noClockWarned)
        {
            noClockWarned = true;
            Debug.LogWarning("[PrintTrailLightup] CsvPath 模式没有时间源：把播放脚本拖到 Clock Source，或勾 Self Clock。");
        }
        return 0f;
    }

    // ---------- 反射小工具 ----------
    static bool ContainsAny(string s, string[] keys)
    {
        for (int i = 0; i < keys.Length; i++) if (s.IndexOf(keys[i]) >= 0) return true;
        return false;
    }

    /// <summary>在对象上找名字含关键字的 public float（属性或字段）。</summary>
    static bool TryReadFloatMember(object src, string[] hints, bool skipMsName, out float value)
    {
        value = 0f;
        if (src == null) return false;
        Type ty = src.GetType();
        PropertyInfo[] props = ty.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        for (int i = 0; i < props.Length; i++)
        {
            if (props[i].PropertyType != typeof(float) || !props[i].CanRead) continue;
            string n = props[i].Name.ToLowerInvariant();
            if (!ContainsAny(n, hints)) continue;
            if (skipMsName && n.EndsWith("ms")) continue;
            try { value = (float)props[i].GetValue(src, null); return true; } catch { }
        }
        FieldInfo[] fields = ty.GetFields(BindingFlags.Public | BindingFlags.Instance);
        for (int i = 0; i < fields.Length; i++)
        {
            if (fields[i].FieldType != typeof(float)) continue;
            string n = fields[i].Name.ToLowerInvariant();
            if (!ContainsAny(n, hints)) continue;
            if (skipMsName && n.EndsWith("ms")) continue;
            try { value = (float)fields[i].GetValue(src); return true; } catch { }
        }
        return false;
    }

    static readonly string[] DurHints = new string[] { "duration", "totalhours", "totaltime", "length", "durations" };

    /// <summary>从播放器读总时长（秒）；找名字带 duration/totaltime 的，毫秒名自动换算。</summary>
    bool TryReadDuration(MonoBehaviour src, out float seconds)
    {
        seconds = 0f;
        if (src == null) return false;
        float v;
        // 1) 优先"秒"量纲
        if (TryReadFloatMember(src, DurHints, true, out v) && v > 0.01f) { seconds = v; return true; }
        // 2) 再退到毫秒量纲（名字里带 ms）
        if (TryReadFloatMember(src, DurHints, false, out v) && v > 10f)
        {
            seconds = v > 1000f ? v * 0.001f : v;   // 长于 1000 的按毫秒处理
            return true;
        }
        return false;
    }

    static readonly string[] TimeHints = new string[] { "currenttimes", "currenttime", "playhead", "currentms", "elapsed", "time" };

   
    void AutoFindClockSourceIfNeeded()
    {
        if (clockSource != null) return;

        MonoBehaviour[] all = FindObjectsOfType<MonoBehaviour>(true);
        MonoBehaviour found = null;
      
        for (int i = 0; i < all.Length; i++)
        {
            MonoBehaviour mb = all[i];
            if (mb == null || ReferenceEquals(mb, this)) continue;
            if (!(mb is ITrailExtrude)) continue;
            float tv, dv;
            if (!TryReadFloatMember(mb, TimeHints, true, out tv)) continue;
            if (!TryReadDuration(mb, out dv) || dv <= 0.01f) continue;
            found = mb;
            break;
        }
      
        if (found == null)
        {
            for (int i = 0; i < all.Length; i++)
            {
                MonoBehaviour mb = all[i];
                if (mb == null || ReferenceEquals(mb, this)) continue;
                if (mb is PrintTrailLightup) continue;    
                float tv, dv;
                if (!TryReadFloatMember(mb, TimeHints, true, out tv)) continue;
                if (!TryReadDuration(mb, out dv) || dv <= 0.01f) continue;
                found = mb;
                break;
            }
        }
        if (found == null) return;

        clockSource = found;
        if (verboseLog)
            Debug.Log("[PrintTrailLightup] 没拖 Clock Source，自动接上场景里的：" + found.GetType().Name +
                      "（" + found.name + "），进度条按它的时间/总长算。");
    }

    bool TryReadClock(MonoBehaviour src, out float value)
    {
        value = 0f;
        ITrailClock c = src as ITrailClock;
        if (c != null) { value = c.CurrentTimeS; return true; }

        if (cachedField == null && cachedProp == null) CacheClock(src);
        if (cachedField != null) { value = (float)cachedField.GetValue(src); return true; }
        if (cachedProp != null) { value = (float)cachedProp.GetValue(src, null); return true; }
        return false;
    }

  
    static bool LooksLikePlayhead(string nameLower)
    {
        if (nameLower.IndexOf("duration") >= 0) return false;   
        if (nameLower.IndexOf("totaltime") >= 0) return false;
        if (nameLower.IndexOf("currenttime") >= 0) return true; 
        if (nameLower.IndexOf("playhead") >= 0) return true;
        if (nameLower.IndexOf("elapsed") >= 0) return true;
        if (nameLower == "time" || nameLower.EndsWith("times") || nameLower.EndsWith("time")) return true;
        return false;
    }

    void CacheClock(MonoBehaviour src)
    {
        Type type = src.GetType();

        // 1) 字段：精确名 → 语义匹配
        FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
        for (int i = 0; i < fields.Length; i++)
        {
            if (fields[i].FieldType != typeof(float)) continue;
            string n = fields[i].Name.ToLowerInvariant();
            if (n == "time" || n == "currenttime" || n == "currenttimes" || n == "playhead")
            { cachedField = fields[i]; return; }
        }
        for (int i = 0; i < fields.Length; i++)
        {
            if (fields[i].FieldType != typeof(float)) continue;
            if (LooksLikePlayhead(fields[i].Name.ToLowerInvariant())) { cachedField = fields[i]; return; }
        }

        // 2) 属性：优先 CurrentTimeS 这类明确名字，再退到语义匹配
        PropertyInfo[] props = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        for (int i = 0; i < props.Length; i++)
        {
            if (props[i].PropertyType != typeof(float) || !props[i].CanRead) continue;
            string n = props[i].Name.ToLowerInvariant();
            if (n == "currenttimes" || n == "currenttime" || n == "playhead" || n == "realtime")
            { cachedProp = props[i]; return; }
        }
        for (int i = 0; i < props.Length; i++)
        {
            if (props[i].PropertyType != typeof(float) || !props[i].CanRead) continue;
            if (LooksLikePlayhead(props[i].Name.ToLowerInvariant())) { cachedProp = props[i]; return; }
        }
    }

    int IndexAtTime(float t)
    {
        int n = times.Count;
        if (n == 0) return -1;
        if (t < times[0]) return 0;
        if (t >= times[n - 1]) return n - 1;
        int lo = 0, hi = n - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (times[mid] <= t) lo = mid; else hi = mid - 1;
        }
        return lo;
    }

    // ============================================================
    // 圆管网格
    // ============================================================
   
    public float CurrentDiameterMeter()
    {
        if (autoDiameterFromPitch && pitchMeter > 1e-6f)
            return Mathf.Clamp(pitchMeter * diameterPitchFactor, 1e-5f, 0.02f);
        return Mathf.Clamp(tubeDiameterMm, 0.01f, 3f) * 0.001f;
    }

    public float CurrentRadiusMeter() { return CurrentDiameterMeter() * 0.5f; }

    public float PitchMeter { get { return pitchMeter; } }

    /// <summary>已点亮的点数 / 总点数（实时录制时两者相等）。</summary>
    public int RevealedPointCount()
    {
        int n = 0;
        for (int i = 0; i < chunks.Count; i++) if (chunks[i] != null) n += Mathf.Max(0, chunks[i].shown);
        return n;
    }

    float TotalDurationS()
    {
        float d;
        if (clockSource != null && TryReadDuration(clockSource, out d) && d > 0.01f) return d;
        if (times.Count > 1)
        {
            float span = times[times.Count - 1] - times[0];
            if (span > 0.01f) return span;
        }
        return 0f;
    }

    public bool HasProgress
    {
        get
        {
            if (TotalDurationS() <= 0.01f) return false;
            if (clockSource != null) return true;
            return mode == Mode.CsvPath;
        }
    }

    public float Progress01
    {
        get
        {
            float dur = TotalDurationS();
            if (dur > 0.01f && (clockSource != null || mode == Mode.CsvPath))
            {
                float cur = (clockSource != null) ? (ReadClockPublic() + timeOffsetS)
                                                  : (ReadClockPublic() - times[0] + timeOffsetS);
                return Mathf.Clamp01(cur / dur);
            }
            //兜底
            int total = Mathf.Max(1, points.Count);
            return Mathf.Clamp01((float)RevealedPointCount() / total);
        }
    }

    public float DurationS { get { return TotalDurationS(); } }

    public float CurrentTimeS
    {
        get
        {
            float dur = DurationS;
            float cur = ReadClockPublic() + timeOffsetS;
            if (clockSource == null && times.Count > 1) cur -= times[0];  
            return Mathf.Clamp(cur, 0f, dur > 0.01f ? dur : cur);
        }
    }

    // ---------- Inspector 诊断用 ----------
    public string ClockSourceName
    {
        get { return clockSource != null ? clockSource.GetType().Name + " @ " + clockSource.name : "未接"; }
    }

    public float ClockRaw { get { return ReadClockPublic(); } }

    public bool DurationFromPlayer
    {
        get
        {
            float d;
            return clockSource != null && TryReadDuration(clockSource, out d) && d > 0.01f;
        }
    }

    float ReadClockPublic()
    {
        float t;
        if (clockSource != null && TryReadClock(clockSource, out t)) return t;
        return selfTime;
    }

    float ComputeRingStep(List<Vector3> pts)
    {
        float step = resampleMeter;
        if (step <= 0f) return 0f;
        float total = 0f;
        for (int i = 1; i < pts.Count; i++) total += (pts[i] - pts[i - 1]).magnitude;
        if (total > 1e-6f && maxRings > 16)
        {
            float minStep = total / maxRings;
            if (step < minStep) step = minStep;
        }
        return step;
    }

    static float EstimatePitch(List<Vector3> pts)
    {
        int n = pts.Count;
        if (n < 80) return 0f;
        int samples = 60;
        int stride = Mathf.Max(1, (n - 40) / samples);
        int window = Mathf.Min(n, 3000);
        List<float> vals = new List<float>(samples);
        for (int i = 20; i < n - 20; i += stride)
        {
            Vector3 p = pts[i];
            float best = float.MaxValue;
            int lo = Mathf.Max(0, i - window);
            int hi = Mathf.Min(n, i + window);
            for (int j = lo; j < hi; j++)
            {
                int dj = j - i;
                if (dj < 4 && dj > -4) continue;         
                float d2 = (pts[j] - p).sqrMagnitude;
                if (d2 < best) best = d2;
            }
            if (best < float.MaxValue) vals.Add(Mathf.Sqrt(best));
        }
        if (vals.Count < 4) return 0f;
        vals.Sort();
        float med = vals[vals.Count / 2];
        if (med < 5e-6f || med > 2e-3f) return 0f;   
        return med;
    }

    static readonly List<Vector3> _fine = new List<Vector3>(4096);
    static Vector3[] _tv = new Vector3[0];
    static Vector3[] _tn = new Vector3[0];
    static Vector2[] _tu = new Vector2[0];
    static readonly List<Vector2> _tuList = new List<Vector2>(4096);
    static int[] _tt = new int[0];

    void BuildTubeForChunk(Chunk c, int avail, bool hasHead, Vector3 head)
    {
        if (c.mesh == null) return;
        if (avail < 2) { c.mesh.Clear(); return; }

        // ---- 1) 取控制点（块内 + 两端各借一个做 Catmull-Rom 邻居）
        int start = c.startIdx;
        int end = c.startIdx + avail - 1;                 // 含
        if (end >= points.Count) end = points.Count - 1;

        BuildFinePoints(start, end, hasHead, head);

        int n = _fine.Count;
        if (n < 2) { c.mesh.Clear(); return; }

        float radius = CurrentRadiusMeter();
        int sides = Mathf.Clamp(tubeSides, 3, 16);
        bool caps = tubeCaps;

        // ---- 2) 平行传输坐标系 + 圆环
        int vCount = n * sides + (caps ? 2 : 0);
        if (_tv.Length < vCount) { _tv = new Vector3[vCount]; _tn = new Vector3[vCount]; _tu = new Vector2[vCount]; }
        int triCount = (n - 1) * sides * 6 + (caps ? sides * 6 : 0);
        if (_tt.Length < triCount) _tt = new int[triCount];

        Vector3 T = SafeDir(_fine[1], _fine[0], Vector3.up);
        Vector3 N = Vector3.ProjectOnPlane(Vector3.up, T);
        if (N.sqrMagnitude < 1e-10f) N = Vector3.ProjectOnPlane(Vector3.forward, T);
        if (N.sqrMagnitude < 1e-10f) N = Vector3.ProjectOnPlane(Vector3.right, T);
        N.Normalize();

        float arc = 0f;
        float uvTile = 0.02f;
        Vector3 prevT = T;

        for (int s = 0; s < n; s++)
        {
            if (s > 0)
            {
                Vector3 t = (s < n - 1) ? SafeDir(_fine[s + 1], _fine[s - 1], prevT)
                                        : SafeDir(_fine[s], _fine[s - 1], prevT);
                // 把上一帧的法线随切线转过去再投影（平行传输）
                Vector3 axis = Vector3.Cross(prevT, t);
                float sin = axis.magnitude;
                float cos = Mathf.Clamp(Vector3.Dot(prevT, t), -1f, 1f);
                if (sin > 1e-7f)
                {
                    Quaternion q = Quaternion.AngleAxis(Mathf.Atan2(sin, cos) * Mathf.Rad2Deg, axis / sin);
                    N = q * N;
                }
                N = Vector3.ProjectOnPlane(N, t);
                if (N.sqrMagnitude < 1e-12f) N = Vector3.ProjectOnPlane(Vector3.up, t);
                if (N.sqrMagnitude < 1e-12f) N = Vector3.ProjectOnPlane(Vector3.right, t);
                N.Normalize();
                arc += (_fine[s] - _fine[s - 1]).magnitude;
                prevT = t;
            }
            T = prevT;
            Vector3 B = Vector3.Cross(T, N).normalized;

            float u = arc / uvTile;
            for (int k = 0; k < sides; k++)
            {
                float a = 2f * Mathf.PI * k / sides;
                Vector3 dir = N * Mathf.Cos(a) + B * Mathf.Sin(a);
                int idx = s * sides + k;
                _tv[idx] = _fine[s] + dir * radius;
                _tn[idx] = dir;
                _tu[idx] = new Vector2(u, (float)k / sides);
            }
        }

        int tt = 0;
        for (int s = 0; s < n - 1; s++)
        {
            for (int k = 0; k < sides; k++)
            {
                int k2 = (k + 1) % sides;
                int a = s * sides + k;
                int b = s * sides + k2;
                int cc = (s + 1) * sides + k;
                int d = (s + 1) * sides + k2;
                _tt[tt++] = a; _tt[tt++] = b; _tt[tt++] = d;
                _tt[tt++] = a; _tt[tt++] = d; _tt[tt++] = cc;
            }
        }

        // ---- 3) 端盖（正反两个圆盘，法线 = ∓T）
        if (caps)
        {
            // 起点
            int cIdx = n * sides;
            _tv[cIdx] = _fine[0];
            _tn[cIdx] = -SafeDir(_fine[1], _fine[0], Vector3.up);
            _tu[cIdx] = new Vector2(0.5f, 0.5f);
            for (int k = 0; k < sides; k++)
            {
                int k2 = (k + 1) % sides;
                _tt[tt++] = cIdx;
                _tt[tt++] = (k2);
                _tt[tt++] = (k);
            }
            // 终点
            int eIdx = n * sides + 1;
            _tv[eIdx] = _fine[n - 1];
            _tn[eIdx] = SafeDir(_fine[n - 1], _fine[n - 2], Vector3.up);
            _tu[eIdx] = new Vector2(0.5f, 0.5f);
            int baseE = (n - 1) * sides;
            for (int k = 0; k < sides; k++)
            {
                int k2 = (k + 1) % sides;
                _tt[tt++] = eIdx;
                _tt[tt++] = baseE + k;
                _tt[tt++] = baseE + k2;
            }
        }

        c.mesh.Clear();
        if (vCount > 65000) c.mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        c.mesh.SetVertices(_tv, 0, vCount);
        c.mesh.SetNormals(_tn, 0, vCount);
        _tuList.Clear();
        for (int i = 0; i < vCount; i++) _tuList.Add(_tu[i]);
        c.mesh.SetUVs(0, _tuList);
        c.mesh.SetTriangles(_tt, 0, tt, 0, true);
        c.mesh.RecalculateBounds();
    }

    void BuildFinePoints(int start, int end, bool hasHead, Vector3 head)
    {
        _fine.Clear();
        int n = points.Count;
        if (start < 0) start = 0;
        if (end >= n) end = n - 1;
        if (end <= start) { _fine.Add(points[start]); return; }

        float step = ringStep;
        bool doSmooth = smooth > 0.001f;



        for (int i = start; i < end; i++)
        {
            Vector3 p1 = points[i];
            Vector3 p2 = (i + 1 == end && hasHead) ? head : points[i + 1];

            float segLen = (p2 - p1).magnitude;
            int sub = 1;
            if (step > 1e-9f && segLen > step) sub = Mathf.Clamp(Mathf.CeilToInt(segLen / step), 1, 64);

            if (!doSmooth)
            {
                for (int s = 0; s < sub; s++) _fine.Add(Vector3.Lerp(p1, p2, (float)s / sub));
                continue;
            }

            Vector3 p0 = points[Mathf.Clamp(i - 1, 0, n - 1)];
            Vector3 p3 = points[Mathf.Clamp(i + 2, 0, n - 1)];
            if (i - 1 < start) p0 = p1 - (p2 - p1);         // 端点外推
            if (i + 2 > end) p3 = p2 + (p2 - p1);

            for (int s = 0; s < sub; s++)
            {
                float u = (float)s / sub;
                Vector3 lin = Vector3.Lerp(p1, p2, u);
                Vector3 cr = CatmullRomCentripetal(p0, p1, p2, p3, u);
                _fine.Add(Vector3.Lerp(lin, cr, smooth));
            }
        }
        _fine.Add(hasHead ? head : points[end]);
    }

    static Vector3 CatmullRomCentripetal(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
    {
        float d0 = Mathf.Pow(Mathf.Max(1e-6f, (p1 - p0).magnitude), 0.5f);
        float d1 = Mathf.Pow(Mathf.Max(1e-6f, (p2 - p1).magnitude), 0.5f);
        float d2 = Mathf.Pow(Mathf.Max(1e-6f, (p3 - p2).magnitude), 0.5f);
        float t0 = 0f, t1 = t0 + d0, t2 = t1 + d1, t3 = t2 + d2;
        float t = Mathf.Lerp(t1, t2, u);

        Vector3 A1 = (t1 - t) / (t1 - t0) * p0 + (t - t0) / (t1 - t0) * p1;
        Vector3 A2 = (t2 - t) / (t2 - t1) * p1 + (t - t1) / (t2 - t1) * p2;
        Vector3 A3 = (t3 - t) / (t3 - t2) * p2 + (t - t2) / (t3 - t2) * p3;
        Vector3 B1 = (t2 - t) / (t2 - t0) * A1 + (t - t0) / (t2 - t0) * A2;
        Vector3 B2 = (t3 - t) / (t3 - t1) * A2 + (t - t1) / (t3 - t1) * A3;
        return (t2 - t) / (t2 - t1) * B1 + (t - t1) / (t2 - t1) * B2;
    }

    static Vector3 SafeDir(Vector3 b, Vector3 a, Vector3 fallback)
    {
        Vector3 d = b - a;
        return d.sqrMagnitude > 1e-12f ? d.normalized : (fallback.sqrMagnitude > 1e-12f ? fallback.normalized : Vector3.forward);
    }

    // ============================================================
    // 块 / 材质
    // ============================================================
    Chunk CreateChunk(int startIdx, float t0, float t1)
    {
        Chunk c = new Chunk();
        c.startIdx = startIdx;
        c.count = 0;
        c.startTime = t0;
        c.endTime = t1;
        c.shown = 0;

        if (geometry == RenderGeometry.Ribbon)
        {
            GameObject go = new GameObject("TrailRibbon_" + chunks.Count.ToString("000"));
            AttachToTrailRoot(go.transform);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.widthMultiplier = lineWidthMeter;
            lr.numCapVertices = 2;
            lr.numCornerVertices = 2;
            Material mat = alternateChunkColors ? MaterialForChunk(chunks.Count) : sharedMat;
            lr.sharedMaterial = mat;
            lr.startColor = Color.white;
            lr.endColor = Color.white;
            lr.positionCount = 0;
            lr.enabled = false;
            c.go = go;
            c.lr = lr;
            c.mat = mat;
        }
        else
        {
            GameObject go = new GameObject("TrailTube_" + chunks.Count.ToString("000"));
            AttachToTrailRoot(go.transform);           // 挂到 TrailTube 下，并保持世界变换为单位
            MeshFilter mf = go.AddComponent<MeshFilter>();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            Mesh mesh = new Mesh { name = "TrailTubeMesh" };
            mesh.MarkDynamic();
            mesh.Clear();
            mf.sharedMesh = mesh;
            Material mat = alternateChunkColors ? MaterialForChunk(chunks.Count) : sharedMat;
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.enabled = false;
            c.go = go;
            c.mf = mf;
            c.mr = mr;
            c.mesh = mesh;
            c.mat = mat;
        }
        return c;
    }

    public Transform ResolveTrailRoot()
    {
        if (trailRoot != null) return trailRoot;
        if (!string.IsNullOrEmpty(trailRootName))
        {
            GameObject found = GameObject.Find(trailRootName);
            if (found == null)
            {
                found = new GameObject(trailRootName);
                if (verboseLog) Debug.Log("[PrintTrailLightup] 没找到节点 " + trailRootName + "，已在根目录新建。");
            }
            trailRoot = found.transform;
        }
        return trailRoot;
    }

    /// <summary>挂到轨迹父节点下，同时把世界变换压成单位（几何按世界坐标写）。</summary>
    void AttachToTrailRoot(Transform tr)
    {
        Transform root = ResolveTrailRoot();
        if (root != null) tr.SetParent(root, true);
        tr.position = Vector3.zero;
        tr.rotation = Quaternion.identity;
        Vector3 ls = (root != null) ? root.lossyScale : Vector3.one;
        tr.localScale = new Vector3(1f / Mathf.Max(1e-6f, ls.x),
                                    1f / Mathf.Max(1e-6f, ls.y),
                                    1f / Mathf.Max(1e-6f, ls.z));
    }

    readonly Dictionary<int, Material> layerMats = new Dictionary<int, Material>();

    Material MaterialForChunk(int index)
    {
        int key = index % LayerPalette.Length;
        if (layerMats.ContainsKey(key)) return layerMats[key];
        Material m = CreateMaterial(LayerPalette[key], litTube, emissionStrength, out string dummy);
        layerMats[key] = m;
        return m;
    }

    static Material CreateMaterial(Color color, bool lit, float emission, out string shaderName)
    {
        string[] names = lit
            ? new string[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/SimpleLit",
                             "Standard", "Universal Render Pipeline/Unlit", "Unlit/Color" }
            : new string[] { "Universal Render Pipeline/Unlit", "Unlit/Color", "Sprites/Default",
                             "Universal Render Pipeline/Lit", "Standard" };

        Shader shader = null;
        for (int i = 0; i < names.Length; i++)
        {
            shader = Shader.Find(names[i]);
            if (shader != null) break;
        }
        if (shader == null)
        {
            shaderName = "(none)";
            Debug.LogError("[PrintTrailLightup] 找不到可用着色器：工程可能不是 URP，或 SRP 设置坏了。");
            return null;
        }
        shaderName = shader.name;
        Material mat = new Material(shader);
        mat.name = "TrailMat_" + shader.name.Replace('/', '_');

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.35f);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.35f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);

        if (emission > 0.001f && mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        return mat;
    }

   
    bool ExtrudingNowLike()
    {
        if (clockSource != null)
        {
            ITrailExtrude e = clockSource as ITrailExtrude;
            if (e != null) return e.CurrentExtrude;
        }
        ITrailExtrude self = GetComponent<ITrailExtrude>();
        if (self != null) return self.CurrentExtrude;
        return true;
    }

    // ============================================================
    // CSV 解析
    // ============================================================
    class CsvPoint
    {
        public float timeS;
        public Vector3 pos;
        public int segment;
        public bool hasSegment;
        public int extrude = 1;
        public bool hasExtrude;
    }

    string ReadCsvText()
    {
        if (csvAsset != null) return csvAsset.text;
        if (string.IsNullOrEmpty(csvFileName))
        {
            Debug.LogError("[PrintTrailLightup] CsvPath 模式需要 CSV：拖一个 TextAsset 或填 Csv File Name（放 Assets/StreamingAssets/）。");
            return null;
        }
        string path = Path.Combine(Application.streamingAssetsPath, csvFileName);
        if (!File.Exists(path))
        {
            Debug.LogError("[PrintTrailLightup] 找不到文件：" + path);
            return null;
        }
        return File.ReadAllText(path, Encoding.UTF8);
    }

    List<CsvPoint> ParseCsv(string text, out string info)
    {
        info = "";
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        int headerLine = -1;
        string[] header = null;
        for (int i = 0; i < lines.Length; i++)
        {
            string t = lines[i].Trim();
            if (t.Length == 0 || t.StartsWith("#")) continue;
            header = t.Split(',');
            headerLine = i;
            break;
        }
        if (header == null) { info = "没有表头"; return null; }

        int iTime = FindColumn(header, new string[] { "timems", "time_ms", "times", "time", "t", "time_s" });
        int iX = FindColumn(header, new string[] { "posxmm", "posx", "xmm", "x" });
        int iY = FindColumn(header, new string[] { "posymm", "posy", "ymm", "y" });
        int iZ = FindColumn(header, new string[] { "poszmm", "posz", "zmm", "z" });
        int iSeg = FindColumn(header, new string[] { "segment", "seg", "pathid" });
        int iExt = FindColumn(header, new string[] { "extrude", "extruding", "flow", "deposit" });

        bool timeIsMs = false;
        if (iTime >= 0)
        {
            string h = header[iTime].Trim().ToLowerInvariant();
            if (h.IndexOf("ms") >= 0) timeIsMs = true;
        }

        if (iX < 0 || iY < 0 || iZ < 0)
        {
            info = "缺坐标列（认 posXmm/posX/x 这类名字）";
            Debug.LogError("[PrintTrailLightup] CSV 表头：" + string.Join(",", header) + "\n" + info);
            return null;
        }
        if (iTime < 0) info = "缺时间列 → 按行号等间隔近似";

        List<CsvPoint> list = new List<CsvPoint>();
        float step = 0.05f;
        for (int i = headerLine + 1; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] cells = line.Split(',');
            if (cells.Length < header.Length) continue;

            float x, y, z;
            if (!TryFloat(cells, iX, out x) || !TryFloat(cells, iY, out y) || !TryFloat(cells, iZ, out z)) continue;

            CsvPoint p = new CsvPoint();
            float t;
            if (iTime >= 0 && TryFloat(cells, iTime, out t)) p.timeS = timeIsMs ? t * 0.001f : t;
            else p.timeS = list.Count * step;

            p.pos = new Vector3(x, y, z);
            if (iSeg >= 0)
            {
                float s;
                if (TryFloat(cells, iSeg, out s)) { p.segment = (int)Math.Round(s); p.hasSegment = true; }
            }
            if (iExt >= 0)
            {
                float e;
                if (TryFloat(cells, iExt, out e)) { p.extrude = (int)Math.Round(e); p.hasExtrude = true; }
            }
            list.Add(p);
        }

        info = "列映射 time=" + iTime + " x=" + iX + " y=" + iY + " z=" + iZ + " seg=" + iSeg
             + (iExt >= 0 ? (" extrude=" + iExt) : " (无extrude列)")
             + (timeIsMs ? " (ms)" : "");
        return list;
    }

    static int FindColumn(string[] header, string[] candidates)
    {
        for (int i = 0; i < header.Length; i++)
        {
            string h = header[i].Trim().ToLowerInvariant();
            for (int k = 0; k < candidates.Length; k++)
                if (h == candidates[k]) return i;
        }
        return -1;
    }

    static bool TryFloat(string[] cells, int idx, out float v)
    {
        v = 0f;
        if (idx < 0 || idx >= cells.Length) return false;
        string s = cells[idx].Trim();
        if (s.Length == 0) return false;
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }

    // ============================================================
    // 对外接口
    // ============================================================
    [ContextMenu("清空轨迹")]
    public void ClearTrail()
    {
        for (int i = 0; i < chunks.Count; i++)
        {
            if (chunks[i] == null) continue;
            if (chunks[i].go != null) Destroy(chunks[i].go);
        }
        chunks.Clear();
        points.Clear();
        times.Clear();
        breaks.Clear();
        layerMats.Clear();
        lastGlobalIndex = -1;
        _anchorSet = true;        // 清空后直接从当前位置接着记，不再重新认位
        _recStarted = true;

        if (mode == Mode.CsvPath) BuildFromCsv();
    }

    [ContextMenu("按当前已录路径重算粗细并重建")]
    public void RecomputeThickness()
    {
        if (points.Count < 80) { Debug.Log("[PrintTrailLightup] 点数太少，先 Play 录一段。"); return; }
        float p = EstimatePitch(points);
        if (p <= 0f) { Debug.Log("[PrintTrailLightup] 没估出可信栅距，保持当前粗细。"); return; }

        pitchMeter = p;
        ringStep = ComputeRingStep(points);
        float eff = CurrentDiameterMeter();

        for (int i = 0; i < chunks.Count; i++)
            if (chunks[i] != null && chunks[i].go != null) Destroy(chunks[i].go);
        chunks.Clear();
        BuildChunksFromPoints();

        if (mode == Mode.NozzleMotion)
        {
            for (int i = 0; i < chunks.Count; i++) RevealFull(chunks[i]);
        }

        Debug.Log(string.Format("[PrintTrailLightup] 粗细已重算：栅距 {0:F1} µm → 半径 {1:F1} µm，重建 {2} 块",
            pitchMeter * 1e6f, eff * 1e6f, chunks.Count));
    }

    [ContextMenu("打印对齐自检（CSV首点 vs 喷嘴当前位置）")]
    public void LogAlignment()
    {
        if (points.Count == 0) { Debug.Log("[PrintTrailLightup] 还没有点，先 Play 一下。"); return; }
        Debug.Log(string.Format("[PrintTrailLightup] 首点 {0} | 末点 {1} | 已记录 {2} 点 | 栅距 {3:F1} µm | 半径 {4:F1} µm",
            points[0], points[points.Count - 1], points.Count, pitchMeter * 1e6f, CurrentRadiusMeter() * 1e6f));
        if (nozzleTip != null)
            Debug.Log(string.Format("[PrintTrailLightup] 喷嘴当前位置 {0}", nozzleTip.position));
    }

    public int PointCount { get { return points.Count; } }
    public int ChunkCount { get { return chunks.Count; } }
}


// ============================================================
// 编辑器部分：Inspector 里的"打印进度条"
// 放在同一个文件里，用 #if UNITY_EDITOR 包住 —— 打包时自动剔除，
// 不需要额外挂任何脚本/组件。
// ============================================================
#if UNITY_EDITOR
[CustomEditor(typeof(PrintTrailLightup))]
public class PrintTrailLightupEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        PrintTrailLightup t = (PrintTrailLightup)target;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("打印进度", EditorStyles.boldLabel);

        if (!t.HasProgress)
        {
            EditorGUILayout.HelpBox("还拿不到总时长，进度条不可用。实时录制请把播放器拖到 Clock Source（一般会自动接上）；或切到 CsvPath 模式按 CSV 的时间列算。", MessageType.Info);
        }
        else
        {
            float p = Mathf.Clamp01(t.Progress01);
            Rect bar = EditorGUILayout.GetControlRect(false, 24f);
            EditorGUI.ProgressBar(bar, p,
                string.Format("  {0:F1}%    {1:F1}ms / {2:F1}ms", p * 100f, t.CurrentTimeS, t.DurationS));
        }

        EditorGUI.BeginDisabledGroup(true);
        EditorGUILayout.IntField("已点亮点数", t.RevealedPointCount());
        EditorGUILayout.IntField("总点数", t.PointCount);
        EditorGUILayout.FloatField("圆柱直径 (µm)", t.CurrentDiameterMeter() * 1e6f);
        EditorGUILayout.LabelField("实测栅距", t.PitchMeter > 1e-9f ? (t.PitchMeter * 1e6f).ToString("F1") + " µm" : "未测（实时录制不估，用手填直径）");
        EditorGUILayout.IntField("管块数", t.ChunkCount);
        EditorGUILayout.LabelField("时间源", t.ClockSourceName);
        EditorGUILayout.LabelField("时钟读数", t.ClockRaw.ToString("F2") + " ms");
        EditorGUILayout.LabelField("总时长来自", t.DurationFromPlayer ? "播放器" : "轨迹自录跨度");
        EditorGUI.EndDisabledGroup();

        EditorGUILayout.Space();
        if (GUILayout.Button("清空轨迹（重播前用）")) t.ClearTrail();
        if (GUILayout.Button("按当前已录路径重算粗细并重建")) t.RecomputeThickness();

        if (Application.isPlaying) Repaint();
    }
}
#endif
