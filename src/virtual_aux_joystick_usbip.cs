// Embedded localhost USB/IP v1.1.1 virtual generic HID flight joystick (8 x 16-bit axes + 64 buttons)
// Exposes auxiliary Steam Controller / Steam Deck axes & buttons directly to Windows DirectInput / Raw Input
// games (Star Citizen, DCS, MSFS, Elite, etc.) with ZERO vJoy dependency.
//
// Uses the already-installed signed usbip-win2 driver (usbip2_ude.sys + usbip.exe).
// Unique per-instance busid ("2-2", "2-3", ...) avoids colliding with VirtualSteamDeckUsbipDevice ("1-1").
// Compiles cleanly under .NET Framework 4.0 csc.exe /warn:4 (strict C# 5.0).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace SCXInputBridge
{
    internal sealed class VirtualAuxHidUsbipDevice : IDisposable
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

        private const int ErrPipe = -32;
        private const int ErrConnReset = -104;

        private const ushort AuxVendorId = 0x1209; // pid.codes generic open-source VID
        private const ushort AuxPidDeck = 0xDF01;
        private const ushort AuxPidSteamController = 0xDF02;

        private const int ReportLength = 14; // 6 * uint16 (12 B) + 16 buttons (2 B)
        private const int KeepaliveIntervalMs = 50;
        private static readonly int[] WireAxisMap = new int[] { 0, 1, 2, 3, 6, 7 }; // X, Y, Z, Rx, Slider, Dial

        private static int _nextInstanceSlot = 0;
        private static string _cachedUsbipExe = "";
        private static int _lastUsbipProbeTick = 0;

        // 50-byte HID Report Descriptor: Generic Desktop Joystick (0x04), NO Report ID.
        // 6 x 16-bit unsigned axes (0..65535): X, Y, Z, Rx (50% center), Slider, Dial (0% rest).
        // 16 x 1-bit buttons (Button 1..16).
        // Note: 0x27 0xFF 0xFF 0x00 0x00 encodes unsigned 65535 (0x26 0xFF 0xFF would be signed -1).
        private static readonly byte[] ReportDescIf0 = new byte[]
        {
            0x05, 0x01,                         // Usage Page (Generic Desktop Ctrls)
            0x09, 0x04,                         // Usage (Joystick)
            0xA1, 0x01,                         // Collection (Application)
            0x05, 0x01,                         //   Usage Page (Generic Desktop Ctrls)
            0x09, 0x30,                         //   Usage (X)
            0x09, 0x31,                         //   Usage (Y)
            0x09, 0x32,                         //   Usage (Z)
            0x09, 0x33,                         //   Usage (Rx)
            0x09, 0x36,                         //   Usage (Slider)
            0x09, 0x37,                         //   Usage (Dial)
            0x15, 0x00,                         //   Logical Minimum (0)
            0x27, 0xFF, 0xFF, 0x00, 0x00,       //   Logical Maximum (65535)
            0x75, 0x10,                         //   Report Size (16)
            0x95, 0x06,                         //   Report Count (6)
            0x81, 0x02,                         //   Input (Data,Var,Abs)
            0x05, 0x09,                         //   Usage Page (Button)
            0x19, 0x01,                         //   Usage Minimum (0x01)
            0x29, 0x10,                         //   Usage Maximum (0x10 = 16)
            0x15, 0x00,                         //   Logical Minimum (0)
            0x25, 0x01,                         //   Logical Maximum (1)
            0x75, 0x01,                         //   Report Size (1)
            0x95, 0x10,                         //   Report Count (16)
            0x81, 0x02,                         //   Input (Data,Var,Abs)
            0xC0                                // End Collection
        };

        private static readonly byte[] HidDescIf0 = new byte[]
        {
            0x09, 0x21, 0x11, 0x01, 0x00, 0x01, 0x22, 0x32, 0x00 // wDescriptorLength = 50 (0x0032)
        };

        // Total length 34 bytes: Config (9) + Interface (9) + HID (9) + Endpoint 1 IN (7)
        private static readonly byte[] ConfigDescriptor = new byte[]
        {
            0x09, 0x02, 0x22, 0x00, 0x01, 0x01, 0x00, 0x80, 0x32,
            0x09, 0x04, 0x00, 0x00, 0x01, 0x03, 0x00, 0x00, 0x00,
            0x09, 0x21, 0x11, 0x01, 0x00, 0x01, 0x22, 0x32, 0x00,
            0x07, 0x05, 0x81, 0x03, 0x20, 0x00, 0x04 // EP1 IN, Interrupt, max 32 B, 4 ms (250 Hz)
        };

        private sealed class PendingUrb
        {
            public uint Seqnum;
            public int Length;
        }

        private readonly bool _isSteamDeck;
        private readonly ushort _productId;
        private readonly string _productName;
        private readonly string _serialAscii;
        private readonly uint _busNum;
        private readonly uint _devNum;
        private readonly string _busId;
        private readonly byte[] _deviceDescriptor;

        private readonly object _lifecycleLock = new object();
        private readonly AutoResetEvent _wakeEvent = new AutoResetEvent(false);
        private readonly Thread _lifecycleThread;
        private volatile bool _disposed;
        private volatile bool _wantAttached;
        private volatile bool _isAttached;
        private int _attachedVhciPort;
        private long _nextRetryTick;

        private TcpListener _listener;
        private TcpClient _activeClient;
        private NetworkStream _activeStream;
        private Thread _serveThread;

        private readonly object _writeLock = new object();
        private readonly object _urbLock = new object();
        private readonly List<PendingUrb> _pendingEp1Urbs = new List<PendingUrb>();
        private readonly byte[] _latestReport24 = new byte[ReportLength];
        private readonly byte[] _lastSentReport24 = new byte[ReportLength];
        private bool _hasFreshInput;
        private bool _hasPushedOnce;
        private long _lastPushMs;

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

        public static bool IsUsbipAvailable { get { return !string.IsNullOrEmpty(GetUsbipExe()); } }
        public static string UsbipExePath { get { return GetUsbipExe(); } }
        public bool IsAttached { get { return _isAttached; } }
        public int AttachedVhciPort { get { return _attachedVhciPort; } }
        public string BusId { get { return _busId; } }
        public string ProductName { get { return _productName; } }
        public ushort ProductId { get { return _productId; } }

        private static string FindUsbipExe()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files\USBip\usbip.exe",
                @"C:\Program Files (x86)\USBip\usbip.exe"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            try
            {
                string envPath = Environment.GetEnvironmentVariable("PATH") ?? "";
                string[] parts = envPath.Split(';');
                for (int i = 0; i < parts.Length; i++)
                {
                    string dir = (parts[i] ?? "").Trim();
                    if (dir.Length == 0) continue;
                    string p = Path.Combine(dir, "usbip.exe");
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return "";
        }

        public static void EnsureOemLabels()
        {
            WriteOemName(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1209&PID_DF02", "Steam Controller (Aux)");
            WriteOemName(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1209&PID_DF01", "Steam Deck (Aux)");
            WriteOemName(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_28DE&PID_1205", "Steam Deck");
        }

        private static void WriteOemName(string subKey, string label)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(subKey))
                {
                    if (k != null) k.SetValue("OEMName", label, RegistryValueKind.String);
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(subKey))
                {
                    if (k != null) k.SetValue("OEMName", label, RegistryValueKind.String);
                }
            }
            catch { }
        }

        public VirtualAuxHidUsbipDevice(bool isSteamDeck, string serialAscii)
        {
            EnsureOemLabels();
            _isSteamDeck = isSteamDeck;
            _productId = isSteamDeck ? AuxPidDeck : AuxPidSteamController;
            _productName = isSteamDeck ? "Steam Deck (Aux)" : "Steam Controller (Aux)";
            string safeSerial = SanitizeSerial(serialAscii, isSteamDeck ? "DECKAUX1" : "SCAUX001");
            _serialAscii = safeSerial;

            int slot = Interlocked.Increment(ref _nextInstanceSlot);
            _busNum = 2u;
            _devNum = (uint)((slot & 0x3F) + 2);
            _busId = "2-" + _devNum;

            // USB 1.10 (Full Speed) avoids USB 2.0 DEVICE_QUALIFIER / BOS probes that STALL
            _deviceDescriptor = new byte[]
            {
                0x12, 0x01, 0x10, 0x01, 0x00, 0x00, 0x00, 0x40,
                (byte)(AuxVendorId & 0xFF), (byte)((AuxVendorId >> 8) & 0xFF),
                (byte)(_productId & 0xFF), (byte)((_productId >> 8) & 0xFF),
                0x00, 0x01, 0x00, 0x02, 0x03, 0x01
            };

            FillNeutralReport(_latestReport24);
            FillNeutralReport(_lastSentReport24);

            _lifecycleThread = new Thread(LifecycleLoop);
            _lifecycleThread.IsBackground = true;
            _lifecycleThread.Name = "SC_AuxUsbip_" + _busId;
            _lifecycleThread.Start();
        }

        private static string SanitizeSerial(string raw, string fallback)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < raw.Length && sb.Length < 24; i++)
            {
                char c = raw[i];
                if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '-' || c == '_')
                    sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : fallback;
        }

        private static void FillNeutralReport(byte[] report)
        {
            Array.Clear(report, 0, ReportLength);
            for (int i = 0; i < 4; i++)
            {
                report[i * 2] = 0x00;
                report[i * 2 + 1] = 0x80; // X, Y, Z, Rx = 32768 (50% center)
            }
            // Slider (bytes 8..9) and Dial (bytes 10..11) rest at 0 (0% pressure)
        }

        public void EnsureAttached()
        {
            if (_disposed || !IsUsbipAvailable) return;
            EnsureOemLabels();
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

        public void ResetNeutral(long nowMs)
        {
            short[] neutral = new short[] { 0, 0, 0, 0, 0, 0, short.MinValue, short.MinValue };
            PushState(neutral, 0UL, nowMs);
        }

        public void PushState(short[] signedAxes8, ulong buttons64, long nowMs)
        {
            if (_disposed) return;
            byte[] next = new byte[ReportLength];
            for (int w = 0; w < 6; w++)
            {
                int srcIdx = WireAxisMap[w];
                int def = (w >= 4) ? short.MinValue : 0; // Slider/Dial default 0% (-32768)
                int s = (signedAxes8 != null && srcIdx < signedAxes8.Length) ? (int)signedAxes8[srcIdx] : def;
                int u = s + 32768;
                if (u < 0) u = 0;
                if (u > 65535) u = 65535;
                next[w * 2] = (byte)(u & 0xFF);
                next[w * 2 + 1] = (byte)((u >> 8) & 0xFF);
            }
            next[12] = (byte)(buttons64 & 0xFFUL);
            next[13] = (byte)((buttons64 >> 8) & 0xFFUL);

            PendingUrb urb = null;
            NetworkStream stream = null;
            byte[] payload = null;
            lock (_urbLock)
            {
                bool changed = !_hasPushedOnce;
                if (!changed)
                {
                    for (int i = 0; i < ReportLength; i++)
                    {
                        if (next[i] != _lastSentReport24[i]) { changed = true; break; }
                    }
                }
                bool keepaliveDue = (nowMs - _lastPushMs) >= KeepaliveIntervalMs;
                if (!changed && !keepaliveDue)
                {
                    return;
                }

                Buffer.BlockCopy(next, 0, _latestReport24, 0, ReportLength);
                Buffer.BlockCopy(next, 0, _lastSentReport24, 0, ReportLength);
                _hasPushedOnce = true;
                _lastPushMs = nowMs;

                if (_activeStream != null && _pendingEp1Urbs.Count > 0)
                {
                    urb = _pendingEp1Urbs[0];
                    _pendingEp1Urbs.RemoveAt(0);
                    stream = _activeStream;
                    int copyLen = Math.Min(ReportLength, urb.Length);
                    if (copyLen > 0)
                    {
                        payload = new byte[copyLen];
                        Buffer.BlockCopy(_latestReport24, 0, payload, 0, copyLen);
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
                bool attached;
                long retryTick;
                lock (_lifecycleLock)
                {
                    want = _wantAttached;
                    attached = _isAttached;
                    retryTick = _nextRetryTick;
                }

                if (want && !attached)
                {
                    long now = Environment.TickCount & 0x7FFFFFFF;
                    if (retryTick == 0 || now >= retryTick || (retryTick - now) > 60000)
                    {
                        if (!TryStartAndAttach())
                        {
                            lock (_lifecycleLock)
                            {
                                _nextRetryTick = (Environment.TickCount & 0x7FFFFFFF) + 3000;
                            }
                        }
                    }
                }
                else if (!want && (attached || _attachedVhciPort > 0 || _listener != null))
                {
                    TearDownConnectionAndDetach();
                }

                _wakeEvent.WaitOne(250);
            }
        }

        private bool TryStartAndAttach()
        {
            try
            {
                TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start(2);
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                lock (_lifecycleLock)
                {
                    _listener = listener;
                }

                Thread t = new Thread(AcceptAndServeLoop);
                t.IsBackground = true;
                t.Name = "SC_AuxUsbipSrv_" + _busId;
                t.Start();
                _serveThread = t;

                int vhciPort;
                string args = "-t " + port + " attach -r 127.0.0.1 -b " + _busId + " --once --receive-mode low-latency --terse";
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
                _pendingEp1Urbs.Clear();
                _hasFreshInput = false;
            }

            // Orderly USB unplug: ask usbip2_ude to detach FIRST while the TCP socket is still alive
            // so Windows does not log a sudden transport error toast before removing the PDO.
            if (portToDetach > 0 && IsUsbipAvailable)
            {
                int dummy;
                RunUsbipCommand("detach -p " + portToDetach, 3000, out dummy);
            }
            if (cli != null)
            {
                try { cli.Close(); } catch { }
            }
            if (lis != null)
            {
                try { lis.Stop(); } catch { }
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
            while (!_disposed && _wantAttached)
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

                bool ranUrbLoop = false;
                try
                {
                    NetworkStream stream = client.GetStream();
                    byte[] opHdr = new byte[8];
                    if (!ReadExact(stream, opHdr, 0, 8)) continue;
                    ushort opCode = ReadBEU16(opHdr, 2);

                    if (opCode == OpReqDevlist)
                    {
                        SendDevlistReply(stream);
                    }
                    else if (opCode == OpReqImport)
                    {
                        byte[] busBuf = new byte[32];
                        if (!ReadExact(stream, busBuf, 0, 32)) continue;
                        string reqBus = Encoding.ASCII.GetString(busBuf).TrimEnd('\0');
                        if (!string.Equals(reqBus, _busId, StringComparison.Ordinal))
                        {
                            SendImportReply(stream, 1u);
                            continue;
                        }
                        SendImportReply(stream, 0u);
                        lock (_lifecycleLock) { _activeClient = client; }
                        lock (_urbLock)
                        {
                            _activeStream = stream;
                            _pendingEp1Urbs.Clear();
                            _hasFreshInput = true;
                        }
                        ranUrbLoop = true;
                        RunUrbLoop(stream);
                    }
                }
                catch
                {
                }
                finally
                {
                    try { client.Close(); } catch { }
                    if (ranUrbLoop)
                    {
                        lock (_urbLock)
                        {
                            _activeStream = null;
                            _pendingEp1Urbs.Clear();
                            _hasFreshInput = false;
                        }
                        lock (_lifecycleLock)
                        {
                            _activeClient = null;
                            _isAttached = false;
                        }
                        _wakeEvent.Set();
                    }
                }
                if (ranUrbLoop) break;
            }
        }

        private void SendDevlistReply(NetworkStream stream)
        {
            byte[] hdr = new byte[12];
            WriteBEU16(hdr, 0, UsbipVersion);
            WriteBEU16(hdr, 2, OpRepDevlist);
            WriteBEU32(hdr, 4, 0u);
            WriteBEU32(hdr, 8, 1u);
            WriteAll(stream, hdr);
            WriteAll(stream, BuildUsbipUsbDevice());
            // 1 HID interface tuple (class, subclass, protocol, padding)
            WriteAll(stream, new byte[] { 0x03, 0x00, 0x00, 0x00 });
        }

        private void SendImportReply(NetworkStream stream, uint status)
        {
            byte[] hdr = new byte[8];
            WriteBEU16(hdr, 0, UsbipVersion);
            WriteBEU16(hdr, 2, OpRepImport);
            WriteBEU32(hdr, 4, status);
            WriteAll(stream, hdr);
            if (status == 0u)
            {
                WriteAll(stream, BuildUsbipUsbDevice());
            }
        }

        private byte[] BuildUsbipUsbDevice()
        {
            byte[] d = new byte[312];
            byte[] pathBytes = Encoding.ASCII.GetBytes("/sys/devices/pci0000:00/0000:00:14.0/usb2/" + _busId);
            Buffer.BlockCopy(pathBytes, 0, d, 0, Math.Min(pathBytes.Length, 255));
            byte[] busBytes = Encoding.ASCII.GetBytes(_busId);
            Buffer.BlockCopy(busBytes, 0, d, 256, Math.Min(busBytes.Length, 31));
            WriteBEU32(d, 0x120, _busNum);
            WriteBEU32(d, 0x124, _devNum);
            WriteBEU32(d, 0x128, 2u); // USB_SPEED_FULL
            WriteBEU16(d, 0x12C, AuxVendorId);
            WriteBEU16(d, 0x12E, _productId);
            WriteBEU16(d, 0x130, 0x0100);
            d[0x132] = 0x00; // bDeviceClass
            d[0x133] = 0x00; // bDeviceSubClass
            d[0x134] = 0x00; // bDeviceProtocol
            d[0x135] = 0x01; // bConfigurationValue
            d[0x136] = 0x01; // bNumConfigurations
            d[0x137] = 0x01; // bNumInterfaces
            return d;
        }

        private void RunUrbLoop(NetworkStream stream)
        {
            byte[] hdr = new byte[48];
            while (!_disposed && _wantAttached)
            {
                if (!ReadExact(stream, hdr, 0, 48)) break;
                uint cmd = ReadBEU32(hdr, 0);
                uint seqnum = ReadBEU32(hdr, 4);
                uint direction = ReadBEU32(hdr, 12); // 0=OUT, 1=IN
                uint ep = ReadBEU32(hdr, 16);

                if (cmd == CmdSubmit)
                {
                    int xferLen = (int)ReadBEU32(hdr, 24);
                    byte[] setup = new byte[8];
                    Buffer.BlockCopy(hdr, 40, setup, 0, 8);
                    byte[] outData = null;
                    if (direction == 0 && xferLen > 0)
                    {
                        outData = new byte[xferLen];
                        if (!ReadExact(stream, outData, 0, xferLen)) break;
                    }

                    if (ep == 0)
                    {
                        HandleControlTransfer(stream, seqnum, direction == 1, setup, outData);
                    }
                    else if (ep == 1 && direction == 1)
                    {
                        byte[] immediate = null;
                        bool sendNow = false;
                        lock (_urbLock)
                        {
                            if (_hasFreshInput)
                            {
                                int copyLen = Math.Min(ReportLength, xferLen);
                                immediate = new byte[copyLen];
                                Buffer.BlockCopy(_latestReport24, 0, immediate, 0, copyLen);
                                _hasFreshInput = false;
                                sendNow = true;
                            }
                            else
                            {
                                PendingUrb pu = new PendingUrb();
                                pu.Seqnum = seqnum;
                                pu.Length = xferLen;
                                _pendingEp1Urbs.Add(pu);
                            }
                        }
                        if (sendNow)
                        {
                            SendRetSubmit(stream, seqnum, 0, true, immediate, immediate.Length);
                        }
                    }
                    else
                    {
                        SendRetSubmit(stream, seqnum, 0, direction == 1, null, direction == 0 ? xferLen : 0);
                    }
                }
                else if (cmd == CmdUnlink)
                {
                    uint unlinkSeq = ReadBEU32(hdr, 20);
                    bool found = false;
                    lock (_urbLock)
                    {
                        for (int i = _pendingEp1Urbs.Count - 1; i >= 0; i--)
                        {
                            if (_pendingEp1Urbs[i].Seqnum == unlinkSeq)
                            {
                                _pendingEp1Urbs.RemoveAt(i);
                                found = true;
                            }
                        }
                    }
                    SendRetUnlink(stream, seqnum, found ? ErrConnReset : 0);
                }
                else
                {
                    break;
                }
            }
        }

        private void HandleControlTransfer(NetworkStream stream, uint seqnum, bool isIn, byte[] setup, byte[] outData)
        {
            byte bmReqType = setup[0];
            byte bRequest = setup[1];
            ushort wValue = (ushort)(setup[2] | (setup[3] << 8));
            ushort wLength = (ushort)(setup[6] | (setup[7] << 8));
            int reqType = bmReqType & 0x60;

            if (reqType == 0x00)
            {
                if (bRequest == 0x06) // GET_DESCRIPTOR
                {
                    byte descType = (byte)(wValue >> 8);
                    byte descIdx = (byte)(wValue & 0xFF);
                    byte[] resp = null;
                    if (descType == 0x01) resp = _deviceDescriptor;
                    else if (descType == 0x02) resp = ConfigDescriptor;
                    else if (descType == 0x03) resp = BuildStringDescriptor(descIdx);
                    else if (descType == 0x21) resp = HidDescIf0;
                    else if (descType == 0x22) resp = ReportDescIf0;

                    if (resp != null)
                    {
                        byte[] sliced = Slice(resp, wLength);
                        SendRetSubmit(stream, seqnum, 0, true, sliced, sliced.Length);
                        return;
                    }
                    SendRetSubmit(stream, seqnum, ErrPipe, isIn, null, 0);
                    return;
                }
                if (bRequest == 0x00) // GET_STATUS
                {
                    byte[] st = Slice(new byte[] { 0x00, 0x00 }, wLength);
                    SendRetSubmit(stream, seqnum, 0, true, st, st.Length);
                    return;
                }
                if (bRequest == 0x08) // GET_CONFIGURATION
                {
                    byte[] cfg = Slice(new byte[] { 0x01 }, wLength);
                    SendRetSubmit(stream, seqnum, 0, true, cfg, cfg.Length);
                    return;
                }
                if (bRequest == 0x0A) // GET_INTERFACE
                {
                    byte[] iface = Slice(new byte[] { 0x00 }, wLength);
                    SendRetSubmit(stream, seqnum, 0, true, iface, iface.Length);
                    return;
                }
                if (bRequest == 0x09 || bRequest == 0x0B || bRequest == 0x01 || bRequest == 0x03)
                {
                    SendRetSubmit(stream, seqnum, 0, false, null, 0);
                    return;
                }
            }
            else if (reqType == 0x20) // HID class
            {
                if (bRequest == 0x0A || bRequest == 0x0B) // SET_IDLE / SET_PROTOCOL
                {
                    SendRetSubmit(stream, seqnum, 0, false, null, 0);
                    return;
                }
                if (bRequest == 0x02) // GET_IDLE
                {
                    byte[] idle = Slice(new byte[] { 0x00 }, wLength);
                    SendRetSubmit(stream, seqnum, 0, true, idle, idle.Length);
                    return;
                }
                if (bRequest == 0x03) // GET_PROTOCOL
                {
                    byte[] proto = Slice(new byte[] { 0x01 }, wLength);
                    SendRetSubmit(stream, seqnum, 0, true, proto, proto.Length);
                    return;
                }
                if (bRequest == 0x09) // SET_REPORT (no writable reports)
                {
                    SendRetSubmit(stream, seqnum, 0, false, null, outData != null ? outData.Length : 0);
                    return;
                }
                if (bRequest == 0x01) // GET_REPORT
                {
                    byte reportType = (byte)(wValue >> 8);
                    if (reportType == 0x01) // Input report
                    {
                        byte[] snap = new byte[ReportLength];
                        lock (_urbLock)
                        {
                            Buffer.BlockCopy(_latestReport24, 0, snap, 0, ReportLength);
                        }
                        byte[] sliced = Slice(snap, wLength);
                        SendRetSubmit(stream, seqnum, 0, true, sliced, sliced.Length);
                        return;
                    }
                    SendRetSubmit(stream, seqnum, ErrPipe, isIn, null, 0);
                    return;
                }
            }

            SendRetSubmit(stream, seqnum, ErrPipe, isIn, null, 0);
        }

        private byte[] BuildStringDescriptor(byte idx)
        {
            if (idx == 0) return new byte[] { 0x04, 0x03, 0x09, 0x04 };
            string s = null;
            if (idx == 1) s = "SteamControllerXInput";
            else if (idx == 2) s = _productName;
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
