using UnityEngine;

[DisallowMultipleComponent]
public class PlcBevelDriver : MonoBehaviour
{
    [Header("齿轮引用（与 ControllerPCL 一致）")]
    public GameObject BevelGear1;   // 锥齿轮1
    public GameObject BevelGear2;   // 锥齿轮2（反向）
    public GameObject Gear1;        // 送料齿轮2（独立电机）
    public GameObject Gear2;        // 送料齿轮系（由 Gear1 派生）
    public GameObject Gear3;
    public GameObject Gear4;

    [Header("真实齿比（照抄 ControllerPCL）")]
    public float bevel2Sign = -1f;
    public float gear1Sign = -1f;
    public float gear2Ratio = 1f / 4.4f;
    public float gear3Ratio = -(85f / 814f);
    public float gear4Ratio = 85f / 814f;

    [Header("数据源")]
    public PlcLink link;
    [Tooltip("锥齿轮1 的频率寄存器（0 基地址）= D301")]
    public ushort bevelSpeedRegister = 301;
    [Tooltip("送料齿轮2 的频率寄存器 = D302")]
    public ushort gearSpeedRegister = 302;
    [Header("启动位")]
    public bool requireRunBit = true;
    public ushort bevelRunCoil = 10;
    public ushort gearRunCoil = 12;
    public float bevelDegPerHz = 360f / 1600f;
    public float gearDegPerHz = 360f / 1600f;
    public int bevelSign = 1;
    public int gearSign = 1;
    [Tooltip("角速度上限")]
    public float maxDegPerSecond = 900f;
    public float staleSeconds = 1.0f;
    [Tooltip("平滑时间常数")]
    public float smoothTime = 0.15f;

    [Header("离线自测")]
    public bool useManualSpeed = false;
    public float manualBevelDegPerSecond = 90f;
    public float manualGearDegPerSecond = 60f;

    [Header("显示")]
    public bool showHud = true;

    float _bevelDeg;
    float _gearDeg;
    float _vBevel;
    float _vGear;

    void Update()
    {
        float targetBevel, targetGear;

        if (useManualSpeed)
        {
            targetBevel = manualBevelDegPerSecond;
            targetGear = manualGearDegPerSecond;
        }
        else
        {
            bool fresh = link != null && link.IsFresh(staleSeconds);
            bool bevelRunning = !requireRunBit || (fresh && link.GetCoil(bevelRunCoil));
            bool gearRunning = !requireRunBit || (fresh && link.GetCoil(gearRunCoil));
            float hzBevel = (fresh && bevelRunning) ? link.GetRegister(bevelSpeedRegister) : 0f;
            float hzGear = (fresh && gearRunning) ? link.GetRegister(gearSpeedRegister) : 0f;

            targetBevel = hzBevel * bevelDegPerHz * bevelSign;
            targetGear = hzGear * gearDegPerHz * gearSign;
            targetBevel = Mathf.Clamp(targetBevel, -maxDegPerSecond, maxDegPerSecond);
            targetGear = Mathf.Clamp(targetGear, -maxDegPerSecond, maxDegPerSecond);
        }

        if (smoothTime > 0.0001f)
        {
            _bevelDeg = Mathf.SmoothDamp(_bevelDeg, targetBevel, ref _vBevel, smoothTime);
            _gearDeg = Mathf.SmoothDamp(_gearDeg, targetGear, ref _vGear, smoothTime);
        }
        else
        {
            _bevelDeg = targetBevel;
            _gearDeg = targetGear;
        }

        float dt = Time.deltaTime;
        float db = _bevelDeg * dt;
        float dg = _gearDeg * dt;

        if (BevelGear1) BevelGear1.transform.Rotate(db, 0f, 0f, Space.Self);
        if (BevelGear2) BevelGear2.transform.Rotate(db* bevel2Sign, 0f, 0f, Space.Self);
        if (Gear1) Gear1.transform.Rotate(0f, 0f, dg * gear1Sign, Space.Self);
        if (Gear2) Gear2.transform.Rotate(0f, 0f, dg * gear2Ratio, Space.Self);
        if (Gear3) Gear3.transform.Rotate(0f, 0f, dg * gear3Ratio, Space.Self);
        if (Gear4) Gear4.transform.Rotate(0f, 0f, dg * gear4Ratio, Space.Self);
    }

    void OnGUI()
    {
        if (!showHud) return;
        GUILayout.BeginArea(new Rect(10, 320, 340, 120), GUI.skin.box);
        GUILayout.Label("PlcBevelDriver v2");
        GUILayout.Label("锥齿轮1：" + _bevelDeg.ToString("F1") + " 度/秒   (D" + bevelSpeedRegister + "=" +
                        (link != null ? link.GetRegister(bevelSpeedRegister).ToString() : "-") + ")");
        GUILayout.Label("送料齿轮2：" + _gearDeg.ToString("F1") + " 度/秒   (D" + gearSpeedRegister + "=" +
                        (link != null ? link.GetRegister(gearSpeedRegister).ToString() : "-") + ")");
        GUILayout.Label((link != null && link.IsFresh(staleSeconds)) ? "数据新鲜" : "数据陈旧/未连接 → 已归零");
        if (link != null)
            GUILayout.Label("启动位 M" + bevelRunCoil + " = " + link.GetCoil(bevelRunCoil) +
                            "   M" + gearRunCoil + " = " + link.GetCoil(gearRunCoil));
        GUILayout.EndArea();
    }
}
