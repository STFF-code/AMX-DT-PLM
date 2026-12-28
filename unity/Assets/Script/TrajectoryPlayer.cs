using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

/// <summary>
/// 按 CSV 播放六轴关节角轨迹，并驱动 PrintTrailLightup 的出料记录。
/// 流程（smoothStartStop 开启时）：Approach（摆放姿态→首帧）→ Print（按 time_ms）→ Retreat（末帧→摆放姿态）→ Done。
/// 关闭 smoothStartStop 时退化为按时间线性播放/循环。
/// 出料状态：CurrentExtrude = 相位/CSV 允许出料 && feedEnabled（由 PlcHmiBridge 按 PLC 供料状态设置）。
/// </summary>
[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public class TrajectoryPlayer : MonoBehaviour, ITrailExtrude
{
    public enum Phase
    {
        Approach = 0,
        Print = 1,
        Retreat = 2,
        Done = 3
    }

    [Header("数据源")]
    [FilePath("csv")]
    public string fileName = "traj.csv";
    public RobotArmController arm;

    [Header("播放")]
    public bool playOnStart = true;
    [Range(0f, 20f)] public float speed = 1f;
    [Tooltip("仅关闭 smoothStartStop 时生效：到末尾自动循环")]
    public bool loop = true;
    public bool hotkeyRestart = true;

    [Header("启动/收尾")]
    [Tooltip("开启：先平滑走到打印起点，结束再平滑回到摆放姿态并停住")]
    public bool smoothStartStop = true;
    [Tooltip("摆放姿态→打印起点用时（秒）；0 = 直接跳到起点")]
    public float approachSeconds = 2.5f;
    [Tooltip("打印终点→摆放姿态用时（秒）；0 = 不回位")]
    public float retreatSeconds = 2.5f;
    [Tooltip("再次打印时清空场景中 PrintTrailLightup 的轨迹")]
    public bool clearTrailOnReplay = true;

    [Header("显示")]
    public bool showOverlay = true;

    // ---------------- 内部数据 ----------------
    float[] _t;
    float[,] _q;
    int[] _ext;
    int _n;
    float _timeMs;
    bool _playing;
    string _err;
    float[] _buf = new float[6];

    float[] _firstRow = new float[6];
    float[] _lastRow = new float[6];
    float[] _home = new float[6];
    float[] _home0 = new float[6];

    Phase _phase = Phase.Done;
    float _phaseT;
    bool _extrudeWanted = true;

    // ---------------- 只读状态 ----------------
    public Phase CurrentPhase { get { return _phase; } }
    public float PhaseProgress { get { return Mathf.Clamp01(_phaseT); } }
    public float DurationMs { get { return _n > 1 ? _t[_n - 1] : 0f; } }
    /// <summary>对外时间（秒）。</summary>
    public float CurrentTimeS { get { return _timeMs * 0.001f; } }
    public float DurationS { get { return DurationMs * 0.001f; } }
    public float CurrentMs { get { return _timeMs; } }
    public bool HasExtrude { get { return _ext != null; } }

    [Tooltip("外部送料使能；为 false 时机械臂照走，但不出料、不记录轨迹")]
    public bool feedEnabled = true;
    /// <summary>当前是否出料（ITrailExtrude）。接近/回位段恒为 false。</summary>
    public bool CurrentExtrude { get { return _extrudeWanted && feedEnabled; } }

    public bool IsPlaying { get { return _playing; } }
    public string LastError { get { return _err; } }

    // ============================================================
    // 生命周期
    // ============================================================

    void Start()
    {
        if (arm == null) arm = GetComponent<RobotArmController>();
        if (arm == null) arm = GetComponentInChildren<RobotArmController>();
        if (arm == null) arm = FindObjectOfType<RobotArmController>();
        if (arm == null)
        {
            _err = "找不到 RobotArmController；请拖到 arm 字段";
            Debug.LogError("[TrajectoryPlayer] " + _err);
            enabled = false;
            return;
        }
        if (arm.useWristCompensation)
            Debug.LogWarning("[TrajectoryPlayer] RobotArmController.useWristCompensation 为 true：A5 会被腕部补偿覆盖，CSV 的 A5 将失效。");

        Load();
        if (_n < 2) return;

        for (int k = 0; k < 6; k++) { _firstRow[k] = _q[0, k]; _lastRow[k] = _q[_n - 1, k]; }
        CaptureHome();
        for (int k = 0; k < 6; k++) _home0[k] = _home[k];

        if (smoothStartStop)
        {
            _phase = Phase.Approach;
            _phaseT = 0f;
            _timeMs = 0f;
            _playing = playOnStart;
            _extrudeWanted = false;
            arm.SetJointAnglesDeg(_home);
            if (approachSeconds <= 0.01f) FinishApproach();
        }
        else
        {
            _phase = Phase.Print;
            _playing = playOnStart && _n > 1;
            ApplyAt(0f);
        }
    }

    void CaptureHome()
    {
        float[] deg = arm.GetJointAnglesDeg();
        if (deg != null && deg.Length >= 6)
            for (int k = 0; k < 6; k++) _home[k] = deg[k];
        Debug.Log("[TrajectoryPlayer] 摆放姿态 = (" + _home[0].ToString("F2") + ", " + _home[1].ToString("F2")
                  + ", " + _home[2].ToString("F2") + ", " + _home[3].ToString("F2") + ", "
                  + _home[4].ToString("F2") + ", " + _home[5].ToString("F2") + ")°");
    }

    void Update()
    {
        if (_n < 2) return;
        if (hotkeyRestart && Input.GetKeyDown(KeyCode.F)) { PrintAgain(); return; }
        if (Input.GetKeyDown(KeyCode.Space) && _phase == Phase.Print) _playing = !_playing;

        if (!smoothStartStop) { LegacyUpdate(); return; }

        switch (_phase)
        {
            case Phase.Approach:
                if (!_playing) return;
                _timeMs = 0f;
                _extrudeWanted = false;
                if (approachSeconds > 0.01f)
                {
                    _phaseT += Time.deltaTime / approachSeconds;
                    BlendTo(_home, _firstRow, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_phaseT)));
                    if (_phaseT >= 1f) FinishApproach();
                }
                else FinishApproach();
                break;

            case Phase.Print:
                if (!_playing) return;
                _timeMs += Time.deltaTime * 1000f * Mathf.Max(0f, speed);
                if (_timeMs >= DurationMs)
                {
                    _timeMs = DurationMs;
                    ApplyAt(_timeMs);
                    BeginRetreat();
                }
                else ApplyAt(_timeMs);
                break;

            case Phase.Retreat:
                if (!_playing) return;
                _timeMs = DurationMs;
                _extrudeWanted = false;
                if (retreatSeconds > 0.01f)
                {
                    _phaseT += Time.deltaTime / retreatSeconds;
                    BlendTo(_lastRow, _home, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_phaseT)));
                    if (_phaseT >= 1f) { _phase = Phase.Done; _playing = false; }
                }
                else { _phase = Phase.Done; _playing = false; }
                break;

            case Phase.Done:
                _extrudeWanted = false;
                break;
        }
    }

    void FinishApproach()
    {
        _phaseT = 1f;
        _phase = Phase.Print;
        ApplyAt(0f);
        Debug.Log("[TrajectoryPlayer] 到达打印起点，开始打印（" + DurationS.ToString("F1") + " s）");
    }

    void BeginRetreat()
    {
        _playing = retreatSeconds > 0.01f;
        if (retreatSeconds > 0.01f)
        {
            _phase = Phase.Retreat;
            _phaseT = 0f;
            for (int k = 0; k < 6; k++) _lastRow[k] = _q[_n - 1, k];
            Debug.Log("[TrajectoryPlayer] 打印结束，回到摆放姿态");
        }
        else
        {
            _phase = Phase.Done;
            Debug.Log("[TrajectoryPlayer] 打印结束（不回位）");
        }
    }

    /// <summary>关闭 smoothStartStop 时的线性播放。</summary>
    void LegacyUpdate()
    {
        if (Input.GetKeyDown(KeyCode.Space)) _playing = !_playing;
        if (!_playing) return;

        _timeMs += Time.deltaTime * 1000f * Mathf.Max(0f, speed);
        if (_timeMs >= _t[_n - 1])
        {
            if (loop) { _timeMs = 0f; }
            else { _timeMs = _t[_n - 1]; _playing = false; }
        }
        ApplyAt(_timeMs);
    }

    // ============================================================
    // 对外接口
    // ============================================================

    /// <summary>清空轨迹、回到摆放姿态并从头播放（含接近/回位）。</summary>
    [ContextMenu("再次打印")]
    public void PrintAgain()
    {
        if (_n < 2) return;
        if (clearTrailOnReplay) ClearTrailInScene();

        CaptureHome();
        _timeMs = 0f;
        _phaseT = 0f;
        _extrudeWanted = false;

        if (smoothStartStop)
        {
            _phase = Phase.Approach;
            _playing = true;
            arm.SetJointAnglesDeg(_home);
            if (approachSeconds <= 0.01f) FinishApproach();
        }
        else
        {
            _phase = Phase.Print;
            _playing = true;
            ApplyAt(0f);
        }
        Debug.Log("[TrajectoryPlayer] 再次打印：已重置到摆放姿态。");
    }

    /// <summary>启动或继续；已完成时从头再来。</summary>
    public void PrintStart()
    {
        if (_n < 2) return;
        if (_phase == Phase.Done) { PrintAgain(); return; }
        _playing = true;
        Debug.Log("[TrajectoryPlayer] 启动/继续（" + _phase + "）");
    }

    /// <summary>暂停（Approach / Print / Retreat 都停住，位置保持）。</summary>
    public void PrintPause()
    {
        _playing = false;
        Debug.Log("[TrajectoryPlayer] 暂停（" + _phase + "）");
    }

    public bool AtIdle
    {
        get
        {
            if (_playing) return false;
            if (_timeMs > 0.0001f) return false;
            if (smoothStartStop) return _phase == Phase.Approach && _phaseT <= 0.0001f;
            return _phase == Phase.Print;
        }
    }

    /// <summary>复位：停止、回到摆放姿态、清空轨迹、待机（不自动开始）。</summary>
    public void PrintReset() { ResetInternal(true); }

    /// <summary>强制待机但不清轨迹；用于 Play 启动时归位。</summary>
    public void ForceIdle() { ResetInternal(false); }

    void ResetInternal(bool clearTrail)
    {
        if (_n < 2) return;
        _playing = false;
        _extrudeWanted = false;
        _timeMs = 0f;
        _phaseT = 0f;
        for (int k = 0; k < 6; k++) { _home[k] = _home0[k]; _buf[k] = _home0[k]; }
        arm.SetJointAnglesDeg(_buf);
        if (smoothStartStop)
        {
            _phase = Phase.Approach;
        }
        else
        {
            _phase = Phase.Print;
            ApplyAt(0f);
        }
        if (clearTrail) ClearTrailInScene();
        Debug.Log("[TrajectoryPlayer] 复位" + (clearTrail ? "（清空轨迹）" : "（回到待机）"));
    }

    /// <summary>跳到指定毫秒（进度条拖动）。</summary>
    public void SeekMs(float ms)
    {
        if (_n < 2) return;
        _timeMs = Mathf.Clamp(ms, 0f, DurationMs);
        if (smoothStartStop && (_phase == Phase.Approach || _phase == Phase.Retreat))
            _phase = Phase.Print;
        _phaseT = _timeMs >= DurationMs ? 1f : 0f;
        ApplyAt(_timeMs);
    }

    void ClearTrailInScene()
    {
        PrintTrailLightup trail = FindObjectOfType<PrintTrailLightup>();
        if (trail != null) trail.ClearTrail();
    }

    // ============================================================
    // 姿态落地
    // ============================================================

    void ApplyAt(float ms)
    {
        int i = FindSegment(ms);
        int j = Mathf.Min(i + 1, _n - 1);
        float t0 = _t[i], t1 = _t[j];
        float u = (t1 > t0) ? Mathf.Clamp01((ms - t0) / (t1 - t0)) : 0f;
        for (int k = 0; k < 6; k++)
            _buf[k] = Mathf.LerpUnclamped(_q[i, k], _q[j, k], u);
        arm.SetJointAnglesDeg(_buf);
        _extrudeWanted = (_ext == null) || (_ext[i] != 0);
    }

    void BlendTo(float[] a, float[] b, float u)
    {
        for (int k = 0; k < 6; k++) _buf[k] = Mathf.LerpUnclamped(a[k], b[k], u);
        arm.SetJointAnglesDeg(_buf);
    }

    int FindSegment(float ms)
    {
        int lo = 0, hi = _n - 1;
        while (lo < hi - 1)
        {
            int mid = (lo + hi) >> 1;
            if (_t[mid] <= ms) lo = mid; else hi = mid;
        }
        return lo;
    }

    // ============================================================
    // 读文件
    // ============================================================

    void Load()
    {
        _err = null;
        string path = Path.IsPathRooted(fileName)
            ? fileName
            : Path.Combine(Application.streamingAssetsPath, fileName);

        if (!File.Exists(path))
        {
            _err = "文件不存在：" + path;
            Debug.LogError("[TrajectoryPlayer] " + _err + "（请把 CSV 放到 Assets/StreamingAssets/）");
            enabled = false;
            return;
        }

        string[] lines;
        try { lines = File.ReadAllLines(path); }
        catch (Exception e)
        {
            _err = "读文件失败：" + e.Message;
            Debug.LogError("[TrajectoryPlayer] " + _err);
            enabled = false;
            return;
        }

        int headerIdx = -1;
        for (int i = 0; i < Mathf.Min(lines.Length, 5); i++)
        {
            if (lines[i].Length > 0 && lines[i].IndexOf("A1", StringComparison.OrdinalIgnoreCase) >= 0)
            { headerIdx = i; break; }
        }
        if (headerIdx < 0) { Fail("前 5 行里找不到含 A1 的表头"); return; }

        string[] head = lines[headerIdx].Split(',');
        int cTime = -1, cA1 = -1, cExt = -1;
        for (int i = 0; i < head.Length; i++)
        {
            string h = head[i].Trim().ToLowerInvariant();
            if (h == "time_ms" || h == "time" || h == "t" || h == "ms") cTime = i;
            if (h == "a1") cA1 = i;
            if (h == "extrude" || h == "extruding" || h == "flow" || h == "deposit") cExt = i;
        }
        if (cTime < 0) cTime = 0;
        if (cA1 < 0) cA1 = 1;
        bool timeIsSeconds = head[cTime].Trim().ToLowerInvariant().IndexOf("ms") < 0;

        var ts = new List<float>();
        var qs = new List<float[]>();
        var es = new List<int>();
        for (int i = headerIdx + 1; i < lines.Length; i++)
        {
            string ln = lines[i];
            if (ln == null || ln.Length == 0 || ln[0] == '#') continue;
            string[] c = ln.Split(',');
            if (c.Length < cA1 + 6) continue;
            float tv;
            if (!float.TryParse(c[cTime].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tv)) continue;
            var row = new float[6];
            bool ok = true;
            for (int k = 0; k < 6; k++)
            {
                if (!float.TryParse(c[cA1 + k].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out row[k]))
                { ok = false; break; }
            }
            if (!ok) continue;
            int ev = 1;
            if (cExt >= 0)
            {
                float ef;
                if (float.TryParse(c[cExt].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out ef))
                    ev = Mathf.RoundToInt(ef) != 0 ? 1 : 0;
            }
            ts.Add(timeIsSeconds ? tv * 1000f : tv);
            qs.Add(row);
            es.Add(ev);
        }

        _n = ts.Count;
        if (_n < 2) { Fail("有效数据行 < 2（读到 " + _n + " 行）"); return; }

        _t = ts.ToArray();
        _q = new float[_n, 6];
        for (int i = 0; i < _n; i++) for (int k = 0; k < 6; k++) _q[i, k] = qs[i][k];
        _ext = (cExt >= 0) ? es.ToArray() : null;
        if (_ext != null)
        {
            int nEx = 0;
            for (int i = 0; i < _ext.Length; i++) if (_ext[i] != 0) nEx++;
            Debug.Log("[TrajectoryPlayer] extrude 列：出料 " + nEx + " 段 / 空走 " + (_n - nEx) + " 段");
        }
        Debug.Log("[TrajectoryPlayer] 载入 " + _n + " 帧，时长 " + DurationS.ToString("F2") + " s" +
                  (_ext == null ? "（无 extrude 列，全程按出料处理）" : ""));
    }

    void Fail(string msg)
    {
        _err = msg;
        Debug.LogError("[TrajectoryPlayer] " + msg);
        enabled = false;
    }

    // ============================================================
    // 进度面板
    // ============================================================

    void OnGUI()
    {
        if (!showOverlay || _n == 0) return;

        float boxH = smoothStartStop ? 132f : 96f;
        GUILayout.BeginArea(new Rect(10f, 10f, 380f, boxH), GUI.skin.box);
        GUILayout.Label((smoothStartStop ? "[" + _phase + "] " : "") +
                        "打印进度 " + (_timeMs / 1000f).ToString("F1") + " / " + DurationS.ToString("F1") + " s" +
                        (_playing ? "  ▶" : "  ⏸"));

        if (SliderEnabled())
        {
            float v = GUILayout.HorizontalSlider(_timeMs, 0f, Mathf.Max(1f, DurationMs));
            if (!Mathf.Approximately(v, _timeMs)) SeekMs(v);
        }

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(_playing ? "暂停" : "播放"))
        {
            if (_phase == Phase.Done) PrintAgain();
            else _playing = !_playing;
        }
        if (GUILayout.Button("再次打印")) PrintAgain();
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("速度", GUILayout.Width(34f));
        speed = GUILayout.HorizontalSlider(speed, 0.1f, 5f, GUILayout.Width(150f));
        GUILayout.Label(speed.ToString("F1") + "×", GUILayout.Width(44f));
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    bool SliderEnabled() { return _phase == Phase.Print || _phase == Phase.Done; }
}
