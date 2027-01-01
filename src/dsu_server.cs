// Built-in Cemuhook DSU (DualShock UDP) v1001 Motion Server on 127.0.0.1:26760
// Streams live 6-axis Gyro (deg/s) + Accelerometer (g) + sticks/buttons/trackpads
// for up to 4 connected Steam Controllers / Steam Decks (plug-and-play with Dolphin,
// Cemu, Ryujinx, Yuzu, RPCS3, OpenTrack, etc.).
//
// Zero per-packet allocation when no DSU client is subscribed.
// Compiles cleanly under .NET Framework 4.0 csc.exe /warn:4 (strict C# 5.0).

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SCXInputBridge
{
    internal sealed class CemuhookDsuServer : IDisposable
    {
        public const int DefaultPort = 26760;
        private const ushort ProtocolVersion = 1001;
        private const uint ServerId = 0x53435831u; // "SCX1"
        private const uint MsgVersion = 0x100000u;
        private const uint MsgListPorts = 0x100001u;
        private const uint MsgPadData = 0x100002u;
        private const int SubscriberTtlMs = 5000;

        private static readonly uint[] Crc32Table = BuildCrc32Table();

        private sealed class Subscriber
        {
            public IPEndPoint EndPoint;
            public byte Flags;      // bit0=slot match, bit1=mac match
            public byte Slot;
            public readonly byte[] Mac = new byte[6];
            public long ExpiresMs;
        }

        private readonly int _port;
        private readonly object _lock = new object();
        private readonly Dictionary<string, Subscriber> _subs = new Dictionary<string, Subscriber>(StringComparer.Ordinal);
        private readonly uint[] _slotCounters = new uint[4];
        private readonly byte[] _pkt100 = new byte[100];
        private readonly object _sendLock = new object();

        private Func<ControllerSessionSnapshot[]> _snapshotProvider;
        private UdpClient _udp;
        private Thread _thread;
        private volatile bool _running;
        private volatile bool _hasSubscribers;
        private bool _disposed;

        public bool IsListening { get { return _running && _udp != null; } }
        public int Port { get { return _port; } }

        public CemuhookDsuServer() : this(DefaultPort) { }

        public CemuhookDsuServer(int port)
        {
            _port = port;
        }

        private static uint[] BuildCrc32Table()
        {
            uint[] table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int j = 0; j < 8; j++)
                {
                    c = ((c & 1u) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                }
                table[i] = c;
            }
            return table;
        }

        private static uint ComputeCrc32(byte[] buf, int offset, int len)
        {
            uint crc = 0xFFFFFFFFu;
            int end = offset + len;
            for (int i = offset; i < end; i++)
            {
                crc = Crc32Table[(crc ^ buf[i]) & 0xFF] ^ (crc >> 8);
            }
            return crc ^ 0xFFFFFFFFu;
        }

        private static void WriteU16(byte[] buf, int off, ushort v)
        {
            buf[off] = (byte)(v & 0xFF);
            buf[off + 1] = (byte)((v >> 8) & 0xFF);
        }

        private static void WriteU32(byte[] buf, int off, uint v)
        {
            buf[off] = (byte)(v & 0xFF);
            buf[off + 1] = (byte)((v >> 8) & 0xFF);
            buf[off + 2] = (byte)((v >> 16) & 0xFF);
            buf[off + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static void WriteU64(byte[] buf, int off, ulong v)
        {
            for (int i = 0; i < 8; i++)
                buf[off + i] = (byte)((v >> (i * 8)) & 0xFFUL);
        }

        private static void WriteFloat(byte[] buf, int off, float v)
        {
            byte[] b = BitConverter.GetBytes(v);
            buf[off] = b[0];
            buf[off + 1] = b[1];
            buf[off + 2] = b[2];
            buf[off + 3] = b[3];
        }

        private static void WriteHeader(byte[] buf, ushort payloadLen)
        {
            buf[0] = (byte)'D';
            buf[1] = (byte)'S';
            buf[2] = (byte)'U';
            buf[3] = (byte)'S';
            WriteU16(buf, 4, ProtocolVersion);
            WriteU16(buf, 6, payloadLen);
            WriteU32(buf, 8, 0u); // CRC placeholder
            WriteU32(buf, 12, ServerId);
        }

        private static void FinalizeCrc(byte[] buf, int len)
        {
            WriteU32(buf, 8, 0u);
            uint crc = ComputeCrc32(buf, 0, len);
            WriteU32(buf, 8, crc);
        }

        private static void FillMacFromDeviceId(string deviceId, byte[] mac6, int off)
        {
            uint h = Protocol.Fnv1a32(Encoding.UTF8.GetBytes(deviceId ?? "scx"));
            mac6[off + 0] = 0x02; // locally administered unicast
            mac6[off + 1] = 0x53; // 'S'
            mac6[off + 2] = 0x43; // 'C'
            mac6[off + 3] = (byte)((h >> 16) & 0xFF);
            mac6[off + 4] = (byte)((h >> 8) & 0xFF);
            mac6[off + 5] = (byte)(h & 0xFF);
        }

        private static byte MapConnType(DeviceTransport t)
        {
            return (t == DeviceTransport.HidWired || t == DeviceTransport.HidDirectDeck) ? (byte)1 : (byte)2;
        }

        private static byte MapBattery(int pct)
        {
            if (pct <= 0 || pct > 100) return 0x00;
            if (pct >= 80) return 0x05;
            if (pct >= 60) return 0x04;
            if (pct >= 40) return 0x03;
            if (pct >= 20) return 0x02;
            return 0x01;
        }

        public bool Start(Func<ControllerSessionSnapshot[]> snapshotProvider)
        {
            if (_disposed || _running) return _running;
            _snapshotProvider = snapshotProvider;
            try
            {
                UdpClient u = new UdpClient(new IPEndPoint(IPAddress.Loopback, _port));
                u.Client.ReceiveTimeout = 100;
                _udp = u;
                _running = true;
                _thread = new Thread(ReceiveLoop);
                _thread.IsBackground = true;
                _thread.Name = "SC_Dsu" + _port;
                _thread.Start();
                return true;
            }
            catch
            {
                // Port already in use by another DSU server (e.g. DS4Windows / BetterJoy) — stay dormant cleanly
                _udp = null;
                _running = false;
                return false;
            }
        }

        public void Stop()
        {
            _running = false;
            _hasSubscribers = false;
            UdpClient u = _udp;
            _udp = null;
            try { if (u != null) u.Close(); } catch { }
            Thread t = _thread;
            _thread = null;
            try { if (t != null && t.IsAlive) t.Join(400); } catch { }
            lock (_lock) _subs.Clear();
        }

        private void ReceiveLoop()
        {
            IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                UdpClient u = _udp;
                if (u == null) break;
                try
                {
                    byte[] data = u.Receive(ref remote);
                    if (data == null || data.Length < 20) continue;
                    // "DSUC" LE = 0x43555344
                    if (data[0] != 'D' || data[1] != 'S' || data[2] != 'U' || data[3] != 'C') continue;
                    uint msgType = BitConverter.ToUInt32(data, 16);
                    long nowMs = Environment.TickCount & 0x7FFFFFFF;

                    if (msgType == MsgVersion)
                    {
                        byte[] rep = new byte[22];
                        WriteHeader(rep, 6);
                        WriteU32(rep, 16, MsgVersion);
                        WriteU16(rep, 20, ProtocolVersion);
                        FinalizeCrc(rep, rep.Length);
                        SendBytes(u, rep, remote);
                    }
                    else if (msgType == MsgListPorts && data.Length >= 24)
                    {
                        int count = BitConverter.ToInt32(data, 20);
                        if (count < 0) count = 0;
                        if (count > 4) count = 4;
                        ControllerSessionSnapshot[] devs = _snapshotProvider != null ? _snapshotProvider() : null;
                        for (int i = 0; i < count && (24 + i) < data.Length; i++)
                        {
                            byte reqSlot = data[24 + i];
                            byte[] rep = new byte[32];
                            WriteHeader(rep, 16);
                            WriteU32(rep, 16, MsgListPorts);
                            rep[20] = reqSlot;
                            if (devs != null && reqSlot < devs.Length && devs[reqSlot].Connected)
                            {
                                ControllerSessionSnapshot d = devs[reqSlot];
                                rep[21] = 2; // Connected
                                rep[22] = 2; // Full gyro
                                rep[23] = MapConnType(d.Transport);
                                FillMacFromDeviceId(d.DeviceId, rep, 24);
                                rep[30] = MapBattery(d.BatteryPct);
                            }
                            else
                            {
                                rep[21] = 0; // Disconnected
                            }
                            rep[31] = 0;
                            FinalizeCrc(rep, rep.Length);
                            SendBytes(u, rep, remote);
                        }
                    }
                    else if (msgType == MsgPadData && data.Length >= 28)
                    {
                        string key = remote.ToString();
                        lock (_lock)
                        {
                            Subscriber sub;
                            if (!_subs.TryGetValue(key, out sub))
                            {
                                sub = new Subscriber();
                                sub.EndPoint = new IPEndPoint(remote.Address, remote.Port);
                                _subs[key] = sub;
                            }
                            sub.Flags = data[20];
                            sub.Slot = data[21];
                            Buffer.BlockCopy(data, 22, sub.Mac, 0, 6);
                            sub.ExpiresMs = nowMs + SubscriberTtlMs;
                            _hasSubscribers = true;
                        }
                    }
                }
                catch (SocketException)
                {
                }
                catch
                {
                }
            }
        }

        private void SendBytes(UdpClient u, byte[] buf, IPEndPoint ep)
        {
            lock (_sendLock)
            {
                try { u.Send(buf, buf.Length, ep); } catch { }
            }
        }

        private static byte AxisToByte(int val, bool invert)
        {
            int v = (val + 32768) >> 8;
            if (v < 0) v = 0;
            if (v > 255) v = 255;
            return invert ? (byte)(255 - v) : (byte)v;
        }

        public void PushControllerState(
            int slot,
            string deviceId,
            DeviceTransport transport,
            byte batteryPct,
            ref TritonState st,
            long nowMs,
            long nowUs)
        {
            if (!_hasSubscribers || slot < 0 || slot >= 4) return;
            UdpClient u = _udp;
            if (u == null) return;

            byte[] mac = new byte[6];
            FillMacFromDeviceId(deviceId, mac, 0);

            List<IPEndPoint> targets = null;
            long tickNow = Environment.TickCount & 0x7FFFFFFF;
            lock (_lock)
            {
                if (_subs.Count == 0) { _hasSubscribers = false; return; }
                List<string> expired = null;
                foreach (KeyValuePair<string, Subscriber> kv in _subs)
                {
                    Subscriber sub = kv.Value;
                    int diff = unchecked((int)(sub.ExpiresMs - tickNow));
                    if (diff <= 0)
                    {
                        if (expired == null) expired = new List<string>();
                        expired.Add(kv.Key);
                        continue;
                    }
                    bool match;
                    if (sub.Flags == 0)
                    {
                        match = true;
                    }
                    else
                    {
                        match = false;
                        if ((sub.Flags & 0x01) != 0 && sub.Slot == slot) match = true;
                        if (!match && (sub.Flags & 0x02) != 0 &&
                            sub.Mac[0] == mac[0] && sub.Mac[1] == mac[1] && sub.Mac[2] == mac[2] &&
                            sub.Mac[3] == mac[3] && sub.Mac[4] == mac[4] && sub.Mac[5] == mac[5])
                            match = true;
                    }
                    if (match)
                    {
                        if (targets == null) targets = new List<IPEndPoint>();
                        targets.Add(sub.EndPoint);
                    }
                }
                if (expired != null)
                {
                    for (int i = 0; i < expired.Count; i++) _subs.Remove(expired[i]);
                }
                if (_subs.Count == 0) _hasSubscribers = false;
            }

            if (targets == null || targets.Count == 0) return;

            lock (_sendLock)
            {
                byte[] p = _pkt100;
                Array.Clear(p, 0, 100);
                WriteHeader(p, 84);
                WriteU32(p, 16, MsgPadData);
                p[20] = (byte)slot;
                p[21] = 2; // Connected
                p[22] = 2; // Full gyro
                p[23] = MapConnType(transport);
                Buffer.BlockCopy(mac, 0, p, 24, 6);
                p[30] = MapBattery(batteryPct);
                p[31] = 1; // isConnected
                uint cnt = _slotCounters[slot]++;
                WriteU32(p, 32, cnt);

                uint b = st.Buttons;
                byte b1 = 0, b2 = 0;
                if ((b & Protocol.BtnMenu) != 0) b1 |= 0x01;       // Share
                if ((b & Protocol.BtnL3) != 0) b1 |= 0x02;
                if ((b & Protocol.BtnR3) != 0) b1 |= 0x04;
                if ((b & Protocol.BtnView) != 0) b1 |= 0x08;       // Options
                if ((b & Protocol.BtnDpadUp) != 0) b1 |= 0x10;
                if ((b & Protocol.BtnDpadRight) != 0) b1 |= 0x20;
                if ((b & Protocol.BtnDpadDown) != 0) b1 |= 0x40;
                if ((b & Protocol.BtnDpadLeft) != 0) b1 |= 0x80;

                if ((b & Protocol.BtnLeftTrigClick) != 0) b2 |= 0x01;
                if ((b & Protocol.BtnRightTrigClick) != 0) b2 |= 0x02;
                if ((b & Protocol.BtnL1) != 0) b2 |= 0x04;
                if ((b & Protocol.BtnR1) != 0) b2 |= 0x08;
                if ((b & Protocol.BtnY) != 0) b2 |= 0x10;
                if ((b & Protocol.BtnB) != 0) b2 |= 0x20;
                if ((b & Protocol.BtnA) != 0) b2 |= 0x40;
                if ((b & Protocol.BtnX) != 0) b2 |= 0x80;

                p[36] = b1;
                p[37] = b2;
                p[38] = (byte)((b & Protocol.BtnSteam) != 0 ? 1 : 0);
                p[39] = (byte)(((b & (Protocol.BtnLeftPadClick | Protocol.BtnRightPadClick)) != 0) ? 1 : 0);

                p[40] = AxisToByte(st.Lsx, false);
                p[41] = AxisToByte(st.Lsy, true);
                p[42] = AxisToByte(st.Rsx, false);
                p[43] = AxisToByte(st.Rsy, true);

                // Analog buttons
                p[44] = (byte)((b & Protocol.BtnDpadLeft) != 0 ? 255 : 0);
                p[45] = (byte)((b & Protocol.BtnDpadDown) != 0 ? 255 : 0);
                p[46] = (byte)((b & Protocol.BtnDpadRight) != 0 ? 255 : 0);
                p[47] = (byte)((b & Protocol.BtnDpadUp) != 0 ? 255 : 0);
                p[48] = (byte)((b & Protocol.BtnX) != 0 ? 255 : 0);
                p[49] = (byte)((b & Protocol.BtnA) != 0 ? 255 : 0);
                p[50] = (byte)((b & Protocol.BtnB) != 0 ? 255 : 0);
                p[51] = (byte)((b & Protocol.BtnY) != 0 ? 255 : 0);
                p[52] = (byte)((b & Protocol.BtnR1) != 0 ? 255 : 0);
                p[53] = (byte)((b & Protocol.BtnL1) != 0 ? 255 : 0);
                p[54] = Protocol.MapTriggerToByte(st.TrigR);
                p[55] = Protocol.MapTriggerToByte(st.TrigL);

                // Trackpad touches (mapped to DS4 1920x942 coordinate space)
                if ((b & Protocol.BtnLeftPadTouch) != 0)
                {
                    p[56] = 1;
                    p[57] = 1;
                    WriteU16(p, 58, (ushort)Math.Max(0, Math.Min(1919, (st.Lpx + 32768) * 1919 / 65535)));
                    WriteU16(p, 60, (ushort)Math.Max(0, Math.Min(941, (32767 - st.Lpy) * 941 / 65535)));
                }
                if ((b & Protocol.BtnRightPadTouch) != 0)
                {
                    p[62] = 1;
                    p[63] = 2;
                    WriteU16(p, 64, (ushort)Math.Max(0, Math.Min(1919, (st.Rpx + 32768) * 1919 / 65535)));
                    WriteU16(p, 66, (ushort)Math.Max(0, Math.Min(941, (32767 - st.Rpy) * 941 / 65535)));
                }

                WriteU64(p, 68, (ulong)nowUs);

                // Motion data (DSU right-handed frame: +X right, +Y down/away gravity, +Z toward user)
                // Accelerometer in g (BMI270 +/-2g = 16384 LSB/g)
                WriteFloat(p, 76, -(st.Ax / 16384.0f));
                WriteFloat(p, 80, -(st.Az / 16384.0f));
                WriteFloat(p, 84, -(st.Ay / 16384.0f));

                // Gyroscope in deg/s (BMI270 +/-2000 dps = 16.4 LSB/dps)
                WriteFloat(p, 88, st.Gx / 16.4f);
                WriteFloat(p, 92, -(st.Gz / 16.4f));
                WriteFloat(p, 96, st.Gy / 16.4f);

                FinalizeCrc(p, 100);
                for (int i = 0; i < targets.Count; i++)
                {
                    try { u.Send(p, 100, targets[i]); } catch { }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
    }
}
