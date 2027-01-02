using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace SCXInputBridge
{
    internal enum ControllerKind
    {
        SteamController = 0,
        SteamDeck = 1
    }

    internal enum DeviceTransport
    {
        HidWired = 0,
        HidBle = 1,
        HidWireless = 2,
        HidDirectDeck = 3,
        RemoteUdp = 4
    }

    internal enum RemoteViGEmMode
    {
        Auto = 0,
        Always = 1,
        Never = 2
    }

    internal struct ControllerSessionSnapshot
    {
        public string DeviceId;
        public ControllerKind Kind;
        public string ControllerType;
        public string DisplayName;
        public DeviceTransport Transport;
        public string TransportLabel;
        public string EndpointInfo;
        public bool Connected;
        public ushort HidPid;
        public int BatteryPct;
        public bool VigemPlugged;
        public uint VigemSerial;
        public string VigemName;
        public bool VigemSuppressedByExternal;
        public bool ExternalFlagFromRemote;
        public bool SteamYielded;
        public bool NativeSteamInputActive;
        public bool AuxJoystickActive;
        public string AuxJoystickName;
        public ulong OutAuxButtons;
        public string SteamFilterSummary;
        public bool StandaloneDesktop;
        public bool DesktopActiveNow;
        public bool AppFocused;
        public string ActiveProfileId;
        public string ActiveProfileName;
        public string ActiveActionSetName;
        public int ActiveActionSetIndex;
        public int HidHz;
        public bool HasLiveState;
        public TritonState LiveState;
        public ushort OutButtons;
        public byte OutLt, OutRt;
        public short OutLx, OutLy, OutRx, OutRy;
    }

    internal static class NeptuneHidParser
    {
        private static short ClampI16(int v)
        {
            if (v < -32768) return -32768;
            if (v > 32767) return 32767;
            return (short)v;
        }

        private static short ClampTrigI16(int v)
        {
            if (v < 0) return 0;
            if (v > 32767) return 32767;
            return (short)v;
        }

        private static ushort ClampU16(int v)
        {
            if (v < 0) return 0;
            if (v > 65535) return 65535;
            return (ushort)v;
        }

        // Parses Valve Steam Deck (Neptune VID 0x28DE / PID 0x1205) 64-byte HID input report (type 0x09)
        // matching decky-plugin/py_modules/flight_aux/neptune_hid.py and REMOTE_DECK_PROTOCOL.md.
        public static bool ParsePacket(byte[] data, int len, out TritonState st, out byte batteryPct)
        {
            st = new TritonState();
            batteryPct = 255;
            if (data == null || len < 60) return false;
            if (data[0] != 0x01 || data[2] != 0x09) return false;

            st.ReportId = 0x09;
            uint seq = BitConverter.ToUInt32(data, 4);
            st.Seq = (byte)(seq & 0xFF);
            st.ImuTs = unchecked(seq * 4000u);

            uint b = 0;
            byte b8 = data[8];
            byte b9 = data[9];
            byte b10 = data[10];
            byte b13 = data[13];
            byte b14 = data[14];

            if ((b8 & 0x01) != 0) b |= Protocol.BtnRightTrigClick;
            if ((b8 & 0x02) != 0) b |= Protocol.BtnLeftTrigClick;
            if ((b8 & 0x04) != 0) b |= Protocol.BtnR1;
            if ((b8 & 0x08) != 0) b |= Protocol.BtnL1;
            if ((b8 & 0x10) != 0) b |= Protocol.BtnY;
            if ((b8 & 0x20) != 0) b |= Protocol.BtnB;
            if ((b8 & 0x40) != 0) b |= Protocol.BtnX;
            if ((b8 & 0x80) != 0) b |= Protocol.BtnA;

            if ((b9 & 0x01) != 0) b |= Protocol.BtnDpadUp;
            if ((b9 & 0x02) != 0) b |= Protocol.BtnDpadRight;
            if ((b9 & 0x04) != 0) b |= Protocol.BtnDpadLeft;
            if ((b9 & 0x08) != 0) b |= Protocol.BtnDpadDown;
            if ((b9 & 0x10) != 0) b |= Protocol.BtnMenu;
            if ((b9 & 0x20) != 0) b |= Protocol.BtnSteam;
            if ((b9 & 0x40) != 0) b |= Protocol.BtnView;
            if ((b9 & 0x80) != 0) b |= Protocol.BtnL5;

            if ((b10 & 0x01) != 0) b |= Protocol.BtnR5;
            if ((b10 & 0x02) != 0) b |= Protocol.BtnLeftPadClick;
            if ((b10 & 0x04) != 0) b |= Protocol.BtnRightPadClick;
            if ((b10 & 0x08) != 0) b |= Protocol.BtnLeftPadTouch;
            if ((b10 & 0x10) != 0) b |= Protocol.BtnRightPadTouch;
            if ((b10 & 0x20) != 0) b |= Protocol.BtnL3;
            if ((b10 & 0x40) != 0) b |= Protocol.BtnR3;

            if ((b13 & 0x02) != 0) b |= Protocol.BtnL4;
            if ((b13 & 0x04) != 0) b |= Protocol.BtnR4;
            if ((b13 & 0x40) != 0) b |= Protocol.BtnLeftStickTouch;
            if ((b13 & 0x80) != 0) b |= Protocol.BtnRightStickTouch;

            if ((b14 & 0x04) != 0) b |= Protocol.BtnQam;

            st.Buttons = b;

            st.Lpx = ClampI16(BitConverter.ToInt16(data, 16));
            st.Lpy = ClampI16(BitConverter.ToInt16(data, 18));
            st.Rpx = ClampI16(BitConverter.ToInt16(data, 20));
            st.Rpy = ClampI16(BitConverter.ToInt16(data, 22));

            st.Ax = BitConverter.ToInt16(data, 24);
            st.Ay = BitConverter.ToInt16(data, 26);
            st.Az = BitConverter.ToInt16(data, 28);
            st.Gx = BitConverter.ToInt16(data, 30);
            st.Gy = BitConverter.ToInt16(data, 32);
            st.Gz = BitConverter.ToInt16(data, 34);

            st.TrigL = ClampTrigI16(BitConverter.ToUInt16(data, 44));
            st.TrigR = ClampTrigI16(BitConverter.ToUInt16(data, 46));

            st.Lsx = ClampI16(BitConverter.ToInt16(data, 48));
            st.Lsy = ClampI16(BitConverter.ToInt16(data, 50));
            st.Rsx = ClampI16(BitConverter.ToInt16(data, 52));
            st.Rsy = ClampI16(BitConverter.ToInt16(data, 54));

            st.Lpp = ClampU16(BitConverter.ToUInt16(data, 56));
            st.Rpp = ClampU16(BitConverter.ToUInt16(data, 58));
            return true;
        }
    }

    internal static class ExternalX360Detector
    {
        private static readonly Guid GUID_DEVINTERFACE_USB_DEVICE = new Guid("A5DCBF10-6530-11D2-901F-00C04FB951ED");
        private static readonly Guid GUID_DEVINTERFACE_HID = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState14(uint dwUserIndex, out XINPUT_STATE pState);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState910(uint dwUserIndex, out XINPUT_STATE pState);

        private static bool _use910 = false;

        public static int CountXInputSlots()
        {
            int count = 0;
            for (uint i = 0; i < 4; i++)
            {
                try
                {
                    XINPUT_STATE st;
                    uint rc = _use910 ? XInputGetState910(i, out st) : XInputGetState14(i, out st);
                    if (rc == 0) count++;
                }
                catch (DllNotFoundException)
                {
                    if (!_use910)
                    {
                        _use910 = true;
                        i--;
                        continue;
                    }
                    return 0;
                }
                catch
                {
                    return count;
                }
            }
            return count;
        }

        public static bool ReadMergedXInput(out ushort btns, out byte lt, out byte rt, out short lx, out short ly, out short rx, out short ry)
        {
            btns = 0;
            lt = 0;
            rt = 0;
            lx = 0;
            ly = 0;
            rx = 0;
            ry = 0;
            bool any = false;
            for (uint i = 0; i < 4; i++)
            {
                try
                {
                    XINPUT_STATE st;
                    uint rc = _use910 ? XInputGetState910(i, out st) : XInputGetState14(i, out st);
                    if (rc != 0) continue;
                    any = true;
                    btns |= st.Gamepad.wButtons;
                    if (st.Gamepad.bLeftTrigger > lt) lt = st.Gamepad.bLeftTrigger;
                    if (st.Gamepad.bRightTrigger > rt) rt = st.Gamepad.bRightTrigger;
                    if (Math.Abs((int)st.Gamepad.sThumbLX) > Math.Abs((int)lx)) lx = st.Gamepad.sThumbLX;
                    if (Math.Abs((int)st.Gamepad.sThumbLY) > Math.Abs((int)ly)) ly = st.Gamepad.sThumbLY;
                    if (Math.Abs((int)st.Gamepad.sThumbRX) > Math.Abs((int)rx)) rx = st.Gamepad.sThumbRX;
                    if (Math.Abs((int)st.Gamepad.sThumbRY) > Math.Abs((int)ry)) ry = st.Gamepad.sThumbRY;
                }
                catch (DllNotFoundException)
                {
                    if (!_use910)
                    {
                        _use910 = true;
                        i--;
                        continue;
                    }
                    return any;
                }
                catch
                {
                    return any;
                }
            }
            return any;
        }

        private static int CountPresentPaths(Guid ifaceGuid, string needle1, string needle2)
        {
            int count = 0;
            Guid g = ifaceGuid;
            IntPtr hdev = Native.SetupDiGetClassDevsW(
                ref g, IntPtr.Zero, IntPtr.Zero, Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (hdev == Native.INVALID_HANDLE_VALUE || hdev == IntPtr.Zero) return 0;
            try
            {
                Native.SP_DEVICE_INTERFACE_DATA did = new Native.SP_DEVICE_INTERFACE_DATA();
                did.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                for (uint idx = 0; idx < 256; idx++)
                {
                    if (!Native.SetupDiEnumDeviceInterfaces(hdev, IntPtr.Zero, ref g, idx, ref did))
                        break;
                    uint required = 0;
                    Native.SetupDiGetDeviceInterfaceDetailW(hdev, ref did, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    if (required <= 4) continue;
                    IntPtr detail = Marshal.AllocHGlobal((int)required);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        uint ignored;
                        if (!Native.SetupDiGetDeviceInterfaceDetailW(hdev, ref did, detail, required, out ignored, IntPtr.Zero))
                            continue;
                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (string.IsNullOrEmpty(path)) continue;
                        string lower = path.ToLowerInvariant();
                        if ((!string.IsNullOrEmpty(needle1) && lower.Contains(needle1)) ||
                            (!string.IsNullOrEmpty(needle2) && lower.Contains(needle2)))
                            count++;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(hdev);
            }
            return count;
        }

        // Returns true if another app (Apollo, Sunshine, Moonlight, Parsec, or Steam Remote Play)
        // is already exposing a virtual Xbox 360 / Steam Virtual Gamepad beyond our own plugged ViGEm targets.
        public static bool IsExternalVirtualX360Present(int ourPlugged028ECount)
        {
            return IsExternalVirtualX360Present(ourPlugged028ECount, ourPlugged028ECount);
        }

        public static bool IsExternalVirtualX360Present(int ourPlugged028ECount, int ourTotalPluggedViGEmCount)
        {
            try
            {
                int present028EUsb = CountPresentPaths(GUID_DEVINTERFACE_USB_DEVICE, "vid_045e&pid_028e", null);
                if (present028EUsb > ourPlugged028ECount) return true;

                int present028EHid = CountPresentPaths(GUID_DEVINTERFACE_HID, "vid_045e&pid_028e", null);
                if (present028EHid > ourPlugged028ECount) return true;

                int presentSteamVirt = CountPresentPaths(GUID_DEVINTERFACE_HID, "vid_28de&pid_11ff", null);
                if (presentSteamVirt > 0) return true;

                if (CountXInputSlots() > ourTotalPluggedViGEmCount) return true;
            }
            catch { }
            return false;
        }

        // Detects an active Apollo/Sunshine streaming session without relying on its virtual X360 gamepad.
        // Verified on live Apollo: media UDP 47998..48000 and RTSP TCP 48010 Established exist only while streaming.
        public static bool IsApolloSunshineStreamActive()
        {
            try
            {
                IPGlobalProperties ipgp = IPGlobalProperties.GetIPGlobalProperties();
                IPEndPoint[] udpListeners = ipgp.GetActiveUdpListeners();
                for (int i = 0; i < udpListeners.Length; i++)
                {
                    int port = udpListeners[i].Port;
                    if (port >= 47998 && port <= 48000)
                        return true;
                }
                TcpConnectionInformation[] tcpConns = ipgp.GetActiveTcpConnections();
                for (int i = 0; i < tcpConns.Length; i++)
                {
                    TcpConnectionInformation c = tcpConns[i];
                    if (c.State == TcpState.Established && c.LocalEndPoint != null && c.LocalEndPoint.Port == 48010)
                        return true;
                }
            }
            catch { }
            return false;
        }
    }

    internal sealed class ControllerSession : IDisposable
    {
        public const int KeepaliveMs = 120;
        public const long SleepTimeoutMs = 2000;

        public readonly string DeviceId;
        public readonly ControllerKind Kind;
        public readonly DeviceTransport Transport;
        public readonly ViGEmX360 Pad;
        public readonly ProfileRuntime Runtime = new ProfileRuntime();
        public readonly DesktopEmulator Desktop = new DesktopEmulator();
        public readonly object StateLock = new object();
        public readonly object HidOpLock = new object();

        public string DisplayName;
        public string EndpointInfo;
        public ushort HidPid;
        public byte BatteryPct = 255;
        public bool Connected;
        public bool HasRawState;
        public TritonState LastRawState = new TritonState();
        public long LastPacketMs;

        public bool StandaloneDesktop;
        public bool DesktopActiveNow;
        public string AutoMatchedProfileId;

        public bool ExternalFlagFromRemote;
        public bool VigemSuppressedByExternal;
        public IPEndPoint RemoteEndPoint;
        public uint RemoteDeviceId;
        public TritonHidDevice HidDevice;
        public VirtualSteamDeckUsbipDevice VirtualSteamInput;
        public VirtualAuxHidUsbipDevice AuxJoystick;
        public readonly short[] LastAuxAxes = new short[8];
        public ulong LastAuxButtons;
        public string SteamFilterSummary = "";
        public bool HasRawNeptune64;
        public readonly byte[] LastRawNeptune64 = new byte[64];
        public uint VirtualSeq32;

        public uint PrevRawBtns;
        public bool SwitchDown;
        public long SwitchDownMs;
        public bool SwitchFired;
        public uint SuppressMask;
        public uint TapPulseTritonMask;
        public long TapPulseUntilMs;
        public long SecondFlipHapticAtMs;

        public ushort OutBtns;
        public byte OutLt, OutRt;
        public short OutLx, OutLy, OutRx, OutRy;
        public long LastSubmitMs;

        public int PacketCountWindow;
        public int HidHz;
        public long LastRateMs;

        public string ControllerType
        {
            get { return Kind == ControllerKind.SteamDeck ? ControllerTypes.TypeSteamDeck : ControllerTypes.TypeSteamController; }
        }

        public string TransportLabel
        {
            get
            {
                switch (Transport)
                {
                    case DeviceTransport.HidWired: return "Wired USB";
                    case DeviceTransport.HidBle: return "Bluetooth LE";
                    case DeviceTransport.HidWireless: return "Wireless";
                    case DeviceTransport.HidDirectDeck: return "Direct USB";
                    case DeviceTransport.RemoteUdp: return "Remote UDP";
                    default: return "Unknown";
                }
            }
        }

        public ControllerSession(string deviceId, ControllerKind kind, DeviceTransport transport, string displayName, string endpointInfo, ushort hidPid)
        {
            DeviceId = deviceId;
            Kind = kind;
            Transport = transport;
            DisplayName = displayName;
            EndpointInfo = endpointInfo ?? "";
            HidPid = hidPid;
            if (kind == ControllerKind.SteamDeck)
                Pad = new ViGEmX360(ViGEmX360.VidMicrosoft, ViGEmX360.PidSteamDeck, ViGEmX360.FriendlyDeckName);
            else
                Pad = new ViGEmX360(ViGEmX360.VidMicrosoft, ViGEmX360.PidSteamController, ViGEmX360.FriendlyControllerName);
            StandaloneDesktop = true; // Start in Desktop Mode (matching Steam Desktop Layout default)
            DesktopActiveNow = true;
        }

        public void ZeroPad(bool forceDisconnect)
        {
            lock (StateLock)
            {
                OutBtns = 0; OutLt = 0; OutRt = 0;
                OutLx = 0; OutLy = 0; OutRx = 0; OutRy = 0;
                LastSubmitMs = 0;
            }
            if (forceDisconnect)
                Pad.Disconnect();
            else if (Pad.IsPluggedIn)
                Pad.SubmitReport(0, 0, 0, 0, 0, 0, 0);
        }

        public void SubmitX360(ushort btns, byte lt, byte rt, short lx, short ly, short rx, short ry, long nowMs, bool allowPlug, bool suppressed, Action<double> onLatencyUs, long readDoneTicks)
        {
            if (suppressed)
            {
                if (Pad.IsPluggedIn) Pad.Disconnect();
                lock (StateLock)
                {
                    OutBtns = 0; OutLt = 0; OutRt = 0;
                    OutLx = 0; OutLy = 0; OutRx = 0; OutRy = 0;
                }
                return;
            }

            if (allowPlug && !Pad.IsPluggedIn)
                Pad.Connect();

            bool nonZero = (btns != 0 || lt != 0 || rt != 0 || lx != 0 || ly != 0 || rx != 0 || ry != 0);
            lock (StateLock)
            {
                bool changed = (btns != OutBtns || lt != OutLt || rt != OutRt ||
                                lx != OutLx || ly != OutLy || rx != OutRx || ry != OutRy);
                if (!changed && (!nonZero || (nowMs - LastSubmitMs) < KeepaliveMs))
                    return;
                OutBtns = btns; OutLt = lt; OutRt = rt;
                OutLx = lx; OutLy = ly; OutRx = rx; OutRy = ry;
                LastSubmitMs = nowMs;
            }

            if (Pad.IsPluggedIn)
            {
                Pad.SubmitReport(btns, lt, rt, lx, ly, rx, ry);
                if (onLatencyUs != null && readDoneTicks > 0)
                {
                    long doneTicks = Stopwatch.GetTimestamp();
                    double us = (doneTicks - readDoneTicks) * 1000000.0 / Stopwatch.Frequency;
                    if (us >= 0.0 && us < 500000.0)
                        onLatencyUs(us);
                }
            }
        }

        public void ApplyRawToX360(ref TritonState st, long readDoneTicks, long nowMs, ushort suppressXusbMask, bool allowPlug, bool suppressed, Action<double> onLatencyUs)
        {
            short lx, ly, rx, ry;
            Protocol.ApplyRadialDeadzone(st.Lsx, st.Lsy, Protocol.StickDeadzone, out lx, out ly);
            Protocol.ApplyRadialDeadzone(st.Rsx, st.Rsy, Protocol.StickDeadzone, out rx, out ry);
            ushort outBtns = Protocol.MapButtonsToXusb(st.Buttons);
            if (suppressXusbMask != 0)
                outBtns = (ushort)(outBtns & ~suppressXusbMask);
            byte outLt = Protocol.MapTriggerToByte(st.TrigL);
            byte outRt = Protocol.MapTriggerToByte(st.TrigR);
            SubmitX360(outBtns, outLt, outRt, lx, ly, rx, ry, nowMs, allowPlug, suppressed, onLatencyUs, readDoneTicks);
        }

        public void UpdateRate(long nowMs)
        {
            lock (StateLock)
            {
                if (LastRateMs == 0) { LastRateMs = nowMs; return; }
                long elapsed = nowMs - LastRateMs;
                if (elapsed >= 1000)
                {
                    HidHz = (int)Math.Round(PacketCountWindow * 1000.0 / elapsed);
                    PacketCountWindow = 0;
                    LastRateMs = nowMs;
                }
            }
        }

        public ControllerSessionSnapshot BuildSnapshot(SettingsStore settings, ProfileStore profiles, bool steamYielded, bool appFocused)
        {
            ControllerSessionSnapshot s = new ControllerSessionSnapshot();
            s.DeviceId = DeviceId;
            s.Kind = Kind;
            s.ControllerType = ControllerType;
            s.Transport = Transport;
            s.TransportLabel = TransportLabel;
            s.NativeSteamInputActive = (VirtualSteamInput != null && VirtualSteamInput.IsAttached);
            s.AuxJoystickActive = (AuxJoystick != null && AuxJoystick.IsAttached);
            s.AuxJoystickName = AuxJoystick != null ? AuxJoystick.ProductName : "";
            s.SteamYielded = (Transport != DeviceTransport.RemoteUdp) ? steamYielded : s.NativeSteamInputActive;
            s.AppFocused = appFocused;
            string autoId;
            lock (StateLock)
            {
                s.DisplayName = DisplayName;
                s.EndpointInfo = EndpointInfo;
                s.Connected = Connected;
                s.HidPid = HidPid;
                s.BatteryPct = BatteryPct;
                s.VigemPlugged = Pad.IsPluggedIn;
                s.VigemSerial = Pad.Serial;
                s.VigemName = Pad.FriendlyName;
                s.VigemSuppressedByExternal = VigemSuppressedByExternal;
                s.ExternalFlagFromRemote = ExternalFlagFromRemote;
                s.StandaloneDesktop = StandaloneDesktop;
                s.DesktopActiveNow = DesktopActiveNow;
                autoId = AutoMatchedProfileId;
                s.HidHz = HidHz;
                s.HasLiveState = HasRawState;
                s.LiveState = LastRawState;
                s.OutButtons = OutBtns;
                s.OutLt = OutLt;
                s.OutRt = OutRt;
                s.OutLx = OutLx;
                s.OutLy = OutLy;
                s.OutRx = OutRx;
                s.OutRy = OutRy;
                s.OutAuxButtons = LastAuxButtons;
                s.SteamFilterSummary = SteamFilterSummary ?? "";
            }
            string effId = autoId ?? settings.GetProfileForDevice(DeviceId, ControllerType);
            ControllerProfile prof = profiles.GetById(effId);
            s.ActiveProfileId = prof != null ? prof.Id : effId;
            s.ActiveProfileName = prof != null ? prof.Name : "Default";
            s.ActiveActionSetName = Runtime.ActiveSetName;
            s.ActiveActionSetIndex = Runtime.ActiveSetIndex;
            return s;
        }

        public void Dispose()
        {
            try { Runtime.ReleaseAll(); } catch { }
            try { Desktop.ReleaseAll(); } catch { }
            try { if (VirtualSteamInput != null) VirtualSteamInput.Dispose(); } catch { }
            VirtualSteamInput = null;
            try { if (AuxJoystick != null) AuxJoystick.Dispose(); } catch { }
            AuxJoystick = null;
            try { Pad.Dispose(); } catch { }
            lock (HidOpLock)
            {
                try { if (HidDevice != null) HidDevice.Dispose(); } catch { }
                HidDevice = null;
            }
        }
    }
}
