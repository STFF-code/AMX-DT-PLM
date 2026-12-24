// PlcMotorPanel.cs —— v6：HMI 四按键模拟调试台（写 M600–M603 线圈，复用 PlcHmiBridge 的触控屏逻辑）+ 手动通路测试
// 原 v3 的「打印启动/暂停/复位」D7100 按钮已从本面板移除；打印相关一律走 HMI 四按键。
// 仍保留：手动写频率 / 启动 / 停止（M10/M12/D301/D302）——仅供通路测试，和 HMI 同时用会互相抢寄存器。

using UnityEngine;

public class PlcMotorPanel : MonoBehaviour
{
    [Header("引用")]
    public PlcLink link;
    [Tooltip("HMI 四按键的解释器（v4）。不拖会在访问时自动找场景里的 PlcHmiBridge。")]
    public PlcHmiBridge hmi;

    [Header("手动电机测试（地址 0 基）")]
    public ushort axis1FreqReg = 301;   // D301
    public ushort axis2FreqReg = 302;   // D302
    public ushort axis1StartCoil = 10;  // M10
    public ushort axis2StartCoil = 12;  // M12
    public ushort axis1EnableCoil = 11; // M11 → Y005（方向/使能）
    public ushort axis2EnableCoil = 13; // M13 → Y006
    public bool alsoDriveEnableBits = false;

    [Header("参数")]
    public int axis1Freq = 300;
    public int axis2Freq = 300;
    public int maxFreq = 3000;
    [Tooltip("勾上才允许发命令")]
    public bool armed = false;

    [Header("连接（停止用，必须与 PlcLink 一致）")]
    public string host = "192.168.1.18";
    public int port = 502;
    public byte unitId = 1;

    [Header("显示")]
    public bool showHud = true;

    // ---------------- HMI 四按键（写线圈，复用触控屏逻辑） ----------------

    /// <summary>HMI 逻辑解释器（没拖就自动找）。</summary>
    public PlcHmiBridge Hmi
    {
        get
        {
            if (hmi == null) hmi = FindObjectOfType<PlcHmiBridge>();
            return hmi;
        }
    }

    public ushort HmiFeedCoil { get { PlcHmiBridge h = Hmi; return h != null ? h.feedCoil : (ushort)600; } }
    public ushort HmiMotionCoil { get { PlcHmiBridge h = Hmi; return h != null ? h.motionCoil : (ushort)601; } }
    public ushort HmiStopCoil { get { PlcHmiBridge h = Hmi; return h != null ? h.stopCoil : (ushort)602; } }
    public ushort HmiResetCoil { get { PlcHmiBridge h = Hmi; return h != null ? h.resetCoil : (ushort)603; } }

    public bool HmiFeedOn { get { PlcHmiBridge h = Hmi; return h != null && h.feedOn; } }
    public bool HmiMotionOn { get { PlcHmiBridge h = Hmi; return h != null && h.motionOn; } }
    public bool HmiPaused { get { PlcHmiBridge h = Hmi; return h != null && h.paused; } }

    /// <summary>模拟按一下触控屏的「开始送料/停止送料」。写完线圈由 PlcHmiBridge 读取、执行并清零。</summary>
    public void HmiPressFeed() { PulseHmiCoil(HmiFeedCoil, "开始/停止送料"); }
    /// <summary>模拟按一下触控屏的「开始运动/停止运动」。</summary>
    public void HmiPressMotion() { PulseHmiCoil(HmiMotionCoil, "开始/停止运动"); }
    /// <summary>模拟按一下触控屏的「停止/继续」。</summary>
    public void HmiPressStop() { PulseHmiCoil(HmiStopCoil, "停止/继续"); }
    /// <summary>模拟按一下触控屏的「复位」。</summary>
    public void HmiPressReset() { PulseHmiCoil(HmiResetCoil, "复位"); }

    void PulseHmiCoil(ushort coil, string label)
    {
        if (link == null) { Debug.LogWarning("[PlcMotorPanel] 没有 PlcLink，HMI 模拟按键未发出"); return; }
        if (Hmi == null) { Debug.LogWarning("[PlcMotorPanel] 场景里没有 PlcHmiBridge：线圈 " + coil + " 写了也不会被执行"); }
        link.RequestWriteCoil(coil, true);
        Debug.Log("[PlcMotorPanel] 模拟 HMI 按键「" + label + "」→ 线圈 " + coil + "=1（随后由 PlcHmiBridge 读取并清 0）");
    }

    // ---------------- 快捷键 ----------------
    void Update()
    {
        if (link == null) return;
        if (Input.GetKeyDown(KeyCode.Alpha1)) WriteFrequencies();
        if (Input.GetKeyDown(KeyCode.Alpha2)) StartBoth();
        if (Input.GetKeyDown(KeyCode.Alpha3)) StopBoth();
        if (Input.GetKeyDown(KeyCode.Alpha4)) HmiPressFeed();
        if (Input.GetKeyDown(KeyCode.Alpha5)) HmiPressMotion();
        if (Input.GetKeyDown(KeyCode.Alpha6)) HmiPressStop();
        if (Input.GetKeyDown(KeyCode.Alpha7)) HmiPressReset();
    }

    // ---------------- 手动通路测试（绕过 HMI，直接写频率/启动位） ----------------

    [ContextMenu("写频率（D301/D302）")]
    public void WriteFrequencies()
    {
        if (link == null) return;
        link.RequestWrite(axis1FreqReg, (ushort)Mathf.Clamp(axis1Freq, 0, maxFreq));
        link.RequestWrite(axis2FreqReg, (ushort)Mathf.Clamp(axis2Freq, 0, maxFreq));
        Debug.Log("[PlcMotorPanel] 写频率 D" + axis1FreqReg + "=" + axis1Freq + "  D" + axis2FreqReg + "=" + axis2Freq);
    }

    [ContextMenu("启动（M10/M12 = ON）")]
    public void StartBoth()
    {
        if (!armed)
        {
            Debug.LogWarning("[PlcMotorPanel] 未勾选 armed，拒绝启动");
            return;
        }
        if (link == null) return;
        WriteFrequencies();
        if (alsoDriveEnableBits)
        {
            link.RequestWriteCoil(axis1EnableCoil, true);
            link.RequestWriteCoil(axis2EnableCoil, true);
        }
        link.RequestWriteCoil(axis1StartCoil, true);
        link.RequestWriteCoil(axis2StartCoil, true);
        Debug.Log("[PlcMotorPanel] 启动：M" + axis1StartCoil + "=1  M" + axis2StartCoil + "=1");
    }

    [ContextMenu("停止")]
    public void StopBoth()
    {
        if (link != null)
        {
            link.RequestWrite(axis1FreqReg, 0);
            link.RequestWrite(axis2FreqReg, 0);
            link.RequestWriteCoil(axis1StartCoil, false);
            link.RequestWriteCoil(axis2StartCoil, false);
        }
        Debug.Log("[PlcMotorPanel] 停止：频率清零 + 关启动位");
    }

    void OnDisable() { HardStop(); }
    void OnApplicationQuit() { HardStop(); }

    void HardStop()
    {
        try
        {
            using (PlcComms.PlcModbusClient c = new PlcComms.PlcModbusClient(host, port, unitId, 500))
            {
                c.Connect();
                c.WriteSingleRegister(axis1FreqReg, 0);
                c.WriteSingleRegister(axis2FreqReg, 0);
                c.WriteSingleCoil(axis1StartCoil, false);
                c.WriteSingleCoil(axis2StartCoil, false);
                if (alsoDriveEnableBits)
                {
                    c.WriteSingleCoil(axis1EnableCoil, false);
                    c.WriteSingleCoil(axis2EnableCoil, false);
                }
            }
            Debug.Log("[PlcMotorPanel] HardStop 已执行");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[PlcMotorPanel] HardStop 失败（PLC 或已断线）：" + e.Message);
        }
    }

    // ---------------- Game 视图 HUD ----------------

    void OnGUI()
    {
        if (!showHud) return;
        GUILayout.BeginArea(new Rect(360, 10, 420, 420), GUI.skin.box);
        GUILayout.Label("PLC 控制台  PlcLink v" + PlcLink.PlcLinkVersion + "   [HMI 四按键模拟 + 手动通路测试]");
        GUILayout.Label("快捷键：1=写频率 2=手动启动 3=手动停止 | 4=送料 5=运动 6=停止/继续 7=复位");

        bool conn = link != null && link.connected;
        GUILayout.Label(conn ? "● 已连接" : "○ 未连接");
        if (link != null)
        {
            GUILayout.Label("PLC 当前：D" + axis1FreqReg + "=" + link.GetRegister(axis1FreqReg) +
                            "   D" + axis2FreqReg + "=" + link.GetRegister(axis2FreqReg));
            GUILayout.Label("D2=" + link.GetRegister(2) + "   D152=" + link.GetRegister(152));
        }

        GUILayout.Space(4);
        PlcHmiBridge h = Hmi;
        if (h == null) GUILayout.Label("⚠ 场景里没有 PlcHmiBridge：HMI 四按键不会生效");
        GUILayout.Label("HMI 状态：送料=" + (HmiFeedOn ? "ON" : "off") + "  运动=" + (HmiMotionOn ? "ON" : "off") +
                        "  暂停=" + (HmiPaused ? "是" : "否"));
        GUILayout.Label("HMI 模拟键（写线圈）：送料 M" + HmiFeedCoil + " / 运动 M" + HmiMotionCoil +
                        " / 停止 M" + HmiStopCoil + " / 复位 M" + HmiResetCoil);

        GUILayout.Space(6);
        GUILayout.Label("—— 手动通路测试（绕过 HMI，直接写 D301/D302 + M10/M12）——");
        armed = GUILayout.Toggle(armed, "armed（勾上才允许手动启动）");
        GUILayout.Label("⚠ 第一次务必确认驱动器断开/电机空载；HMI 运行时不要用本区按钮");

        GUILayout.BeginHorizontal();
        GUILayout.Label("轴1 Hz", GUILayout.Width(48));
        axis1Freq = (int)GUILayout.HorizontalSlider(axis1Freq, 0, maxFreq);
        GUILayout.Label(axis1Freq.ToString(), GUILayout.Width(48));
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("轴2 Hz", GUILayout.Width(48));
        axis2Freq = (int)GUILayout.HorizontalSlider(axis2Freq, 0, maxFreq);
        GUILayout.Label(axis2Freq.ToString(), GUILayout.Width(48));
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("写频率")) WriteFrequencies();
        if (GUILayout.Button("启动")) StartBoth();
        if (GUILayout.Button("停止")) StopBoth();
        GUILayout.EndHorizontal();

        if (GUILayout.Button("全部停止（频率 0 + 关启动位 + 关使能）"))
        {
            StopBoth();
            if (link != null && alsoDriveEnableBits)
            {
                link.RequestWriteCoil(axis1EnableCoil, false);
                link.RequestWriteCoil(axis2EnableCoil, false);
            }
        }
        GUILayout.EndArea();
    }
}
