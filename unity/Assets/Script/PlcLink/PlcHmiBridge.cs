// PLC → 数字孪生显示桥。
// 只读 PLC 实际状态（M10/M12/M14/M16/M18/M19/M22 + D 区），驱动：
//   · TrajectoryPlayer 的六轴演示播放（PLC 程序不控制六轴，这部分仅作演示）
//   · player.feedEnabled 与 NozzleSpray 粒子（由 Gear1 供料与热工就绪共同门控）
// 齿轮旋转由 PlcBevelDriver 负责；HMI 输入由 PlcMotorPanel 写 PLC，本脚本不写 PLC。

using UnityEngine;

[DefaultExecutionOrder(30)]
[DisallowMultipleComponent]
public class PlcHmiBridge : MonoBehaviour
{
    [Header("引用")]
    public PlcLink link;
    public TrajectoryPlayer player;
    public NozzleSpray spray;
    [Tooltip("热工模拟；留空时自动查找，找不到则自动挂一个")]
    public PlcThermalSim thermal;
    public bool autoCreateThermal = true;

    [Header("PLC 线圈（地址 = M 号；只读）")]
    public ushort bevelCoil = 10;
    public ushort gearFeedCoil = 12;
    public ushort spoolCoil = 14;
    public ushort pauseCoil = 16;
    public ushort pauseGateCoil = 18;
    public ushort fastFeedCoil = 19;
    public ushort dualMotorCoil = 22;

    [Header("机械臂演示（非 PLC）")]
    [Tooltip("「开始运动」演出开关")]
    public bool twinMotionOn = false;
    [Tooltip("「停止/继续」的演示暂停开关")]
    public bool twinPaused = false;
    public bool forceIdleOnStart = true;
    public bool autoStartTwin = false;

    [Header("出料门控")]
    public bool gateSpray = true;
    [Tooltip("要求热工就绪才允许出料；默认关闭——当前 PLC 程序的 PID 存在已知缺陷，先保证运动/信号链路可测")]
    public bool requireThermalReady = false;

    [Header("显示")]
    public bool hudShow = true;

    [Header("状态（只读）")]
    public bool bevelRunning;
    public bool gearRunning;
    public bool spoolRunning;
    public bool pausedByPlc;
    public bool feedActive;
    public bool thermalReady;

    void Start()
    {
        if (player == null) player = FindObjectOfType<TrajectoryPlayer>();
        if (link == null) link = FindObjectOfType<PlcLink>();
        if (spray == null && gateSpray) spray = FindObjectOfType<NozzleSpray>();
        if (thermal == null) thermal = FindObjectOfType<PlcThermalSim>();
        if (thermal == null && autoCreateThermal)
        {
            thermal = gameObject.AddComponent<PlcThermalSim>();
            thermal.link = link;
        }
        if (thermal != null && thermal.link == null) thermal.link = link;

        if (forceIdleOnStart && player != null) player.ForceIdle();
        if (gateSpray && spray != null) spray.SetEmitting(false);
        if (autoStartTwin) twinMotionOn = true;
    }

    public void TwinToggleMotion() { twinMotionOn = !twinMotionOn; }
    public void TwinPauseToggle() { twinPaused = !twinPaused; }

    public void TwinReset()
    {
        twinMotionOn = false;
        twinPaused = false;
        if (player != null) player.PrintReset();
    }

    void Update()
    {
        if (link == null || player == null) return;
        if (!link.connected || link.pollsDone <= 0) return;

        bool fresh = link.IsFresh(1.0f);
        bool m10 = fresh && link.GetCoil(bevelCoil);
        bool m12 = fresh && link.GetCoil(gearFeedCoil);
        bool m14 = fresh && link.GetCoil(spoolCoil);
        bool m16 = fresh && link.GetCoil(pauseCoil);
        bool m18 = fresh && link.GetCoil(pauseGateCoil);
        bool m19 = fresh && link.GetCoil(fastFeedCoil);
        bool m22 = fresh && link.GetCoil(dualMotorCoil);

        bevelRunning = fresh && (m10 || m22) && !m18;
        gearRunning = fresh && ((m12 || m22) || m19) && !m18;
        spoolRunning = fresh && m14;
        pausedByPlc = m16;
        feedActive = gearRunning;

        bool wantRun = twinMotionOn && !twinPaused && !pausedByPlc;
        if (wantRun)
        {
            if (!player.IsPlaying && player.CurrentPhase != TrajectoryPlayer.Phase.Done)
                player.PrintStart();
        }
        else if (player.IsPlaying)
        {
            player.PrintPause();
        }

        thermalReady = (thermal == null) || !requireThermalReady || thermal.ExtrudeReady;
        player.feedEnabled = feedActive && thermalReady;

        if (gateSpray && spray != null)
            spray.SetEmitting(feedActive && thermalReady && player.IsPlaying);
    }

    void OnDisable()
    {
        if (spray != null) spray.SetEmitting(false);
    }

    void OnGUI()
    {
        if (!hudShow) return;
        GUILayout.BeginArea(new Rect(640, 10, 440, 150), GUI.skin.box);
        GUILayout.Label("PLC 状态 → 孪生显示");
        GUILayout.Label("搅拌 BevelGear1=" + (bevelRunning ? "●转" : "○停") +
                        "   送料 Gear1=" + (gearRunning ? "●转" : "○停") +
                        "   纤维料盘=" + (spoolRunning ? "●转" : "○停"));
        GUILayout.Label("M18 门控=" + (link != null && link.GetCoil(pauseGateCoil) ? "1" : "0") +
                        "   M16 暂停=" + (pausedByPlc ? "1" : "0") +
                        "   M19 快进=" + (link != null && link.GetCoil(fastFeedCoil) ? "1" : "0") +
                        "   M22 双电机=" + (link != null && link.GetCoil(dualMotorCoil) ? "1" : "0"));
        GUILayout.Label("出料：" + (feedActive ? "供料中" : "无供料") + "   热工就绪=" + (thermalReady ? "是" : "否") +
                        "   feedEnabled=" + (player != null && player.feedEnabled));
        GUILayout.Label("机械臂演示：运动=" + (twinMotionOn ? "开" : "关") + "  暂停=" + (twinPaused || pausedByPlc ? "是" : "否"));
        GUILayout.EndArea();
    }
}
