// PlcMotorPanelEditor.cs —— v6：Inspector 重新组织
// 顶部是「HMI 四按键模拟」：按钮文字随 PlcHmiBridge 状态变化，点击写的是触控屏同一组线圈（M600–M603），
// 由场景里的 PlcHmiBridge 执行——没有触控屏时用它模拟调试。下面保留手动通路测试（直接写 D301/D302 + M10/M12）。

using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PlcMotorPanel))]
[CanEditMultipleObjects]
public class PlcMotorPanelEditor : Editor
{
    SerializedProperty _link, _hmi;
    SerializedProperty _axis1FreqReg, _axis2FreqReg, _axis1StartCoil, _axis2StartCoil, _axis1EnableCoil, _axis2EnableCoil;
    SerializedProperty _alsoDriveEnableBits;
    SerializedProperty _axis1Freq, _axis2Freq, _maxFreq, _armed;
    SerializedProperty _host, _port, _unitId, _showHud;

    void OnEnable()
    {
        _link = serializedObject.FindProperty("link");
        _hmi = serializedObject.FindProperty("hmi");
        _axis1FreqReg = serializedObject.FindProperty("axis1FreqReg");
        _axis2FreqReg = serializedObject.FindProperty("axis2FreqReg");
        _axis1StartCoil = serializedObject.FindProperty("axis1StartCoil");
        _axis2StartCoil = serializedObject.FindProperty("axis2StartCoil");
        _axis1EnableCoil = serializedObject.FindProperty("axis1EnableCoil");
        _axis2EnableCoil = serializedObject.FindProperty("axis2EnableCoil");
        _alsoDriveEnableBits = serializedObject.FindProperty("alsoDriveEnableBits");
        _axis1Freq = serializedObject.FindProperty("axis1Freq");
        _axis2Freq = serializedObject.FindProperty("axis2Freq");
        _maxFreq = serializedObject.FindProperty("maxFreq");
        _armed = serializedObject.FindProperty("armed");
        _host = serializedObject.FindProperty("host");
        _port = serializedObject.FindProperty("port");
        _unitId = serializedObject.FindProperty("unitId");
        _showHud = serializedObject.FindProperty("showHud");
    }

    public override bool RequiresConstantRepaint()
    {
        return Application.isPlaying;
    }

    public override void OnInspectorGUI()
    {
        PlcMotorPanel panel = (PlcMotorPanel)target;
        serializedObject.Update();

        EditorGUILayout.HelpBox(
            "HMI 四按键模拟调试台：四个按钮写的是触控屏同一组线圈（M600–M603），由场景里的 PlcHmiBridge 解释（与真实触控屏同一套逻辑）。\n" +
            "按钮文字随状态变化：开始送料 ↔ 停止送料、开始运动 ↔ 停止运动、停止 ↔ 继续、复位。\n" +
            "快捷键（Game 视图）：4=送料 5=运动 6=停止/继续 7=复位；1=写频率 2=手动启动 3=手动停止。",
            MessageType.Info);

        EditorGUILayout.LabelField("引用", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_link, new GUIContent("PlcLink"));
        EditorGUILayout.PropertyField(_hmi, new GUIContent("PlcHmiBridge（HMI 四按键逻辑）"));
        serializedObject.ApplyModifiedProperties();
        serializedObject.Update();

        bool playing = Application.isPlaying;
        PlcHmiBridge hmi = panel.Hmi;
        PlcLink link = panel.link;

        // ================= ① HMI 四按键 =================
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("① HMI 四按键模拟（写 PLC 线圈 → 复用触控屏逻辑）", EditorStyles.boldLabel);

        if (!playing)
            EditorGUILayout.HelpBox("未播放：按钮不可用。点 Unity 的 Play 后，四键状态与文字会实时刷新。", MessageType.Info);
        else if (hmi == null)
            EditorGUILayout.HelpBox("场景里没有找到 PlcHmiBridge：四按键写了线圈也没人执行。请先给场景物体挂上 PlcHmiBridge 并拖好 link / player。", MessageType.Error);
        else if (link == null || !link.connected)
            EditorGUILayout.HelpBox("PlcLink 未连接：写线圈发不出去。", MessageType.Warning);

        if (playing && hmi != null)
        {
            var s = new GUIStyle(EditorStyles.label) { fontSize = 13, fontStyle = FontStyle.Bold };
            EditorGUILayout.LabelField("状态：送料 " + (hmi.feedOn ? "● 开" : "○ 关") +
                                       "    运动 " + (hmi.motionOn ? "● 开" : "○ 关") +
                                       "    暂停 " + (hmi.paused ? "● 是" : "○ 否") +
                                       "    齿轮 " + (hmi.gearsRunning ? "● 转" : "○ 停"), s);
            string coils = "HMI 线圈  M" + panel.HmiFeedCoil + "(送料) / M" + panel.HmiMotionCoil + "(运动) / M" +
                           panel.HmiStopCoil + "(停止) / M" + panel.HmiResetCoil + "(复位)";
            if (link != null)
                coils += "    读回 " + link.GetCoil(panel.HmiFeedCoil) + "/" + link.GetCoil(panel.HmiMotionCoil) + "/" +
                         link.GetCoil(panel.HmiStopCoil) + "/" + link.GetCoil(panel.HmiResetCoil);
            EditorGUILayout.LabelField(coils, EditorStyles.miniLabel);
        }

        string feedLabel = (hmi != null && hmi.feedOn) ? "停止送料" : "开始送料";
        string motionLabel = (hmi != null && hmi.motionOn) ? "停止运动" : "开始运动";
        string stopLabel = (hmi != null && hmi.paused) ? "继续" : "停止";

        bool wasEnabled = GUI.enabled;
        GUI.enabled = playing && hmi != null && link != null;
        using (new EditorGUILayout.HorizontalScope())
        {
            Color oldBg = GUI.backgroundColor;
            GUI.backgroundColor = (hmi != null && hmi.feedOn) ? new Color(0.55f, 0.85f, 0.55f) : Color.white;
            if (GUILayout.Button(feedLabel, GUILayout.Height(42))) panel.HmiPressFeed();
            GUI.backgroundColor = (hmi != null && hmi.motionOn) ? new Color(0.55f, 0.85f, 0.55f) : Color.white;
            if (GUILayout.Button(motionLabel, GUILayout.Height(42))) panel.HmiPressMotion();
            GUI.backgroundColor = (hmi != null && hmi.paused) ? new Color(1f, 0.85f, 0.45f) : Color.white;
            if (GUILayout.Button(stopLabel, GUILayout.Height(42))) panel.HmiPressStop();
            GUI.backgroundColor = Color.white;
            if (GUILayout.Button("复位", GUILayout.Height(42))) panel.HmiPressReset();
            GUI.backgroundColor = oldBg;
        }
        GUI.enabled = wasEnabled;
        EditorGUILayout.LabelField("点击 = 写对应线圈 1（PlcHmiBridge 读到后执行并清 0）——与触控屏点动同一入口。", EditorStyles.miniLabel);

        // ================= 实时状态 =================
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("实时状态", EditorStyles.boldLabel);

        if (!playing)
        {
            EditorGUILayout.HelpBox("未播放：数值不会刷新。点 Unity 的 Play 后这里会实时更新。", MessageType.Info);
        }
        else if (link == null)
        {
            EditorGUILayout.HelpBox("没有引用 PlcLink，先拖进来。", MessageType.Error);
        }
        else
        {
            var s = new GUIStyle(EditorStyles.label) { fontSize = 13 };
            EditorGUILayout.LabelField(link.connected ? "● 已连接" : ("○ 未连接：" + link.lastError), s);
            EditorGUILayout.LabelField("RTT " + link.rttMs.ToString("F1") + " ms   轮询 " + link.pollsDone + " 次   数据龄 " +
                                       link.secondsSinceData.ToString("F1") + " s", s);
            EditorGUILayout.LabelField("D301（轴1 Hz） = " + link.GetRegister(panel.axis1FreqReg) +
                                       "    D302（轴2 Hz） = " + link.GetRegister(panel.axis2FreqReg), s);
            EditorGUILayout.LabelField("D2（温度1） = " + link.GetRegister(2) + "    D152（温度2） = " + link.GetRegister(152), s);
            EditorGUILayout.LabelField("D100（PID1） = " + link.GetRegister(100) + "    D250（PID2） = " + link.GetRegister(250), s);
            EditorGUILayout.LabelField("M10（轴1启动） = " + link.GetCoil(panel.axis1StartCoil) +
                                       "    M12（轴2启动） = " + link.GetCoil(panel.axis2StartCoil), s);
        }

        // ================= ② 手动通路测试 =================
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("② 手动通路测试（绕过 HMI：直接写 D301/D302 + M10/M12）", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "⚠ 与 HMI 四按键不要同时使用（会抢 D301/D302/M10/M12）；第一次务必确认驱动器断开/电机空载！",
            MessageType.Warning);

        EditorGUILayout.LabelField("手动测试地址", EditorStyles.miniBoldLabel);
        EditorGUILayout.PropertyField(_axis1FreqReg, new GUIContent("轴1 频率寄存器（D301）"));
        EditorGUILayout.PropertyField(_axis2FreqReg, new GUIContent("轴2 频率寄存器（D302）"));
        EditorGUILayout.PropertyField(_axis1StartCoil, new GUIContent("轴1 启动线圈（M10）"));
        EditorGUILayout.PropertyField(_axis2StartCoil, new GUIContent("轴2 启动线圈（M12）"));
        EditorGUILayout.PropertyField(_axis1EnableCoil, new GUIContent("轴1 使能线圈（M11）"));
        EditorGUILayout.PropertyField(_axis2EnableCoil, new GUIContent("轴2 使能线圈（M13）"));
        EditorGUILayout.PropertyField(_alsoDriveEnableBits, new GUIContent("同时写使能位（M11/M13）"));

        EditorGUILayout.Space(4);
        EditorGUILayout.PropertyField(_armed, new GUIContent("Armed（勾上才允许手动启动）"));
        _axis1Freq.intValue = EditorGUILayout.IntSlider("轴1 频率 Hz（写 D301）", _axis1Freq.intValue, 0, _maxFreq.intValue);
        _axis2Freq.intValue = EditorGUILayout.IntSlider("轴2 频率 Hz（写 D302）", _axis2Freq.intValue, 0, _maxFreq.intValue);

        serializedObject.ApplyModifiedProperties();
        serializedObject.Update();

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("写频率", GUILayout.Height(34))) panel.WriteFrequencies();
            if (GUILayout.Button("启动", GUILayout.Height(34))) panel.StartBoth();
            if (GUILayout.Button("停止", GUILayout.Height(34))) panel.StopBoth();
        }

        GUI.backgroundColor = new Color(1f, 0.6f, 0.6f);
        if (GUILayout.Button("全部停止（频率 0 + 关启动位 + 关使能）", GUILayout.Height(38)))
        {
            panel.StopBoth();
            if (panel.link != null && panel.alsoDriveEnableBits)
            {
                panel.link.RequestWriteCoil(panel.axis1EnableCoil, false);
                panel.link.RequestWriteCoil(panel.axis2EnableCoil, false);
            }
        }
        GUI.backgroundColor = Color.white;

        // ================= 其它 =================
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("其它", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_host, new GUIContent("HardStop 用 Host"));
        EditorGUILayout.PropertyField(_port, new GUIContent("HardStop 用 Port"));
        EditorGUILayout.PropertyField(_unitId, new GUIContent("HardStop 用 UnitId"));
        EditorGUILayout.PropertyField(_showHud, new GUIContent("显示 Game 视图 HUD（4K 下看不清可关）"));

        serializedObject.ApplyModifiedProperties();
    }
}
