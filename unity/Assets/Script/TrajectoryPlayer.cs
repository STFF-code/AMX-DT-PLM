using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

// ============================================================
// TrajectoryPlayer.cs —— 按 CSV 播放机械臂轨迹
//
// 一个完整的"打印流程"分四段（smoothStartStop 打开时）：
//   Approach  从当前摆放姿态，平滑插值到 CSV 第 1 帧（打印起点）
//   Print     按 CSV 的 time_ms 正常播放（打印进度 0 → 100%）
//   Retreat   从 CSV 末帧（打印终点）平滑插值送回摆放姿态
//   Done      停住；不清空、不重播
// 想再打一遍：点"再次打印"（或按 F）→ 清空轨迹 + 从摆放姿态重新开始。
//
// v3（2026-12-20）新增"面板/PLC 寄存器控制"接口（其余行为不变）：
//   PrintStart()  启动 / 继续
//   PrintPause()  暂停（Approach / Print / Retreat 三个阶段都停）
//   PrintReset()  复位：停止、回到摆放姿态、清空轨迹、回待机（不自动开始）
//   ForceIdle()   与 PrintReset 相同但不清轨迹（供 PlcPrintBridge 在 Play 时强制待机）
//   AtIdle        是否处于待机
// 为了让"待机"真的停在原处，Approach / Retreat 也改为受 _playing 门控（原来只有 Print 段受控）。
//
// 时间对外语义（供 PrintTrailLightup 的 clockSource 使用）：
//   Approach 期间 CurrentTimeS 恒为 0（进度 0）
//   Retreat/Done 期间 CurrentTimeS = 总时长（进度 100%）
// ============================================================

[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public class TrajectoryPlayer : MonoBehaviour, ITrailExtrude
{
    public enum Phase
    {
        Approach = 0,   // 摆放姿态 → 打印起点
        Print = 1,      // 打印中
        Retreat = 2,    // 打印终点 → 摆放姿态
        Done = 3        // 结束（画面保留）
    }

    [Header("数据源")]
    [FilePath("csv")]
    public string fileName = "traj.csv";

    public RobotArmController arm;

    [Header("播放")]
    public bool playOnStart = true;

    [Range(0f, 20f)]
    public float speed = 1f;

    [Tooltip("smoothStartStop 打开时此项被忽略（打完就停在摆放姿态，不再自动重播）")]
    public bool loop = true;

    public bool hotkeyRestart = true;

    [Header("启动/收尾：摆放姿态 ↔ 打印起点/终点")]
    [Tooltip("打开：先平滑走到打印起点再开始打印，打完再平滑回摆放姿态并停住")]
    public bool smoothStartStop = true;
    [Tooltip("从摆放姿态走到打印起点用多久（秒）；0 = 直接跳到起点")]
    public float approachSeconds = 2.5f;
    [Tooltip("打完从终点走回摆放姿态用多久（秒）；0 = 不回位，停在终点")]
    public float retreatSeconds = 2.5f;
    [Tooltip("点“再次打印”时自动清空轨迹（自动找场景里的 PrintTrailLightup）")]
    public bool clearTrailOnReplay = true;

    [Header("显示")]
    public bool showOverlay = true;

    // ---------------- 内部数据 ----------------
    float[] _t;            // 毫秒
    float[,] _q;           // [帧, 6]
    int[] _ext;            // 每帧的出料标志：1=从本帧走到下一帧出料
    int _n;
    float _timeMs;
    bool _playing;
    string _err;
    float[] _buf = new float[6];

    float[] _firstRow = new float[6];   // CSV 第 1 帧（打印起点）
    float[] _lastRow = new float[6];    // CSV 末帧（打印终点）
    float[] _home = new float[6];       // 摆放姿态（Play 开始时机械臂所在姿态）
    float[] _home0 = new float[6];      // 原始摆放姿态（Start 时记下；复位永远回到这里）

    Phase _phase = Phase.Done;
    float _phaseT;                      // 当前阶段的 0..1 进度

    // ---------------- 对外只读 ----------------
    public Phase CurrentPhase { get { return _phase; } }
    public float PhaseProgress { get { return Mathf.Clamp01(_phaseT); } }

    public float DurationMs => _n > 1 ? _t[_n - 1] : 0f;

    /// <summary>对外时间（秒）。PrintTrailLightup 的 clockSource 会按 "time" 自动认出它。</summary>
    public float CurrentTimeS => _timeMs * 0.001f;

    /// <summary>总时长（秒）。</summary>
    public float DurationS => DurationMs * 0.001f;
    public float CurrentMs => _timeMs;

    /// <summary>CSV 里有没有 extrude 列。</summary>
    public bool HasExtrude => _ext != null;

    // ---- v4：出料门控（HMI 的"开始送料"开关） ----
    // _extrudeWanted = 相位/CSV 要求的出料（接近段/回位段恒为 false）；feedEnabled = 外部送料使能。
    // 对外 CurrentExtrude（ITrailExtrude）= 两者相与 → 不送料时机械臂照走，但 PrintTrailLightup 不记录、不出料。
    bool _extrudeWanted = true;
    public bool feedEnabled = true;
    /// <summary>当前是否在出料（ITrailExtrude）。接近段/回位段恒为 false；不送料时恒为 false。</summary>
    public bool CurrentExtrude { get { return _extrudeWanted && feedEnabled; } }

    public bool IsPlaying => _playing;
    public string LastError => _err;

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
            _err = "找不到 RobotArmController；请手动拖到 arm 字段";
            Debug.LogError("[TrajectoryPlayer] " + _err);
            enabled = false;
            return;
        }
        if (arm.useWristCompensation)
        {
            Debug.LogWarning("[TrajectoryPlayer] RobotArmController.useWristCompensation = true，" +
                             "A5 会被覆盖成 (-90 - A2 - A3)，CSV 里的 A5 将失效。请关闭它。");
        }

        Load();
        if (_n < 2) return;

        for (int k = 0; k < 6; k++) { _firstRow[k] = _q[0, k]; _lastRow[k] = _q[_n - 1, k]; }

        // 记下"摆放姿态"：RobotArmController 执行顺序 -100，它的 Start 已经 SyncFromScene 过
        CaptureHome();
        for (int k = 0; k < 6; k++) _home0[k] = _home[k];

        if (smoothStartStop)
        {
            _phase = Phase.Approach;
            _phaseT = 0f;
            _timeMs = 0f;
            _playing = playOnStart;
            _extrudeWanted = false;                 // 接近段不出料
            // 先把手臂摆到 home，保证第一帧插值起点正确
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
                if (!_playing) return;                          // v3：待机/暂停时停在原处
                _timeMs = 0f;                                   // 进度恒 0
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
                if (!_playing) return;                          // v3：回位也可暂停
                _timeMs = DurationMs;                           // 进度恒 100%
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
        Debug.Log("[TrajectoryPlayer] 已到打印起点，开始打印（" + DurationS.ToString("F1") + " s）");
    }

    void BeginRetreat()
    {
        _playing = retreatSeconds > 0.01f;   // v3：回位段需要 _playing 才能动；暂停键可停回位
        if (retreatSeconds > 0.01f)
        {
            _phase = Phase.Retreat;
            _phaseT = 0f;
            for (int k = 0; k < 6; k++) _lastRow[k] = _q[_n - 1, k];
            Debug.Log("[TrajectoryPlayer] 打印结束，正在回到摆放姿态…");
        }
        else
        {
            _phase = Phase.Done;
            Debug.Log("[TrajectoryPlayer] 打印结束（不回位），停在终点。");
        }
    }

    /// <summary>旧行为：到末尾按 loop 决定重播还是停住（smoothStartStop 关闭时使用）。</summary>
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

    /// <summary>再次打印：清空轨迹 → 回到摆放姿态 → 重新走一遍（接近 → 打印 → 回位）。</summary>
    [ContextMenu("再次打印")]
    public void PrintAgain()
    {
        if (_n < 2) return;

        if (clearTrailOnReplay) ClearTrailInScene();

        // 以"当前位置"作为新的摆放姿态（打完时就在 home，中途点击也平滑）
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
        Debug.Log("[TrajectoryPlayer] 再次打印：已重置到摆放姿态并清空轨迹。");
    }

    /// <summary>兼容旧接口：等同"再次打印"。</summary>
    public void Restart() { PrintAgain(); }

    public void Pause() { _playing = false; }

    // ============================================================
    // v3：面板 / PLC 寄存器控制接口
    // ============================================================

    /// <summary>启动或继续打印。已完成时等同"再次打印"。</summary>
    public void PrintStart()
    {
        if (_n < 2) return;
        if (_phase == Phase.Done) { PrintAgain(); return; }
        _playing = true;
        Debug.Log("[TrajectoryPlayer] 面板：启动/继续（phase=" + _phase + "）");
    }

    /// <summary>暂停（Approach / Print / Retreat 都停住，位置保持）。</summary>
    public void PrintPause()
    {
        _playing = false;
        Debug.Log("[TrajectoryPlayer] 面板：暂停（phase=" + _phase + "）");
    }

    /// <summary>是否处于"待机"（初始或复位后，尚未开始）。</summary>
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

    /// <summary>复位（面板/寄存器）：停止 → 回摆放姿态 → 清空轨迹 → 待机（不自动开始）。</summary>
    public void PrintReset()
    {
        ResetInternal(true);
    }

    /// <summary>强制待机但不清轨迹（供 PlcPrintBridge 在 Play 时使用，避免干扰 PrintTrailLightup 的录制起点判断）。</summary>
    public void ForceIdle()
    {
        ResetInternal(false);
    }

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
        Debug.Log("[TrajectoryPlayer] 复位" + (clearTrail ? "（清空轨迹）" : "（仅回待机）") +
                  "：回到摆放姿态，_playing=false");
    }

    public void Resume()
    {
        if (_n < 2) return;
        if (_phase == Phase.Done) { PrintAgain(); return; }
        _playing = true;
    }

    public void SeekMs(float ms)
    {
        if (_n < 2) return;
        _timeMs = Mathf.Clamp(ms, 0f, DurationMs);
        if (smoothStartStop && (_phase == Phase.Approach || _phase == Phase.Retreat))
            _phase = Phase.Print;   // 拖动进度条即视为直接进入打印段
        _phaseT = _timeMs >= DurationMs ? 1f : 0f;
        ApplyAt(_timeMs);
    }

    public void SetSpeed(float s) { speed = Mathf.Clamp(s, 0f, 20f); }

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

        // 当前段是否出料（i = 从本帧走向下一帧的那一段）
        _extrudeWanted = (_ext == null) || (_ext[i] != 0);
    }

    /// <summary>把关节角从 a 平滑插值到 b（u 已经是 0..1）。</summary>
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
            Debug.LogError("[TrajectoryPlayer] " + _err +
                           "\n（把 CSV 放到 Assets/StreamingAssets/ 下，WebGL 平台除外）");
            enabled = false;
            return;
        }

        string[] lines;
        try { lines = File.ReadAllLines(path); }
        catch (Exception e) { _err = "读文件失败：" + e.Message; Debug.LogError("[TrajectoryPlayer] " + _err); enabled = false; return; }

        // ---- 表头
        int headerIdx = -1;
        for (int i = 0; i < Mathf.Min(lines.Length, 5); i++)
            if (lines[i].Length > 0 && lines[i].IndexOf("A1", StringComparison.OrdinalIgnoreCase) >= 0)
            { headerIdx = i; break; }
        if (headerIdx < 0) { _err = "前 5 行里找不到含 A1 的表头"; Debug.LogError("[TrajectoryPlayer] " + _err); enabled = false; return; }

        string[] head = lines[headerIdx].Split(',');
        int cTime = -1, cA1 = -1, cExt = -1;
        for (int i = 0; i < head.Length; i++)
        {
            string h = head[i].Trim().ToLowerInvariant();
            if (h == "time_ms" || h == "time" || h == "t" || h == "ms") cTime = i;
            if (h == "a1") cA1 = i;
            if (h == "extrude" || h == "extruding" || h == "flow" || h == "deposit") cExt = i;
        }
        if (cTime < 0) cTime = 0;                       // 兜底：第 0 列当时间
        if (cA1 < 0) cA1 = 1;                           // 兜底：A1 从第 1 列开始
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
            if (!float.TryParse(c[cTime].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tv))
                continue;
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
        if (_n < 2) { _err = "有效数据行 < 2（读到 " + _n + " 行）"; Debug.LogError("[TrajectoryPlayer] " + _err); enabled = false; return; }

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
        Debug.Log("[TrajectoryPlayer] 载入 " + _n + " 帧，时长 " + (DurationMs / 1000f).ToString("F2") + " s"
                  + (cExt >= 0 ? "" : "（CSV 无 extrude 列，全程按出料处理）"));
    }

    // ============================================================
    // 调试面板
    // ============================================================
    void OnGUI()
    {
        if (!showOverlay || _n == 0) return;

        float boxH = smoothStartStop ? 132f : 96f;
        GUILayout.BeginArea(new Rect(10f, 10f, 380f, boxH), GUI.skin.box);

        string phaseText = smoothStartStop ? ("[" + _phase + "] ") : "";
        GUILayout.Label(phaseText + "打印进度 " + (_timeMs / 1000f).ToString("F1") + " / "
                        + (DurationMs / 1000f).ToString("F1") + " s"
                        + (_playing ? "  ▶" : "  ⏸"));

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
