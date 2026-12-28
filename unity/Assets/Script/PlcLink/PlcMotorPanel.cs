// 虚拟 HMI：把面板状态写成真实 PLC 的输入线圈与寄存器（只写不读）。
// 地址对应（0 基；以 print-head.gxw 梯形图为准）：
//   M100 → M0：总控 / PID 使能
//   M10  → Y001（D301）：熔腔搅拌（BevelGear1）
//   M12  → Y003（D302）：树脂送料（Gear1）
//   M19  → Y003 的 OR 支路：快速进丝（仍用 D302，绕过 T1，仍受 M18 限制）
//   M22  → M21：双电机（Y001、Y003 两支路并联使能）
//   M16  → M17 → T11 → M18：打印中暂停（M18 只门控 Y001/Y003）
//   M14  → Y002（D303）：纤维料盘（欧拉 z）
//   M11→Y005、M13→Y006、M15→Y004：方向/使能/辅助位
//   D301/D302/D303：三轴频率；D4：铜圈/熔腔温度目标；D154：加热棒/树脂预热温度目标
// 写总开关 hmiWriteEnabled 默认关闭（只读）；Unity 作为 HMI 使用时再勾选，避免覆盖外部 HMI。

using UnityEngine;

public class PlcMotorPanel : MonoBehaviour
{
    [Header("引用")]
    public PlcLink link;
    public PlcHmiBridge hmi;
    public PlcThermalSim thermal;

    [Header("HMI → PLC 线圈（M 号，0 基）")]
    public ushort mainEnableCoil = 100;   // M100 总控/PID 使能
    public ushort bevelCoil = 10;         // M10 熔腔搅拌
    public ushort gearFeedCoil = 12;      // M12 树脂送料
    public ushort fiberSpoolCoil = 14;    // M14 纤维料盘
    public ushort fastFeedCoil = 19;      // M19 快速进丝
    public ushort pauseCoil = 16;         // M16 打印中暂停
    public ushort dualMotorCoil = 22;     // M22 双电机
    public ushort dir1Coil = 11;          // M11 → Y005
    public ushort dir2Coil = 13;          // M13 → Y006
    public ushort aux15Coil = 15;         // M15 → Y004

    [Header("HMI → PLC 寄存器（D 号）")]
    public ushort bevelHzReg = 301;       // D301 锥齿轮1 频率
    public ushort gearHzReg = 302;        // D302 送料齿轮1 频率
    public ushort spoolHzReg = 303;       // D303 纤维料盘 频率
    public ushort ringTargetReg = 4;      // D4  铜圈/熔腔 目标温度（0.1°C）
    public ushort rodTargetReg = 154;     // D154 加热棒/树脂预热 目标温度（0.1°C）

    [Header("HMI 状态（写入 PLC，电平保持）")]
    [Tooltip("M100 总控 / PID 使能（M100→M0）")] public bool mainEnable = false;
    [Tooltip("M10 熔腔搅拌：BevelGear1（Y001 PLSY D301）")] public bool bevelOn = false;
    [Tooltip("M12 树脂送料：Gear1（Y003 PLSY D302）")] public bool gearFeedOn = false;
    [Tooltip("M14 纤维料盘：Y002 PLSY D303；不受 M16/M18 暂停门控")] public bool fiberSpoolOn = false;
    [Tooltip("M19 快速进丝：Gear1 的 OR 分支（绕过 T1；仍受 M18 限制）；速度用 D302")] public bool fastFeedOn = false;
    [Tooltip("M16 打印中暂停：经 M17→T11(15s)→M18 节拍门控 Y001/Y003")] public bool paused = false;
    [Tooltip("M22 双电机：M21=M22，Y001 与 Y003 两支路都并联使能")] public bool dualMotorOn = false;
    [Tooltip("M11 → Y005（轴1 方向/使能）")] public bool dir1On = false;
    [Tooltip("M13 → Y006（轴2 方向/使能）")] public bool dir2On = false;
    [Tooltip("M15 → Y004（轴3 控制位，语义待核）")] public bool aux15On = false;

    [Header("HMI 设定值（写入 PLC）")]
    public int maxHz = 3000;
    [Range(0, 3000)] public int bevelHz = 300;   // D301
    [Range(0, 3000)] public int gearHz = 300;    // D302
    [Range(0, 3000)] public int spoolHz = 300;   // D303
    [Range(0, 6200)] public int ringTarget = 3200; // D4   (0.1°C；3200=320.0°C)
    [Range(0, 6100)] public int rodTarget = 3100;  // D154 (0.1°C；3100=310.0°C)

    [Header("选项")]
    [Tooltip("虚拟 HMI 写总开关：默认 false = 只读监视（Unity 不写 PLC 任何控制位/设定值，独立 HMI 模拟器实验用）。需要 Unity 当 HMI 时在 Inspector 勾选")]
    public bool hmiWriteEnabled = false;
    [Tooltip("首次连上 PLC 时把当前 HMI 状态/设定值全部写入。默认 false：避免 Unity Play 把外部 HMI 已设好的 M 位/D 值覆盖为 Unity 面板默认值")]
    public bool applyOnStart = false;
    [Tooltip("失能（退出 Play）时把运动类线圈写 0。默认 false：避免 Unity 退出时把外部 HMI 正在使用的 M 位清零")]
    public bool stopMotionOnDisable = false;
    [Tooltip("Game 视图 HUD（Inspector 面板才是主 UI）")]
    public bool showHud = true;

    bool _hasCache = false;
    bool _wMain, _wBevel, _wFeed, _wSpool, _wFast, _wPause, _wDual, _wDir1, _wDir2, _wAux15;
    int _wBevelHz, _wGearHz, _wSpoolHz, _wRingTarget, _wRodTarget;

    public PlcHmiBridge Hmi { get { if (hmi == null) hmi = FindObjectOfType<PlcHmiBridge>(); return hmi; } }

    // ---- HMI 读回（只读；供 Inspector / 外部脚本使用） ----
    /// <summary>PLC 数据是否在线且新鲜（1 s 内）。</summary>
    public bool PlcFresh { get { return link != null && link.connected && link.IsFresh(1.0f); } }
    /// <summary>D2 铜圈/熔腔测量（原始 0.1 °C → °C）。</summary>
    public float CopperTempC { get { return link != null ? link.GetRegisterSigned(2) / 10f : 0f; } }
    /// <summary>D152 加热棒/树脂预热测量（原始 0.1 °C → °C）。</summary>
    public float RodTempC { get { return link != null ? link.GetRegisterSigned(152) / 10f : 0f; } }
    public float CopperTargetC { get { return ringTarget / 10f; } }
    public float RodTargetC { get { return rodTarget / 10f; } }
    public short CopperMv { get { return link != null ? link.GetRegisterSigned(100) : (short)0; } }
    public short RodMv { get { return link != null ? link.GetRegisterSigned(250) : (short)0; } }

    void Start()
    {
        if (link == null) link = FindObjectOfType<PlcLink>();
        if (hmi == null) hmi = FindObjectOfType<PlcHmiBridge>();
        if (thermal == null) thermal = FindObjectOfType<PlcThermalSim>();
        if (!applyOnStart) CacheCurrent();
    }

    void CacheCurrent()
    {
        _wMain = mainEnable; _wBevel = bevelOn; _wFeed = gearFeedOn; _wSpool = fiberSpoolOn;
        _wFast = fastFeedOn; _wPause = paused; _wDual = dualMotorOn;
        _wDir1 = dir1On; _wDir2 = dir2On; _wAux15 = aux15On;
        _wBevelHz = bevelHz; _wGearHz = gearHz; _wSpoolHz = spoolHz;
        _wRingTarget = ringTarget; _wRodTarget = rodTarget;
        _hasCache = true;
    }

    static ushort ClampHz(int v, int maxHz) { return (ushort)Mathf.Clamp(v, 0, Mathf.Max(0, Mathf.Min(maxHz, 30000))); }
    static ushort ClampReg(int v, int max) { return (ushort)Mathf.Clamp(v, 0, Mathf.Max(0, Mathf.Min(max, 32767))); }

    void WriteAll()
    {
        if (!hmiWriteEnabled) return;
        link.RequestWriteCoil(mainEnableCoil, mainEnable);
        link.RequestWriteCoil(bevelCoil, bevelOn);
        link.RequestWriteCoil(gearFeedCoil, gearFeedOn);
        link.RequestWriteCoil(fiberSpoolCoil, fiberSpoolOn);
        link.RequestWriteCoil(fastFeedCoil, fastFeedOn);
        link.RequestWriteCoil(pauseCoil, paused);
        link.RequestWriteCoil(dualMotorCoil, dualMotorOn);
        link.RequestWriteCoil(dir1Coil, dir1On);
        link.RequestWriteCoil(dir2Coil, dir2On);
        link.RequestWriteCoil(aux15Coil, aux15On);
        link.RequestWrite(bevelHzReg, ClampHz(bevelHz, maxHz));
        link.RequestWrite(gearHzReg, ClampHz(gearHz, maxHz));
        link.RequestWrite(spoolHzReg, ClampHz(spoolHz, maxHz));
        link.RequestWrite(ringTargetReg, ClampReg(ringTarget, 32767));
        link.RequestWrite(rodTargetReg, ClampReg(rodTarget, 32767));
        CacheCurrent();
    }

    void Update()
    {
        if (link == null) return;
        if (!link.connected || link.pollsDone <= 0) return;
        if (!hmiWriteEnabled) return;

        if (!_hasCache) { WriteAll(); return; }

        // 变化才写（请求进 PlcLink 队列）
        if (mainEnable != _wMain) { link.RequestWriteCoil(mainEnableCoil, mainEnable); _wMain = mainEnable; }
        if (bevelOn != _wBevel) { link.RequestWriteCoil(bevelCoil, bevelOn); _wBevel = bevelOn; }
        if (gearFeedOn != _wFeed) { link.RequestWriteCoil(gearFeedCoil, gearFeedOn); _wFeed = gearFeedOn; }
        if (fiberSpoolOn != _wSpool) { link.RequestWriteCoil(fiberSpoolCoil, fiberSpoolOn); _wSpool = fiberSpoolOn; }
        if (fastFeedOn != _wFast) { link.RequestWriteCoil(fastFeedCoil, fastFeedOn); _wFast = fastFeedOn; }
        if (paused != _wPause) { link.RequestWriteCoil(pauseCoil, paused); _wPause = paused; }
        if (dualMotorOn != _wDual) { link.RequestWriteCoil(dualMotorCoil, dualMotorOn); _wDual = dualMotorOn; }
        if (dir1On != _wDir1) { link.RequestWriteCoil(dir1Coil, dir1On); _wDir1 = dir1On; }
        if (dir2On != _wDir2) { link.RequestWriteCoil(dir2Coil, dir2On); _wDir2 = dir2On; }
        if (aux15On != _wAux15) { link.RequestWriteCoil(aux15Coil, aux15On); _wAux15 = aux15On; }

        if (bevelHz != _wBevelHz) { link.RequestWrite(bevelHzReg, ClampHz(bevelHz, maxHz)); _wBevelHz = bevelHz; }
        if (gearHz != _wGearHz) { link.RequestWrite(gearHzReg, ClampHz(gearHz, maxHz)); _wGearHz = gearHz; }
        if (spoolHz != _wSpoolHz) { link.RequestWrite(spoolHzReg, ClampHz(spoolHz, maxHz)); _wSpoolHz = spoolHz; }
        if (ringTarget != _wRingTarget) { link.RequestWrite(ringTargetReg, ClampReg(ringTarget, 32767)); _wRingTarget = ringTarget; }
        if (rodTarget != _wRodTarget) { link.RequestWrite(rodTargetReg, ClampReg(rodTarget, 32767)); _wRodTarget = rodTarget; }
    }

    // ---------------- HMI 按钮动作（Inspector 调用） ----------------
    public void ToggleMain() { mainEnable = !mainEnable; }
    public void ToggleBevel() { bevelOn = !bevelOn; }
    public void ToggleGearFeed() { gearFeedOn = !gearFeedOn; }
    public void ToggleFiberSpool() { fiberSpoolOn = !fiberSpoolOn; }
    public void ToggleFastFeed() { fastFeedOn = !fastFeedOn; }
    public void TogglePaused() { paused = !paused; }
    public void ToggleDualMotor() { dualMotorOn = !dualMotorOn; }
    public void ToggleDir1() { dir1On = !dir1On; }
    public void ToggleDir2() { dir2On = !dir2On; }
    public void ToggleAux15() { aux15On = !aux15On; }

    /// <summary>全部停止运动类线圈（保留 M100 总控 / 频率 / 温度设定）。等价于 HMI 的"停止运动"。</summary>
    public void StopMotion()
    {
        bevelOn = false; gearFeedOn = false; fiberSpoolOn = false; fastFeedOn = false;
        paused = false; dualMotorOn = false; dir1On = false; dir2On = false; aux15On = false;
    }

    /// <summary>急停：运动类全关 + M100 总控关（温度 PID 停）。</summary>
    public void EmergencyStop()
    {
        StopMotion();
        mainEnable = false;
    }

    /// <summary>测试用：把状态清空但保留频率/温度设定；下一次 Update 会把全 0 写入（经变化检测）。</summary>
    [ContextMenu("把运动类/HMI状态清零（不写温度频率）")]
    public void ClearAllBits() { StopMotion(); mainEnable = false; }

    void OnDisable()
    {
        if (!stopMotionOnDisable || !hmiWriteEnabled || link == null) return;
        // 尽力而为：队列写到 PlcLink 后台线程；若正在退出 Play 可能来不及，仅作兜底。
        try
        {
            link.RequestWriteCoil(bevelCoil, false);
            link.RequestWriteCoil(gearFeedCoil, false);
            link.RequestWriteCoil(fiberSpoolCoil, false);
            link.RequestWriteCoil(fastFeedCoil, false);
            link.RequestWriteCoil(pauseCoil, false);
            link.RequestWriteCoil(dualMotorCoil, false);
            link.RequestWriteCoil(dir1Coil, false);
            link.RequestWriteCoil(dir2Coil, false);
            link.RequestWriteCoil(aux15Coil, false);
        }
        catch { }
    }

    // ---------------- Game 视图 HUD（简版；Inspector 面板是主 UI） ----------------
    void OnGUI()
    {
        if (!showHud) return;
        GUILayout.BeginArea(new Rect(360, 10, 420, 300), GUI.skin.box);
        GUILayout.Label("虚拟 HMI（写使能 " + (hmiWriteEnabled ? "ON" : "OFF · 只读") + "）");
        GUILayout.Label((link != null && link.connected) ? "● PLC 已连接" : "○ PLC 未连接");
        GUILayout.Label("读回温度：铜圈/熔腔 D2=" + CopperTempC.ToString("F1") + " °C   加热棒/预热 D152=" + RodTempC.ToString("F1") + " °C");
        GUILayout.Label("读回目标：D4=" + CopperTargetC.ToString("F1") + " °C   D154=" + RodTargetC.ToString("F1") + " °C   MV D100=" + CopperMv + "  D250=" + RodMv);
        GUILayout.Label("M100 总控=" + B(mainEnable) + "  M10 搅拌=" + B(bevelOn) + "  M12 送料=" + B(gearFeedOn) + "  M14 料盘=" + B(fiberSpoolOn));
        GUILayout.Label("M19 快进=" + B(fastFeedOn) + "  M16 暂停=" + B(paused) + "  M22 双电机=" + B(dualMotorOn));
        GUILayout.Label("D301=" + bevelHz + " Hz   D302=" + gearHz + " Hz   D303=" + spoolHz + " Hz");
        GUILayout.Label("D4 铜圈目标=" + (ringTarget / 10f).ToString("F1") + " °C   D154 加热棒目标=" + (rodTarget / 10f).ToString("F1") + " °C");
        if (link != null && link.connected)
        {
            GUILayout.Label("PLC 读回：M18 暂停门控=" + B(link.GetCoil((ushort)(pauseCoil + 2))) + "   M17=" + B(link.GetCoil((ushort)(pauseCoil + 1))));
        }
        GUILayout.EndArea();
    }

    static string B(bool v) { return v ? "ON" : "off"; }
}
