// 虚拟 HMI 的 Inspector 面板：面板状态直接写真实 PLC 的输入线圈与寄存器。
// 孪生显示由 PlcBevelDriver / PlcHmiBridge / PlcThermalSim 负责。

using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PlcMotorPanel))]
[CanEditMultipleObjects]
public class PlcMotorPanelEditor : Editor
{
    static bool _showAdvanced = false;
    static bool _showRaw = true;

    public override bool RequiresConstantRepaint()
    {
        return Application.isPlaying;
    }

    static Color Green(bool on) { return on ? new Color(0.55f, 0.85f, 0.55f) : Color.white; }
    static Color Amber(bool on) { return on ? new Color(1f, 0.85f, 0.45f) : Color.white; }

    bool BigToggle(string text, bool active, Color activeColor, System.Action onClick)
    {
        Color old = GUI.backgroundColor;
        GUI.backgroundColor = active ? activeColor : Color.white;
        bool clicked = GUILayout.Button(text, GUILayout.Height(36));
        GUI.backgroundColor = old;
        if (clicked) onClick();
        return clicked;
    }

    public override void OnInspectorGUI()
    {
        PlcMotorPanel panel = (PlcMotorPanel)target;

        EditorGUILayout.HelpBox(
            "虚拟 HMI（写真实 PLC 输入，按 plc/print-head.gxw 解码）：\n" +
            "  M100→M0 总控/PID 使能；M10→Y001/D301 熔腔搅拌(BevelGear1)；M12→Y003/D302 树脂送料(Gear1)；\n" +
            "  M19→快速进丝(Gear1 的 OR 分支，受 M18 限制)；M22→M21 双电机；M16→M17→T11→M18 打印中暂停；\n" +
            "  M14→Y002/D303 纤维料盘；D301/D302/D303 频率；D4 铜圈(熔腔)目标、D154 加热棒(树脂预热)目标。\n" +
            "进入 Play 后【允许写 PLC】勾选时，改动才写（变化才写）。用外部 HMI（SmartManager 模拟器）做实验时取消勾选——\n" +
            "  此时 Unity 是纯只读孪生，不会覆盖外部 HMI 的 M/D。默认 applyOnStart=false、stopMotionOnDisable=false。\n" +
            "旧 M600~M603 信箱/D7100 协议已弃用。\n" +
            "⚠ 电机/加热安全：真实负载前先确认驱动器断开/空载；本面板只是 HMI 替身，不会代替安全回路。",
            MessageType.Info);

        EditorGUI.BeginChangeCheck();

        // ---------------- 引用 ----------------
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("引用", EditorStyles.boldLabel);
        panel.link = (PlcLink)EditorGUILayout.ObjectField("PlcLink", panel.link, typeof(PlcLink), true);
        panel.hmi = (PlcHmiBridge)EditorGUILayout.ObjectField("PlcHmiBridge（孪生桥）", panel.hmi, typeof(PlcHmiBridge), true);
        panel.thermal = (PlcThermalSim)EditorGUILayout.ObjectField("PlcThermalSim（可空，自动找/自动挂）", panel.thermal, typeof(PlcThermalSim), true);

        EditorGUILayout.Space(4);
        panel.hmiWriteEnabled = EditorGUILayout.ToggleLeft("允许本面板写 PLC（hmiWriteEnabled）—— 外部 HMI 实验时取消勾选 → Unity 只读", panel.hmiWriteEnabled);
        if (!panel.hmiWriteEnabled)
            EditorGUILayout.HelpBox("只读模式：Unity 不写任何 PLC 线圈/寄存器（不启动、不变化写、OnDisable 也不清线圈）。", MessageType.Info);
        else if (panel.applyOnStart)
            EditorGUILayout.HelpBox("applyOnStart=true：进入 Play 首次连上会把本面板全部状态/设定值写入 PLC，可能覆盖外部 HMI 的设定！外部 HMI 共存时请保持 applyOnStart=false。", MessageType.Warning);

        DrawReadback(panel);

        // ---------------- ① 主控与安全 ----------------
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("① 主控 / 安全", EditorStyles.boldLabel);

        BigToggle(panel.mainEnable ? "● 总控 M100：ON（PID 使能；点击关闭）" : "○ 总控 M100：OFF（PID 停；点击使能）",
                  panel.mainEnable, Green(true), () => panel.mainEnable = !panel.mainEnable);

        using (new EditorGUILayout.HorizontalScope())
        {
            GUI.backgroundColor = new Color(1f, 0.75f, 0.45f);
            if (GUILayout.Button("全部停止运动（M10/M12/M14/M16/M19/M22 + M11/M13/M15 → 0）", GUILayout.Height(32))) panel.StopMotion();
            GUI.backgroundColor = new Color(1f, 0.55f, 0.55f);
            if (GUILayout.Button("急停（上面全部 + M100 → 0）", GUILayout.Height(32))) panel.EmergencyStop();
            GUI.backgroundColor = Color.white;
        }
        EditorGUILayout.LabelField("注意：StopMotion 不清 D301~D303 与温度设定；M16 的暂停门控 M18 仍会按 PLC 的 T11 节拍表现（见下）。", EditorStyles.miniLabel);

        // ---------------- ② 电机 / 送料 ----------------
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("② 电机 / 送料（真实 PLC 输入 M 位 + D 频率）", EditorStyles.boldLabel);

        EditorGUILayout.LabelField("熔腔搅拌 · BevelGear1（锥齿轮1）  ←  M10 + D301 + Y001", EditorStyles.miniBoldLabel);
        BigToggle(panel.bevelOn ? "● 熔腔搅拌运行中（M10=1）→ 点击停止" : "○ 熔腔搅拌停止（M10=0）→ 点击启动",
                  panel.bevelOn, Green(true), panel.ToggleBevel);
        int bhz = EditorGUILayout.IntSlider("  D301 频率 (Hz) → " + panel.bevelHz + " Hz", panel.bevelHz, 0, panel.maxHz);
        if (bhz != panel.bevelHz) panel.bevelHz = bhz;
        EditorGUILayout.LabelField("  换算：1 Hz = 0.225 °/s（1600 脉冲/转）；" + panel.bevelHz + " Hz ≈ " + (panel.bevelHz * 0.225f).ToString("F1") + " °/s", EditorStyles.miniLabel);

        EditorGUILayout.Space(3);
        EditorGUILayout.LabelField("树脂送料 · Gear1（送料齿轮1）  ←  M12 + D302 + Y003", EditorStyles.miniBoldLabel);
        BigToggle(panel.gearFeedOn ? "● 树脂送料运行中（M12=1）→ 点击停止" : "○ 树脂送料停止（M12=0）→ 点击启动",
                  panel.gearFeedOn, Green(true), panel.ToggleGearFeed);
        int ghz = EditorGUILayout.IntSlider("  D302 频率 (Hz) → " + panel.gearHz + " Hz", panel.gearHz, 0, panel.maxHz);
        if (ghz != panel.gearHz) panel.gearHz = ghz;
        EditorGUILayout.LabelField("  换算：" + panel.gearHz + " Hz ≈ " + (panel.gearHz * 0.225f).ToString("F1") + " °/s。注意 PLC 程序里 M12 支路每 0.5 s 被 T1 停顿一个扫描（不可见）。", EditorStyles.miniLabel);

        EditorGUILayout.Space(3);
        EditorGUILayout.LabelField("快速进丝 · Gear1 的 OR 支路  ←  M19（仍用 D302，绕开 T1；仍受 M18 限制）", EditorStyles.miniBoldLabel);
        BigToggle(panel.fastFeedOn ? "● 快速进丝 ON（M19=1）→ 点击关闭" : "○ 快速进丝 OFF（M19=0）→ 点击开启",
                  panel.fastFeedOn, Green(true), panel.ToggleFastFeed);
        EditorGUILayout.LabelField("  M19 不单独换频率：要更快请把上面 D302 调大（或 M12 关、只留 M19）。", EditorStyles.miniLabel);

        EditorGUILayout.Space(3);
        EditorGUILayout.LabelField("打印中暂停  ←  M16 → M17 → T11(15s 自复位) → M18（串在 Y001/Y003 上）", EditorStyles.miniBoldLabel);
        BigToggle(panel.paused ? "● 已暂停（M16=1）→ 点击恢复" : "○ 未暂停（M16=0）→ 点击暂停",
                  panel.paused, Amber(true), panel.TogglePaused);
        EditorGUILayout.LabelField("  PLC 现有行为：M16=1 后约 2.1 s 才 M18=1 停脉冲；M17 持续时 T11 每 15 s 自复位 → 每 15 s 有约 2.1 s 的放行窗口。", EditorStyles.miniLabel);
        EditorGUILayout.LabelField("  M16/M18 不影响 M14→Y002（纤维料盘会继续转）；也不影响 M15→Y004。", EditorStyles.miniLabel);

        EditorGUILayout.Space(3);
        EditorGUILayout.LabelField("双电机  ←  M22 → M21（Y001 与 Y003 两支路并联使能，各用各的频率 D301/D302）", EditorStyles.miniBoldLabel);
        BigToggle(panel.dualMotorOn ? "● 双电机 ON（M22=1）→ 点击关闭" : "○ 双电机 OFF（M22=0）→ 点击开启",
                  panel.dualMotorOn, Green(true), panel.ToggleDualMotor);

        EditorGUILayout.Space(3);
        EditorGUILayout.LabelField("纤维料盘（nodeL5 下方电机，欧拉 z）  ←  M14 + D303 + Y002（不受 M16/M18 门控）", EditorStyles.miniBoldLabel);
        BigToggle(panel.fiberSpoolOn ? "● 纤维料盘转动中（M14=1）→ 点击停止" : "○ 纤维料盘停止（M14=0）→ 点击启动",
                  panel.fiberSpoolOn, Green(true), panel.ToggleFiberSpool);
        int shz = EditorGUILayout.IntSlider("  D303 频率 (Hz) → " + panel.spoolHz + " Hz", panel.spoolHz, 0, panel.maxHz);
        if (shz != panel.spoolHz) panel.spoolHz = shz;
        EditorGUILayout.LabelField("  换算按 0.225 °/s/Hz（与轴1/2 同，待标定）；场景物体名：纤维料盘。", EditorStyles.miniLabel);

        // ---------------- ③ 高级原始位 ----------------
        EditorGUILayout.Space(8);
        _showAdvanced = EditorGUILayout.Foldout(_showAdvanced, "③ 其他原始输出位（M11/M13/M15，按梯形图字面）");
        if (_showAdvanced)
        {
            BigToggle(panel.dir1On ? "M11 → Y005：ON（点击关闭）" : "M11 → Y005：OFF（点击开启）", panel.dir1On, Green(true), panel.ToggleDir1);
            BigToggle(panel.dir2On ? "M13 → Y006：ON（点击关闭）" : "M13 → Y006：OFF（点击开启）", panel.dir2On, Green(true), panel.ToggleDir2);
            BigToggle(panel.aux15On ? "M15 → Y004：ON（点击关闭）" : "M15 → Y004：OFF（点击开启）", panel.aux15On, Green(true), panel.ToggleAux15);
            EditorGUILayout.LabelField("Y005=(M11∨M17)、Y006=(M13∨M17)、Y004=M15；用途按梯形图未说明。", EditorStyles.miniLabel);
        }

        // ---------------- ④ 温度设定 ----------------
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("④ 温度设定（写入 PLC，PID 的 SV；单位 0.1 °C）", EditorStyles.boldLabel);
        int rt = EditorGUILayout.IntSlider("D4  铜圈/熔腔 目标", panel.ringTarget, 0, 6200);
        if (rt != panel.ringTarget) panel.ringTarget = rt;
        EditorGUILayout.LabelField("    = " + (panel.ringTarget / 10f).ToString("F1") + " °C   （加热铜圈→维持熔腔：树脂+碳纤维充分浸润）", EditorStyles.miniLabel);
        int dt = EditorGUILayout.IntSlider("D154 加热棒/树脂预热 目标", panel.rodTarget, 0, 6100);
        if (dt != panel.rodTarget) panel.rodTarget = dt;
        EditorGUILayout.LabelField("    = " + (panel.rodTarget / 10f).ToString("F1") + " °C   （加热棒→树脂预热熔融）", EditorStyles.miniLabel);
        EditorGUILayout.LabelField("注：PLC 程序上电 M8002 会写 D4=3200、D154=3100；本面板在 Play 首次连接时会按这里的值写入。", EditorStyles.miniLabel);

        // ---------------- ⑤ 实时状态 ----------------
        EditorGUILayout.Space(8);
        _showRaw = EditorGUILayout.Foldout(_showRaw, "⑤ 实时状态（读 PLC / 孪生）");
        if (_showRaw)
        {
            bool playing = Application.isPlaying;
            PlcLink link = panel.link;
            if (!playing) EditorGUILayout.HelpBox("未播放：数值不刷新。点 Play 后实时更新。", MessageType.Info);
            else if (link == null) EditorGUILayout.HelpBox("没有引用 PlcLink。", MessageType.Error);
            else
            {
                var s = new GUIStyle(EditorStyles.label) { fontSize = 12 };
                EditorGUILayout.LabelField(link.connected ? ("● 已连接  RTT " + link.rttMs.ToString("F1") + " ms  轮询 " + link.pollsDone + "  数据龄 " + link.secondsSinceData.ToString("F1") + " s")
                                                           : ("○ 未连接：" + link.lastError), s);
                EditorGUILayout.LabelField("M10=" + B(link.GetCoil(10)) + " M12=" + B(link.GetCoil(12)) + " M14=" + B(link.GetCoil(14)) +
                                           " M16=" + B(link.GetCoil(16)) + " M17=" + B(link.GetCoil(17)) + " M18=" + B(link.GetCoil(18)) +
                                           " M19=" + B(link.GetCoil(19)) + " M21=" + B(link.GetCoil(21)) + " M22=" + B(link.GetCoil(22)), s);
                EditorGUILayout.LabelField("D301=" + link.GetRegister(301) + "  D302=" + link.GetRegister(302) + "  D303=" + link.GetRegister(303) + "  (Hz)", s);
                EditorGUILayout.LabelField("铜圈/熔腔：D2(PV)=" + (link.GetRegisterSigned(2) / 10f).ToString("F1") + "°C  D4(SV)=" + (link.GetRegisterSigned(4) / 10f).ToString("F1") +
                                           "°C  D100(MV)=" + link.GetRegisterSigned(100), s);
                EditorGUILayout.LabelField("加热棒/预热：D152(PV)=" + (link.GetRegisterSigned(152) / 10f).ToString("F1") + "°C  D154(SV)=" + (link.GetRegisterSigned(154) / 10f).ToString("F1") +
                                           "°C  D250(MV)=" + link.GetRegisterSigned(250), s);
                PlcHmiBridge bridge = panel.Hmi;
                if (bridge != null)
                {
                    EditorGUILayout.LabelField("孪生：搅拌=" + B(bridge.bevelRunning) + " 送料=" + B(bridge.gearRunning) + " 纤维料盘=" + B(bridge.spoolRunning) +
                                               " 供料=" + B(bridge.feedActive) + " 热工就绪=" + B(bridge.thermalReady), s);
                    EditorGUILayout.LabelField("机械臂演示：运动=" + B(bridge.twinMotionOn) + " 演示暂停=" + B(bridge.twinPaused) + " PLC暂停(M16)=" + B(bridge.pausedByPlc), s);
                }
                PlcThermalSim th = panel.thermal != null ? panel.thermal : (bridge != null ? bridge.thermal : null);
                if (th == null) th = FindObjectOfType<PlcThermalSim>();
                if (th != null)
                {
                    EditorGUILayout.LabelField("热模拟：树脂预热=" + th.ResinTempC.ToString("F1") + "°C(" + (th.ResinMolten ? "熔融" : "未熔融") +
                                               ")  熔腔=" + th.ChamberTempC.ToString("F1") + "°C(" + (th.ChamberReady ? "就绪" : "未就绪") +
                                               ")  出料就绪=" + (th.ExtrudeReady ? "是" : "否") + "  功率来源=" + (th.PowerFromPlc ? "PLC D100/D250" : "手动/未连"), s);
                }
            }
        }

        // ---------------- ⑥ 孪生·机械臂演示 ----------------
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("⑥ 数字孪生·六轴机械臂演示（非 PLC 程序；只驱动 TrajectoryPlayer）", EditorStyles.boldLabel);
        PlcHmiBridge hb = panel.Hmi;
        if (hb == null)
        {
            EditorGUILayout.HelpBox("没有找到 PlcHmiBridge。", MessageType.Warning);
        }
        else
        {
            EditorGUILayout.LabelField("说明：PLC 程序不控制六轴机械臂轨迹；这里沿用旧「开始运动 / 停止 / 复位」作为孪生演示。M16 暂停时演示也会暂停。", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.backgroundColor = Green(hb.twinMotionOn && !hb.twinPaused);
                if (GUILayout.Button(hb.twinMotionOn ? "停止运动（演示）" : "开始运动（演示）", GUILayout.Height(34))) hb.TwinToggleMotion();
                GUI.backgroundColor = Amber(hb.twinPaused);
                if (GUILayout.Button(hb.twinPaused ? "继续（演示）" : "停止/继续（演示）", GUILayout.Height(34))) hb.TwinPauseToggle();
                GUI.backgroundColor = Color.white;
                if (GUILayout.Button("复位（清轨迹回位）", GUILayout.Height(34))) hb.TwinReset();
                GUI.backgroundColor = Color.white;
            }
        }

        // ---------------- ⑦ 其它 ----------------
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("其它", EditorStyles.boldLabel);
        panel.applyOnStart = EditorGUILayout.Toggle("首次连接时写入初始 HMI 状态/设定（外部 HMI 共存时保持 false）", panel.applyOnStart);
        panel.stopMotionOnDisable = EditorGUILayout.Toggle("失能时把运动线圈写 0（外部 HMI 共存时保持 false）", panel.stopMotionOnDisable);
        panel.showHud = EditorGUILayout.Toggle("显示 Game 视图 HUD", panel.showHud);
        panel.maxHz = EditorGUILayout.IntSlider("最大频率上限 (Hz)", panel.maxHz, 100, 3000);

        if (EditorGUI.EndChangeCheck())
        {
            EditorUtility.SetDirty(panel);
        }
        // 引用/桥可能在播放中被改；同步一下 dirty 状态（简单起见）
        if (Application.isPlaying) EditorUtility.SetDirty(panel);
        EditorUtility.SetDirty(panel);
    }

    static string B(bool v) { return v ? "ON" : "off"; }

    // ---------------- HMI 读回（只读 · 传感器温度等） ----------------
    void DrawReadback(PlcMotorPanel panel)
    {
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("⓪ HMI 读回（只读 · 来自 PLC；含传感器温度）", EditorStyles.boldLabel);
        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("未播放：HMI 读回不刷新。点 Play 后显示 PLC 的传感器温度/目标/PID输出等。", MessageType.Info);
            return;
        }
        PlcLink l = panel.link;
        if (l == null) { EditorGUILayout.HelpBox("没有引用 PlcLink。", MessageType.Error); return; }
        if (!l.connected) { EditorGUILayout.HelpBox("未连接 PLC：" + l.lastError, MessageType.Warning); return; }

        var big = new GUIStyle(EditorStyles.label) { fontSize = 14, fontStyle = FontStyle.Bold };
        bool fresh = l.IsFresh(1.0f);
        float pvRing = l.GetRegisterSigned(2) / 10f;
        float svRing = l.GetRegisterSigned(4) / 10f;
        float pvRod = l.GetRegisterSigned(152) / 10f;
        float svRod = l.GetRegisterSigned(154) / 10f;
        EditorGUILayout.LabelField("铜圈/熔腔   PV(D2)=" + pvRing.ToString("F1") + " °C     SV(D4)=" + svRing.ToString("F1") + " °C", big);
        EditorGUILayout.LabelField("加热棒/预热 PV(D152)=" + pvRod.ToString("F1") + " °C     SV(D154)=" + svRod.ToString("F1") + " °C", big);
        EditorGUILayout.LabelField("PID 输出：D100(铜圈)=" + l.GetRegisterSigned(100) + "   D250(加热棒)=" + l.GetRegisterSigned(250) +
                                   "   [数据" + (fresh ? "新鲜" : "陈旧/断线") + "]");
        EditorGUILayout.LabelField("频率：D301=" + l.GetRegister(301) + "  D302=" + l.GetRegister(302) + "  D303=" + l.GetRegister(303) + " Hz");
        EditorGUILayout.LabelField("中间位：M17(暂停中继)=" + B(l.GetCoil(17)) + "   M18(暂停门控)=" + B(l.GetCoil(18)) +
                                   "   M21(双电机缓存)=" + B(l.GetCoil(21)) + "   M16=" + B(l.GetCoil(16)) + "   M19=" + B(l.GetCoil(19)));
        EditorGUILayout.LabelField("注：D2/D152 是 PLC 的 RD3A 读数（原始 0.1 °C）。当前读回 0.0 表示 PLC 侧没给出读数（校对报告 F01/F03/F04 等），不是 panel 隐藏了它。", EditorStyles.miniLabel);
    }
}
