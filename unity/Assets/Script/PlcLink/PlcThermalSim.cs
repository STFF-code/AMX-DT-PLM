// 两路加热的简单热模拟（Unity 侧显示用，不参与真实控温）。
// 功率来源：PLC 的 PID 输出 D100（铜圈/熔腔）、D250（加热棒/树脂预热），按有符号数读并钳到 0..满量程。
// 两节点一阶模型：
//   加热棒 → 树脂预热区 T_resin，趋向 ambient + P_rod*(rodMaxC-ambient)
//   铜圈   → 熔腔       T_chamber，趋向 ambient + P_ring*(ringMaxC-ambient) + 耦合*(T_resin-ambient)
// 阈值：T_resin ≥ resinMeltC 为熔融；T_chamber ≥ chamberReadyC 为浸润就绪；两者同时满足 ExtrudeReady。
// 注：当前 PLC 程序 PID 存在已知缺陷，D100/D250 可能为负而不升温；此时可关闭 usePlcPower，改用手动功率观察模型。

using UnityEngine;

[DefaultExecutionOrder(35)]
public class PlcThermalSim : MonoBehaviour
{
    [Header("引用")]
    public PlcLink link;

    [Header("PLC 地址（D 号；只读）")]
    public ushort ringPvReg = 2;
    public ushort ringSvReg = 4;
    public ushort ringMvReg = 100;
    public ushort rodPvReg = 152;
    public ushort rodSvReg = 154;
    public ushort rodMvReg = 250;
    [Tooltip("PID 输出满量程（D100/D250 达到此值视为 100% 功率）")]
    public float mvFullScale = 100f;

    [Header("功率来源")]
    public bool usePlcPower = true;
    [Range(0f, 100f)] public float manualRodPowerPct = 0f;
    [Range(0f, 100f)] public float manualRingPowerPct = 0f;

    [Header("热模型（°C / 秒）")]
    public float ambientC = 25f;
    public float rodMaxC = 360f;
    public float ringMaxC = 430f;
    public float rodTauS = 12f;
    public float ringTauS = 20f;
    [Range(0f, 1f)] public float resinToChamberCoupling = 0.15f;
    public float startResinC = 25f;
    public float startChamberC = 25f;

    [Header("工艺判据（°C）")]
    public float resinMeltC = 180f;
    public float chamberReadyC = 280f;

    [Header("虚拟温度回写（仅演示；供 HMI 读取模拟温度）")]
    [Tooltip("开启后把模拟温度写入下面两个 PLC 备用寄存器。不要写入 D2/D152（PLC 的 PID 测量值，写它会反过来影响真实控温）")]
    public bool mirrorToPlc = false;
    [Tooltip("铜圈/熔腔 模拟温度 → 该 D 寄存器（0.1°C；250 = 25.0°C）。D400 为原梯形图未使用的备用寄存器")]
    public ushort mirrorChamberReg = 400;
    [Tooltip("树脂预热 模拟温度 → 该 D 寄存器（0.1°C）。D401 为原梯形图未使用的备用寄存器")]
    public ushort mirrorResinReg = 401;
    [Tooltip("回写周期（秒）")]
    public float mirrorIntervalS = 0.2f;
    [Tooltip("每次回写温度时同时递增写心跳计数（PLC 看门狗用）")]
    public bool mirrorHeartbeat = true;
    [Tooltip("心跳寄存器；D402 为程序未使用的备用寄存器")]
    public ushort mirrorHeartbeatReg = 402;

    [Header("显示")]
    public bool showHud = true;
    public bool showPlcReadback = true;

    public float ResinTempC { get; private set; }
    public float ChamberTempC { get; private set; }
    public float RodPowerPct { get; private set; }
    public float RingPowerPct { get; private set; }
    public bool ResinMolten { get; private set; }
    public bool ChamberReady { get; private set; }
    public bool ExtrudeReady { get; private set; }
    public bool PowerFromPlc { get; private set; }

    float _mirrorTimer;
    int _heartbeat;

    void Start()
    {
        ResinTempC = startResinC;
        ChamberTempC = startChamberC;
        Recompute(0f);
    }

    void Update()
    {
        Recompute(Mathf.Min(Time.deltaTime, 0.25f));
        MirrorTemps();
    }

    void MirrorTemps()
    {
        if (!mirrorToPlc || link == null || !link.IsFresh(1.0f)) return;
        _mirrorTimer -= Time.deltaTime;
        if (_mirrorTimer > 0f) return;
        _mirrorTimer = Mathf.Max(0.05f, mirrorIntervalS);
        link.RequestWrite(mirrorChamberReg, ToRaw0p1(ChamberTempC));
        link.RequestWrite(mirrorResinReg, ToRaw0p1(ResinTempC));
        if (mirrorHeartbeat)
        {
            _heartbeat = (_heartbeat + 1) & 0x7FFF;
            link.RequestWrite(mirrorHeartbeatReg, (ushort)_heartbeat);
        }
    }

    static ushort ToRaw0p1(float tempC)
    {
        return (ushort)Mathf.Clamp(Mathf.RoundToInt(tempC * 10f), 0, 32767);
    }

    [ContextMenu("重置温度为初值")]
    public void ResetTemps()
    {
        ResinTempC = startResinC;
        ChamberTempC = startChamberC;
        Recompute(0f);
    }

    void Recompute(float dt)
    {
        bool fresh = link != null && link.IsFresh(1.0f);
        float rodPct, ringPct;
        PowerFromPlc = usePlcPower && fresh;
        if (PowerFromPlc)
        {
            float full = Mathf.Max(1f, mvFullScale);
            rodPct = Mathf.Clamp01(link.GetRegisterSigned(rodMvReg) / full);
            ringPct = Mathf.Clamp01(link.GetRegisterSigned(ringMvReg) / full);
        }
        else
        {
            rodPct = Mathf.Clamp01(manualRodPowerPct / 100f);
            ringPct = Mathf.Clamp01(manualRingPowerPct / 100f);
        }
        RodPowerPct = rodPct;
        RingPowerPct = ringPct;

        if (dt > 0f)
        {
            float resinSs = ambientC + rodPct * (rodMaxC - ambientC);
            ResinTempC += (resinSs - ResinTempC) * (1f - Mathf.Exp(-dt / Mathf.Max(0.01f, rodTauS)));

            float chamberSs = ambientC + ringPct * (ringMaxC - ambientC) +
                              resinToChamberCoupling * (ResinTempC - ambientC);
            ChamberTempC += (chamberSs - ChamberTempC) * (1f - Mathf.Exp(-dt / Mathf.Max(0.01f, ringTauS)));
        }

        ResinMolten = ResinTempC >= resinMeltC;
        ChamberReady = ChamberTempC >= chamberReadyC;
        ExtrudeReady = ResinMolten && ChamberReady;
    }

    void OnGUI()
    {
        if (!showHud) return;
        GUILayout.BeginArea(new Rect(10, 500, 400, 200), GUI.skin.box);
        GUILayout.Label("两路加热模拟（°C）  功率来源：" + (PowerFromPlc ? "PLC D100/D250" : "手动 / 未连 PLC"));
        DrawBar("加热棒→树脂预热", ResinTempC, rodMaxC, RodPowerPct, resinMeltC, ResinMolten ? "熔融" : "未熔融");
        DrawBar("铜圈→熔腔", ChamberTempC, ringMaxC, RingPowerPct, chamberReadyC, ChamberReady ? "浸润就绪" : "未就绪");
        GUILayout.Label("出料就绪：" + (ExtrudeReady ? "是 ●" : "否 ○"));
        if (mirrorToPlc)
            GUILayout.Label("虚拟温度回写：D" + mirrorChamberReg + "=" + ToRaw0p1(ChamberTempC) +
                            "  D" + mirrorResinReg + "=" + ToRaw0p1(ResinTempC) + "（0.1°C）" +
                            (mirrorHeartbeat ? "  心跳 D" + mirrorHeartbeatReg + "=" + _heartbeat : "  （心跳关）"));
        if (showPlcReadback && link != null)
        {
            GUILayout.Label("PLC 读回：D2=" + (link.GetRegisterSigned(ringPvReg) / 10f).ToString("F1") +
                            " D4=" + (link.GetRegisterSigned(ringSvReg) / 10f).ToString("F1") +
                            " D100=" + link.GetRegisterSigned(ringMvReg) +
                            " | D152=" + (link.GetRegisterSigned(rodPvReg) / 10f).ToString("F1") +
                            " D154=" + (link.GetRegisterSigned(rodSvReg) / 10f).ToString("F1") +
                            " D250=" + link.GetRegisterSigned(rodMvReg));
        }
        GUILayout.EndArea();
    }

    void DrawBar(string name, float temp, float maxC, float powerPct, float threshold, string state)
    {
        GUILayout.Label(name + "：" + temp.ToString("F1") + " °C   功率 " + (powerPct * 100f).ToString("F0") + "%   阈值 " +
                        threshold.ToString("F0") + " °C   " + state);
        Rect r = GUILayoutUtility.GetRect(10f, 14f, GUILayout.ExpandWidth(true));
        GUI.Box(r, "");
        float frac = maxC > 0f ? Mathf.Clamp01(temp / maxC) : 0f;
        GUI.Box(new Rect(r.x, r.y, r.width * frac, r.height), "");
        float tf = maxC > 0f ? Mathf.Clamp01(threshold / maxC) : 0f;
        if (tf > 0f && tf < 1f) GUI.Box(new Rect(r.x + r.width * tf - 1f, r.y - 2f, 2f, r.height + 4f), "");
    }
}
