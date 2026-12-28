// 齿轮/料盘显示驱动：按 print-head.gxw 的脉冲输出逻辑旋转模型，不控制 PLC。
//   Y001  PLSY D301 : (M10 ∨ M22) ∧ ¬M18                    → 锥齿轮1/2（熔腔搅拌）
//   Y003  PLSY D302 : (((M12 ∨ M22) ∧ ¬T1) ∨ M19) ∧ ¬M18    → 送料齿轮1..4（树脂送料 / M19 快速进丝）
//   Y002  PLSY D303 : M14                                   → 纤维料盘（欧拉 z）
// M18 由 PLC 的 M16→M17→T11 逻辑产生，这里直接读取，不在 Unity 重算定时器。
// T1 每 0.5 s 只停一个扫描，视觉上可忽略，按连续处理。

using UnityEngine;

[DisallowMultipleComponent]
public class PlcBevelDriver : MonoBehaviour
{
    [Header("齿轮引用")]
    public GameObject BevelGear1;
    public GameObject BevelGear2;
    public GameObject Gear1;
    public GameObject Gear2;
    public GameObject Gear3;
    public GameObject Gear4;

    [Header("纤维料盘（Y002 / D303 / M14）")]
    [Tooltip("留空时在 Start 用 GameObject.Find(\"纤维料盘\") 自动查找")]
    public Transform fiberSpool;

    [Header("齿比与符号")]
    public float bevel2Sign = -1f;
    public float gear1Sign = -1f;
    public float gear2Ratio = 1f / 4.4f;
    public float gear3Ratio = -(85f / 814f);
    public float gear4Ratio = 85f / 814f;

    [Header("数据源")]
    public PlcLink link;
    public ushort bevelSpeedRegister = 301;
    public ushort gearSpeedRegister = 302;
    public ushort spoolSpeedRegister = 303;

    [Header("PLC 线圈（地址 = M 号）")]
    public bool requireRunBit = true;
    public ushort bevelRunCoil = 10;    // M10 熔腔搅拌
    public ushort gearRunCoil = 12;     // M12 树脂送料
    public ushort spoolRunCoil = 14;    // M14 纤维料盘
    public ushort pauseGateCoil = 18;   // M18 暂停门控（只限制 Y001/Y003）
    public ushort fastFeedCoil = 19;    // M19 快速进丝（Gear1 的 OR 分支）
    public ushort dualMotorCoil = 22;   // M22 双电机（M21=M22）

    [Header("换算")]
    public float bevelDegPerHz = 360f / 1600f;
    public float gearDegPerHz = 360f / 1600f;
    public float spoolDegPerHz = 360f / 1600f;
    public int bevelSign = 1;
    public int gearSign = 1;
    public int spoolSign = 1;
    public float maxDegPerSecond = 900f;
    public float staleSeconds = 1.0f;
    public float smoothTime = 0.15f;

    [Header("离线自测")]
    public bool useManualSpeed = false;
    public float manualBevelDegPerSecond = 90f;
    public float manualGearDegPerSecond = 60f;
    public float manualSpoolDegPerSecond = 0f;

    [Header("显示")]
    public bool showHud = true;

    float _bevelDeg, _gearDeg, _spoolDeg;
    float _vBevel, _vGear, _vSpool;
    bool _warnedNoSpool;

    public bool BevelAllowed { get; private set; }
    public bool GearAllowed { get; private set; }
    public bool SpoolAllowed { get; private set; }
    public bool PauseGate { get; private set; }
    public bool DualMotor { get; private set; }
    public bool FastFeed { get; private set; }

    void Start()
    {
        ResolveSpool();
    }

    void ResolveSpool()
    {
        if (fiberSpool != null) return;
        GameObject go = GameObject.Find("纤维料盘");
        if (go != null) fiberSpool = go.transform;
    }

    void Update()
    {
        bool fresh = link != null && link.IsFresh(staleSeconds);
        bool m10 = false, m12 = false, m14 = false, m19 = false, m22 = false, m18 = false;
        if (fresh)
        {
            m10 = link.GetCoil(bevelRunCoil);
            m12 = link.GetCoil(gearRunCoil);
            m14 = link.GetCoil(spoolRunCoil);
            m19 = link.GetCoil(fastFeedCoil);
            m22 = link.GetCoil(dualMotorCoil);
            m18 = link.GetCoil(pauseGateCoil);
        }
        DualMotor = m22;
        FastFeed = m19;
        PauseGate = m18;

        BevelAllowed = !requireRunBit || ((m10 || m22) && !m18);
        GearAllowed = !requireRunBit || (((m12 || m22) || m19) && !m18);
        SpoolAllowed = !requireRunBit || m14;

        float targetBevel, targetGear, targetSpool;
        if (useManualSpeed)
        {
            targetBevel = manualBevelDegPerSecond;
            targetGear = manualGearDegPerSecond;
            targetSpool = manualSpoolDegPerSecond;
        }
        else
        {
            float hzBevel = (fresh && BevelAllowed) ? link.GetRegister(bevelSpeedRegister) : 0f;
            float hzGear = (fresh && GearAllowed) ? link.GetRegister(gearSpeedRegister) : 0f;
            float hzSpool = (fresh && SpoolAllowed) ? link.GetRegister(spoolSpeedRegister) : 0f;

            targetBevel = Mathf.Clamp(hzBevel * bevelDegPerHz * bevelSign, -maxDegPerSecond, maxDegPerSecond);
            targetGear = Mathf.Clamp(hzGear * gearDegPerHz * gearSign, -maxDegPerSecond, maxDegPerSecond);
            targetSpool = Mathf.Clamp(hzSpool * spoolDegPerHz * spoolSign, -maxDegPerSecond, maxDegPerSecond);
        }

        if (smoothTime > 0.0001f)
        {
            _bevelDeg = Mathf.SmoothDamp(_bevelDeg, targetBevel, ref _vBevel, smoothTime);
            _gearDeg = Mathf.SmoothDamp(_gearDeg, targetGear, ref _vGear, smoothTime);
            _spoolDeg = Mathf.SmoothDamp(_spoolDeg, targetSpool, ref _vSpool, smoothTime);
        }
        else
        {
            _bevelDeg = targetBevel;
            _gearDeg = targetGear;
            _spoolDeg = targetSpool;
        }

        float dt = Time.deltaTime;
        float db = _bevelDeg * dt;
        float dg = _gearDeg * dt;
        float ds = _spoolDeg * dt;

        if (BevelGear1) BevelGear1.transform.Rotate(db, 0f, 0f, Space.Self);
        if (BevelGear2) BevelGear2.transform.Rotate(db * bevel2Sign, 0f, 0f, Space.Self);
        if (Gear1) Gear1.transform.Rotate(0f, 0f, dg * gear1Sign, Space.Self);
        if (Gear2) Gear2.transform.Rotate(0f, 0f, dg * gear2Ratio, Space.Self);
        if (Gear3) Gear3.transform.Rotate(0f, 0f, dg * gear3Ratio, Space.Self);
        if (Gear4) Gear4.transform.Rotate(0f, 0f, dg * gear4Ratio, Space.Self);

        if (fiberSpool == null)
        {
            ResolveSpool();
            if (fiberSpool == null && !_warnedNoSpool)
            {
                _warnedNoSpool = true;
                Debug.LogWarning("[PlcBevelDriver] 找不到 纤维料盘：请把 Transform 拖到 fiberSpool，或确认场景中存在同名的激活物体。");
            }
        }
        if (fiberSpool != null) fiberSpool.Rotate(0f, 0f, ds, Space.Self);
    }

    void OnGUI()
    {
        if (!showHud) return;
        GUILayout.BeginArea(new Rect(10, 320, 400, 168), GUI.skin.box);
        GUILayout.Label("齿轮 / 料盘输出");
        if (useManualSpeed)
        {
            GUILayout.Label("离线自测：锥齿轮1 " + _bevelDeg.ToString("F1") + " °/s   Gear1 " + _gearDeg.ToString("F1") +
                            " °/s   纤维料盘 " + _spoolDeg.ToString("F1") + " °/s");
        }
        else
        {
            GUILayout.Label("锥齿轮1 " + _bevelDeg.ToString("F1") + " °/s   [D301=" + Reg(301) + "  (M10∨M22)∧¬M18=" + BevelAllowed + "]");
            GUILayout.Label("送料齿轮1 " + _gearDeg.ToString("F1") + " °/s   [D302=" + Reg(302) + "  (M12∨M22∨M19)∧¬M18=" + GearAllowed + "]");
            GUILayout.Label("纤维料盘 " + _spoolDeg.ToString("F1") + " °/s   [D303=" + Reg(303) + "  M14=" + SpoolAllowed + "]");
            GUILayout.Label("M10=" + Coil(bevelRunCoil) + " M12=" + Coil(gearRunCoil) + " M14=" + Coil(spoolRunCoil) +
                            " M16=" + Coil(16) + " M19=" + Coil(fastFeedCoil) + " M22=" + Coil(dualMotorCoil) + " M18=" + Coil(pauseGateCoil));
        }
        GUILayout.Label((link != null && link.IsFresh(staleSeconds)) ? "PLC 数据新鲜" : "PLC 未连接/数据陈旧 → 速度归零");
        GUILayout.EndArea();
    }

    string Reg(ushort a) { return link != null ? link.GetRegister(a).ToString() : "-"; }
    string Coil(ushort a) { return link != null ? (link.GetCoil(a) ? "1" : "0") : "-"; }
}
