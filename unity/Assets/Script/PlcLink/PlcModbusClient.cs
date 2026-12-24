using System;
using System.Net.Sockets;

namespace PlcComms
{
    /// <summary>Modbus 异常应答（功能码 | 0x80）。</summary>
    public class ModbusException : Exception
    {
        public readonly byte Code;
        public ModbusException(byte code) : base("Modbus 异常应答，异常码 " + code + "（" + Describe(code) + "）")
        {
            Code = code;
        }

        static string Describe(byte code)
        {
            switch (code)
            {
                case 1: return "非法功能码";
                case 2: return "非法数据地址";
                case 3: return "非法数据值";
                case 4: return "从站设备故障";
                case 5: return "确认，处理中";
                case 6: return "从站忙";
                case 11: return "网关目标设备无响应";
                default: return "未知";
            }
        }
    }

    public class PlcModbusClient : IDisposable
    {
        public const string Version = "2.3";

        readonly string _host;
        readonly int _port;
        readonly byte _unitId;
        readonly int _timeoutMs;
        readonly object _gate = new object();

        TcpClient _client;
        NetworkStream _stream;
        ushort _tid;

        public PlcModbusClient(string host, int port = 502, byte unitId = 1, int timeoutMs = 1000)
        {
            _host = host;
            _port = port;
            _unitId = unitId;
            _timeoutMs = timeoutMs;
        }

        public string Host { get { return _host; } }
        public int Port { get { return _port; } }

        public bool IsConnected
        {
            get { lock (_gate) { return _client != null && _client.Connected && _stream != null; } }
        }

        // ---------------- 连接 ----------------

        public void Connect()
        {
            lock (_gate)
            {
                CloseNoLock();
                TcpClient c = new TcpClient();
                c.NoDelay = true;
                try
                {
                    IAsyncResult ar = c.BeginConnect(_host, _port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(_timeoutMs))
                        throw new TimeoutException("连接 " + _host + ":" + _port + " 超时（" + _timeoutMs + " ms）");
                    c.EndConnect(ar);
                    c.ReceiveTimeout = _timeoutMs;
                    c.SendTimeout = _timeoutMs;
                    _client = c;
                    _stream = c.GetStream();
                }
                catch
                {
                    try { c.Close(); } catch { /* ignore */ }
                    throw;
                }
            }
        }

        public void Close()
        {
            lock (_gate) { CloseNoLock(); }
        }

        void CloseNoLock()
        {
            try { if (_stream != null) _stream.Close(); } catch { /* ignore */ }
            try { if (_client != null) _client.Close(); } catch { /* ignore */ }
            _stream = null;
            _client = null;
        }

        public void Dispose() { Close(); }

        // ---------------- 读 ----------------

        /// <summary>FC03 读保持寄存器。返回 count 个 16 位值。</summary>
        public ushort[] ReadHoldingRegisters(ushort start, ushort count)
        {
            if (count == 0 || count > 125) throw new ArgumentOutOfRangeException("count", "一次最多读 125 个寄存器");

            byte[] pdu = new byte[5];
            pdu[0] = 0x03;
            pdu[1] = (byte)(start >> 8); pdu[2] = (byte)(start & 0xFF);
            pdu[3] = (byte)(count >> 8); pdu[4] = (byte)(count & 0xFF);

            byte[] resp = Transact(pdu, 2 + count * 2);
            int byteCount = resp[1];
            int n = byteCount / 2;
            ushort[] values = new ushort[n];
            for (int i = 0; i < n; i++)
                values[i] = (ushort)((resp[2 + i * 2] << 8) | resp[3 + i * 2]);
            return values;
        }

        // ---------------- 写 ----------------

        /// <summary>FC01 读线圈（M 区，地址 = M 号）。返回 count 个位。</summary>
        public bool[] ReadCoils(ushort start, ushort count)
        {
            if (count == 0 || count > 2000) throw new ArgumentOutOfRangeException("count", "一次最多读 2000 个线圈");
            byte[] pdu = new byte[5];
            pdu[0] = 0x01;
            pdu[1] = (byte)(start >> 8); pdu[2] = (byte)(start & 0xFF);
            pdu[3] = (byte)(count >> 8); pdu[4] = (byte)(count & 0xFF);
            int byteCount = (count + 7) / 8;
            byte[] resp = Transact(pdu, 2 + byteCount);
            bool[] bits = new bool[count];
            for (int i = 0; i < count; i++)
                bits[i] = (resp[2 + i / 8] & (1 << (i % 8))) != 0;
            return bits;
        }

        // ---------------- 写 ----------------

        /// <summary>FC06 写单个保持寄存器。</summary>
        public void WriteSingleRegister(ushort address, ushort value)
        {
            byte[] pdu = new byte[5];
            pdu[0] = 0x06;
            pdu[1] = (byte)(address >> 8); pdu[2] = (byte)(address & 0xFF);
            pdu[3] = (byte)(value >> 8); pdu[4] = (byte)(value & 0xFF);
            Transact(pdu, 5);   // 正常应答为 5 字节回显
        }

        /// <summary>FC16 写多个保持寄存器。</summary>
        public void WriteMultipleRegisters(ushort start, ushort[] values)
        {
            if (values == null || values.Length == 0 || values.Length > 123)
                throw new ArgumentOutOfRangeException("values", "一次最多写 123 个寄存器");

            int n = values.Length;
            byte[] pdu = new byte[6 + n * 2];
            pdu[0] = 0x10;
            pdu[1] = (byte)(start >> 8); pdu[2] = (byte)(start & 0xFF);
            pdu[3] = (byte)(n >> 8); pdu[4] = (byte)(n & 0xFF);
            pdu[5] = (byte)(n * 2);
            for (int i = 0; i < n; i++)
            {
                pdu[6 + i * 2] = (byte)(values[i] >> 8);
                pdu[7 + i * 2] = (byte)(values[i] & 0xFF);
            }
            Transact(pdu, 5);   // 正常应答为 5 字节：功能码 + 起始地址 + 数量
        }

        /// <summary>FC05 写单个线圈（M 区；手册映射 M0~M1535 → 地址 0~1535）。</summary>
        public void WriteSingleCoil(ushort address, bool on)
        {
            byte[] pdu = new byte[5];
            pdu[0] = 0x05;
            pdu[1] = (byte)(address >> 8); pdu[2] = (byte)(address & 0xFF);
            pdu[3] = on ? (byte)0xFF : (byte)0x00;
            pdu[4] = 0x00;
            Transact(pdu, 5);
        }

        // ---------------- 事务 ----------------

        /// <summary>发一帧、收一帧；返回 PDU（不含 MBAP）。</summary>
        byte[] Transact(byte[] pdu, int expectPduLen)
        {
            lock (_gate)
            {
                if (_stream == null) throw new InvalidOperationException("未连接（先调用 Connect）");

                _tid++;
                byte[] frame = new byte[7 + pdu.Length];
                frame[0] = (byte)(_tid >> 8); frame[1] = (byte)(_tid & 0xFF);
                frame[2] = 0x00; frame[3] = 0x00;                       // 协议号
                frame[4] = (byte)((pdu.Length + 1) >> 8);               // 长度 = 单元号 + PDU
                frame[5] = (byte)((pdu.Length + 1) & 0xFF);
                frame[6] = _unitId;
                Array.Copy(pdu, 0, frame, 7, pdu.Length);

                try
                {
                    _stream.Write(frame, 0, frame.Length);
                    _stream.Flush();

                    byte[] header = ReadExact(7);
                    int length = (header[4] << 8) | header[5];
                    if (length < 2 || length > 260)
                        throw new InvalidOperationException("MBAP 长度字段异常：" + length);

                    byte[] body = ReadExact(length - 1);                 // 不含单元号
                    // header[6] 是单元号，body 是 PDU
                    if (body.Length == 0) throw new InvalidOperationException("空 PDU");

                    if ((body[0] & 0x80) != 0)
                        throw new ModbusException(body.Length > 1 ? body[1] : (byte)0);

                    if (body[0] != pdu[0])
                        throw new InvalidOperationException("功能码不匹配：期望 " + pdu[0] + "，收到 " + body[0]);

                    if (body.Length < expectPduLen)
                        throw new InvalidOperationException("应答 PDU 太短：" + body.Length + " < " + expectPduLen);

                    return body;
                }
                catch (Exception)
                {
                    CloseNoLock();   // 任何异常都视为链路已坏，交给上层重连
                    throw;
                }
            }
        }

        byte[] ReadExact(int n)
        {
            byte[] buf = new byte[n];
            int got = 0;
            while (got < n)
            {
                int r = _stream.Read(buf, got, n - got);
                if (r <= 0) throw new System.IO.IOException("对端关闭了连接");
                got += r;
            }
            return buf;
        }
    }
}
