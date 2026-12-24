using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using PlcComms;   // PlcModbusClient 所在的命名空间

public class PlcLink : MonoBehaviour
{
    public const string PlcLinkVersion = "4.0";

    [Serializable]
    public class Block
    {
        [Tooltip("起始地址（0 基）")]
        public ushort start = 0;
        [Tooltip("读数（≤125）")]
        public ushort count = 8;
    }

    [Header("连接")]
    public string host = "192.168.1.18";
    public int port = 502;
    [Range(0, 255)] public byte unitId = 1;
    public int timeoutMs = 1000;

    [Header("轮询块")]
    public Block[] blocks = new Block[]
    {
        new Block { start = 0,   count = 8  },   // D0..D7   ：设定/测量温度
        new Block { start = 96,  count = 8  },   // D96..D103：PID 输出
        new Block { start = 296, count = 12 },   // D296..D307：三轴频率 D301/D302/D303
    };
    public int pollIntervalMs = 200;

    [Header("线圈块")]
    public bool pollCoils = true;
    public ushort coilStart = 0;
    public ushort coilCount = 32;

    [Header("打印命令区（v3，可选；每次一次 FC03；地址 = D 号）")]
    public bool pollPrintBlock = true;
    public ushort printBlockStart = 7100;
    public ushort printBlockCount = 16;

    [Header("HMI 按钮区（v4：线圈；地址 = M 号；每次一次 FC01）")]
    public bool pollHmiCoils = true;
    public ushort hmiCoilStart = 600;
    public ushort hmiCoilCount = 16;

    [Header("运行状态（只读）")]
    public bool connected;
    public string lastError = "";
    public float rttMs;
    public long pollsDone;
    public float secondsSinceData;

    /// <summary>每次拿到新数据回调（主线程）。</summary>
    public event Action<Dictionary<ushort, ushort>> OnData;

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

    // ---------------- 主线程 ----------------

    void Update()
    {
        secondsSinceData += Time.unscaledDeltaTime;

        Dictionary<ushort, ushort> data = null;
        if (_hasNew)
        {
            lock (_gate)
            {
                data = _data;
                Dictionary<ushort, bool> coilSnap = _coils;
                _hasNew = false;
                _prevCoils = coilSnap;
            }
        }
        if (data != null)
        {
            _prev = data;
            secondsSinceData = 0f;
            Action<Dictionary<ushort, ushort>> cb = OnData;
            if (cb != null) cb(data);
        }
    }

    // ---------------- 对外接口 ----------------

    public ushort GetRegister(ushort address)
    {
        ushort v;
        return _prev.TryGetValue(address, out v) ? v : (ushort)0;
    }

    public bool GetCoil(ushort address)
    {
        bool v;
        return _prevCoils.TryGetValue(address, out v) && v;
    }

    public short GetRegisterSigned(ushort address)
    {
        return unchecked((short)GetRegister(address));
    }

    public bool IsFresh(float staleSeconds)
    {
        return connected && secondsSinceData < staleSeconds;
    }

    public void RequestWrite(ushort address, ushort value)
    {
        _writes.Enqueue(c => c.WriteSingleRegister(address, value));
    }

    public void RequestWriteMultiple(ushort start, ushort[] values)
    {
        ushort[] copy = (ushort[])values.Clone();
        _writes.Enqueue(c => c.WriteMultipleRegisters(start, copy));
    }

    /// <summary>请求写单个线圈（M 区，地址 = M 号）。</summary>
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
                    ushort[] vals = _client.ReadHoldingRegisters(blk.start, blk.count);
                    for (int i = 0; i < vals.Length; i++)
                        fresh[(ushort)(blk.start + i)] = vals[i];
                }
                if (pollPrintBlock && printBlockCount > 0)
                {
                    // 独立于 blocks 数组：这样老场景里已经序列化的 blocks（3 个）不用手动改也能读到打印命令区
                    ushort[] pv = _client.ReadHoldingRegisters(printBlockStart, printBlockCount);
                    for (int i = 0; i < pv.Length; i++)
                        fresh[(ushort)(printBlockStart + i)] = pv[i];
                }
                Dictionary<ushort, bool> freshCoils = new Dictionary<ushort, bool>();
                if (pollCoils && coilCount > 0)
                {
                    bool[] bits = _client.ReadCoils(coilStart, coilCount);
                    for (int i = 0; i < bits.Length; i++)
                        freshCoils[(ushort)(coilStart + i)] = bits[i];
                }
                if (pollHmiCoils && hmiCoilCount > 0)
                {
                    // v4：HMI 的四个按钮（M600~M603）在远端线圈区，单独读一小段
                    bool[] hb = _client.ReadCoils(hmiCoilStart, hmiCoilCount);
                    for (int i = 0; i < hb.Length; i++)
                        freshCoils[(ushort)(hmiCoilStart + i)] = hb[i];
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

    // ---------------- 调试面板 ----------------

    [Header("调试面板")]
    public bool showHud = true;

    void OnGUI()
    {
        if (!showHud) return;
        GUILayout.BeginArea(new Rect(10, 10, 340, 300), GUI.skin.box);
        GUILayout.Label("PlcLink v" + PlcLinkVersion + "   " + host + ":" + port + "  unit=" + unitId);
        GUILayout.Label(connected ? ("● 已连接  RTT " + rttMs.ToString("F1") + " ms")
                                  : ("○ 未连接  " + lastError));
        GUILayout.Label("轮询 " + pollsDone + " 次，最近数据 " + secondsSinceData.ToString("F1") + " s 前");

        GUILayout.Label("D301(轴1 Hz) = " + GetRegister(301) + "    D302(轴2 Hz) = " + GetRegister(302));
        GUILayout.Label("D2(温度1) = " + GetRegister(2) + "    D152(温度2) = " + GetRegister(152));
        GUILayout.Label("D100(PID1) = " + GetRegister(100) + "    D250(PID2) = " + GetRegister(250));
        GUILayout.Label("M10(轴1启动) = " + GetCoil(10) + "    M12(轴2启动) = " + GetCoil(12));
        GUILayout.Label("D7100 命令=" + GetRegister(7100) + "  序号=" + GetRegister(7101) +
                        "  状态=" + GetRegister(7103) + "  进度‰=" + GetRegister(7104));
        GUILayout.Label("HMI: M600送料=" + GetCoil(600) + " M601运动=" + GetCoil(601) +
                        " M602停止=" + GetCoil(602) + " M603复位=" + GetCoil(603));
        GUILayout.EndArea();
    }
}
