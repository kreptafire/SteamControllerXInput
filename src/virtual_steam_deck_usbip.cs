// Embedded localhost USB/IP v1.1.1 virtual Valve Steam Deck (VID 0x28DE / PID 0x1205)
// Exposes a remote paired Steam Deck to Windows Steam Input (steam.exe) with full features:
// dual pressure trackpads, L4/L5/R4/R5, stick capacitive touch, dual-stage triggers,
// 6-axis IMU + DSP quaternions, and raw haptic/rumble feature report return (0x8F/0xEA/0xEB).
//
// Requires signed usbip-win2 (usbip2_ude.sys + usbip.exe) installed on Windows.
// Compiles cleanly under .NET Framework 4.0 csc.exe /warn:4 (strict C# 5.0).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SCXInputBridge
{
    internal static class NeptuneHidSynthesizer
    {
        private static void WriteU16(byte[] buf, int off, int val)
        {
            if (val < 0) val = 0;
            if (val > 65535) val = 65535;
            buf[off] = (byte)(val & 0xFF);
            buf[off + 1] = (byte)((val >> 8) & 0xFF);
        }

        private static void WriteI16(byte[] buf, int off, int val)
        {
            if (val < -32768) val = -32768;
            if (val > 32767) val = 32767;
            ushort u = unchecked((ushort)(short)val);
            buf[off] = (byte)(u & 0xFF);
            buf[off + 1] = (byte)((u >> 8) & 0xFF);
        }

        private static void WriteU32(byte[] buf, int off, uint val)
        {
            buf[off] = (byte)(val & 0xFF);
            buf[off + 1] = (byte)((val >> 8) & 0xFF);
            buf[off + 2] = (byte)((val >> 16) & 0xFF);
            buf[off + 3] = (byte)((val >> 24) & 0xFF);
        }

        // Inverse of NeptuneHidParser.ParsePacket — used as fallback for legacy 68-byte SCD2 frames.
        public static void BuildFromTritonState(ref TritonState st, uint seq32, byte[] out64)
        {
            Array.Clear(out64, 0, 64);
            out64[0] = 0x01;
            out64[1] = 0x00;
            out64[2] = 0x09;
            out64[3] = 0x40;
            WriteU32(out64, 4, seq32);

            uint b = st.Buttons;
            byte b8 = 0, b9 = 0, b10 = 0, b13 = 0, b14 = 0;

            if ((b & Protocol.BtnRightTrigClick) != 0) b8 |= 0x01;
            if ((b & Protocol.BtnLeftTrigClick) != 0) b8 |= 0x02;
            if ((b & Protocol.BtnR1) != 0) b8 |= 0x04;
            if ((b & Protocol.BtnL1) != 0) b8 |= 0x08;
            if ((b & Protocol.BtnY) != 0) b8 |= 0x10;
            if ((b & Protocol.BtnB) != 0) b8 |= 0x20;
            if ((b & Protocol.BtnX) != 0) b8 |= 0x40;
            if ((b & Protocol.BtnA) != 0) b8 |= 0x80;

            if ((b & Protocol.BtnDpadUp) != 0) b9 |= 0x01;
            if ((b & Protocol.BtnDpadRight) != 0) b9 |= 0x02;
            if ((b & Protocol.BtnDpadLeft) != 0) b9 |= 0x04;
            if ((b & Protocol.BtnDpadDown) != 0) b9 |= 0x08;
            if ((b & Protocol.BtnMenu) != 0) b9 |= 0x10;   // Left two-squares (BACK)
            if ((b & Protocol.BtnSteam) != 0) b9 |= 0x20;
            if ((b & Protocol.BtnView) != 0) b9 |= 0x40;   // Right hamburger (START)
            if ((b & Protocol.BtnL5) != 0) b9 |= 0x80;

            if ((b & Protocol.BtnR5) != 0) b10 |= 0x01;
            if ((b & Protocol.BtnLeftPadClick) != 0) b10 |= 0x02;
            if ((b & Protocol.BtnRightPadClick) != 0) b10 |= 0x04;
            if ((b & Protocol.BtnLeftPadTouch) != 0) b10 |= 0x08;
            if ((b & Protocol.BtnRightPadTouch) != 0) b10 |= 0x10;
            if ((b & Protocol.BtnL3) != 0) b10 |= 0x40;

            if ((b & Protocol.BtnR3) != 0) b13 |= 0x04;
            if ((b & Protocol.BtnL4) != 0) b13 |= 0x08;
            if ((b & Protocol.BtnR4) != 0) b13 |= 0x10;
            if ((b & Protocol.BtnLeftStickTouch) != 0) b13 |= 0x40;
            if ((b & Protocol.BtnRightStickTouch) != 0) b13 |= 0x80;

            if ((b & Protocol.BtnQam) != 0) b14 |= 0x04;

            out64[8] = b8;
            out64[9] = b9;
            out64[10] = b10;
            out64[13] = b13;
            out64[14] = b14;

            WriteI16(out64, 16, st.Lpx);
            WriteI16(out64, 18, st.Lpy);
            WriteI16(out64, 20, st.Rpx);
            WriteI16(out64, 22, st.Rpy);

            WriteI16(out64, 24, st.Ax);
            WriteI16(out64, 26, st.Ay);
            WriteI16(out64, 28, st.Az);
            WriteI16(out64, 30, st.Gx);
            WriteI16(out64, 32, st.Gy);
            WriteI16(out64, 34, st.Gz);

            // Identity orientation quaternion (w=1.0 scaled to 0x4000)
            WriteI16(out64, 36, 16384);
            WriteI16(out64, 38, 0);
            WriteI16(out64, 40, 0);
            WriteI16(out64, 42, 0);

            WriteU16(out64, 44, st.TrigL);
            WriteU16(out64, 46, st.TrigR);

            WriteI16(out64, 48, st.Lsx);
            WriteI16(out64, 50, st.Lsy);
            WriteI16(out64, 52, st.Rsx);
            WriteI16(out64, 54, st.Rsy);

            WriteU16(out64, 56, st.Lpp);
            WriteU16(out64, 58, st.Rpp);
        }
    }

    public sealed class VirtualSteamDeckUsbipDevice : IDisposable
    {
        private const ushort UsbipVersion = 0x0111;
        private const ushort OpReqDevlist = 0x8005;
        private const ushort OpRepDevlist = 0x0005;
        private const ushort OpReqImport = 0x8003;
        private const ushort OpRepImport = 0x0003;
        private const uint CmdSubmit = 1;
        private const uint CmdUnlink = 2;
        private const uint RetSubmit = 3;
        private const uint RetUnlink = 4;

        private const int ErrPipe = -32;       // -EPIPE (USB STALL)
        private const int ErrConnReset = -104; // -ECONNRESET (URB unlinked)

        // Exact Valve Steam Deck Neptune (28DE:1205) descriptors captured from real hardware.
        // Config exposes the 3 HID interfaces (MI_00 mouse, MI_01 keyboard, MI_02 Valve vendor HID)
        // matching real Steam Deck hardware without CDC-ACM serial port noise.
        private static readonly byte[] DeviceDescriptor = new byte[] {
            0x12, 0x01, 0x00, 0x02, 0x00, 0x00, 0x00, 0x40,
            0xDE, 0x28, 0x05, 0x12, 0x00, 0x03, 0x01, 0x02,
            0x03, 0x01
        };

        private static readonly byte[] ConfigDescriptor = new byte[] {
            // Configuration (9 B): wTotalLength = 84 (0x0054), bNumInterfaces = 3
            0x09, 0x02, 0x54, 0x00, 0x03, 0x01, 0x04, 0x80, 0xFA,
            // Interface 0: Mouse Boot HID (9 + 9 + 7 = 25 B)
            0x09, 0x04, 0x00, 0x00, 0x01, 0x03, 0x00, 0x02, 0x00,
            0x09, 0x21, 0x10, 0x01, 0x00, 0x01, 0x22, 0x41, 0x00,
            0x07, 0x05, 0x81, 0x03, 0x08, 0x00, 0x01,
            // Interface 1: Keyboard Boot HID (9 + 9 + 7 = 25 B)
            0x09, 0x04, 0x01, 0x00, 0x01, 0x03, 0x01, 0x01, 0x00,
            0x09, 0x21, 0x10, 0x01, 0x00, 0x01, 0x22, 0x27, 0x00,
            0x07, 0x05, 0x82, 0x03, 0x08, 0x00, 0x01,
            // Interface 2: Valve Vendor HID (9 + 9 + 7 = 25 B)
            0x09, 0x04, 0x02, 0x00, 0x01, 0x03, 0x00, 0x00, 0x00,
            0x09, 0x21, 0x10, 0x01, 0x21, 0x01, 0x22, 0x26, 0x00,
            0x07, 0x05, 0x83, 0x03, 0x40, 0x00, 0x01
        };

        private static readonly byte[] HidDescIf0 = new byte[] { 0x09, 0x21, 0x10, 0x01, 0x00, 0x01, 0x22, 0x41, 0x00 };
        private static readonly byte[] HidDescIf1 = new byte[] { 0x09, 0x21, 0x10, 0x01, 0x00, 0x01, 0x22, 0x27, 0x00 };
        private static readonly byte[] HidDescIf2 = new byte[] { 0x09, 0x21, 0x10, 0x01, 0x21, 0x01, 0x22, 0x26, 0x00 };

        private static readonly byte[] ReportDescIf0 = new byte[] {
            0x05, 0x01, 0x09, 0x02, 0xA1, 0x01, 0x09, 0x01, 0xA1, 0x00, 0x05, 0x09, 0x19, 0x01, 0x29, 0x02,
            0x15, 0x00, 0x25, 0x01, 0x75, 0x01, 0x95, 0x02, 0x81, 0x02, 0x75, 0x06, 0x95, 0x01, 0x81, 0x01,
            0x05, 0x01, 0x09, 0x30, 0x09, 0x31, 0x15, 0x81, 0x25, 0x7F, 0x75, 0x08, 0x95, 0x02, 0x81, 0x06,
            0x95, 0x01, 0x09, 0x38, 0x81, 0x06, 0x05, 0x0C, 0x0A, 0x38, 0x02, 0x95, 0x01, 0x81, 0x06, 0xC0,
            0xC0
        };

        private static readonly byte[] ReportDescIf1 = new byte[] {
            0x05, 0x01, 0x09, 0x06, 0xA1, 0x01, 0x05, 0x07, 0x19, 0xE0, 0x29, 0xE7, 0x15, 0x00, 0x25, 0x01,
            0x75, 0x01, 0x95, 0x08, 0x81, 0x02, 0x81, 0x01, 0x19, 0x00, 0x29, 0x65, 0x15, 0x00, 0x25, 0x65,
            0x75, 0x08, 0x95, 0x06, 0x81, 0x00, 0xC0
        };

        private static readonly byte[] ReportDescIf2 = new byte[] {
            0x06, 0xFF, 0xFF, 0x09, 0x01, 0xA1, 0x01, 0x09, 0x02, 0x09, 0x03, 0x15, 0x00, 0x26, 0xFF, 0x00,
            0x75, 0x08, 0x95, 0x40, 0x81, 0x02, 0x09, 0x06, 0x09, 0x07, 0x15, 0x00, 0x26, 0xFF, 0x00, 0x75,
            0x08, 0x95, 0x40, 0xB1, 0x02, 0xC0
        };

        private static string _cachedUsbipExe = "";
        private static int _lastUsbipProbeTick = 0;

        private static string GetUsbipExe()
        {
            string cur = _cachedUsbipExe;
            if (!string.IsNullOrEmpty(cur)) return cur;
            int now = Environment.TickCount;
            if (_lastUsbipProbeTick != 0 && unchecked(now - _lastUsbipProbeTick) < 5000) return "";
            _lastUsbipProbeTick = now == 0 ? 1 : now;
            string found = FindUsbipExe();
            if (!string.IsNullOrEmpty(found)) _cachedUsbipExe = found;
            return found ?? "";
        }

        public static bool IsUsbipAvailable
        {
            get { return !string.IsNullOrEmpty(GetUsbipExe()); }
        }

        public static string UsbipExePath
        {
            get { return GetUsbipExe(); }
        }

        private static string FindUsbipExe()
        {
            string[] candidates = new string[] {
                @"C:\Program Files\USBip\usbip.exe",
                @"C:\Program Files (x86)\USBip\usbip.exe"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    if (File.Exists(candidates[i])) return candidates[i];
                }
                catch { }
            }
            try
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                string[] dirs = pathEnv.Split(';');
                for (int i = 0; i < dirs.Length; i++)
                {
                    string d = dirs[i].Trim();
                    if (d.Length == 0) continue;
                    string p = Path.Combine(d, "usbip.exe");
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return null;
        }

        private sealed class PendingUrb
        {
            public uint Seqnum;
            public int Length;
        }

        private readonly uint _deviceId;
        private readonly string _serialAscii;
        private readonly Action<byte[]> _onHapticFeature;

        private readonly object _lifecycleLock = new object();
        private readonly AutoResetEvent _wakeEvent = new AutoResetEvent(false);
        private readonly Thread _lifecycleThread;
        private volatile bool _disposed = false;
        private volatile bool _wantAttached = false;
        private volatile bool _isAttached = false;
        private int _attachedVhciPort = 0;
        private long _nextRetryTick = 0;

        private TcpListener _listener;
        private TcpClient _activeClient;
        private NetworkStream _activeStream;
        private Thread _serveThread;

        private readonly object _writeLock = new object();
        private readonly object _urbLock = new object();
        private readonly List<PendingUrb> _pendingEp3Urbs = new List<PendingUrb>();
        private readonly List<PendingUrb> _pendingIdleInUrbs = new List<PendingUrb>();
        private readonly byte[] _latestInput64 = new byte[64];
        private bool _hasFreshInput = false;

        private readonly object _featLock = new object();
        private readonly byte[] _featureReply = new byte[64];

        public bool IsAttached
        {
            get { return _isAttached; }
        }

        public int AttachedVhciPort
        {
            get { return _attachedVhciPort; }
        }

        public VirtualSteamDeckUsbipDevice(uint deviceId, Action<byte[]> onHapticFeature)
        {
            _deviceId = deviceId;
            _serialAscii = "DNC" + deviceId.ToString("X8");
            _onHapticFeature = onHapticFeature;
            _lifecycleThread = new Thread(LifecycleLoop) { IsBackground = true, Name = "SC_UsbipLife_" + deviceId.ToString("X8") };
            _lifecycleThread.Start();
        }

        public void EnsureAttached()
        {
            if (_disposed || !IsUsbipAvailable) return;
            bool wake = false;
            lock (_lifecycleLock)
            {
                if (!_wantAttached)
                {
                    _wantAttached = true;
                    _nextRetryTick = 0;
                    wake = true;
                }
            }
            if (wake) _wakeEvent.Set();
        }

        public void EnsureDetached()
        {
            if (_disposed) return;
            bool wake = false;
            lock (_lifecycleLock)
            {
                if (_wantAttached || _isAttached || _attachedVhciPort > 0 || _listener != null)
                {
                    _wantAttached = false;
                    wake = true;
                }
            }
            if (wake) _wakeEvent.Set();
        }

        public void PushReport64(byte[] raw64)
        {
            if (raw64 == null || raw64.Length < 64 || _disposed) return;
            PendingUrb urb = null;
            NetworkStream stream = null;
            byte[] payload = null;
            lock (_urbLock)
            {
                Buffer.BlockCopy(raw64, 0, _latestInput64, 0, 64);
                if (_activeStream != null && _pendingEp3Urbs.Count > 0)
                {
                    urb = _pendingEp3Urbs[0];
                    _pendingEp3Urbs.RemoveAt(0);
                    stream = _activeStream;
                    int copyLen = Math.Min(64, urb.Length);
                    if (copyLen > 0)
                    {
                        payload = new byte[copyLen];
                        Buffer.BlockCopy(_latestInput64, 0, payload, 0, copyLen);
                    }
                    _hasFreshInput = false;
                }
                else
                {
                    _hasFreshInput = true;
                }
            }
            if (urb != null && stream != null)
            {
                SendRetSubmit(stream, urb.Seqnum, 0, true, payload, payload != null ? payload.Length : 0);
            }
        }

        private void LifecycleLoop()
        {
            while (!_disposed)
            {
                bool want;
                long retryTick;
                lock (_lifecycleLock)
                {
                    want = _wantAttached;
                    retryTick = _nextRetryTick;
                }

                if (want && !_isAttached)
                {
                    long now = Environment.TickCount;
                    if (retryTick == 0 || (now - retryTick) >= 0)
                    {
                        if (!TryStartAndAttach())
                        {
                            lock (_lifecycleLock)
                            {
                                _nextRetryTick = Environment.TickCount + 3000;
                            }
                        }
                    }
                }
                else if (!want && (_isAttached || _attachedVhciPort > 0 || _listener != null))
                {
                    TearDownConnectionAndDetach();
                }

                _wakeEvent.WaitOne(250);
            }
            TearDownConnectionAndDetach();
        }

        private bool TryStartAndAttach()
        {
            if (!IsUsbipAvailable) return false;
            TearDownConnectionAndDetach();
            try
            {
                TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start(4);
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                lock (_lifecycleLock)
                {
                    _listener = listener;
                }

                Thread t = new Thread(AcceptAndServeLoop) { IsBackground = true, Name = "SC_UsbipSrv_" + _deviceId.ToString("X8") };
                t.Start();
                _serveThread = t;

                int vhciPort;
                string args = "-t " + port + " attach -r 127.0.0.1 -b 1-1 --once --receive-mode low-latency --terse";
                if (RunUsbipCommand(args, 6000, out vhciPort) && vhciPort > 0)
                {
                    lock (_lifecycleLock)
                    {
                        _attachedVhciPort = vhciPort;
                        _isAttached = true;
                    }
                    return true;
                }

                TearDownConnectionAndDetach();
                return false;
            }
            catch
            {
                TearDownConnectionAndDetach();
                return false;
            }
        }

        private void TearDownConnectionAndDetach()
        {
            int portToDetach;
            TcpClient cli;
            TcpListener lis;
            lock (_lifecycleLock)
            {
                portToDetach = _attachedVhciPort;
                _attachedVhciPort = 0;
                _isAttached = false;
                cli = _activeClient;
                _activeClient = null;
                lis = _listener;
                _listener = null;
            }

            lock (_urbLock)
            {
                _activeStream = null;
                _pendingEp3Urbs.Clear();
                _pendingIdleInUrbs.Clear();
                _hasFreshInput = false;
            }

            if (cli != null)
            {
                try { cli.Close(); } catch { }
            }
            if (lis != null)
            {
                try { lis.Stop(); } catch { }
            }
            if (portToDetach > 0 && IsUsbipAvailable)
            {
                int dummy;
                RunUsbipCommand("detach -p " + portToDetach, 3000, out dummy);
            }
            Thread st = _serveThread;
            _serveThread = null;
            if (st != null && st != Thread.CurrentThread && st.IsAlive)
            {
                try { st.Join(400); } catch { }
            }
        }

        private static bool RunUsbipCommand(string args, int timeoutMs, out int parsedPort)
        {
            parsedPort = 0;
            string exe = UsbipExePath;
            if (string.IsNullOrEmpty(exe)) return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.Arguments = args;
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    string stdout = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(timeoutMs);
                    if (!p.HasExited)
                    {
                        try { p.Kill(); } catch { }
                        return false;
                    }
                    if (p.ExitCode != 0) return false;
                    string trimmed = (stdout ?? "").Trim();
                    int val;
                    if (int.TryParse(trimmed, out val) && val > 0)
                    {
                        parsedPort = val;
                    }
                    else
                    {
                        // Fallback if output contains extra text around port number
                        string[] toks = trimmed.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int i = toks.Length - 1; i >= 0; i--)
                        {
                            if (int.TryParse(toks[i], out val) && val > 0)
                            {
                                parsedPort = val;
                                break;
                            }
                        }
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private void AcceptAndServeLoop()
        {
            while (!_disposed)
            {
                TcpListener lis;
                lock (_lifecycleLock) { lis = _listener; }
                if (lis == null) break;

                TcpClient client = null;
                try
                {
                    client = lis.AcceptTcpClient();
                    client.NoDelay = true;
                }
                catch
                {
                    break;
                }

                bool enteredUrbLoop = false;
                try
                {
                    using (NetworkStream stream = client.GetStream())
                    {
                        byte[] opHdr = new byte[8];
                        if (!ReadExact(stream, opHdr, 0, 8)) continue;
                        ushort code = ReadBEU16(opHdr, 2);

                        if (code == OpReqDevlist)
                        {
                            SendDevlistReply(stream);
                            continue;
                        }
                        if (code == OpReqImport)
                        {
                            byte[] busidBuf = new byte[32];
                            if (!ReadExact(stream, busidBuf, 0, 32)) continue;
                            string busid = Encoding.ASCII.GetString(busidBuf).TrimEnd('\0');
                            if (!string.Equals(busid, "1-1", StringComparison.Ordinal))
                            {
                                byte[] fail = new byte[8];
                                WriteBEU16(fail, 0, UsbipVersion);
                                WriteBEU16(fail, 2, OpRepImport);
                                WriteBEU32(fail, 4, 1);
                                WriteAll(stream, fail);
                                continue;
                            }

                            lock (_lifecycleLock) { _activeClient = client; }
                            lock (_urbLock)
                            {
                                _activeStream = stream;
                                _pendingEp3Urbs.Clear();
                                _pendingIdleInUrbs.Clear();
                            }
                            SendImportReply(stream);
                            enteredUrbLoop = true;
                            RunUrbLoop(stream);
                        }
                    }
                }
                catch { }
                finally
                {
                    try { client.Close(); } catch { }
                    if (enteredUrbLoop)
                    {
                        lock (_urbLock)
                        {
                            _activeStream = null;
                            _pendingEp3Urbs.Clear();
                            _pendingIdleInUrbs.Clear();
                        }
                        lock (_lifecycleLock)
                        {
                            if (_activeClient == client) _activeClient = null;
                            _isAttached = false;
                            if (_wantAttached) _nextRetryTick = Environment.TickCount + 2000;
                        }
                        _wakeEvent.Set();
                    }
                }

                if (enteredUrbLoop) break;
            }
        }

        private void SendDevlistReply(NetworkStream stream)
        {
            byte[] dev = BuildUsbipUsbDevice();
            // 12-byte OP_REP_DEVLIST header + 312-byte device + 3 * 4 interface bytes
            byte[] rep = new byte[12 + 312 + 12];
            WriteBEU16(rep, 0, UsbipVersion);
            WriteBEU16(rep, 2, OpRepDevlist);
            WriteBEU32(rep, 4, 0);
            WriteBEU32(rep, 8, 1);
            Buffer.BlockCopy(dev, 0, rep, 12, 312);
            // Interface 0: HID Boot Mouse
            rep[324] = 0x03; rep[325] = 0x00; rep[326] = 0x02; rep[327] = 0x00;
            // Interface 1: HID Boot Keyboard
            rep[328] = 0x03; rep[329] = 0x01; rep[330] = 0x01; rep[331] = 0x00;
            // Interface 2: HID Vendor (Valve)
            rep[332] = 0x03; rep[333] = 0x00; rep[334] = 0x00; rep[335] = 0x00;
            WriteAll(stream, rep);
        }

        private void SendImportReply(NetworkStream stream)
        {
            byte[] dev = BuildUsbipUsbDevice();
            // 8-byte OP_REP_IMPORT header + 312-byte device ONLY (NO interface bytes!)
            byte[] rep = new byte[8 + 312];
            WriteBEU16(rep, 0, UsbipVersion);
            WriteBEU16(rep, 2, OpRepImport);
            WriteBEU32(rep, 4, 0);
            Buffer.BlockCopy(dev, 0, rep, 8, 312);
            WriteAll(stream, rep);
        }

        private byte[] BuildUsbipUsbDevice()
        {
            byte[] d = new byte[312];
            byte[] path = Encoding.ASCII.GetBytes("/sys/devices/pci0000:00/0000:00:14.0/usb1/1-1");
            Buffer.BlockCopy(path, 0, d, 0, Math.Min(255, path.Length));
            byte[] busid = Encoding.ASCII.GetBytes("1-1");
            Buffer.BlockCopy(busid, 0, d, 256, busid.Length);

            WriteBEU32(d, 0x120, 1);        // busnum
            WriteBEU32(d, 0x124, 2);        // devnum
            WriteBEU32(d, 0x128, 2);        // USB_SPEED_FULL (12 Mbps)
            WriteBEU16(d, 0x12C, 0x28DE);   // idVendor (Valve Software)
            WriteBEU16(d, 0x12E, 0x1205);   // idProduct (Steam Deck Neptune)
            WriteBEU16(d, 0x130, 0x0300);   // bcdDevice
            d[0x132] = 0x00;                // bDeviceClass
            d[0x133] = 0x00;                // bDeviceSubClass
            d[0x134] = 0x00;                // bDeviceProtocol
            d[0x135] = 0x01;                // bConfigurationValue
            d[0x136] = 0x01;                // bNumConfigurations
            d[0x137] = 0x03;                // bNumInterfaces
            return d;
        }

        private void RunUrbLoop(NetworkStream stream)
        {
            byte[] hdr = new byte[48];
            while (!_disposed)
            {
                if (!ReadExact(stream, hdr, 0, 48)) break;
                uint command = ReadBEU32(hdr, 0);
                uint seqnum = ReadBEU32(hdr, 4);
                uint direction = ReadBEU32(hdr, 12);
                uint ep = ReadBEU32(hdr, 16);

                if (command == CmdSubmit)
                {
                    int transferLen = (int)ReadBEU32(hdr, 24);
                    byte[] setup = new byte[8];
                    Buffer.BlockCopy(hdr, 40, setup, 0, 8);

                    byte[] outData = null;
                    if (direction == 0 && transferLen > 0)
                    {
                        if (transferLen > 65536) break;
                        outData = new byte[transferLen];
                        if (!ReadExact(stream, outData, 0, transferLen)) break;
                    }

                    if (ep == 0)
                    {
                        HandleControlTransfer(stream, seqnum, direction == 1, transferLen, setup, outData);
                    }
                    else if (ep == 3 && direction == 1)
                    {
                        bool replyNow = false;
                        byte[] payload = null;
                        lock (_urbLock)
                        {
                            if (_hasFreshInput)
                            {
                                int copyLen = Math.Min(64, transferLen > 0 ? transferLen : 64);
                                payload = new byte[copyLen];
                                Buffer.BlockCopy(_latestInput64, 0, payload, 0, copyLen);
                                _hasFreshInput = false;
                                replyNow = true;
                            }
                            else
                            {
                                PendingUrb u = new PendingUrb();
                                u.Seqnum = seqnum;
                                u.Length = transferLen > 0 ? transferLen : 64;
                                _pendingEp3Urbs.Add(u);
                            }
                        }
                        if (replyNow)
                        {
                            SendRetSubmit(stream, seqnum, 0, true, payload, payload.Length);
                        }
                    }
                    else if ((ep == 1 || ep == 2) && direction == 1)
                    {
                        // Keep Lizard Mode mouse/keyboard endpoints silent until unlinked/closed.
                        lock (_urbLock)
                        {
                            PendingUrb u = new PendingUrb();
                            u.Seqnum = seqnum;
                            u.Length = transferLen;
                            _pendingIdleInUrbs.Add(u);
                        }
                    }
                    else
                    {
                        SendRetSubmit(stream, seqnum, 0, direction == 1, null, direction == 1 ? 0 : transferLen);
                    }
                }
                else if (command == CmdUnlink)
                {
                    uint unlinkSeq = ReadBEU32(hdr, 20);
                    bool removed = false;
                    lock (_urbLock)
                    {
                        for (int i = 0; i < _pendingEp3Urbs.Count; i++)
                        {
                            if (_pendingEp3Urbs[i].Seqnum == unlinkSeq)
                            {
                                _pendingEp3Urbs.RemoveAt(i);
                                removed = true;
                                break;
                            }
                        }
                        if (!removed)
                        {
                            for (int i = 0; i < _pendingIdleInUrbs.Count; i++)
                            {
                                if (_pendingIdleInUrbs[i].Seqnum == unlinkSeq)
                                {
                                    _pendingIdleInUrbs.RemoveAt(i);
                                    removed = true;
                                    break;
                                }
                            }
                        }
                    }
                    SendRetUnlink(stream, seqnum, removed ? ErrConnReset : 0);
                }
            }
        }

        private void HandleControlTransfer(NetworkStream stream, uint seqnum, bool isIn, int transferLen, byte[] setup, byte[] outData)
        {
            byte bmRequestType = setup[0];
            byte bRequest = setup[1];
            ushort wValue = (ushort)(setup[2] | (setup[3] << 8));
            ushort wIndex = (ushort)(setup[4] | (setup[5] << 8));
            ushort wLength = (ushort)(setup[6] | (setup[7] << 8));
            int maxLen = Math.Min(wLength, transferLen > 0 ? transferLen : wLength);
            int reqType = bmRequestType & 0x60;

            if (reqType == 0x00) // Standard USB requests
            {
                if (bRequest == 0x06 && isIn) // GET_DESCRIPTOR
                {
                    byte descType = (byte)(wValue >> 8);
                    byte descIdx = (byte)(wValue & 0xFF);
                    byte[] desc = null;
                    if (descType == 0x01) desc = DeviceDescriptor;
                    else if (descType == 0x02) desc = ConfigDescriptor;
                    else if (descType == 0x03) desc = BuildStringDescriptor(descIdx);
                    else if (descType == 0x21)
                    {
                        if (wIndex == 0) desc = HidDescIf0;
                        else if (wIndex == 1) desc = HidDescIf1;
                        else if (wIndex == 2) desc = HidDescIf2;
                    }
                    else if (descType == 0x22)
                    {
                        if (wIndex == 0) desc = ReportDescIf0;
                        else if (wIndex == 1) desc = ReportDescIf1;
                        else if (wIndex == 2) desc = ReportDescIf2;
                    }
                    // DEVICE_QUALIFIER (0x06), BOS (0x0F), unknown strings (e.g. 0xEE) -> STALL
                    if (desc == null)
                    {
                        SendRetSubmit(stream, seqnum, ErrPipe, true, null, 0);
                        return;
                    }
                    byte[] slice = Slice(desc, maxLen);
                    SendRetSubmit(stream, seqnum, 0, true, slice, slice.Length);
                    return;
                }
                if (bRequest == 0x00 && isIn) // GET_STATUS
                {
                    byte[] st = Slice(new byte[] { 0x00, 0x00 }, maxLen);
                    SendRetSubmit(stream, seqnum, 0, true, st, st.Length);
                    return;
                }
                if (bRequest == 0x08 && isIn) // GET_CONFIGURATION
                {
                    byte[] cfg = Slice(new byte[] { 0x01 }, maxLen);
                    SendRetSubmit(stream, seqnum, 0, true, cfg, cfg.Length);
                    return;
                }
                if (bRequest == 0x0A && isIn) // GET_INTERFACE
                {
                    byte[] alt = Slice(new byte[] { 0x00 }, maxLen);
                    SendRetSubmit(stream, seqnum, 0, true, alt, alt.Length);
                    return;
                }
                if (bRequest == 0x09 || bRequest == 0x0B || bRequest == 0x01 || bRequest == 0x03)
                {
                    SendRetSubmit(stream, seqnum, 0, isIn, null, isIn ? 0 : transferLen);
                    return;
                }
            }
            else if (reqType == 0x20) // HID Class requests
            {
                if (bRequest == 0x0A || bRequest == 0x0B) // SET_IDLE / SET_PROTOCOL
                {
                    SendRetSubmit(stream, seqnum, 0, isIn, null, isIn ? 0 : transferLen);
                    return;
                }
                if (bRequest == 0x02 && isIn) // GET_IDLE
                {
                    byte[] idle = Slice(new byte[] { 0x00 }, maxLen);
                    SendRetSubmit(stream, seqnum, 0, true, idle, idle.Length);
                    return;
                }
                if (bRequest == 0x03 && isIn) // GET_PROTOCOL
                {
                    byte[] proto = Slice(new byte[] { 0x01 }, maxLen);
                    SendRetSubmit(stream, seqnum, 0, true, proto, proto.Length);
                    return;
                }
                if (bRequest == 0x09 && !isIn) // SET_REPORT
                {
                    if (wIndex == 2 && outData != null && outData.Length > 0)
                    {
                        HandleValveSetReport(outData);
                    }
                    SendRetSubmit(stream, seqnum, 0, false, null, transferLen);
                    return;
                }
                if (bRequest == 0x01 && isIn) // GET_REPORT
                {
                    byte reportType = (byte)(wValue >> 8);
                    if (wIndex == 2 && reportType == 3) // Feature Report
                    {
                        byte[] copy = new byte[64];
                        lock (_featLock) { Buffer.BlockCopy(_featureReply, 0, copy, 0, 64); }
                        byte[] slice = Slice(copy, maxLen);
                        SendRetSubmit(stream, seqnum, 0, true, slice, slice.Length);
                        return;
                    }
                    if (wIndex == 2 && reportType == 1) // Input Report
                    {
                        byte[] copy = new byte[64];
                        lock (_urbLock) { Buffer.BlockCopy(_latestInput64, 0, copy, 0, 64); }
                        byte[] slice = Slice(copy, maxLen);
                        SendRetSubmit(stream, seqnum, 0, true, slice, slice.Length);
                        return;
                    }
                    byte[] zeros = new byte[Math.Min(maxLen, 8)];
                    SendRetSubmit(stream, seqnum, 0, true, zeros, zeros.Length);
                    return;
                }
            }

            SendRetSubmit(stream, seqnum, ErrPipe, isIn, null, 0);
        }

        private void HandleValveSetReport(byte[] data)
        {
            byte cmdId = data[0];
            if (cmdId == 0x83) // ID_GET_ATTRIBUTES_VALUES
            {
                lock (_featLock)
                {
                    Array.Clear(_featureReply, 0, 64);
                    _featureReply[0] = 0x83;
                    _featureReply[1] = 25;
                    int pos = 2;
                    WriteAttr(ref pos, 1, 0x1205);      // ATTRIB_PRODUCT_ID (Neptune)
                    WriteAttr(ref pos, 2, 0x00000000);  // ATTRIB_CAPABILITIES
                    WriteAttr(ref pos, 4, 0x65E11B80);  // ATTRIB_FIRMWARE_BUILD_TIME
                    WriteAttr(ref pos, 9, 34);          // ATTRIB_BOARD_REVISION
                    WriteAttr(ref pos, 10, 0x00000000); // ATTRIB_BOOTLOADER_BUILD_TIME
                }
            }
            else if (cmdId == 0xAE) // ID_GET_STRING_ATTRIBUTE
            {
                byte strType = data.Length > 2 ? data[2] : (byte)1;
                lock (_featLock)
                {
                    Array.Clear(_featureReply, 0, 64);
                    _featureReply[0] = 0xAE;
                    _featureReply[1] = 0x15;
                    _featureReply[2] = strType;
                    byte[] ser = Encoding.ASCII.GetBytes(_serialAscii);
                    Buffer.BlockCopy(ser, 0, _featureReply, 3, Math.Min(ser.Length, 18));
                }
            }
            else if (cmdId == 0x8F || cmdId == 0xEA || cmdId == 0xEB) // Tactile haptics / rumble ONLY
            {
                lock (_featLock)
                {
                    Array.Clear(_featureReply, 0, 64);
                    _featureReply[0] = cmdId;
                    _featureReply[1] = 0;
                }
                if (_onHapticFeature != null)
                {
                    byte[] feat64 = new byte[64];
                    Buffer.BlockCopy(data, 0, feat64, 0, Math.Min(64, data.Length));
                    try { _onHapticFeature(feat64); } catch { }
                }
            }
            else
            {
                // Absorb config opcodes (0x81, 0x85, 0x87, 0x8E, etc.) locally — never forwarded to Deck!
                lock (_featLock)
                {
                    Array.Clear(_featureReply, 0, 64);
                    _featureReply[0] = cmdId;
                    _featureReply[1] = 0;
                }
            }
        }

        private void WriteAttr(ref int pos, byte tag, uint val)
        {
            _featureReply[pos++] = tag;
            _featureReply[pos++] = (byte)(val & 0xFF);
            _featureReply[pos++] = (byte)((val >> 8) & 0xFF);
            _featureReply[pos++] = (byte)((val >> 16) & 0xFF);
            _featureReply[pos++] = (byte)((val >> 24) & 0xFF);
        }

        private byte[] BuildStringDescriptor(byte idx)
        {
            if (idx == 0) return new byte[] { 0x04, 0x03, 0x09, 0x04 };
            string s = null;
            if (idx == 1) s = "Valve Software";
            else if (idx == 2 || idx == 4) s = "Steam Deck";
            else if (idx == 3) s = _serialAscii;
            if (s == null) return null;
            byte[] utf16 = Encoding.Unicode.GetBytes(s);
            byte[] res = new byte[2 + utf16.Length];
            res[0] = (byte)res.Length;
            res[1] = 0x03;
            Buffer.BlockCopy(utf16, 0, res, 2, utf16.Length);
            return res;
        }

        private static byte[] Slice(byte[] src, int maxLen)
        {
            if (maxLen <= 0) return new byte[0];
            int n = Math.Min(src.Length, maxLen);
            if (n == src.Length) return src;
            byte[] dst = new byte[n];
            Buffer.BlockCopy(src, 0, dst, 0, n);
            return dst;
        }

        private void SendRetSubmit(NetworkStream stream, uint seqnum, int status, bool isIn, byte[] payload, int actualLen)
        {
            int sendPayloadLen = (isIn && status == 0 && payload != null && actualLen > 0) ? Math.Min(actualLen, payload.Length) : 0;
            byte[] pkt = new byte[48 + sendPayloadLen];
            WriteBEU32(pkt, 0, RetSubmit);
            WriteBEU32(pkt, 4, seqnum);
            // devid (8), direction (12), ep (16) stay 0 on server responses
            WriteBEU32(pkt, 20, unchecked((uint)status));
            WriteBEU32(pkt, 24, status == 0 ? (uint)(isIn ? sendPayloadLen : Math.Max(0, actualLen)) : 0u);
            if (sendPayloadLen > 0)
            {
                Buffer.BlockCopy(payload, 0, pkt, 48, sendPayloadLen);
            }
            WriteAll(stream, pkt);
        }

        private void SendRetUnlink(NetworkStream stream, uint seqnum, int status)
        {
            byte[] pkt = new byte[48];
            WriteBEU32(pkt, 0, RetUnlink);
            WriteBEU32(pkt, 4, seqnum);
            WriteBEU32(pkt, 20, unchecked((uint)status));
            WriteAll(stream, pkt);
        }

        private void WriteAll(NetworkStream stream, byte[] buf)
        {
            lock (_writeLock)
            {
                try { stream.Write(buf, 0, buf.Length); } catch { }
            }
        }

        private static bool ReadExact(NetworkStream stream, byte[] buf, int offset, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(buf, offset + read, count - read);
                if (n <= 0) return false;
                read += n;
            }
            return true;
        }

        private static ushort ReadBEU16(byte[] b, int off)
        {
            return (ushort)((b[off] << 8) | b[off + 1]);
        }

        private static uint ReadBEU32(byte[] b, int off)
        {
            return ((uint)b[off] << 24) | ((uint)b[off + 1] << 16) | ((uint)b[off + 2] << 8) | (uint)b[off + 3];
        }

        private static void WriteBEU16(byte[] b, int off, ushort v)
        {
            b[off] = (byte)((v >> 8) & 0xFF);
            b[off + 1] = (byte)(v & 0xFF);
        }

        private static void WriteBEU32(byte[] b, int off, uint v)
        {
            b[off] = (byte)((v >> 24) & 0xFF);
            b[off + 1] = (byte)((v >> 16) & 0xFF);
            b[off + 2] = (byte)((v >> 8) & 0xFF);
            b[off + 3] = (byte)(v & 0xFF);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _wantAttached = false;
            _wakeEvent.Set();
            try { if (_lifecycleThread != null && _lifecycleThread.IsAlive) _lifecycleThread.Join(1500); } catch { }
            TearDownConnectionAndDetach();
            try { _wakeEvent.Close(); } catch { }
        }
    }
}
