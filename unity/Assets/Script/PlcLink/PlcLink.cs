using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using PlcComms;

/// <summary>
/// 后台线程轮询 PLC（Modbus TCP 主站），主线程从快照读取。
/// 地址规则：保持寄存器 N ↔ D N；线圈 N ↔ M N（均 0 基）。
/// 写操作入队，由后台线程在轮询间隙执行。
/// </summary>
public class PlcLink : MonoBehaviour
{
    [Serializable]
    public class Block
    {
        public ushort start = 0;
        [Tooltip("一次读取的寄存器个数（≤125）")]
        public ushort count = 8;
    }

    [Header("连接")]
    public string host = "192.168.1.18";
    public int port = 502;
    [Range(0, 255)] public byte unitId = 1;
    public int timeoutMs = 1000;
    public int pollIntervalMs = 200;

    [Header("轮询块")]
    public Block[] blocks = new Block[]
    {
        new Block { start = 0,   count = 8  },   // D0..D7   温度设定/测量
        new Block { start = 96,  count = 8  },   // D96..D103 PID 输出（含 D100）
        new Block { start = 296, count = 12 },   // D296..D307 三轴频率（D301..D303）
    };

    [Header("线圈块（M0..M31）")]
    public bool pollCoils = true;
    public ushort coilStart = 0;
    public ushort coilCount = 32;

    [Header("热工区（D148..D155；D152 加热棒测量、D154 加热棒目标）")]
    public bool pollThermalBlock = true;
    public ushort thermalBlockStart = 148;
    public ushort thermalBlockCount = 8;

    [Header("加热棒 PID 输出区（D248..D255；D250 加热棒输出）")]
    public bool pollRodBlock = true;
    public ushort rodBlockStart = 248;
    public ushort rodBlockCount = 8;

    [Header("运行状态（只读）")]
    public bool connected;
    public string lastError = "";
    public float rttMs;
    public long pollsDone;
    public float secondsSinceData;

    readonly ConcurrentQueue<Action<PlcModbusClient>> _writes = new ConcurrentQueue<Action<PlcModbusClient>>();
    readonly object _gate = new object();

    Dictionary<ushort, ushort> _data = new Dictionary<ushort, ushort>();
    Dictionary<ushort, ushort> _prev = new Dictionary<ushort, ushort>();
    Dictionary<ushort, bool> _coils = new Dictionary<ushort, bool>();
    Dictionary<ushort, bool> _prevCoils = new Dictionary<ushort, bool>();
    volatile bool _hasNew;
    bool _running;
    Thread _thread;
    PlcModbusClient _client;

    // ---------------- 生命周期 ----------------

    void OnEnable()
    {
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "PlcLink" };
        _thread.Start();
    }

    void OnDisable()
    {
        _running = false;
        try { if (_client != null) _client.Close(); } catch { /* ignore */ }
        _thread = null;
    }

    void Update()
    {
        secondsSinceData += Time.unscaledDeltaTime;
        if (!_hasNew) return;

        lock (_gate)
        {
            _prev = _data;
            _prevCoils = _coils;
            _hasNew = false;
        }
        secondsSinceData = 0f;
    }

    // ---------------- 对外接口（主线程读快照） ----------------

    public ushort GetRegister(ushort address)
    {
        ushort v;
        return _prev.TryGetValue(address, out v) ? v : (ushort)0;
    }

    /// <summary>按 16 位有符号数解释寄存器（温度/PID 输出可能为负）。</summary>
    public short GetRegisterSigned(ushort address)
    {
        return unchecked((short)GetRegister(address));
    }

    public bool GetCoil(ushort address)
    {
        bool v;
        return _prevCoils.TryGetValue(address, out v) && v;
    }

    public bool IsFresh(float staleSeconds)
    {
        return connected && secondsSinceData < staleSeconds;
    }

    public void RequestWrite(ushort address, ushort value)
    {
        _writes.Enqueue(c => c.WriteSingleRegister(address, value));
    }

    public void RequestWriteCoil(ushort address, bool on)
    {
        _writes.Enqueue(c => c.WriteSingleCoil(address, on));
    }

    // ---------------- 后台线程 ----------------

    void Loop()
    {
        while (_running)
        {
            try
            {
                if (_client == null) _client = new PlcModbusClient(host, port, unitId, timeoutMs);
                if (!_client.IsConnected)
                {
                    _client.Connect();
                    connected = true;
                    lastError = "";
                }

                Action<PlcModbusClient> w;
                while (_writes.TryDequeue(out w)) w(_client);

                long t0 = DateTime.Now.Ticks;
                Dictionary<ushort, ushort> fresh = new Dictionary<ushort, ushort>();
                for (int b = 0; b < blocks.Length; b++)
                {
                    Block blk = blocks[b];
                    if (blk == null || blk.count == 0) continue;
                    ReadBlock(fresh, blk.start, blk.count);
                }
                if (pollThermalBlock && thermalBlockCount > 0) ReadBlock(fresh, thermalBlockStart, thermalBlockCount);
                if (pollRodBlock && rodBlockCount > 0) ReadBlock(fresh, rodBlockStart, rodBlockCount);

                Dictionary<ushort, bool> freshCoils = new Dictionary<ushort, bool>();
                if (pollCoils && coilCount > 0)
                {
                    bool[] bits = _client.ReadCoils(coilStart, coilCount);
                    for (int i = 0; i < bits.Length; i++)
                        freshCoils[(ushort)(coilStart + i)] = bits[i];
                }

                rttMs = (float)((DateTime.Now.Ticks - t0) / 10000.0);
                pollsDone++;
                lock (_gate)
                {
                    _data = fresh;
                    _coils = freshCoils;
                    _hasNew = true;
                }
                connected = true;
            }
            catch (Exception e)
            {
                connected = false;
                lastError = e.GetType().Name + "：" + e.Message;
                try { if (_client != null) _client.Close(); } catch { /* ignore */ }
                Thread.Sleep(1000);
            }

            int sleep = Math.Max(20, pollIntervalMs);
            int waited = 0;
            while (_running && waited < sleep)
            {
                Thread.Sleep(10);
                waited += 10;
            }
        }
        try { if (_client != null) _client.Close(); } catch { /* ignore */ }
    }

    void ReadBlock(Dictionary<ushort, ushort> target, ushort start, ushort count)
    {
        ushort[] vals = _client.ReadHoldingRegisters(start, count);
        for (int i = 0; i < vals.Length; i++)
            target[(ushort)(start + i)] = vals[i];
    }

    // ---------------- 调试 HUD ----------------

    [Header("调试 HUD")]
    public bool showHud = false;

    void OnGUI()
    {
        if (!showHud) return;
        GUILayout.BeginArea(new Rect(10, 10, 320, 190), GUI.skin.box);
        GUILayout.Label("PLC 轮询  " + host + ":" + port + "  unit=" + unitId);
        GUILayout.Label(connected ? ("● 已连接  RTT " + rttMs.ToString("F1") + " ms")
                                  : ("○ 未连接  " + lastError));
        GUILayout.Label("轮询 " + pollsDone + " 次，最近数据 " + secondsSinceData.ToString("F1") + " s 前");
        GUILayout.Label("D301=" + GetRegister(301) + "  D302=" + GetRegister(302) + "  D303=" + GetRegister(303) + " Hz");
        GUILayout.Label("D2=" + GetRegister(2) + "  D152=" + GetRegister(152) + "  D4=" + GetRegister(4) + "  D154=" + GetRegister(154));
        GUILayout.Label("D100=" + GetRegisterSigned(100) + "  D250=" + GetRegisterSigned(250));
        GUILayout.Label("M10=" + GetCoil(10) + " M12=" + GetCoil(12) + " M14=" + GetCoil(14) + " M16=" + GetCoil(16) +
                        " M18=" + GetCoil(18) + " M19=" + GetCoil(19) + " M22=" + GetCoil(22));
        GUILayout.EndArea();
    }
}
