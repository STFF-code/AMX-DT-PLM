// PlcHmiBridge.cs —— v4：把 HMI 的四个按钮（写进 PLC 的远端线圈 M600–M603）翻译成 Unity 的动作。
//
// 设计：HMI 只写 PLC 线圈，PLC 程序一行不改（M600–M603 是程序没用到的线圈）；Unity 读这些线圈，
//       在本地做"起保停/状态机"，再决定两件事：
//         ① 齿轮：通过已有 PLC 输出位（M10/M12 + D301/D302，PLC 程序原本就认这几个）驱动
//         ② 机械臂/打印：TrajectoryPlayer.PrintStart()/PrintPause()/PrintReset() + feedEnabled 门控
//
// 四个按钮（点动型：按下=1、松开=0；本组件读完会顺手写回 0）：
//   M600 开始送料  —— 按一下切换"送料"开/关。开 = 两个齿轮转（M10+M12，D301=D302=feedHz）；关 = 齿轮停。
//   M601 开始运动  —— 按一下切换"运动"开/关。开 = 机械臂开始/继续走 traj；关 = 停住（保持位置）。
//   M602 停止      —— 按一下切换"暂停/继续"。暂停 = 齿轮停、机械臂停（位置不复位）；再按 = 接着动。
//   M603 复位      —— 清空轨迹 + 回到最初摆放姿态 + 停止运动/送料 + 清暂停（回待机）。
//
// 状态语义（与学员定义一致）：
//   送料=0 运动=0  → 系统无反应
//   送料=1 运动=0  → 齿轮空转，机械臂不动，不出料
//   送料=0 运动=1  → 机械臂沿 traj 走，但不出料/不留下打印痕迹（TrajectoryPlayer.feedEnabled=false）
//   送料=1 运动=1  → 机械臂走 + 出料（打印）
//
// 安装：Assets/Script/PlcLink/PlcHmiBridge.cs；场景里新建空物体（或复用 PlcPrintBridge 物体）挂上；
//       link→PlcLink，player→TrajectoryPlayer；其余默认（线圈 600/601/602/603，D301/D302，M10/M12）。
// 注意：与 PlcMotorPanel 的手动电机按钮不要同时用（两边都会写 M10/M12/D301/D302）。

using UnityEngine;

[DefaultExecutionOrder(30)]
[DisallowMultipleComponent]
public class PlcHmiBridge : MonoBehaviour
{
    [Header("引用")]
    public PlcLink link;
    public TrajectoryPlayer player;
    [Tooltip("可选：喷嘴粒子（有就按送料状态一起开/关；不拖会在 Start 自动找）")]
    public NozzleSpray spray;

    [Header("HMI 按钮线圈（地址 = M 号）")]
    public ushort feedCoil = 600;     // 开始送料（点动）
    public ushort motionCoil = 601;   // 开始运动（点动）
    public ushort stopCoil = 602;     // 停止/继续（点动）
    public ushort resetCoil = 603;    // 复位（点动）

    [Header("齿轮：经已有 PLC 输出控制（PLC 程序不改）")]
    public bool driveGears = true;
    public ushort axis1FreqReg = 301;   // D301 锥齿轮1（Y001）
    public ushort axis2FreqReg = 302;   // D302 送料齿轮2（Y003）
    public ushort axis1StartCoil = 10;  // M10
    public ushort axis2StartCoil = 12;  // M12
    public ushort axis1EnableCoil = 11; // M11（Y005 方向/使能）
    public ushort axis2EnableCoil = 13; // M13（Y006）
    public bool alsoWriteEnableBits = false;
    [Tooltip("送料时写的频率（Hz）；300 Hz ≈ 67.5 度/秒")]
    public float feedHz = 300f;

    [Header("其它选项")]
    [Tooltip("Play 后先停在待机（不自动开始打印）")]
    public bool forceIdleOnStart = true;
    [Tooltip("把喷嘴粒子发射也按送料门控（有料才喷）")]
    public bool gateSpray = true;

    [Header("运行状态（只读）")]
    public bool feedOn;
    public bool motionOn;
    public bool paused;
    public bool gearsRunning;

    bool _fDown, _mDown, _sDown, _rDown;
    bool _inited;

    void Start()
    {
        if (player == null) player = FindObjectOfType<TrajectoryPlayer>();
        if (link == null) link = FindObjectOfType<PlcLink>();
        if (spray == null && gateSpray) spray = FindObjectOfType<NozzleSpray>();
        if (forceIdleOnStart && player != null) player.ForceIdle();
    }

    void Update()
    {
        if (link == null || player == null) return;
        if (!link.connected || link.pollsDone <= 0) return;

        if (!_inited)
        {
            _inited = true;
            player.feedEnabled = false;
            Debug.Log("[PlcHmiBridge] 初始化：HMI 按钮线圈 " + feedCoil + "/" + motionCoil + "/" + stopCoil + "/" + resetCoil);
        }

        // ---------- 1) 读四个按钮（上升沿 + 自动清零） ----------
        bool f = link.GetCoil(feedCoil);
        if (f && !_fDown) { _fDown = true; feedOn = !feedOn; link.RequestWriteCoil(feedCoil, false); Debug.Log("[PlcHmiBridge] 开始送料 → " + (feedOn ? "开" : "关")); }
        else if (!f) _fDown = false;

        bool m = link.GetCoil(motionCoil);
        if (m && !_mDown) { _mDown = true; motionOn = !motionOn; link.RequestWriteCoil(motionCoil, false); Debug.Log("[PlcHmiBridge] 开始运动 → " + (motionOn ? "开" : "关")); }
        else if (!m) _mDown = false;

        bool s = link.GetCoil(stopCoil);
        if (s && !_sDown) { _sDown = true; paused = !paused; link.RequestWriteCoil(stopCoil, false); Debug.Log("[PlcHmiBridge] 停止/继续 → " + (paused ? "暂停" : "继续")); }
        else if (!s) _sDown = false;

        bool r = link.GetCoil(resetCoil);
        if (r && !_rDown)
        {
            _rDown = true;
            link.RequestWriteCoil(resetCoil, false);
            feedOn = false; motionOn = false; paused = false;
            player.PrintReset();
            Debug.Log("[PlcHmiBridge] 复位：清空轨迹 + 回摆放姿态 + 全部停止");
        }
        else if (!r) _rDown = false;

        // ---------- 2) 出料门控（送料开关决定"有没有料"） ----------
        player.feedEnabled = feedOn;

        // ---------- 3) 齿轮 ----------
        bool wantGear = driveGears && feedOn && !paused;
        if (wantGear != gearsRunning) ApplyGears(wantGear);

        // ---------- 4) 机械臂运动 ----------
        bool wantRun = motionOn && !paused;
        if (wantRun)
        {
            if (!player.IsPlaying && player.CurrentPhase != TrajectoryPlayer.Phase.Done)
                player.PrintStart();
        }
        else
        {
            if (player.IsPlaying) player.PrintPause();
        }

        // ---------- 5) 粒子（可选） ----------
        if (gateSpray && spray != null)
        {
            bool emit = feedOn && motionOn && !paused && player.IsPlaying;
            spray.SetEmitting(emit);
        }
    }

    void ApplyGears(bool on)
    {
        gearsRunning = on;
        if (link == null) return;
        if (on)
        {
            ushort hz = (ushort)Mathf.Clamp(Mathf.RoundToInt(feedHz), 0, 3000);
            link.RequestWrite(axis1FreqReg, hz);
            link.RequestWrite(axis2FreqReg, hz);
            if (alsoWriteEnableBits)
            {
                link.RequestWriteCoil(axis1EnableCoil, true);
                link.RequestWriteCoil(axis2EnableCoil, true);
            }
            link.RequestWriteCoil(axis1StartCoil, true);
            link.RequestWriteCoil(axis2StartCoil, true);
            Debug.Log("[PlcHmiBridge] 齿轮开：D" + axis1FreqReg + "=D" + axis2FreqReg + "=" + hz + " Hz，M" + axis1StartCoil + "=M" + axis2StartCoil + "=ON");
        }
        else
        {
            link.RequestWrite(axis1FreqReg, 0);
            link.RequestWrite(axis2FreqReg, 0);
            link.RequestWriteCoil(axis1StartCoil, false);
            link.RequestWriteCoil(axis2StartCoil, false);
            if (alsoWriteEnableBits)
            {
                link.RequestWriteCoil(axis1EnableCoil, false);
                link.RequestWriteCoil(axis2EnableCoil, false);
            }
            Debug.Log("[PlcHmiBridge] 齿轮停：频率清零 + 关启动位");
        }
    }

    void OnDisable()
    {
        // 兜底：桥被禁用时不要留下还在转的齿轮/还在播的轨迹
        if (link != null && gearsRunning)
        {
            link.RequestWrite(axis1FreqReg, 0);
            link.RequestWrite(axis2FreqReg, 0);
            link.RequestWriteCoil(axis1StartCoil, false);
            link.RequestWriteCoil(axis2StartCoil, false);
            gearsRunning = false;
        }
        if (player != null) player.PrintPause();
    }

    void OnGUI()
    {
        // 很小的状态条（可关：把 link/hud 关了也不影响逻辑；这里只在 Inspector 之外留一个快捷观察）
        if (link == null) return;
        if (hudShow)
        {
            GUILayout.BeginArea(new Rect(640, 10, 330, 96), GUI.skin.box);
            GUILayout.Label("PlcHmiBridge 送料=" + (feedOn ? "ON" : "off") + "  运动=" + (motionOn ? "ON" : "off") + "  停止=" + (paused ? "暂停" : "运行"));
            GUILayout.Label("齿轮=" + (gearsRunning ? "转" : "停") + "  出料门控=" + (player != null && player.feedEnabled));
            GUILayout.Label("HMI 线圈 M" + feedCoil + "=" + link.GetCoil(feedCoil) + " M" + motionCoil + "=" + link.GetCoil(motionCoil) +
                            " M" + stopCoil + "=" + link.GetCoil(stopCoil) + " M" + resetCoil + "=" + link.GetCoil(resetCoil));
            GUILayout.EndArea();
        }
    }

    [Header("显示")]
    public bool hudShow = true;
}
