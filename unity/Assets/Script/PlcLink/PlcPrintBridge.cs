// PlcPrintBridge.cs —— "打印命令执行器"：监听 PLC 的 D7100 区寄存器，把面板/触摸屏写进来的命令
// 翻译成 TrajectoryPlayer 的动作（启动 / 暂停 / 复位清轨迹），并把打印状态、进度写回 PLC。
//
// 协议（Modbus 地址 = D 号，0 基）：
//   D7100 命令字     : 0=无 / 1=启动(或继续) / 2=暂停 / 3=复位(清空轨迹)
//   D7101 命令序号   : 每点一次按钮 +1（0..32767 循环）；执行方以此判断"来了一条新命令"
//   D7102 已执行序号 : 执行后把 D7101 的值回显到这里，供面板/触摸屏确认
//   D7103 打印状态   : 0=待机 / 1=运行中 / 2=已暂停 / 3=已完成
//   D7104 进度千分比 : 0..1000（每 progressWriteInterval 秒最多写一次）
//   D7105 心跳       : 每 200 ms +1（给 PLC 程序做看门狗预留；当前 PLC 程序没读它也不影响）
//
// 为什么是"同一个 Unity 进程里的一个组件"而不是另起一个进程：
//   PLC 的 Modbus TCP 只有 2 路连接，PlcLink 已经占 1 路长连接；再开一个进程就要再占 1 路，
//   会把 GX Works2/触摸屏等客户端挤掉。PlcPrintBridge 直接读 PlcLink 的快照，零新增连接。
//
// 安装：把本文件放 Assets/Script/PlcLink/；场景里新建空物体（或复用 PlcLink 物体）挂上；
//       link → PlcLink，player → 场景里的 TrajectoryPlayer；其余地址默认即可。

using UnityEngine;

[DefaultExecutionOrder(20)]   // 在 PlcLink.Update（默认 0）之后跑，拿到的是一帧新快照
[DisallowMultipleComponent]
public class PlcPrintBridge : MonoBehaviour
{
    [Header("引用")]
    public PlcLink link;
    public TrajectoryPlayer player;

    [Header("寄存器（0 基，= D 号）")]
    public ushort cmdReg = 7100;
    public ushort seqReg = 7101;
    public ushort ackReg = 7102;
    public ushort stateReg = 7103;
    public ushort progressReg = 7104;
    public ushort heartbeatReg = 7105;

    [Header("选项")]
    [Tooltip("Play 后先强制待机（不自动开始打印，等面板/寄存器命令）")]
    public bool forceIdleOnStart = true;
    [Tooltip("每 200 ms 递增 D7105（给 PLC 程序做看门狗预留）")]
    public bool writeHeartbeat = true;
    [Tooltip("暂停时把 M16 置 1（程序已有『打印中暂停电机』：M16→M17→2 秒后 M18 停脉冲）；继续/复位时清 0")]
    public bool mirrorPauseToPlc = false;
    public ushort plcPauseCoil = 16;
    public float progressWriteInterval = 0.5f;

    [Header("运行状态（只读）")]
    public int lastCommand;
    public int lastSeq = -1;
    public bool initialized;
    public int stateWord;
    public int progressPermille;

    float _progressTimer;
    float _hbTimer;
    ushort _hb;
    int _lastStateWritten = -1;

    void Start()
    {
        if (player == null) player = FindObjectOfType<TrajectoryPlayer>();
        if (link == null) link = FindObjectOfType<PlcLink>();
        if (forceIdleOnStart && player != null) player.ForceIdle();   // 不清轨迹，只停在待机
    }

    void Update()
    {
        if (link == null || player == null) return;
        if (!link.connected) return;

        // ---- 1) 首次拿到有效数据：当前序号作为基线，不执行历史命令
        if (!initialized)
        {
            if (link.pollsDone <= 0) return;
            lastSeq = link.GetRegister(seqReg);
            initialized = true;
            Debug.Log("[PlcPrintBridge] 初始化：基线序号 D" + seqReg + "=" + lastSeq);
        }

        // ---- 2) 序号变化 = 新命令
        int seq = link.GetRegister(seqReg);
        if (seq != lastSeq)
        {
            lastSeq = seq;
            int cmd = link.GetRegister(cmdReg);
            lastCommand = cmd;
            Execute(cmd);
            link.RequestWrite(ackReg, (ushort)(seq & 0x7FFF));
            Debug.Log("[PlcPrintBridge] 执行命令 cmd=" + cmd + "  序号=" + seq);
        }

        // ---- 3) 状态回写（变化才写）
        int st = ComputeState();
        if (st != _lastStateWritten)
        {
            stateWord = st;
            _lastStateWritten = st;
            link.RequestWrite(stateReg, (ushort)st);
        }

        // ---- 4) 进度回写（节流）
        _progressTimer += Time.unscaledDeltaTime;
        if (_progressTimer >= Mathf.Max(0.1f, progressWriteInterval))
        {
            _progressTimer = 0f;
            float p = player.DurationS > 0.001f ? player.CurrentTimeS / player.DurationS : 0f;
            int pm = Mathf.Clamp(Mathf.RoundToInt(p * 1000f), 0, 1000);
            if (pm != progressPermille)
            {
                progressPermille = pm;
                link.RequestWrite(progressReg, (ushort)pm);
            }
        }

        // ---- 5) 心跳（预留）
        if (writeHeartbeat)
        {
            _hbTimer += Time.unscaledDeltaTime;
            if (_hbTimer >= 0.2f)
            {
                _hbTimer = 0f;
                _hb = (ushort)((_hb + 1) & 0x7FFF);
                link.RequestWrite(heartbeatReg, _hb);
            }
        }
    }

    int ComputeState()
    {
        if (player.AtIdle) return 0;
        if (player.IsPlaying) return 1;
        if (player.CurrentPhase == TrajectoryPlayer.Phase.Done) return 3;
        return 2;   // 不播放、不在待机、不在完成 → 已暂停
    }

    void Execute(int cmd)
    {
        switch (cmd)
        {
            case 1:
                player.PrintStart();
                if (mirrorPauseToPlc) link.RequestWriteCoil(plcPauseCoil, false);
                break;
            case 2:
                player.PrintPause();
                if (mirrorPauseToPlc) link.RequestWriteCoil(plcPauseCoil, true);
                break;
            case 3:
                player.PrintReset();
                if (mirrorPauseToPlc) link.RequestWriteCoil(plcPauseCoil, false);
                break;
            default:
                Debug.LogWarning("[PlcPrintBridge] 未知命令 " + cmd + "（忽略）");
                break;
        }
    }
}
