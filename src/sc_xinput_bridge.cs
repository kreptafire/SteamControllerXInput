using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SCXInputBridge
{
    internal static class Native
    {
        public const uint DIGCF_PRESENT = 0x02;
        public const uint DIGCF_DEVICEINTERFACE = 0x10;
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x01;
        public const uint FILE_SHARE_WRITE = 0x02;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const uint ERROR_IO_PENDING = 997;
        public const uint WAIT_OBJECT_0 = 0;

        public const uint IOCTL_VIGEM_PLUGIN_TARGET = (0x2Au << 16) | (2u << 14) | (0x801u << 2);
        public const uint IOCTL_VIGEM_UNPLUG_TARGET = (0x2Au << 16) | (2u << 14) | (0x802u << 2);
        public const uint IOCTL_VIGEM_CHECK_VERSION = (0x2Au << 16) | (2u << 14) | (0x803u << 2);
        public const uint IOCTL_VIGEM_WAIT_DEVICE_READY = (0x2Au << 16) | (2u << 14) | (0x804u << 2);
        public const uint IOCTL_XUSB_SUBMIT_REPORT = (0x2Au << 16) | (2u << 14) | (0xA02u << 2);

        public const uint INPUT_MOUSE = 0;
        public const uint INPUT_KEYBOARD = 1;
        public const uint MOUSEEVENTF_MOVE = 0x0001;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;
        public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        public const uint MOUSEEVENTF_XDOWN = 0x0080;
        public const uint MOUSEEVENTF_XUP = 0x0100;
        public const uint MOUSEEVENTF_WHEEL = 0x0800;
        public const uint XBUTTON1 = 0x0001;
        public const uint XBUTTON2 = 0x0002;

        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        // Virtual Key codes
        public const ushort VK_TAB = 0x09;
        public const ushort VK_RETURN = 0x0D;
        public const ushort VK_ESCAPE = 0x1B;
        public const ushort VK_SPACE = 0x20;
        public const ushort VK_PRIOR = 0x21;  // Page Up
        public const ushort VK_NEXT = 0x22;   // Page Down
        public const ushort VK_LEFT = 0x25;
        public const ushort VK_UP = 0x26;
        public const ushort VK_RIGHT = 0x27;
        public const ushort VK_DOWN = 0x28;
        public const ushort VK_LWIN = 0x5B;
        public const ushort VK_LSHIFT = 0xA0;
        public const ushort VK_LCONTROL = 0xA2;
        public const ushort VK_LMENU = 0xA4;  // Left Alt

        public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);
        public static Guid VIGEM_BUS_GUID = new Guid("96E42B22-F5E9-42F8-B043-ED0F932F014F");

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public uint Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct OVERLAPPED
        {
            public IntPtr Internal;
            public IntPtr InternalHigh;
            public uint Offset;
            public uint OffsetHigh;
            public IntPtr hEvent;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [DllImport("hid.dll", SetLastError = true)]
        public static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool HidD_GetAttributes(IntPtr hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool HidD_GetPreparsedData(IntPtr hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool HidD_SetFeature(IntPtr hidDeviceObject, byte[] reportBuffer, uint reportBufferLength);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevsW(
            ref Guid ClassGuid,
            IntPtr Enumerator,
            IntPtr hwndParent,
            uint Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr DeviceInfoSet,
            IntPtr DeviceInfoData,
            ref Guid InterfaceClassGuid,
            uint MemberIndex,
            ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetupDiGetDeviceInterfaceDetailW(
            IntPtr DeviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData,
            IntPtr DeviceInterfaceDetailData,
            uint DeviceInterfaceDetailDataSize,
            out uint RequiredSize,
            IntPtr DeviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr CreateEventW(
            IntPtr lpEventAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool bManualReset,
            [MarshalAs(UnmanagedType.Bool)] bool bInitialState,
            IntPtr lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ResetEvent(IntPtr hEvent);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ReadFile(
            IntPtr hFile,
            IntPtr lpBuffer,
            uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead,
            ref OVERLAPPED lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool WriteFile(
            IntPtr hFile,
            IntPtr lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            ref OVERLAPPED lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetOverlappedResult(
            IntPtr hFile,
            ref OVERLAPPED lpOverlapped,
            out uint lpNumberOfBytesTransferred,
            [MarshalAs(UnmanagedType.Bool)] bool bWait);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CancelIoEx(IntPtr hFile, ref OVERLAPPED lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeviceIoControl(
            IntPtr hDevice,
            uint dwIoControlCode,
            byte[] lpInBuffer,
            uint nInBufferSize,
            byte[] lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKeyW(uint uCode, uint uMapType);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        public const int SW_SHOWNOACTIVATE = 4;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, System.Text.StringBuilder lpExeName, ref uint lpdwSize);

        public static string GetForegroundProcessExeName()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return "";
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return "";
                IntPtr hProc = OpenProcess(0x1000u, false, pid);
                if (hProc == IntPtr.Zero) return "";
                try
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder(512);
                    uint cap = (uint)sb.Capacity;
                    if (QueryFullProcessImageNameW(hProc, 0, sb, ref cap))
                        return Path.GetFileName(sb.ToString()).ToLowerInvariant();
                }
                finally { CloseHandle(hProc); }
            }
            catch { }
            return "";
        }

        public static void SendMouseMove(int dx, int dy)
        {
            if (dx == 0 && dy == 0) return;
            INPUT[] inp = new INPUT[1];
            inp[0].type = INPUT_MOUSE;
            inp[0].u.mi.dx = dx;
            inp[0].u.mi.dy = dy;
            inp[0].u.mi.dwFlags = MOUSEEVENTF_MOVE;
            SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        // which: 0 = Left, 1 = Right, 2 = Middle, 3 = XButton1, 4 = XButton2
        public static void SendMouseButton(int which, bool down)
        {
            INPUT[] inp = new INPUT[1];
            inp[0].type = INPUT_MOUSE;
            if (which == 0)
                inp[0].u.mi.dwFlags = down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP;
            else if (which == 1)
                inp[0].u.mi.dwFlags = down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP;
            else if (which == 2)
                inp[0].u.mi.dwFlags = down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP;
            else if (which == 3)
            {
                inp[0].u.mi.dwFlags = down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP;
                inp[0].u.mi.mouseData = XBUTTON1;
            }
            else if (which == 4)
            {
                inp[0].u.mi.dwFlags = down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP;
                inp[0].u.mi.mouseData = XBUTTON2;
            }
            SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendMouseWheel(int delta)
        {
            if (delta == 0) return;
            INPUT[] inp = new INPUT[1];
            inp[0].type = INPUT_MOUSE;
            inp[0].u.mi.mouseData = unchecked((uint)delta);
            inp[0].u.mi.dwFlags = MOUSEEVENTF_WHEEL;
            SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendKey(ushort vk, bool down, bool extended)
        {
            INPUT[] inp = new INPUT[1];
            inp[0].type = INPUT_KEYBOARD;
            inp[0].u.ki.wVk = vk;
            inp[0].u.ki.wScan = (ushort)MapVirtualKeyW(vk, 0);
            uint flags = 0;
            if (extended) flags |= KEYEVENTF_EXTENDEDKEY;
            if (!down) flags |= KEYEVENTF_KEYUP;
            inp[0].u.ki.dwFlags = flags;
            SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
        }
    }

    internal static class Protocol
    {
        public const int Port = 41955;

        public const uint MagicPing = 0x53435830;   // "SCX0"
        public const uint MagicLegacy = 0x53435831; // "SCX1" (also ping reply magic)
        public const uint MagicGate = 0x53435832;   // "SCX2"
        public const uint MagicHaptic = 0x53435833; // "SCX3"
        public const uint MagicUnsub = 0x53435834;  // "SCX4"
        public const uint MagicPush = 0x52435331;   // "SCR1"

        public const byte FlagHidConnected = 0x01;
        public const byte FlagSteamYielded = 0x02;
        public const byte FlagVigemPlugged = 0x08;
        public const byte FlagHasStateData = 0x10;

        public const ushort SubFlagAppFocused = 0x0001;

        public const byte GremlinModeDesktop = 5;

        public const ushort ValveVid = 0x28DE;
        public const ushort PidWired = 0x1302;
        public const ushort PidBle = 0x1303;
        public const ushort PidProteus = 0x1304;
        public const ushort PidNereid = 0x1305;
        public const ushort UsagePage = 0xFF00;
        public const ushort Usage = 0x0001;

        public const byte IdState = 0x42;
        public const byte IdBattery = 0x43;
        public const byte IdStateBle = 0x45;
        public const byte IdStateTs = 0x47;
        public const byte IdSetSettings = 0x87;
        public const byte SettingLizardMode = 0x09;
        public const byte SettingImuMode = 0x30;
        public const ushort SettingGyroRawAccel = 0x0008;
        public const ushort SettingGyroRawGyro = 0x0010;
        public const byte IdOutHapticCmd = 0x82;

        // Valve Triton 0x82 MsgHapticCommand side byte (0=Left, 1=Right, 2=Both)
        public const byte HapticSideLeft = 0;
        public const byte HapticSideRight = 1;
        public const byte HapticSideBoth = 2;
        public const byte HapticCmdTick = 1;
        public const byte HapticCmdClick = 2;

        // Triton 32-bit physical button bitmask
        public const uint BtnA = 0x00000001;
        public const uint BtnB = 0x00000002;
        public const uint BtnX = 0x00000004;
        public const uint BtnY = 0x00000008;
        public const uint BtnQam = 0x00000010;
        public const uint BtnR3 = 0x00000020;
        public const uint BtnView = 0x00000040; // Physical hamburger (= Xbox START)
        public const uint BtnR4 = 0x00000080;
        public const uint BtnR5 = 0x00000100;
        public const uint BtnR1 = 0x00000200;
        public const uint BtnDpadDown = 0x00000400;
        public const uint BtnDpadRight = 0x00000800;
        public const uint BtnDpadLeft = 0x00001000;
        public const uint BtnDpadUp = 0x00002000;
        public const uint BtnMenu = 0x00004000; // Physical two-squares (= Xbox BACK)
        public const uint BtnL3 = 0x00008000;
        public const uint BtnSteam = 0x00010000;
        public const uint BtnL4 = 0x00020000;
        public const uint BtnL5 = 0x00040000;
        public const uint BtnL1 = 0x00080000;
        public const uint BtnRightStickTouch = 0x00100000;
        public const uint BtnRightPadTouch = 0x00200000;
        public const uint BtnRightPadClick = 0x00400000;
        public const uint BtnRightTrigClick = 0x00800000;
        public const uint BtnLeftStickTouch = 0x01000000;
        public const uint BtnLeftPadTouch = 0x02000000;
        public const uint BtnLeftPadClick = 0x04000000;
        public const uint BtnLeftTrigClick = 0x08000000;
        public const uint BtnRightGripTouch = 0x10000000;
        public const uint BtnLeftGripTouch = 0x20000000;

        // XUSB button bitmask
        public const ushort XusbDpadUp = 0x0001;
        public const ushort XusbDpadDown = 0x0002;
        public const ushort XusbDpadLeft = 0x0004;
        public const ushort XusbDpadRight = 0x0008;
        public const ushort XusbStart = 0x0010;
        public const ushort XusbBack = 0x0020;
        public const ushort XusbLeftThumb = 0x0040;
        public const ushort XusbRightThumb = 0x0080;
        public const ushort XusbLeftShoulder = 0x0100;
        public const ushort XusbRightShoulder = 0x0200;
        public const ushort XusbA = 0x1000;
        public const ushort XusbB = 0x2000;
        public const ushort XusbX = 0x4000;
        public const ushort XusbY = 0x8000;

        public const float StickDeadzone = 0.12f;

        public static bool IsTritonPid(ushort pid)
        {
            return pid == PidWired || pid == PidBle || pid == PidProteus || pid == PidNereid;
        }

        public static string PidLabel(ushort pid)
        {
            if (pid == PidWired) return "Wired USB";
            if (pid == PidBle) return "Bluetooth LE";
            if (pid == PidProteus) return "Wireless (Proteus)";
            if (pid == PidNereid) return "Wireless (Nereid)";
            return string.Format("0x{0:X4}", pid);
        }

        public static string GremlinModeLabel(byte mode)
        {
            switch (mode)
            {
                case 0: return "Flight";
                case 1: return "VR UI";
                case 2: return "On Foot";
                case 3: return "Interact / PIT";
                case 4: return "Standby";
                case 5: return "Desktop (SC unfocused)";
                default: return string.Format("Mode {0}", mode);
            }
        }

        public static void ApplyRadialDeadzone(short rawX, short rawY, float dz, out short outX, out short outY)
        {
            float fx = rawX / 32768.0f;
            float fy = rawY / 32768.0f;
            float mag = (float)Math.Sqrt(fx * fx + fy * fy);
            if (mag <= dz || mag <= 0.0f)
            {
                outX = 0;
                outY = 0;
                return;
            }
            float scaled = (mag - dz) / (1.0f - dz);
            if (scaled > 1.0f) scaled = 1.0f;
            float k = scaled / mag;
            int ix = (int)Math.Round(fx * k * 32767.0f);
            int iy = (int)Math.Round(fy * k * 32767.0f);
            if (ix < -32767) ix = -32767; else if (ix > 32767) ix = 32767;
            if (iy < -32767) iy = -32767; else if (iy > 32767) iy = 32767;
            outX = (short)ix;
            outY = (short)iy;
        }

        public static ushort MapButtonsToXusb(uint btns)
        {
            ushort xb = 0;
            if ((btns & BtnDpadUp) != 0) xb |= XusbDpadUp;
            if ((btns & BtnDpadDown) != 0) xb |= XusbDpadDown;
            if ((btns & BtnDpadLeft) != 0) xb |= XusbDpadLeft;
            if ((btns & BtnDpadRight) != 0) xb |= XusbDpadRight;
            if ((btns & BtnView) != 0) xb |= XusbStart;
            if ((btns & BtnMenu) != 0) xb |= XusbBack;
            if ((btns & BtnL3) != 0) xb |= XusbLeftThumb;
            if ((btns & BtnR3) != 0) xb |= XusbRightThumb;
            if ((btns & BtnL1) != 0) xb |= XusbLeftShoulder;
            if ((btns & BtnR1) != 0) xb |= XusbRightShoulder;
            if ((btns & BtnA) != 0) xb |= XusbA;
            if ((btns & BtnB) != 0) xb |= XusbB;
            if ((btns & BtnX) != 0) xb |= XusbX;
            if ((btns & BtnY) != 0) xb |= XusbY;
            return xb;
        }

        public static byte MapTriggerToByte(short raw)
        {
            if (raw <= 0) return 0;
            int v = (int)Math.Round((raw / 32767.0f) * 255.0f);
            if (v < 0) return 0;
            if (v > 255) return 255;
            return (byte)v;
        }
    }

    internal struct TritonState
    {
        public byte ReportId;
        public byte Seq;
        public uint Buttons;
        public short TrigL;
        public short TrigR;
        public short Lsx;
        public short Lsy;
        public short Rsx;
        public short Rsy;
        public short Lpx;
        public short Lpy;
        public ushort Lpp;
        public short Rpx;
        public short Rpy;
        public ushort Rpp;
        public uint ImuTs;
        public short Ax, Ay, Az;
        public short Gx, Gy, Gz;
    }

    internal sealed class TritonSlotInfo
    {
        public string Path;
        public ushort Pid;
        public int InLen;
        public int OutLen;
        public int FeatLen;
    }

    internal sealed class TritonHidDevice : IDisposable
    {
        public readonly TritonSlotInfo Info;
        private IntPtr _handle = Native.INVALID_HANDLE_VALUE;
        private IntPtr _readEv = IntPtr.Zero;
        private IntPtr _writeEv = IntPtr.Zero;
        private readonly byte[] _inBuf;
        private readonly GCHandle _inPin;
        private readonly IntPtr _inPtr;
        private readonly byte[] _outBuf;
        private readonly GCHandle _outPin;
        private readonly IntPtr _outPtr;
        private readonly byte[] _featBuf;

        public TritonHidDevice(TritonSlotInfo info)
        {
            Info = info;
            int inLen = Math.Max(54, info.InLen);
            int outLen = Math.Max(64, info.OutLen);
            int featLen = Math.Max(64, info.FeatLen);
            _inBuf = new byte[inLen];
            _inPin = GCHandle.Alloc(_inBuf, GCHandleType.Pinned);
            _inPtr = _inPin.AddrOfPinnedObject();
            _outBuf = new byte[outLen];
            _outPin = GCHandle.Alloc(_outBuf, GCHandleType.Pinned);
            _outPtr = _outPin.AddrOfPinnedObject();
            _featBuf = new byte[featLen];
        }

        public static TritonSlotInfo[] FindDevices()
        {
            var list = new List<TritonSlotInfo>();
            Guid hidGuid;
            Native.HidD_GetHidGuid(out hidGuid);
            IntPtr devInfo = Native.SetupDiGetClassDevsW(
                ref hidGuid, IntPtr.Zero, IntPtr.Zero, Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (devInfo == Native.INVALID_HANDLE_VALUE || devInfo == IntPtr.Zero)
                return list.ToArray();

            try
            {
                Native.SP_DEVICE_INTERFACE_DATA did = new Native.SP_DEVICE_INTERFACE_DATA();
                did.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                int detailCbSize = IntPtr.Size == 8 ? 8 : 6;
                uint idx = 0;
                while (Native.SetupDiEnumDeviceInterfaces(devInfo, IntPtr.Zero, ref hidGuid, idx, ref did))
                {
                    idx++;
                    uint req = 0;
                    Native.SetupDiGetDeviceInterfaceDetailW(devInfo, ref did, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req <= 4) continue;

                    IntPtr detail = Marshal.AllocHGlobal((int)req);
                    try
                    {
                        Marshal.WriteInt32(detail, detailCbSize);
                        uint ignored;
                        if (!Native.SetupDiGetDeviceInterfaceDetailW(devInfo, ref did, detail, req, out ignored, IntPtr.Zero))
                            continue;
                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (string.IsNullOrEmpty(path) || path.IndexOf("vid_28de", StringComparison.OrdinalIgnoreCase) < 0)
                            continue;

                        IntPtr h = Native.CreateFileW(
                            path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                            IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
                        if (h == Native.INVALID_HANDLE_VALUE || h == IntPtr.Zero)
                            continue;
                        try
                        {
                            Native.HIDD_ATTRIBUTES attr = new Native.HIDD_ATTRIBUTES();
                            attr.Size = (uint)Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
                            if (!Native.HidD_GetAttributes(h, ref attr)) continue;
                            if (attr.VendorID != Protocol.ValveVid || !Protocol.IsTritonPid(attr.ProductID)) continue;

                            IntPtr ppd;
                            if (!Native.HidD_GetPreparsedData(h, out ppd)) continue;
                            try
                            {
                                Native.HIDP_CAPS caps;
                                if (Native.HidP_GetCaps(ppd, out caps) < 0) continue;
                                if (caps.UsagePage == Protocol.UsagePage && caps.Usage == Protocol.Usage)
                                {
                                    list.Add(new TritonSlotInfo
                                    {
                                        Path = path,
                                        Pid = attr.ProductID,
                                        InLen = caps.InputReportByteLength,
                                        OutLen = caps.OutputReportByteLength,
                                        FeatLen = caps.FeatureReportByteLength
                                    });
                                }
                            }
                            finally
                            {
                                Native.HidD_FreePreparsedData(ppd);
                            }
                        }
                        finally
                        {
                            Native.CloseHandle(h);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(devInfo);
            }
            return list.ToArray();
        }

        public bool Open()
        {
            IntPtr h = Native.CreateFileW(
                Info.Path,
                Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero,
                Native.OPEN_EXISTING,
                Native.FILE_FLAG_OVERLAPPED,
                IntPtr.Zero);
            if (h == Native.INVALID_HANDLE_VALUE || h == IntPtr.Zero)
                return false;
            _handle = h;
            _readEv = Native.CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
            _writeEv = Native.CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
            return true;
        }

        public int ReadPacket(uint timeoutMs, out byte[] buffer)
        {
            buffer = _inBuf;
            if (_handle == Native.INVALID_HANDLE_VALUE || _handle == IntPtr.Zero)
                return -1;

            Native.ResetEvent(_readEv);
            Native.OVERLAPPED ov = new Native.OVERLAPPED();
            ov.hEvent = _readEv;
            uint transferred = 0;

            bool ok = Native.ReadFile(_handle, _inPtr, (uint)_inBuf.Length, out transferred, ref ov);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == Native.ERROR_IO_PENDING)
                {
                    uint w = Native.WaitForSingleObject(_readEv, timeoutMs);
                    if (w == Native.WAIT_OBJECT_0)
                    {
                        ok = Native.GetOverlappedResult(_handle, ref ov, out transferred, false);
                        if (!ok) return -1;
                        return (int)transferred;
                    }
                    Native.CancelIoEx(_handle, ref ov);
                    bool okC = Native.GetOverlappedResult(_handle, ref ov, out transferred, true);
                    if (okC && transferred > 0)
                        return (int)transferred;
                    return 0;
                }
                return -1;
            }
            return (int)transferred;
        }

        public bool WriteOutput(byte[] payload, int length, uint timeoutMs)
        {
            if (_handle == Native.INVALID_HANDLE_VALUE || _handle == IntPtr.Zero)
                return false;
            Array.Clear(_outBuf, 0, _outBuf.Length);
            int n = Math.Min(length, _outBuf.Length);
            Buffer.BlockCopy(payload, 0, _outBuf, 0, n);

            Native.ResetEvent(_writeEv);
            Native.OVERLAPPED ov = new Native.OVERLAPPED();
            ov.hEvent = _writeEv;
            uint transferred = 0;

            bool ok = Native.WriteFile(_handle, _outPtr, (uint)_outBuf.Length, out transferred, ref ov);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == Native.ERROR_IO_PENDING)
                {
                    uint w = Native.WaitForSingleObject(_writeEv, timeoutMs);
                    if (w == Native.WAIT_OBJECT_0)
                    {
                        ok = Native.GetOverlappedResult(_handle, ref ov, out transferred, false);
                    }
                    else
                    {
                        Native.CancelIoEx(_handle, ref ov);
                        Native.GetOverlappedResult(_handle, ref ov, out transferred, true);
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }
            return ok;
        }

        public bool SendMaintenance(bool enableImu)
        {
            if (_handle == Native.INVALID_HANDLE_VALUE || _handle == IntPtr.Zero)
                return false;
            Array.Clear(_featBuf, 0, _featBuf.Length);
            _featBuf[0] = 0x01;
            _featBuf[1] = Protocol.IdSetSettings;
            if (enableImu)
            {
                _featBuf[2] = 0x06;
                _featBuf[3] = Protocol.SettingLizardMode;
                _featBuf[4] = 0x00;
                _featBuf[5] = 0x00;
                _featBuf[6] = Protocol.SettingImuMode;
                ushort imuVal = (ushort)(Protocol.SettingGyroRawAccel | Protocol.SettingGyroRawGyro);
                _featBuf[7] = (byte)(imuVal & 0xFF);
                _featBuf[8] = (byte)((imuVal >> 8) & 0xFF);
            }
            else
            {
                _featBuf[2] = 0x03;
                _featBuf[3] = Protocol.SettingLizardMode;
                _featBuf[4] = 0x00;
                _featBuf[5] = 0x00;
            }
            return Native.HidD_SetFeature(_handle, _featBuf, (uint)_featBuf.Length);
        }

        public bool SendHapticClick(byte side, byte cmd, byte gainU8)
        {
            byte[] p = new byte[] { Protocol.IdOutHapticCmd, side, cmd, gainU8 };
            return WriteOutput(p, p.Length, 40);
        }

        public static bool ParsePacket(byte[] data, int len, out TritonState st, out byte batteryPct)
        {
            st = new TritonState();
            batteryPct = 255;
            if (data == null || len <= 0) return false;
            byte rid = data[0];
            if (rid == Protocol.IdBattery)
            {
                if (len >= 2)
                {
                    int pct = data[len >= 13 ? 12 : 1];
                    if (pct >= 1 && pct <= 100)
                        batteryPct = (byte)pct;
                }
                return false;
            }
            if ((rid == Protocol.IdState || rid == Protocol.IdStateBle) && len >= 46)
            {
                st.ReportId = rid;
                st.Seq = data[1];
                st.Buttons = BitConverter.ToUInt32(data, 2);
                st.TrigL = BitConverter.ToInt16(data, 6);
                st.TrigR = BitConverter.ToInt16(data, 8);
                st.Lsx = BitConverter.ToInt16(data, 10);
                st.Lsy = BitConverter.ToInt16(data, 12);
                st.Rsx = BitConverter.ToInt16(data, 14);
                st.Rsy = BitConverter.ToInt16(data, 16);
                st.Lpx = BitConverter.ToInt16(data, 18);
                st.Lpy = BitConverter.ToInt16(data, 20);
                st.Lpp = BitConverter.ToUInt16(data, 22);
                st.Rpx = BitConverter.ToInt16(data, 24);
                st.Rpy = BitConverter.ToInt16(data, 26);
                st.Rpp = BitConverter.ToUInt16(data, 28);
                st.ImuTs = BitConverter.ToUInt32(data, 30);
                st.Ax = BitConverter.ToInt16(data, 34);
                st.Ay = BitConverter.ToInt16(data, 36);
                st.Az = BitConverter.ToInt16(data, 38);
                st.Gx = BitConverter.ToInt16(data, 40);
                st.Gy = BitConverter.ToInt16(data, 42);
                st.Gz = BitConverter.ToInt16(data, 44);
                return true;
            }
            if (rid == Protocol.IdStateTs && len >= 46)
            {
                st.ReportId = rid;
                st.Seq = data[1];
                st.Buttons = BitConverter.ToUInt32(data, 2);
                st.TrigL = BitConverter.ToInt16(data, 6);
                st.TrigR = BitConverter.ToInt16(data, 8);
                st.Lsx = BitConverter.ToInt16(data, 10);
                st.Lsy = BitConverter.ToInt16(data, 12);
                st.Rsx = BitConverter.ToInt16(data, 14);
                st.Rsy = BitConverter.ToInt16(data, 16);
                st.Lpx = BitConverter.ToInt16(data, 20);
                st.Lpy = BitConverter.ToInt16(data, 22);
                st.Lpp = BitConverter.ToUInt16(data, 24);
                st.Rpx = BitConverter.ToInt16(data, 26);
                st.Rpy = BitConverter.ToInt16(data, 28);
                st.Rpp = BitConverter.ToUInt16(data, 30);
                st.ImuTs = BitConverter.ToUInt16(data, 32);
                st.Ax = BitConverter.ToInt16(data, 34);
                st.Ay = BitConverter.ToInt16(data, 36);
                st.Az = BitConverter.ToInt16(data, 38);
                st.Gx = BitConverter.ToInt16(data, 40);
                st.Gy = BitConverter.ToInt16(data, 42);
                st.Gz = BitConverter.ToInt16(data, 44);
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            IntPtr h = _handle;
            _handle = Native.INVALID_HANDLE_VALUE;
            if (h != Native.INVALID_HANDLE_VALUE && h != IntPtr.Zero)
            {
                try { Native.CloseHandle(h); } catch { }
            }
            if (_readEv != IntPtr.Zero)
            {
                try { Native.CloseHandle(_readEv); } catch { }
                _readEv = IntPtr.Zero;
            }
            if (_writeEv != IntPtr.Zero)
            {
                try { Native.CloseHandle(_writeEv); } catch { }
                _writeEv = IntPtr.Zero;
            }
            if (_inPin.IsAllocated) _inPin.Free();
            if (_outPin.IsAllocated) _outPin.Free();
        }
    }

    internal sealed class ViGEmX360 : IDisposable
    {
        public const string FriendlyControllerName = "Steam Controller (Xinput)";

        private readonly object _ioLock = new object();
        private IntPtr _handle = Native.INVALID_HANDLE_VALUE;
        private uint _serial = 0;
        private readonly byte[] _reportBuf = new byte[20];

        public uint Serial { get { lock (_ioLock) return _serial; } }
        public bool IsPluggedIn { get { lock (_ioLock) return _handle != Native.INVALID_HANDLE_VALUE && _handle != IntPtr.Zero && _serial != 0; } }

        public static bool IsBusPresent()
        {
            return !string.IsNullOrEmpty(FindBusPath());
        }

        public static void EnsureControllerLabel()
        {
            try
            {
                const string keyPath = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_045E&PID_028E";
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath))
                {
                    if (key != null)
                        key.SetValue("OEMName", FriendlyControllerName, RegistryValueKind.String);
                }
            }
            catch { }
        }

        private static string FindBusPath()
        {
            Guid guid = Native.VIGEM_BUS_GUID;
            IntPtr hdev = Native.SetupDiGetClassDevsW(
                ref guid, IntPtr.Zero, IntPtr.Zero, Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (hdev == Native.INVALID_HANDLE_VALUE || hdev == IntPtr.Zero)
                return null;
            try
            {
                Native.SP_DEVICE_INTERFACE_DATA did = new Native.SP_DEVICE_INTERFACE_DATA();
                did.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                if (!Native.SetupDiEnumDeviceInterfaces(hdev, IntPtr.Zero, ref guid, 0, ref did))
                    return null;

                uint required = 0;
                Native.SetupDiGetDeviceInterfaceDetailW(hdev, ref did, IntPtr.Zero, 0, out required, IntPtr.Zero);
                if (required <= 4) return null;

                IntPtr detail = Marshal.AllocHGlobal((int)required);
                try
                {
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    uint ignored;
                    if (!Native.SetupDiGetDeviceInterfaceDetailW(hdev, ref did, detail, required, out ignored, IntPtr.Zero))
                        return null;
                    return Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                }
                finally
                {
                    Marshal.FreeHGlobal(detail);
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(hdev);
            }
        }

        private bool IoctlUnlocked(uint code, byte[] payload)
        {
            if (_handle == Native.INVALID_HANDLE_VALUE || _handle == IntPtr.Zero)
                return false;
            uint returned;
            return Native.DeviceIoControl(_handle, code, payload, (uint)payload.Length, null, 0, out returned, IntPtr.Zero);
        }

        public bool Connect()
        {
            EnsureControllerLabel();
            lock (_ioLock)
            {
                if (_handle != Native.INVALID_HANDLE_VALUE && _handle != IntPtr.Zero && _serial != 0)
                    return true;

                DisconnectUnlocked();

                string path = FindBusPath();
                if (string.IsNullOrEmpty(path)) return false;

                _handle = Native.CreateFileW(
                    path,
                    Native.GENERIC_READ | Native.GENERIC_WRITE,
                    Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    Native.OPEN_EXISTING,
                    0,
                    IntPtr.Zero);
                if (_handle == Native.INVALID_HANDLE_VALUE || _handle == IntPtr.Zero)
                    return false;

                byte[] ver = new byte[8];
                Buffer.BlockCopy(BitConverter.GetBytes((uint)8), 0, ver, 0, 4);
                Buffer.BlockCopy(BitConverter.GetBytes((uint)0x0001), 0, ver, 4, 4);
                if (!IoctlUnlocked(Native.IOCTL_VIGEM_CHECK_VERSION, ver))
                {
                    DisconnectUnlocked();
                    return false;
                }

                for (uint slot = 1; slot <= 4; slot++)
                {
                    byte[] plugin = new byte[16];
                    Buffer.BlockCopy(BitConverter.GetBytes((uint)16), 0, plugin, 0, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(slot), 0, plugin, 4, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes((uint)0), 0, plugin, 8, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes((ushort)0x045E), 0, plugin, 12, 2);
                    Buffer.BlockCopy(BitConverter.GetBytes((ushort)0x028E), 0, plugin, 14, 2);
                    if (IoctlUnlocked(Native.IOCTL_VIGEM_PLUGIN_TARGET, plugin))
                    {
                        _serial = slot;
                        byte[] wait = new byte[8];
                        Buffer.BlockCopy(BitConverter.GetBytes((uint)8), 0, wait, 0, 4);
                        Buffer.BlockCopy(BitConverter.GetBytes(slot), 0, wait, 4, 4);
                        IoctlUnlocked(Native.IOCTL_VIGEM_WAIT_DEVICE_READY, wait);
                        SubmitReportUnlocked(0, 0, 0, 0, 0, 0, 0);
                        return true;
                    }
                }

                DisconnectUnlocked();
                return false;
            }
        }

        public bool Reconnect()
        {
            return Connect();
        }

        private bool SubmitReportUnlocked(ushort buttons, byte lt, byte rt, short lx, short ly, short rx, short ry)
        {
            if (_handle == Native.INVALID_HANDLE_VALUE || _handle == IntPtr.Zero || _serial == 0)
                return false;
            Buffer.BlockCopy(BitConverter.GetBytes((uint)20), 0, _reportBuf, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(_serial), 0, _reportBuf, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(buttons), 0, _reportBuf, 8, 2);
            _reportBuf[10] = lt;
            _reportBuf[11] = rt;
            Buffer.BlockCopy(BitConverter.GetBytes(lx), 0, _reportBuf, 12, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(ly), 0, _reportBuf, 14, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(rx), 0, _reportBuf, 16, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(ry), 0, _reportBuf, 18, 2);
            return IoctlUnlocked(Native.IOCTL_XUSB_SUBMIT_REPORT, _reportBuf);
        }

        public bool SubmitReport(ushort buttons, byte lt, byte rt, short lx, short ly, short rx, short ry)
        {
            lock (_ioLock)
            {
                return SubmitReportUnlocked(buttons, lt, rt, lx, ly, rx, ry);
            }
        }

        private void DisconnectUnlocked()
        {
            IntPtr h = _handle;
            uint ser = _serial;
            if (h != Native.INVALID_HANDLE_VALUE && h != IntPtr.Zero && ser != 0)
            {
                try
                {
                    SubmitReportUnlocked(0, 0, 0, 0, 0, 0, 0);
                    byte[] unplug = new byte[8];
                    Buffer.BlockCopy(BitConverter.GetBytes((uint)8), 0, unplug, 0, 4);
                    Buffer.BlockCopy(BitConverter.GetBytes(ser), 0, unplug, 4, 4);
                    IoctlUnlocked(Native.IOCTL_VIGEM_UNPLUG_TARGET, unplug);
                }
                catch { }
            }
            _serial = 0;
            _handle = Native.INVALID_HANDLE_VALUE;
            if (h != Native.INVALID_HANDLE_VALUE && h != IntPtr.Zero)
            {
                try { Native.CloseHandle(h); } catch { }
            }
        }

        public void Disconnect()
        {
            lock (_ioLock)
            {
                DisconnectUnlocked();
            }
        }

        public void Dispose()
        {
            Disconnect();
        }
    }

    internal enum FrictionPreset { Low = 0, Medium = 1, High = 2 }
    internal enum ScrollMode { Circular = 0, Vertical = 1 }
    internal enum DesktopSwitchBinding
    {
        HoldHamburger = 0,
        HoldView = 1,
        HoldSteam = 2,
        HoldQam = 3,
        ChordSteamHamburger = 4,
        ChordQamHamburger = 5,
        ChordBackStart = 6,
        ChordL4R4 = 7,
        Disabled = 8
    }

    internal static class SwitchMeta
    {
        public static readonly DesktopSwitchBinding[] All = new DesktopSwitchBinding[]
        {
            DesktopSwitchBinding.HoldHamburger,
            DesktopSwitchBinding.HoldView,
            DesktopSwitchBinding.HoldSteam,
            DesktopSwitchBinding.HoldQam,
            DesktopSwitchBinding.ChordSteamHamburger,
            DesktopSwitchBinding.ChordQamHamburger,
            DesktopSwitchBinding.ChordBackStart,
            DesktopSwitchBinding.ChordL4R4,
            DesktopSwitchBinding.Disabled
        };

        public static string Label(DesktopSwitchBinding b)
        {
            switch (b)
            {
                case DesktopSwitchBinding.HoldHamburger: return "Hold Hamburger (☰)";
                case DesktopSwitchBinding.HoldView: return "Hold Back (⧉)";
                case DesktopSwitchBinding.HoldSteam: return "Hold STEAM";
                case DesktopSwitchBinding.HoldQam: return "Hold QAM (•••)";
                case DesktopSwitchBinding.ChordSteamHamburger: return "STEAM + ☰ (Chord)";
                case DesktopSwitchBinding.ChordQamHamburger: return "QAM + ☰ (Chord)";
                case DesktopSwitchBinding.ChordBackStart: return "Back + Start (Chord)";
                case DesktopSwitchBinding.ChordL4R4: return "L4 + R4 (Chord)";
                default: return "Disabled (Tray Only)";
            }
        }

        public static bool IsHold(DesktopSwitchBinding b)
        {
            return b <= DesktopSwitchBinding.HoldQam;
        }

        public static uint ButtonMask(DesktopSwitchBinding b)
        {
            switch (b)
            {
                case DesktopSwitchBinding.HoldHamburger: return Protocol.BtnView;
                case DesktopSwitchBinding.HoldView: return Protocol.BtnMenu;
                case DesktopSwitchBinding.HoldSteam: return Protocol.BtnSteam;
                case DesktopSwitchBinding.HoldQam: return Protocol.BtnQam;
                case DesktopSwitchBinding.ChordSteamHamburger: return Protocol.BtnSteam | Protocol.BtnView;
                case DesktopSwitchBinding.ChordQamHamburger: return Protocol.BtnQam | Protocol.BtnView;
                case DesktopSwitchBinding.ChordBackStart: return Protocol.BtnMenu | Protocol.BtnView;
                case DesktopSwitchBinding.ChordL4R4: return Protocol.BtnL4 | Protocol.BtnR4;
                default: return 0;
            }
        }

        public static ushort HoldXusbMask(DesktopSwitchBinding b)
        {
            if (b == DesktopSwitchBinding.HoldHamburger) return Protocol.XusbStart;
            if (b == DesktopSwitchBinding.HoldView) return Protocol.XusbBack;
            return 0;
        }

        public static ushort HoldDesktopVk(DesktopSwitchBinding b)
        {
            if (b == DesktopSwitchBinding.HoldHamburger) return Native.VK_ESCAPE;
            if (b == DesktopSwitchBinding.HoldView) return Native.VK_TAB;
            return 0;
        }

        public static ushort TritonMaskToXusb(uint tritonMask)
        {
            ushort m = 0;
            if ((tritonMask & Protocol.BtnView) != 0) m |= Protocol.XusbStart;
            if ((tritonMask & Protocol.BtnMenu) != 0) m |= Protocol.XusbBack;
            return m;
        }
    }

    internal sealed class SettingsStore
    {
        private readonly string _path;
        private readonly object _lock = new object();

        public bool YieldToSteam { get; private set; }
        public bool StandaloneDesktop { get; private set; }
        public bool TrackballEnabled { get; private set; }
        public FrictionPreset TrackballFriction { get; private set; }
        public bool TrackpadHaptics { get; private set; }
        public double TrackpadSensitivity { get; private set; }
        public ScrollMode LeftPadScrollMode { get; private set; }
        public DesktopSwitchBinding DesktopSwitch { get; private set; }
        public int DesktopSwitchHoldMs { get; private set; }
        public bool ShowModeToasts { get; private set; }
        public string ActiveProfileId { get; private set; }
        public bool AutoSwitchProfiles { get; private set; }

        public SettingsStore(string _ignoredExeDir)
        {
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SteamControllerXInput");
            try { Directory.CreateDirectory(appData); } catch { }
            _path = Path.Combine(appData, "settings.ini");
            YieldToSteam = true;
            // Always start in Controller Mode (never persist Desktop mode across restarts/sleep)
            StandaloneDesktop = false;
            TrackballEnabled = true;
            TrackballFriction = FrictionPreset.Medium;
            TrackpadHaptics = true;
            TrackpadSensitivity = 1.0;
            LeftPadScrollMode = ScrollMode.Circular;
            DesktopSwitch = DesktopSwitchBinding.HoldHamburger;
            DesktopSwitchHoldMs = 850;
            ShowModeToasts = true;
            ActiveProfileId = "builtin_steam_desktop";
            AutoSwitchProfiles = true;
            Load();
        }

        public void Load()
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(_path)) return;
                    foreach (string rawLine in File.ReadAllLines(_path))
                    {
                        string line = rawLine.Trim();
                        if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        string val = line.Substring(eq + 1).Trim();
                        if (key.Equals("YieldToSteam", StringComparison.OrdinalIgnoreCase))
                            YieldToSteam = ParseBool(val);
                        // StandaloneProfile / DesktopTrackpadMouse intentionally ignored so startup is always Controller Mode
                        else if (key.Equals("TrackballEnabled", StringComparison.OrdinalIgnoreCase))
                            TrackballEnabled = ParseBool(val);
                        else if (key.Equals("TrackballFriction", StringComparison.OrdinalIgnoreCase))
                        {
                            if (val.Equals("Low", StringComparison.OrdinalIgnoreCase)) TrackballFriction = FrictionPreset.Low;
                            else if (val.Equals("High", StringComparison.OrdinalIgnoreCase)) TrackballFriction = FrictionPreset.High;
                            else TrackballFriction = FrictionPreset.Medium;
                        }
                        else if (key.Equals("TrackpadHaptics", StringComparison.OrdinalIgnoreCase))
                            TrackpadHaptics = ParseBool(val);
                        else if (key.Equals("TrackpadSensitivity", StringComparison.OrdinalIgnoreCase))
                        {
                            double d;
                            if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                                TrackpadSensitivity = Math.Max(0.4, Math.Min(2.5, d));
                        }
                        else if (key.Equals("LeftPadScrollMode", StringComparison.OrdinalIgnoreCase))
                            LeftPadScrollMode = val.Equals("Vertical", StringComparison.OrdinalIgnoreCase) ? ScrollMode.Vertical : ScrollMode.Circular;
                        else if (key.Equals("DesktopSwitch", StringComparison.OrdinalIgnoreCase))
                        {
                            DesktopSwitchBinding parsed;
                            if (Enum.TryParse(val, true, out parsed))
                                DesktopSwitch = parsed;
                        }
                        else if (key.Equals("DesktopSwitchHoldMs", StringComparison.OrdinalIgnoreCase))
                        {
                            int ms;
                            if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out ms))
                                DesktopSwitchHoldMs = Math.Max(300, Math.Min(2500, ms));
                        }
                        else if (key.Equals("ShowModeToasts", StringComparison.OrdinalIgnoreCase))
                            ShowModeToasts = ParseBool(val);
                        else if (key.Equals("ActiveProfileId", StringComparison.OrdinalIgnoreCase))
                            ActiveProfileId = val;
                        else if (key.Equals("AutoSwitchProfiles", StringComparison.OrdinalIgnoreCase))
                            AutoSwitchProfiles = ParseBool(val);
                    }
                }
                catch { }
            }
        }

        private static bool ParseBool(string val)
        {
            return val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public void Save()
        {
            lock (_lock)
            {
                try
                {
                    string[] lines = new string[]
                    {
                        "YieldToSteam=" + (YieldToSteam ? "1" : "0"),
                        "TrackballEnabled=" + (TrackballEnabled ? "1" : "0"),
                        "TrackballFriction=" + TrackballFriction.ToString(),
                        "TrackpadHaptics=" + (TrackpadHaptics ? "1" : "0"),
                        "TrackpadSensitivity=" + TrackpadSensitivity.ToString("0.00", CultureInfo.InvariantCulture),
                        "LeftPadScrollMode=" + LeftPadScrollMode.ToString(),
                        "DesktopSwitch=" + DesktopSwitch.ToString(),
                        "DesktopSwitchHoldMs=" + DesktopSwitchHoldMs.ToString(CultureInfo.InvariantCulture),
                        "ShowModeToasts=" + (ShowModeToasts ? "1" : "0"),
                        "ActiveProfileId=" + (ActiveProfileId ?? "builtin_default"),
                        "AutoSwitchProfiles=" + (AutoSwitchProfiles ? "1" : "0")
                    };
                    File.WriteAllLines(_path, lines);
                }
                catch { }
            }
        }

        public void SetYieldToSteam(bool v) { lock (_lock) { YieldToSteam = v; } Save(); }
        public void SetStandaloneDesktop(bool v) { lock (_lock) { StandaloneDesktop = v; } }
        public void SetTrackballEnabled(bool v) { lock (_lock) { TrackballEnabled = v; } Save(); }
        public void SetTrackballFriction(FrictionPreset v) { lock (_lock) { TrackballFriction = v; } Save(); }
        public void SetTrackpadHaptics(bool v) { lock (_lock) { TrackpadHaptics = v; } Save(); }
        public void SetTrackpadSensitivity(double v) { lock (_lock) { TrackpadSensitivity = v; } Save(); }
        public void SetLeftPadScrollMode(ScrollMode v) { lock (_lock) { LeftPadScrollMode = v; } Save(); }
        public void SetDesktopSwitch(DesktopSwitchBinding v) { lock (_lock) { DesktopSwitch = v; } Save(); }
        public void SetDesktopSwitchHoldMs(int ms) { lock (_lock) { DesktopSwitchHoldMs = Math.Max(300, Math.Min(2500, ms)); } Save(); }
        public void SetShowModeToasts(bool v) { lock (_lock) { ShowModeToasts = v; } Save(); }
        public void SetActiveProfileId(string id) { lock (_lock) { ActiveProfileId = string.IsNullOrEmpty(id) ? "builtin_steam_desktop" : id; } Save(); }
        public void SetAutoSwitchProfiles(bool v) { lock (_lock) { AutoSwitchProfiles = v; } Save(); }
    }

    internal struct HapticEvent
    {
        public bool Fire;
        public byte Side;
        public byte Cmd;
        public sbyte GainDb;
    }

    // Exact C# port of _TrackballMouse from steam_controller_triton.py
    internal sealed class TrackballPhysics
    {
        private const double LpfCutoffHz = 22.0;
        private const double JitterDeadzonePx = 0.55;
        private const double MinLaunchVel = 220.0;
        private const double MaxVel = 3400.0;
        private const double StopVel = 25.0;
        private const double HapticStepPx = 72.0;
        private const double HapticMinIntervalSec = 0.055;

        private struct Sample { public double T, Dx, Dy; }

        private double _vx, _vy;
        private double _filtVx, _filtVy;
        private bool _touchDown;
        private readonly List<Sample> _samples = new List<Sample>(32);
        private double _distAccum;
        private double _lastHapticT;
        private bool _hasLastT;
        private double _lastT;

        public bool IsCoasting { get { return Math.Sqrt(_vx * _vx + _vy * _vy) > 0.0; } }

        public void Reset()
        {
            _vx = 0; _vy = 0;
            _filtVx = 0; _filtVy = 0;
            _touchDown = false;
            _samples.Clear();
            _distAccum = 0;
            _hasLastT = false;
        }

        public void StopSpin()
        {
            _vx = 0; _vy = 0;
            _samples.Clear();
        }

        public void Update(
            double nowSec,
            bool touching,
            double dxPx,
            double dyPx,
            bool trackballEnabled,
            FrictionPreset frictionPreset,
            bool hapticsEnabled,
            out double outDx,
            out double outDy,
            out HapticEvent haptic)
        {
            outDx = 0; outDy = 0;
            haptic = new HapticEvent();

            double dt = _hasLastT ? (nowSec - _lastT) : 0.004;
            if (dt < 0.001) dt = 0.001;
            else if (dt > 0.03) dt = 0.03;
            _lastT = nowSec;
            _hasLastT = true;

            double viscous = 4.2, linearDecel = 240.0;
            if (frictionPreset == FrictionPreset.Low) { viscous = 2.2; linearDecel = 120.0; }
            else if (frictionPreset == FrictionPreset.High) { viscous = 7.5; linearDecel = 420.0; }

            if (touching)
            {
                if (!_touchDown)
                {
                    if (Math.Sqrt(_vx * _vx + _vy * _vy) > 250.0 && hapticsEnabled)
                    {
                        haptic = new HapticEvent { Fire = true, Side = Protocol.HapticSideRight, Cmd = Protocol.HapticCmdTick, GainDb = -10 };
                        _lastHapticT = nowSec;
                    }
                    _vx = 0; _vy = 0;
                    _filtVx = 0; _filtVy = 0;
                    _samples.Clear();
                    _distAccum = 0;
                    _touchDown = true;
                    return;
                }

                double rawVx = dxPx / dt;
                double rawVy = dyPx / dt;
                double alpha = 1.0 - Math.Exp(-2.0 * Math.PI * LpfCutoffHz * dt);
                _filtVx += alpha * (rawVx - _filtVx);
                _filtVy += alpha * (rawVy - _filtVy);
                double odx = _filtVx * dt;
                double ody = _filtVy * dt;
                double mag = Math.Sqrt(odx * odx + ody * ody);
                if (mag < JitterDeadzonePx)
                {
                    odx = 0; ody = 0; mag = 0;
                }

                _samples.Add(new Sample { T = nowSec, Dx = odx, Dy = ody });
                double cutoff = nowSec - 0.060;
                while (_samples.Count > 0 && (_samples.Count > 32 || _samples[0].T < cutoff))
                    _samples.RemoveAt(0);

                _distAccum += mag;
                if (_distAccum >= HapticStepPx)
                {
                    _distAccum = _distAccum % HapticStepPx;
                    if (hapticsEnabled && (nowSec - _lastHapticT) >= HapticMinIntervalSec)
                    {
                        haptic = new HapticEvent { Fire = true, Side = Protocol.HapticSideRight, Cmd = Protocol.HapticCmdTick, GainDb = -12 };
                        _lastHapticT = nowSec;
                    }
                }
                outDx = odx; outDy = ody;
                return;
            }

            if (_touchDown)
            {
                _touchDown = false;
                if (trackballEnabled && _samples.Count > 0)
                {
                    double winStart = nowSec - 0.050;
                    double winEnd = nowSec - 0.006; // reject final 6ms liftoff snap
                    int count = 0;
                    double sumDx = 0, sumDy = 0, firstT = 0, lastT = 0;
                    for (int i = 0; i < _samples.Count; i++)
                    {
                        Sample s = _samples[i];
                        if (s.T >= winStart && s.T <= winEnd)
                        {
                            if (count == 0) firstT = s.T;
                            lastT = s.T;
                            sumDx += s.Dx; sumDy += s.Dy;
                            count++;
                        }
                    }
                    if (count < 2)
                    {
                        count = 0; sumDx = 0; sumDy = 0;
                        for (int i = 0; i < _samples.Count; i++)
                        {
                            Sample s = _samples[i];
                            if (s.T >= winStart)
                            {
                                if (count == 0) firstT = s.T;
                                lastT = s.T;
                                sumDx += s.Dx; sumDy += s.Dy;
                                count++;
                            }
                        }
                    }
                    if (count >= 2)
                    {
                        double span = Math.Max(0.012, lastT - firstT);
                        double lvx = sumDx / span;
                        double lvy = sumDy / span;
                        double speed = Math.Sqrt(lvx * lvx + lvy * lvy);
                        if (speed >= MinLaunchVel)
                        {
                            if (speed > MaxVel)
                            {
                                double sc = MaxVel / speed;
                                lvx *= sc; lvy *= sc;
                            }
                            _vx = lvx; _vy = lvy;
                        }
                        else { _vx = 0; _vy = 0; }
                    }
                    else { _vx = 0; _vy = 0; }
                }
                else { _vx = 0; _vy = 0; }
                _samples.Clear();
                return;
            }

            double spd = Math.Sqrt(_vx * _vx + _vy * _vy);
            if (spd > 0.0)
            {
                double stepX = _vx * dt;
                double stepY = _vy * dt;
                double newSpd = spd * Math.Exp(-viscous * dt) - linearDecel * dt;
                if (newSpd <= StopVel)
                {
                    _vx = 0; _vy = 0;
                }
                else
                {
                    double sc = newSpd / spd;
                    _vx *= sc; _vy *= sc;
                }

                _distAccum += Math.Sqrt(stepX * stepX + stepY * stepY);
                if (_distAccum >= HapticStepPx)
                {
                    _distAccum = _distAccum % HapticStepPx;
                    if (hapticsEnabled && (nowSec - _lastHapticT) >= HapticMinIntervalSec)
                    {
                        double frac = Math.Min(1.0, spd / 1200.0);
                        sbyte gain = (sbyte)Math.Round(-15.0 + 3.0 * frac);
                        haptic = new HapticEvent { Fire = true, Side = Protocol.HapticSideRight, Cmd = Protocol.HapticCmdTick, GainDb = gain };
                        _lastHapticT = nowSec;
                    }
                }
                outDx = stepX; outDy = stepY;
            }
        }
    }

    // Valve Desktop Configuration (lifted from desktop_neptune.vdf)
    internal sealed class DesktopEmulator
    {
        private const double BaseTrackpadSens = 760.0;
        private const double RightStickPxPerSec = 1200.0;
        private const short TriggerThreshold = 14745; // ~45% pull
        private const double CircularRadPerNotch = 0.61; // ~35 deg per notch

        public readonly TrackballPhysics Trackball = new TrackballPhysics();
        private bool _prevR, _prevL;
        private double _lastRx, _lastRy, _lastLy, _lastAng;
        private bool _hasLastAng;
        private double _accX, _accY, _accScroll;
        private bool _hasLastT;
        private double _lastT;
        private bool _prevTrigR, _prevTrigL;
        private bool _lmb, _rmb, _mmb;
        private readonly Dictionary<ushort, bool> _keys = new Dictionary<ushort, bool>();
        private readonly List<Tuple<long, ushort, bool>> _pulses = new List<Tuple<long, ushort, bool>>();

        private void SetMouse(int which, bool down)
        {
            if (which == 0) { if (_lmb != down) { Native.SendMouseButton(0, down); _lmb = down; } }
            else if (which == 1) { if (_rmb != down) { Native.SendMouseButton(1, down); _rmb = down; } }
            else { if (_mmb != down) { Native.SendMouseButton(2, down); _mmb = down; } }
        }

        private void SetKey(ushort vk, bool down, bool extended)
        {
            bool cur;
            if (_keys.TryGetValue(vk, out cur) && cur == down) return;
            _keys[vk] = down;
            Native.SendKey(vk, down, extended);
        }

        public void PulseKey(ushort vk, bool extended, long nowMs, int durationMs)
        {
            SetKey(vk, true, extended);
            _pulses.Add(Tuple.Create(nowMs + durationMs, vk, extended));
        }

        public void TickPulses(long nowMs)
        {
            for (int i = _pulses.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _pulses[i].Item1)
                {
                    SetKey(_pulses[i].Item2, false, _pulses[i].Item3);
                    _pulses.RemoveAt(i);
                }
            }
        }

        private void EmitMove(double dx, double dy)
        {
            _accX += dx;
            _accY += dy;
            int ix = (int)_accX;
            int iy = (int)_accY;
            if (ix != 0 || iy != 0)
            {
                _accX -= ix;
                _accY -= iy;
                Native.SendMouseMove(ix, iy);
            }
        }

        public void ReleaseAll()
        {
            _pulses.Clear();
            SetMouse(0, false);
            SetMouse(1, false);
            SetMouse(2, false);
            foreach (var kv in new List<KeyValuePair<ushort, bool>>(_keys))
            {
                if (kv.Value)
                {
                    bool ext = (kv.Key == Native.VK_UP || kv.Key == Native.VK_DOWN ||
                                kv.Key == Native.VK_LEFT || kv.Key == Native.VK_RIGHT ||
                                kv.Key == Native.VK_PRIOR || kv.Key == Native.VK_NEXT ||
                                kv.Key == Native.VK_LWIN);
                    Native.SendKey(kv.Key, false, ext);
                }
            }
            _keys.Clear();
            _prevR = false; _prevL = false; _hasLastAng = false;
            _prevTrigR = false; _prevTrigL = false;
            _accX = 0; _accY = 0; _accScroll = 0;
            _hasLastT = false;
            Trackball.Reset();
        }

        public void TickCoasting(double nowSec, SettingsStore settings, Action<HapticEvent> onHaptic)
        {
            if (!Trackball.IsCoasting) return;
            double dx, dy;
            HapticEvent hap;
            Trackball.Update(nowSec, false, 0, 0, settings.TrackballEnabled, settings.TrackballFriction, settings.TrackpadHaptics, out dx, out dy, out hap);
            if (hap.Fire && onHaptic != null) onHaptic(hap);
            EmitMove(dx, dy);
        }

        public void Process(ref TritonState st, uint prevBtns, double nowSec, long nowMs, SettingsStore settings, Action<HapticEvent> onHaptic)
        {
            TickPulses(nowMs);
            double dt = _hasLastT ? (nowSec - _lastT) : 0.004;
            if (dt < 0.001) dt = 0.001;
            else if (dt > 0.03) dt = 0.03;
            _lastT = nowSec;
            _hasLastT = true;

            double sens = settings.TrackpadSensitivity;
            uint btns = st.Buttons;
            uint pressed = btns & ~prevBtns;

            // Right Trackpad: Trackball Mouse + Click = Left Mouse Button
            if ((pressed & Protocol.BtnRightPadClick) != 0)
                Trackball.StopSpin();

            bool rpTouch = (btns & Protocol.BtnRightPadTouch) != 0;
            double rdxPx = 0, rdyPx = 0;
            double curRx = st.Rpx / 32768.0;
            double curRy = st.Rpy / 32768.0;
            if (rpTouch)
            {
                if (_prevR)
                {
                    rdxPx = (curRx - _lastRx) * BaseTrackpadSens * sens;
                    rdyPx = -(curRy - _lastRy) * BaseTrackpadSens * sens;
                }
                _lastRx = curRx;
                _lastRy = curRy;
            }
            _prevR = rpTouch;

            double tbDx, tbDy;
            HapticEvent tbHap;
            Trackball.Update(nowSec, rpTouch, rdxPx, rdyPx, settings.TrackballEnabled, settings.TrackballFriction, settings.TrackpadHaptics, out tbDx, out tbDy, out tbHap);
            if (tbHap.Fire && onHaptic != null) onHaptic(tbHap);

            // Right Stick: joystick_mouse (quadratic curve)
            short rsx, rsy;
            Protocol.ApplyRadialDeadzone(st.Rsx, st.Rsy, Protocol.StickDeadzone, out rsx, out rsy);
            double frx = rsx / 32767.0;
            double fry = rsy / 32767.0;
            double stickDx = frx * (0.35 + 0.65 * Math.Abs(frx)) * RightStickPxPerSec * sens * dt;
            double stickDy = -fry * (0.35 + 0.65 * Math.Abs(fry)) * RightStickPxPerSec * sens * dt;
            EmitMove(tbDx + stickDx, tbDy + stickDy);

            // Left Trackpad: Circular (Steam default spiral wheel) or Vertical scroll + Click = Middle Click
            bool lpTouch = (btns & Protocol.BtnLeftPadTouch) != 0;
            double curLx = st.Lpx / 32768.0;
            double curLy = st.Lpy / 32768.0;
            if (lpTouch)
            {
                if (settings.LeftPadScrollMode == ScrollMode.Circular)
                {
                    double rad = Math.Sqrt(curLx * curLx + curLy * curLy);
                    if (rad > 0.15)
                    {
                        double ang = Math.Atan2(curLy, curLx);
                        if (_hasLastAng)
                        {
                            double da = ang - _lastAng;
                            while (da > Math.PI) da -= 2.0 * Math.PI;
                            while (da < -Math.PI) da += 2.0 * Math.PI;
                            // Clockwise (da < 0) = Scroll Up (+), CCW = Scroll Down (-)
                            _accScroll += (-da) / CircularRadPerNotch;
                        }
                        _lastAng = ang;
                        _hasLastAng = true;
                    }
                    else
                    {
                        _hasLastAng = false;
                    }
                }
                else
                {
                    if (_prevL)
                        _accScroll += (curLy - _lastLy) * 10.0;
                    _lastLy = curLy;
                }
            }
            else
            {
                _hasLastAng = false;
            }
            _prevL = lpTouch;

            bool scrolled = false;
            while (_accScroll >= 1.0) { _accScroll -= 1.0; Native.SendMouseWheel(120); scrolled = true; }
            while (_accScroll <= -1.0) { _accScroll += 1.0; Native.SendMouseWheel(-120); scrolled = true; }
            if (scrolled && settings.TrackpadHaptics && onHaptic != null)
                onHaptic(new HapticEvent { Fire = true, Side = Protocol.HapticSideLeft, Cmd = Protocol.HapticCmdTick, GainDb = -10 });

            // Triggers (with haptic click) + Pad/R3 mouse clicks
            bool trigR = st.TrigR >= TriggerThreshold || (btns & Protocol.BtnRightTrigClick) != 0;
            bool trigL = st.TrigL >= TriggerThreshold || (btns & Protocol.BtnLeftTrigClick) != 0;
            if (settings.TrackpadHaptics && onHaptic != null)
            {
                if (trigR && !_prevTrigR) onHaptic(new HapticEvent { Fire = true, Side = Protocol.HapticSideRight, Cmd = Protocol.HapticCmdClick, GainDb = -8 });
                if (trigL && !_prevTrigL) onHaptic(new HapticEvent { Fire = true, Side = Protocol.HapticSideLeft, Cmd = Protocol.HapticCmdClick, GainDb = -8 });
            }
            _prevTrigR = trigR;
            _prevTrigL = trigL;

            bool lmb = trigR || (btns & (Protocol.BtnRightPadClick | Protocol.BtnR3)) != 0;
            bool rmb = trigL;
            bool mmb = (btns & Protocol.BtnLeftPadClick) != 0;
            SetMouse(0, lmb);
            SetMouse(1, rmb);
            SetMouse(2, mmb);

            // Left Stick + D-Pad -> Arrow Keys (extended)
            short lsx, lsy;
            Protocol.ApplyRadialDeadzone(st.Lsx, st.Lsy, Protocol.StickDeadzone, out lsx, out lsy);
            SetKey(Native.VK_UP, (btns & Protocol.BtnDpadUp) != 0 || lsy > 14745, true);
            SetKey(Native.VK_DOWN, (btns & Protocol.BtnDpadDown) != 0 || lsy < -14745, true);
            SetKey(Native.VK_LEFT, (btns & Protocol.BtnDpadLeft) != 0 || lsx < -14745, true);
            SetKey(Native.VK_RIGHT, (btns & Protocol.BtnDpadRight) != 0 || lsx > 14745, true);

            // Face Buttons, Bumpers, Back Grips, Menu (from desktop_neptune.vdf)
            SetKey(Native.VK_RETURN, (btns & Protocol.BtnA) != 0, false);
            SetKey(Native.VK_ESCAPE, (btns & Protocol.BtnB) != 0, false);
            SetKey(Native.VK_SPACE, (btns & Protocol.BtnY) != 0, false);
            SetKey(Native.VK_LCONTROL, (btns & Protocol.BtnL1) != 0, false);
            SetKey(Native.VK_LMENU, (btns & Protocol.BtnR1) != 0, false);
            SetKey(Native.VK_LSHIFT, (btns & Protocol.BtnL4) != 0, false);
            SetKey(Native.VK_LWIN, (btns & Protocol.BtnL5) != 0, true);
            SetKey(Native.VK_PRIOR, (btns & Protocol.BtnR4) != 0, true);
            SetKey(Native.VK_NEXT, (btns & Protocol.BtnR5) != 0, true);
            SetKey(Native.VK_TAB, (btns & Protocol.BtnMenu) != 0, false);
        }
    }

    internal struct StatsSnapshot
    {
        public bool HidConnected;
        public ushort HidPid;
        public int BatteryPct;
        public bool VigemPlugged;
        public uint VigemSerial;
        public bool SteamRunning;
        public bool SteamYielded;
        public bool StandaloneDesktop;
        public bool DesktopActiveNow;
        public bool GremlinConnected;
        public bool AppFocused;
        public byte GremlinMode;
        public string ActiveProfileName;
        public string ActiveActionSetName;
        public ushort OutButtons;
        public byte OutLt, OutRt;
        public short OutLx, OutLy, OutRx, OutRy;
        public int HidHz;
        public int UdpPps;
        public long SeqGaps;
        public double LatAvgUs;
        public double LatP95Us;
        public double LatMaxUs;
    }

    internal struct ToastMessage
    {
        public string Title;
        public string Subtitle;
        public Color Accent;
    }

    internal sealed class DriverEngine : IDisposable
    {
        private const int WatchdogMs = 350;
        private const int GremlinTimeoutMs = 450;
        private const int KeepaliveMs = 120;
        private const int MaintIntervalMs = 2500;
        private const int StatusHeartbeatMs = 200;
        private const long HidSleepTimeoutMs = 2000;

        public readonly SettingsStore Settings;
        public readonly ProfileStore Profiles = new ProfileStore();
        private readonly ProfileRuntime _profileRuntime = new ProfileRuntime();
        private volatile string _autoMatchedProfileId = null;

        public string ActiveActionSetName { get { return _profileRuntime.ActiveSetName; } }
        public int ActiveActionSetIndex { get { return _profileRuntime.ActiveSetIndex; } }

        public void SelectActionSet(ControllerProfile profile, int idx)
        {
            _profileRuntime.SelectActionSetByIndex(profile, idx);
        }

        public void ClearAutoProfileOverride()
        {
            _autoMatchedProfileId = null;
        }

        private void SyncDesktopActionSet(bool desktop)
        {
            string effId = _autoMatchedProfileId ?? Settings.ActiveProfileId;
            ControllerProfile p = Profiles.GetById(effId);
            if (p != null)
            {
                if (!_profileRuntime.SelectActionSetByName(p, desktop ? "Desktop" : "Gamepad"))
                {
                    if (desktop)
                    {
                        ControllerProfile desk = Profiles.GetDesktopProfile();
                        _profileRuntime.SelectActionSetByName(desk, "Desktop");
                    }
                    else
                    {
                        _profileRuntime.SelectActionSetByIndex(p, 0);
                    }
                }
            }
        }
        private readonly ViGEmX360 _pad = new ViGEmX360();
        private readonly DesktopEmulator _desktop = new DesktopEmulator();
        private readonly object _stateLock = new object();
        private readonly object _subLock = new object();
        private readonly object _toastLock = new object();
        private readonly Queue<ToastMessage> _toasts = new Queue<ToastMessage>();

        private volatile bool _running = false;
        private Thread _udpThread;
        private Thread _hidThread;
        private Thread _watchThread;
        private UdpClient _udp;

        private IPEndPoint _subEp = null;
        private long _lastSubMs = -10000;
        private ushort _subFlags = 0;
        private byte _gremlinMode = 4;
        private ushort _lastClientSeq = 0;

        private volatile bool _hidConnected = false;
        private ushort _hidPid = 0;
        private byte _batteryPct = 255;
        private volatile bool _steamRunning = false;
        private volatile bool _steamYielded = false;
        private volatile bool _desktopActiveNow = false;
        private volatile bool _testIsolate = false;
        private bool _hasRawState = false;
        private TritonState _lastRawState = new TritonState();

        private TritonHidDevice _activeHid = null;
        private readonly object _hidOpLock = new object();

        private uint _prevRawBtns = 0;
        private bool _switchDown = false;
        private long _switchDownMs = 0;
        private bool _switchFired = false;
        private uint _suppressMask = 0;
        private uint _tapPulseTritonMask = 0;
        private long _tapPulseUntilMs = 0;
        private long _secondFlipHapticAtMs = 0;
        private long _lastHidPacketMs = 0;

        private ushort _outBtns = 0;
        private byte _outLt = 0, _outRt = 0;
        private short _outLx = 0, _outLy = 0, _outRx = 0, _outRy = 0;
        private long _lastSubmitMs = 0;
        private long _lastLegacyMs = 0;
        private bool _legacyNonZero = false;

        // Metrics
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        private int _hidCountWindow = 0;
        private int _udpCountWindow = 0;
        private int _hidHz = 0;
        private int _udpPps = 0;
        private long _lastRateMs = 0;
        private long _seqGaps = 0;
        private bool _hasLastSeq = false;
        private byte _lastSeq = 0;

        private readonly double[] _latRing = new double[256];
        private int _latIdx = 0;
        private int _latCount = 0;
        private double _latAvgUs = 0.0;
        private double _latP95Us = 0.0;
        private double _latMaxUs = 0.0;

        private readonly byte[] _pushBuf = new byte[54];

        public DriverEngine(SettingsStore settings)
        {
            Settings = settings;
        }

        public bool Start()
        {
            ViGEmX360.EnsureControllerLabel();
            // Verify ViGEmBus driver is installed without plugging a phantom Xbox 360 controller while sleeping/off
            if (!ViGEmX360.IsBusPresent())
                return false;

            _udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, Protocol.Port));
            _udp.Client.ReceiveTimeout = 50;

            _running = true;
            _lastRateMs = _sw.ElapsedMilliseconds;

            _watchThread = new Thread(WatcherLoop) { IsBackground = true, Name = "SC_SteamWatcher" };
            _udpThread = new Thread(UdpLoop) { IsBackground = true, Name = "SC_UdpLoop" };
            _hidThread = new Thread(HidLoop) { IsBackground = true, Name = "SC_HidLoop" };

            _watchThread.Start();
            _udpThread.Start();
            _hidThread.Start();
            return true;
        }

        public void EnqueueToast(string title, string subtitle, Color accent)
        {
            if (!Settings.ShowModeToasts) return;
            lock (_toastLock)
            {
                while (_toasts.Count >= 4) _toasts.Dequeue();
                _toasts.Enqueue(new ToastMessage { Title = title, Subtitle = subtitle, Accent = accent });
            }
        }

        public bool TryDequeueToast(out ToastMessage msg)
        {
            lock (_toastLock)
            {
                if (_toasts.Count > 0)
                {
                    msg = _toasts.Dequeue();
                    return true;
                }
            }
            msg = new ToastMessage();
            return false;
        }

        public void SetStandaloneMode(bool desktop, bool showToast)
        {
            bool changed = Settings.StandaloneDesktop != desktop;
            Settings.SetStandaloneDesktop(desktop);
            SyncDesktopActionSet(desktop);
            if (changed)
            {
                if (desktop) ZeroPad(false);
                else _desktop.ReleaseAll();
                if (showToast) ShowModeToast(desktop);
            }
        }

        private void ShowModeToast(bool desktop)
        {
            if (desktop)
            {
                EnqueueToast(
                    "Desktop Mode",
                    "Mouse + Trackball  •  " + SwitchMeta.Label(Settings.DesktopSwitch),
                    Color.FromArgb(120, 92, 245));
            }
            else
            {
                EnqueueToast(
                    "Controller Mode",
                    "Steam Controller (Xinput)  •  Xbox 360",
                    Color.FromArgb(32, 168, 92));
            }
        }

        private void OnProfileActionSetChanged(string newSetName)
        {
            if (string.IsNullOrEmpty(newSetName)) return;
            bool isDesk = string.Equals(newSetName, "Desktop", StringComparison.OrdinalIgnoreCase);
            bool isPad = string.Equals(newSetName, "Gamepad", StringComparison.OrdinalIgnoreCase);
            if (isDesk || isPad)
            {
                Settings.SetStandaloneDesktop(isDesk);
                _desktopActiveNow = isDesk;
                if (isDesk) ZeroPad(true);
                FireHaptic(new HapticEvent { Fire = true, Side = Protocol.HapticSideBoth, Cmd = Protocol.HapticCmdClick, GainDb = -6 });
                _secondFlipHapticAtMs = _sw.ElapsedMilliseconds + 90;
                ShowModeToast(isDesk);
            }
            else
            {
                EnqueueToast("Action Set: " + newSetName, "Profile: " + Profiles.GetById(_autoMatchedProfileId ?? Settings.ActiveProfileId).Name, Color.FromArgb(26, 159, 255));
            }
        }

        private void FlipStandaloneMode(long nowMs)
        {
            bool nextDesk = !Settings.StandaloneDesktop;
            Settings.SetStandaloneDesktop(nextDesk);
            _desktopActiveNow = nextDesk;
            _desktop.ReleaseAll();
            ZeroPad(true);
            SyncDesktopActionSet(nextDesk);
            FireHaptic(new HapticEvent { Fire = true, Side = Protocol.HapticSideBoth, Cmd = Protocol.HapticCmdClick, GainDb = -6 });
            _secondFlipHapticAtMs = nowMs + 90;
            ShowModeToast(nextDesk);
        }

        private byte CurrentFlags(bool hasState)
        {
            byte f = 0;
            if (_hidConnected) f |= Protocol.FlagHidConnected;
            if (_steamYielded) f |= Protocol.FlagSteamYielded;
            if (_pad.IsPluggedIn) f |= Protocol.FlagVigemPlugged;
            if (hasState) f |= Protocol.FlagHasStateData;
            return f;
        }

        private void FireHaptic(HapticEvent hap)
        {
            if (!hap.Fire || _steamYielded) return;
            lock (_hidOpLock)
            {
                if (_activeHid != null)
                    _activeHid.SendHapticClick(hap.Side, hap.Cmd, unchecked((byte)hap.GainDb));
            }
        }

        public void SetTestIsolate(bool on)
        {
            _testIsolate = on;
            if (on)
            {
                _desktop.ReleaseAll();
                _desktopActiveNow = false;
                ZeroPad(false);
            }
        }

        public bool TryGetRawState(out TritonState st)
        {
            lock (_stateLock)
            {
                st = _lastRawState;
                return _hasRawState;
            }
        }

        public void TriggerTestHaptic(byte side, byte cmd, sbyte gainDb)
        {
            FireHaptic(new HapticEvent { Fire = true, Side = side, Cmd = cmd, GainDb = gainDb });
        }

        public StatsSnapshot GetStats()
        {
            long nowMs = _sw.ElapsedMilliseconds;
            StatsSnapshot s = new StatsSnapshot();
            lock (_stateLock)
            {
                s.HidConnected = _hidConnected;
                s.HidPid = _hidPid;
                s.BatteryPct = _batteryPct;
                s.VigemPlugged = _pad.IsPluggedIn;
                s.VigemSerial = _pad.Serial;
                s.SteamRunning = _steamRunning;
                s.SteamYielded = _steamYielded;
                s.StandaloneDesktop = Settings.StandaloneDesktop;
                s.DesktopActiveNow = _desktopActiveNow;
                s.OutButtons = _outBtns;
                s.OutLt = _outLt;
                s.OutRt = _outRt;
                s.OutLx = _outLx;
                s.OutLy = _outLy;
                s.OutRx = _outRx;
                s.OutRy = _outRy;
                s.HidHz = _hidHz;
                s.UdpPps = _udpPps;
                s.SeqGaps = _seqGaps;
                s.LatAvgUs = _latAvgUs;
                s.LatP95Us = _latP95Us;
                s.LatMaxUs = _latMaxUs;
            }
            lock (_subLock)
            {
                s.GremlinConnected = _subEp != null && (nowMs - _lastSubMs) <= GremlinTimeoutMs;
                s.GremlinMode = _gremlinMode;
                s.AppFocused = s.GremlinConnected && ((_subFlags & Protocol.SubFlagAppFocused) != 0);
            }
            string effId = _autoMatchedProfileId ?? Settings.ActiveProfileId;
            s.ActiveProfileName = _desktopActiveNow ? "Desktop (Steam Default)" : Profiles.GetById(effId).Name;
            s.ActiveActionSetName = _profileRuntime.ActiveSetName;
            return s;
        }

        private void RecordLatencyUs(double us)
        {
            lock (_stateLock)
            {
                _latRing[_latIdx] = us;
                _latIdx = (_latIdx + 1) & 255;
                if (_latCount < 256) _latCount++;
                if (us > _latMaxUs) _latMaxUs = us;
            }
        }

        private void RefreshRateMetrics(long nowMs)
        {
            if (nowMs - _lastRateMs < 1000) return;
            lock (_stateLock)
            {
                double dtSec = Math.Max(0.25, (nowMs - _lastRateMs) / 1000.0);
                _hidHz = (int)Math.Round(_hidCountWindow / dtSec);
                _udpPps = (int)Math.Round(_udpCountWindow / dtSec);
                _hidCountWindow = 0;
                _udpCountWindow = 0;
                _lastRateMs = nowMs;

                if (_latCount > 0)
                {
                    double[] tmp = new double[_latCount];
                    double sum = 0.0;
                    for (int i = 0; i < _latCount; i++)
                    {
                        double v = _latRing[i];
                        tmp[i] = v;
                        sum += v;
                    }
                    Array.Sort(tmp);
                    _latAvgUs = sum / _latCount;
                    int p95Idx = Math.Min(_latCount - 1, (int)(_latCount * 0.95));
                    _latP95Us = tmp[p95Idx];
                }
            }
        }

        private void ZeroPad(bool force)
        {
            lock (_stateLock)
            {
                if (!force && _outBtns == 0 && _outLt == 0 && _outRt == 0 &&
                    _outLx == 0 && _outLy == 0 && _outRx == 0 && _outRy == 0)
                    return;
                _outBtns = 0; _outLt = 0; _outRt = 0;
                _outLx = 0; _outLy = 0; _outRx = 0; _outRy = 0;
                _lastSubmitMs = _sw.ElapsedMilliseconds;
            }
            _pad.SubmitReport(0, 0, 0, 0, 0, 0, 0);
        }

        private void WatcherLoop()
        {
            bool prevYielded = _steamYielded;
            while (_running)
            {
                bool steamUp = false;
                try { var ps = Process.GetProcessesByName("steam"); steamUp = ps != null && ps.Length > 0; } catch { }

                _steamRunning = steamUp;
                bool wantYield = steamUp && Settings.YieldToSteam;
                _steamYielded = wantYield;

                if (wantYield != prevYielded)
                {
                    prevYielded = wantYield;
                    if (wantYield)
                        EnqueueToast("Yielded to Steam", "Driver paused while Steam is open", Color.FromArgb(215, 140, 32));
                    else if (_hidConnected)
                    {
                        Profiles.ReloadSteamDesktopIfChanged(false);
                        EnqueueToast("Resumed from Steam", "Steam Controller (Xinput) active", Color.FromArgb(32, 168, 92));
                    }
                }

                if (wantYield)
                {
                    ZeroPad(false);
                    _desktop.ReleaseAll();
                    _desktopActiveNow = false;
                    if (_pad.IsPluggedIn)
                        _pad.Disconnect();
                }
                else
                {
                    // Only expose virtual Xbox 360 in Windows Game Controllers while the physical controller is awake
                    bool wantPad = _hidConnected;
                    if (wantPad && !_pad.IsPluggedIn)
                        _pad.Connect();
                    else if (!wantPad && _pad.IsPluggedIn)
                    {
                        ZeroPad(false);
                        _pad.Disconnect();
                    }

                    // Per-app profile auto-switching (does not override external UDP focused apps like Gremlin)
                    if (_hidConnected && Settings.AutoSwitchProfiles)
                    {
                        string fgExe = Native.GetForegroundProcessExeName();
                        ControllerProfile match = Profiles.FindByAppExe(fgExe);
                        string nextAuto = match != null ? match.Id : null;
                        if (!string.Equals(nextAuto, _autoMatchedProfileId, StringComparison.OrdinalIgnoreCase))
                        {
                            _autoMatchedProfileId = nextAuto;
                            ControllerProfile nowP = Profiles.GetById(nextAuto ?? Settings.ActiveProfileId);
                            EnqueueToast("Profile: " + nowP.Name, match != null ? ("Auto-switched for " + fgExe) : "Restored default profile", Color.FromArgb(56, 189, 248));
                        }
                    }
                    else if (_autoMatchedProfileId != null)
                    {
                        _autoMatchedProfileId = null;
                    }
                }

                RefreshRateMetrics(_sw.ElapsedMilliseconds);
                Thread.Sleep(500);
            }
        }

        private void PushStatusHeartbeat()
        {
            IPEndPoint ep;
            ushort echo;
            lock (_subLock)
            {
                if (_subEp == null) return;
                ep = _subEp;
                echo = _lastClientSeq;
            }
            Array.Clear(_pushBuf, 0, _pushBuf.Length);
            Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicPush), 0, _pushBuf, 0, 4);
            _pushBuf[4] = CurrentFlags(false);
            _pushBuf[5] = 0; _pushBuf[6] = 0; _pushBuf[7] = _batteryPct;
            Buffer.BlockCopy(BitConverter.GetBytes(echo), 0, _pushBuf, 52, 2);
            try { _udp.Send(_pushBuf, _pushBuf.Length, ep); lock (_stateLock) { _udpCountWindow++; } } catch { }
        }

        private void PushState(ref TritonState st)
        {
            IPEndPoint ep;
            ushort echo;
            long nowMs = _sw.ElapsedMilliseconds;
            lock (_subLock)
            {
                if (_subEp == null || (nowMs - _lastSubMs) > GremlinTimeoutMs) return;
                ep = _subEp;
                echo = _lastClientSeq;
            }

            Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicPush), 0, _pushBuf, 0, 4);
            _pushBuf[4] = CurrentFlags(true);
            _pushBuf[5] = st.ReportId;
            _pushBuf[6] = st.Seq;
            _pushBuf[7] = _batteryPct;
            Buffer.BlockCopy(BitConverter.GetBytes(st.Buttons), 0, _pushBuf, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(st.TrigL), 0, _pushBuf, 12, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.TrigR), 0, _pushBuf, 14, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lsx), 0, _pushBuf, 16, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lsy), 0, _pushBuf, 18, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rsx), 0, _pushBuf, 20, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rsy), 0, _pushBuf, 22, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lpx), 0, _pushBuf, 24, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lpy), 0, _pushBuf, 26, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lpp), 0, _pushBuf, 28, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rpx), 0, _pushBuf, 30, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rpy), 0, _pushBuf, 32, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rpp), 0, _pushBuf, 34, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.ImuTs), 0, _pushBuf, 36, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Ax), 0, _pushBuf, 40, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Ay), 0, _pushBuf, 42, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Az), 0, _pushBuf, 44, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Gx), 0, _pushBuf, 46, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Gy), 0, _pushBuf, 48, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Gz), 0, _pushBuf, 50, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(echo), 0, _pushBuf, 52, 2);
            try { _udp.Send(_pushBuf, _pushBuf.Length, ep); lock (_stateLock) { _udpCountWindow++; } } catch { }
        }

        private void ApplyStateToX360(ref TritonState st, long readDoneTicks, long nowMs, ushort suppressXusbMask)
        {
            short lx, ly, rx, ry;
            Protocol.ApplyRadialDeadzone(st.Lsx, st.Lsy, Protocol.StickDeadzone, out lx, out ly);
            Protocol.ApplyRadialDeadzone(st.Rsx, st.Rsy, Protocol.StickDeadzone, out rx, out ry);
            ushort outBtns = Protocol.MapButtonsToXusb(st.Buttons);
            if (suppressXusbMask != 0)
                outBtns = (ushort)(outBtns & ~suppressXusbMask);
            byte outLt = Protocol.MapTriggerToByte(st.TrigL);
            byte outRt = Protocol.MapTriggerToByte(st.TrigR);
            short outLx = lx, outLy = ly, outRx = rx, outRy = ry;

            bool changed;
            bool nonZero = (outBtns != 0 || outLt != 0 || outRt != 0 || outLx != 0 || outLy != 0 || outRx != 0 || outRy != 0);
            lock (_stateLock)
            {
                changed = (outBtns != _outBtns || outLt != _outLt || outRt != _outRt ||
                           outLx != _outLx || outLy != _outLy || outRx != _outRx || outRy != _outRy);
                if (!changed && (!nonZero || (nowMs - _lastSubmitMs) < KeepaliveMs))
                    return;
                _outBtns = outBtns; _outLt = outLt; _outRt = outRt;
                _outLx = outLx; _outLy = outLy; _outRx = outRx; _outRy = outRy;
                _lastSubmitMs = nowMs;
            }

            if (_pad.IsPluggedIn)
            {
                _pad.SubmitReport(outBtns, outLt, outRt, outLx, outLy, outRx, outRy);
                long doneTicks = Stopwatch.GetTimestamp();
                double us = (doneTicks - readDoneTicks) * 1000000.0 / Stopwatch.Frequency;
                if (us >= 0.0 && us < 500000.0)
                    RecordLatencyUs(us);
            }
        }

        private TritonHidDevice OpenActiveSlot()
        {
            TritonSlotInfo[] slots = TritonHidDevice.FindDevices();
            for (int i = 0; i < slots.Length; i++)
            {
                if (!_running || _steamYielded) return null;
                TritonHidDevice dev = new TritonHidDevice(slots[i]);
                if (!dev.Open()) { dev.Dispose(); continue; }
                byte[] buf;
                int n = dev.ReadPacket(120, out buf);
                if (n > 0)
                {
                    TritonState probeSt;
                    byte probeBatt;
                    bool awake = TritonHidDevice.ParsePacket(buf, n, out probeSt, out probeBatt) || probeBatt <= 100;
                    if (awake) return dev;
                }
                dev.Dispose();
            }
            return null;
        }

        private void CloseActiveHid()
        {
            lock (_hidOpLock)
            {
                if (_activeHid != null)
                {
                    try { _activeHid.Dispose(); } catch { }
                    _activeHid = null;
                }
            }
            _hidConnected = false;
            _hidPid = 0;
            _hasLastSeq = false;
            _prevRawBtns = 0;
            _switchDown = false;
            _switchFired = false;
            _suppressMask = 0;
            _tapPulseTritonMask = 0;
            _tapPulseUntilMs = 0;
            _desktopActiveNow = false;
            _desktop.ReleaseAll();
        }

        private void HidLoop()
        {
            long lastMaintMs = 0;
            long lastHbMs = 0;
            long lastProbeMs = -5000;

            while (_running)
            {
                long nowMs = _sw.ElapsedMilliseconds;
                double nowSec = _sw.Elapsed.TotalSeconds;
                RefreshRateMetrics(nowMs);

                if (_secondFlipHapticAtMs > 0 && nowMs >= _secondFlipHapticAtMs)
                {
                    _secondFlipHapticAtMs = 0;
                    FireHaptic(new HapticEvent { Fire = true, Side = Protocol.HapticSideBoth, Cmd = Protocol.HapticCmdClick, GainDb = -6 });
                }

                if (_steamYielded)
                {
                    if (_activeHid != null) { CloseActiveHid(); ZeroPad(false); }
                    if (_pad.IsPluggedIn) _pad.Disconnect();
                    if (nowMs - lastHbMs >= StatusHeartbeatMs) { PushStatusHeartbeat(); lastHbMs = nowMs; }
                    Thread.Sleep(100);
                    continue;
                }

                if (_activeHid == null)
                {
                    if (nowMs - lastHbMs >= StatusHeartbeatMs) { PushStatusHeartbeat(); lastHbMs = nowMs; }
                    if (nowMs - lastProbeMs < 400) { Thread.Sleep(40); continue; }
                    lastProbeMs = nowMs;
                    TritonHidDevice found = OpenActiveSlot();
                    if (found != null)
                    {
                        lock (_hidOpLock) { _activeHid = found; }
                        _hidConnected = true;
                        _hidPid = found.Info.Pid;
                        _lastHidPacketMs = _sw.ElapsedMilliseconds;
                        // Always wake into Controller Mode and sync any edits made in Steam Desktop Config
                        Profiles.ReloadSteamDesktopIfChanged(false);
                        Settings.SetStandaloneDesktop(false);
                        _desktopActiveNow = false;
                        _desktop.ReleaseAll();
                        SyncDesktopActionSet(false);
                        if (!_steamYielded && !_pad.IsPluggedIn)
                            _pad.Connect();
                        found.SendMaintenance(true);
                        lastMaintMs = _sw.ElapsedMilliseconds;
                        string battSuffix = (_batteryPct >= 1 && _batteryPct <= 100) ? ("  •  Batt " + _batteryPct + "%") : "";
                        EnqueueToast("Controller Mode", "Steam Controller (Xinput) connected" + battSuffix, Color.FromArgb(32, 168, 92));
                        PushStatusHeartbeat();
                        lastHbMs = _sw.ElapsedMilliseconds;
                    }
                    continue;
                }

                if (nowMs - lastMaintMs >= MaintIntervalMs)
                {
                    lock (_hidOpLock) { if (_activeHid != null) _activeHid.SendMaintenance(true); }
                    lastMaintMs = nowMs;
                }

                TritonHidDevice dev;
                lock (_hidOpLock) { dev = _activeHid; }
                if (dev == null) continue;

                uint readTimeout = (_profileRuntime.IsCoasting || (_desktopActiveNow && _desktop.Trackball.IsCoasting)) ? 10u : 40u;
                byte[] buf;
                int n = dev.ReadPacket(readTimeout, out buf);
                long readDoneTicks = Stopwatch.GetTimestamp();
                nowMs = _sw.ElapsedMilliseconds;
                nowSec = _sw.Elapsed.TotalSeconds;

                if (n < 0)
                {
                    CloseActiveHid();
                    _profileRuntime.ReleaseAll();
                    ZeroPad(false);
                    if (_pad.IsPluggedIn) _pad.Disconnect();
                    EnqueueToast("Controller Disconnected", "Virtual Xbox 360 gamepad removed", Color.FromArgb(110, 120, 136));
                    PushStatusHeartbeat();
                    lastHbMs = nowMs;
                    continue;
                }

                if (n == 0)
                {
                    if ((nowMs - _lastHidPacketMs) >= HidSleepTimeoutMs)
                    {
                        CloseActiveHid();
                        _profileRuntime.ReleaseAll();
                        ZeroPad(false);
                        if (_pad.IsPluggedIn) _pad.Disconnect();
                        EnqueueToast("Controller Sleeping", "Virtual Xbox 360 gamepad removed", Color.FromArgb(110, 120, 136));
                        PushStatusHeartbeat();
                        lastHbMs = nowMs;
                        continue;
                    }
                    _desktop.TickPulses(nowMs);
                    if (_desktopActiveNow)
                        _desktop.TickCoasting(nowSec, Settings, FireHaptic);
                    else
                    {
                        string idleProfId = _autoMatchedProfileId ?? Settings.ActiveProfileId;
                        _profileRuntime.TickIdle(Profiles.GetById(idleProfId), nowSec, nowMs, FireHaptic);
                        if (_tapPulseTritonMask != 0 && nowMs >= _tapPulseUntilMs)
                        {
                            uint endedMask = _tapPulseTritonMask;
                            _tapPulseTritonMask = 0;
                            // Push one release tick so a replayed tap releases keyboard/X360 cleanly even during idle frames
                            TritonState relSt = _lastRawState;
                            relSt.Buttons &= ~endedMask;
                            ushort rBtns; byte rLt, rRt; short rLx, rLy, rRx, rRy;
                            _profileRuntime.Process(Profiles.GetById(idleProfId), ref relSt, _prevRawBtns, nowSec, nowMs, endedMask, FireHaptic, OnProfileActionSetChanged, out rBtns, out rLt, out rRt, out rLx, out rLy, out rRx, out rRy);
                            ZeroPad(false);
                        }
                    }
                    if (nowMs - lastHbMs >= StatusHeartbeatMs) { PushStatusHeartbeat(); lastHbMs = nowMs; }
                    continue;
                }

                TritonState st;
                byte batt;
                if (!TritonHidDevice.ParsePacket(buf, n, out st, out batt))
                {
                    if (batt <= 100)
                    {
                        _batteryPct = batt;
                        _lastHidPacketMs = nowMs;
                    }
                    continue;
                }
                _lastHidPacketMs = nowMs;

                lock (_stateLock)
                {
                    _lastRawState = st;
                    _hasRawState = true;
                    _hidCountWindow++;
                    if (_hasLastSeq)
                    {
                        int diff = (st.Seq - _lastSeq) & 0xFF;
                        if (diff > 1 && diff < 64) _seqGaps += (diff - 1);
                    }
                    _lastSeq = st.Seq;
                    _hasLastSeq = true;
                }

                if (_testIsolate)
                {
                    if (_desktopActiveNow)
                    {
                        _desktop.ReleaseAll();
                        _desktopActiveNow = false;
                    }
                    ZeroPad(false);
                    _prevRawBtns = st.Buttons;
                    _switchDown = false;
                    _switchFired = false;
                    _suppressMask = 0;
                    _tapPulseTritonMask = 0;
                    _tapPulseUntilMs = 0;
                    PushState(ref st);
                    lastHbMs = nowMs;
                    continue;
                }

                bool clientConnected;
                bool appFocused;
                lock (_subLock)
                {
                    clientConnected = _subEp != null && (nowMs - _lastSubMs) <= GremlinTimeoutMs;
                    appFocused = clientConnected && ((_subFlags & Protocol.SubFlagAppFocused) != 0);
                }

                uint prevBtns = _prevRawBtns;
                _prevRawBtns = st.Buttons;

                bool useDesktop = (!appFocused) && Settings.StandaloneDesktop;
                if (useDesktop != _desktopActiveNow)
                {
                    _desktopActiveNow = useDesktop;
                    if (useDesktop) ZeroPad(false);
                    else _desktop.ReleaseAll();
                }

                // Customizable Desktop <-> Controller switch when no game client is focused
                uint suppressTritonMask = 0;
                if (!appFocused)
                {
                    DesktopSwitchBinding swBind = Settings.DesktopSwitch;
                    uint swMask = SwitchMeta.ButtonMask(swBind);
                    if (swBind == DesktopSwitchBinding.Disabled || swMask == 0)
                    {
                        _switchDown = false;
                        _switchFired = false;
                        _suppressMask = 0;
                    }
                    else if (SwitchMeta.IsHold(swBind))
                    {
                        _suppressMask = 0;
                        suppressTritonMask = swMask;
                        bool bNow = (st.Buttons & swMask) != 0;
                        bool bPrev = (prevBtns & swMask) != 0;
                        if (bNow && !bPrev)
                        {
                            _switchDown = true;
                            _switchDownMs = nowMs;
                            _switchFired = false;
                        }
                        else if (bNow && _switchDown && !_switchFired && (nowMs - _switchDownMs) >= Settings.DesktopSwitchHoldMs)
                        {
                            _switchFired = true;
                            FlipStandaloneMode(nowMs);
                        }
                        else if (!bNow && bPrev)
                        {
                            if (_switchDown && !_switchFired)
                            {
                                // Released early: replay clean tap through ProfileRuntime (Escape/Tab/Start/etc.)
                                _tapPulseTritonMask = swMask;
                                _tapPulseUntilMs = nowMs + 60;
                            }
                            _switchDown = false;
                        }
                    }
                    else
                    {
                        _switchDown = false;
                        _switchFired = false;
                        bool cNow = (st.Buttons & swMask) == swMask;
                        bool cPrev = (prevBtns & swMask) == swMask;
                        if (cNow && !cPrev)
                        {
                            _suppressMask = swMask;
                            FlipStandaloneMode(nowMs);
                        }
                        if (_suppressMask != 0)
                        {
                            if ((st.Buttons & _suppressMask) == 0)
                                _suppressMask = 0;
                            else
                                suppressTritonMask = _suppressMask;
                        }
                    }
                }
                else
                {
                    _switchDown = false;
                    _switchFired = false;
                    _suppressMask = 0;
                    _tapPulseTritonMask = 0;
                    _tapPulseUntilMs = 0;
                }

                if (appFocused)
                {
                    _profileRuntime.ReleaseAll();
                    ApplyStateToX360(ref st, readDoneTicks, nowMs, SwitchMeta.TritonMaskToXusb(suppressTritonMask));
                }
                else
                {
                    ControllerProfile effProf = Profiles.GetById(_autoMatchedProfileId ?? Settings.ActiveProfileId);
                    if (_desktopActiveNow)
                    {
                        bool hasDesktopSet = false;
                        for (int si = 0; si < effProf.ActionSets.Count; si++)
                            if (string.Equals(effProf.ActionSets[si].Name, "Desktop", StringComparison.OrdinalIgnoreCase))
                                hasDesktopSet = true;
                        if (!hasDesktopSet) effProf = Profiles.GetDesktopProfile();
                    }

                    TritonState stForProfile = st;
                    uint effSuppress = suppressTritonMask;
                    if (_tapPulseTritonMask != 0 && nowMs < _tapPulseUntilMs)
                    {
                        stForProfile.Buttons = (st.Buttons & ~suppressTritonMask) | _tapPulseTritonMask;
                        effSuppress = 0;
                    }
                    else if (_tapPulseTritonMask != 0 && nowMs >= _tapPulseUntilMs)
                    {
                        _tapPulseTritonMask = 0;
                    }

                    ushort pBtns; byte pLt, pRt; short pLx, pLy, pRx, pRy;
                    _profileRuntime.Process(effProf, ref stForProfile, prevBtns, nowSec, nowMs, effSuppress, FireHaptic, OnProfileActionSetChanged, out pBtns, out pLt, out pRt, out pLx, out pLy, out pRx, out pRy);

                    if (!_desktopActiveNow)
                    {
                        bool changed;
                        bool nonZero = (pBtns != 0 || pLt != 0 || pRt != 0 || pLx != 0 || pLy != 0 || pRx != 0 || pRy != 0);
                        lock (_stateLock)
                        {
                            changed = (pBtns != _outBtns || pLt != _outLt || pRt != _outRt || pLx != _outLx || pLy != _outLy || pRx != _outRx || pRy != _outRy);
                            if (changed || (nonZero && (nowMs - _lastSubmitMs) >= KeepaliveMs))
                            {
                                _outBtns = pBtns; _outLt = pLt; _outRt = pRt;
                                _outLx = pLx; _outLy = pLy; _outRx = pRx; _outRy = pRy;
                                _lastSubmitMs = nowMs;
                            }
                            else
                            {
                                changed = false;
                            }
                        }
                        if (changed && _pad.IsPluggedIn)
                        {
                            _pad.SubmitReport(pBtns, pLt, pRt, pLx, pLy, pRx, pRy);
                            long doneTicks = Stopwatch.GetTimestamp();
                            double us = (doneTicks - readDoneTicks) * 1000000.0 / Stopwatch.Frequency;
                            if (us >= 0.0 && us < 500000.0) RecordLatencyUs(us);
                        }
                    }
                }

                // Forward full raw packet to subscribed Gremlin client (even on desktop so SC refocus works immediately)
                PushState(ref st);
                lastHbMs = nowMs;
            }

            CloseActiveHid();
        }

        private void UdpLoop()
        {
            IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                long nowMs = _sw.ElapsedMilliseconds;
                try
                {
                    byte[] data = _udp.Receive(ref remote);
                    nowMs = _sw.ElapsedMilliseconds;
                    if (data == null || data.Length < 4) continue;
                    uint magic = BitConverter.ToUInt32(data, 0);

                    if (magic == Protocol.MagicPing && data.Length == 4)
                    {
                        byte[] reply = new byte[8];
                        Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicLegacy), 0, reply, 0, 4);
                        reply[4] = (byte)_pad.Serial;
                        reply[5] = CurrentFlags(false);
                        reply[6] = 0; reply[7] = 0;
                        _udp.Send(reply, reply.Length, remote);
                    }
                    else if (magic == Protocol.MagicGate && data.Length == 12)
                    {
                        ushort subFlags = BitConverter.ToUInt16(data, 4);
                        byte gMode = data[7];
                        ushort seq = BitConverter.ToUInt16(data, 8);
                        lock (_subLock)
                        {
                            _subEp = new IPEndPoint(remote.Address, remote.Port);
                            _lastSubMs = nowMs;
                            _subFlags = subFlags;
                            _gremlinMode = gMode;
                            _lastClientSeq = seq;
                        }
                    }
                    else if (magic == Protocol.MagicHaptic && data.Length == 8)
                    {
                        byte side = data[4];
                        byte cmd = data[5];
                        byte gainU8 = data[6];
                        if (!_steamYielded)
                        {
                            lock (_hidOpLock)
                            {
                                if (_activeHid != null)
                                    _activeHid.SendHapticClick(side, cmd, gainU8);
                            }
                        }
                    }
                    else if (magic == Protocol.MagicUnsub && data.Length == 4)
                    {
                        lock (_subLock)
                        {
                            _subEp = null;
                            _lastSubMs = -10000;
                            _subFlags = 0;
                            _gremlinMode = 4;
                        }
                    }
                    else if (magic == Protocol.MagicLegacy && data.Length == 12)
                    {
                        if (!_hidConnected && !_steamYielded && _pad.IsPluggedIn)
                        {
                            short lx = BitConverter.ToInt16(data, 4);
                            short ly = BitConverter.ToInt16(data, 6);
                            short rx = BitConverter.ToInt16(data, 8);
                            short ry = BitConverter.ToInt16(data, 10);
                            _lastLegacyMs = nowMs;
                            _legacyNonZero = (lx != 0 || ly != 0 || rx != 0 || ry != 0);
                            lock (_stateLock)
                            {
                                _outBtns = 0; _outLt = 0; _outRt = 0;
                                _outLx = lx; _outLy = ly; _outRx = rx; _outRy = ry;
                            }
                            _pad.SubmitReport(0, 0, 0, lx, ly, rx, ry);
                        }
                    }
                }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode != SocketError.TimedOut)
                        Thread.Sleep(5);
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(5);
                }

                if (!_hidConnected && _legacyNonZero && (nowMs - _lastLegacyMs) >= WatchdogMs)
                {
                    _legacyNonZero = false;
                    ZeroPad(true);
                }
            }
        }

        public void Dispose()
        {
            _running = false;
            try { if (_udp != null) _udp.Close(); } catch { }
            if (_hidThread != null && _hidThread.IsAlive) _hidThread.Join(1200);
            if (_udpThread != null && _udpThread.IsAlive) _udpThread.Join(600);
            if (_watchThread != null && _watchThread.IsAlive) _watchThread.Join(600);
            CloseActiveHid();
            _pad.Dispose();
        }
    }

    internal sealed class TestCanvas : Panel
    {
        public TestCanvas()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }
    }

    internal sealed class HardwareTesterForm : Form
    {
        private readonly DriverEngine _engine;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly System.Windows.Forms.Timer _burstTimer;
        private readonly CheckBox _chkIsolate;
        private readonly TestCanvas _canvas;

        private TritonState _curState;
        private bool _hasState;
        private uint _testedBtns;
        private bool _tLsMove, _tRsMove, _tLtAnalog, _tRtAnalog, _tLpMove, _tRpMove, _tLpForce, _tRpForce, _tImu;

        // Tracked checklist bits (25 digital/touch + 9 analog = 34 total)
        private const uint TrackedBtnMask =
            Protocol.BtnA | Protocol.BtnB | Protocol.BtnX | Protocol.BtnY |
            Protocol.BtnDpadUp | Protocol.BtnDpadDown | Protocol.BtnDpadLeft | Protocol.BtnDpadRight |
            Protocol.BtnL1 | Protocol.BtnR1 | Protocol.BtnL3 | Protocol.BtnR3 |
            Protocol.BtnL4 | Protocol.BtnL5 | Protocol.BtnR4 | Protocol.BtnR5 |
            Protocol.BtnView | Protocol.BtnMenu | Protocol.BtnQam | Protocol.BtnSteam |
            Protocol.BtnLeftPadTouch | Protocol.BtnRightPadTouch |
            Protocol.BtnLeftPadClick | Protocol.BtnRightPadClick |
            Protocol.BtnLeftTrigClick | Protocol.BtnRightTrigClick |
            Protocol.BtnLeftStickTouch | Protocol.BtnRightStickTouch |
            Protocol.BtnLeftGripTouch | Protocol.BtnRightGripTouch;

        private static readonly Color BgCol = Color.FromArgb(18, 22, 28);
        private static readonly Color CardCol = Color.FromArgb(26, 31, 40);
        private static readonly Color BorderCol = Color.FromArgb(52, 62, 78);
        private static readonly Color ActiveCol = Color.FromArgb(56, 212, 255);
        private static readonly Color TestedCol = Color.FromArgb(52, 211, 118);
        private static readonly Color TextCol = Color.FromArgb(222, 232, 244);
        private static readonly Color DimCol = Color.FromArgb(132, 146, 166);

        private readonly Font _fTitle = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        private readonly Font _fMono = new Font("Consolas", 8.0f);
        private readonly Font _fBtn = new Font("Segoe UI", 8.0f, FontStyle.Bold);

        public HardwareTesterForm(DriverEngine engine)
        {
            _engine = engine;
            Text = "Steam Controller (Xinput) — Hardware Tester";
            ClientSize = new Size(860, 586);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgCol;
            ForeColor = TextCol;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            _chkIsolate = new CheckBox
            {
                Text = "Isolate inputs while testing (recommended)",
                Checked = true,
                Location = new Point(14, 10),
                Size = new Size(280, 22),
                ForeColor = TextCol,
                Font = new Font("Segoe UI", 8.8f)
            };
            _chkIsolate.CheckedChanged += (s, e) => { if (Visible) _engine.SetTestIsolate(_chkIsolate.Checked); };
            Controls.Add(_chkIsolate);

            Button btnReset = MakeTopBtn("Reset Checklist", 304, 108);
            btnReset.Click += (s, e) => ResetChecklist();
            Controls.Add(btnReset);

            Controls.Add(new Label
            {
                Text = "Haptics:",
                Location = new Point(428, 12),
                Size = new Size(52, 18),
                ForeColor = DimCol,
                Font = new Font("Segoe UI", 8.5f)
            });

            Button bLt = MakeTopBtn("L Tick", 482, 62);
            Button bLc = MakeTopBtn("L Click", 550, 64);
            Button bRt = MakeTopBtn("R Tick", 620, 62);
            Button bRc = MakeTopBtn("R Click", 688, 64);
            Button bBb = MakeTopBtn("Both Burst", 758, 88);
            bLt.Click += (s, e) => _engine.TriggerTestHaptic(Protocol.HapticSideLeft, Protocol.HapticCmdTick, -8);
            bLc.Click += (s, e) => _engine.TriggerTestHaptic(Protocol.HapticSideLeft, Protocol.HapticCmdClick, -6);
            bRt.Click += (s, e) => _engine.TriggerTestHaptic(Protocol.HapticSideRight, Protocol.HapticCmdTick, -8);
            bRc.Click += (s, e) => _engine.TriggerTestHaptic(Protocol.HapticSideRight, Protocol.HapticCmdClick, -6);
            bBb.Click += (s, e) =>
            {
                _engine.TriggerTestHaptic(Protocol.HapticSideBoth, Protocol.HapticCmdClick, -6);
                _burstTimer.Stop();
                _burstTimer.Start();
            };
            Controls.AddRange(new Control[] { bLt, bLc, bRt, bRc, bBb });

            _canvas = new TestCanvas
            {
                Location = new Point(10, 40),
                Size = new Size(840, 536),
                BackColor = BgCol
            };
            _canvas.Paint += OnCanvasPaint;
            Controls.Add(_canvas);

            _burstTimer = new System.Windows.Forms.Timer { Interval = 90 };
            _burstTimer.Tick += (s, e) =>
            {
                _burstTimer.Stop();
                _engine.TriggerTestHaptic(Protocol.HapticSideBoth, Protocol.HapticCmdClick, -6);
            };

            _timer = new System.Windows.Forms.Timer { Interval = 16 };
            _timer.Tick += (s, e) => { if (Visible) PollAndInvalidate(); };
            _timer.Start();

            VisibleChanged += (s, e) =>
            {
                if (Visible) _engine.SetTestIsolate(_chkIsolate.Checked);
                else _engine.SetTestIsolate(false);
            };

            FormClosing += (s, e) =>
            {
                _engine.SetTestIsolate(false);
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };
        }

        private Button MakeTopBtn(string text, int x, int w)
        {
            return new Button
            {
                Text = text,
                Location = new Point(x, 8),
                Size = new Size(w, 25),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(36, 44, 56),
                ForeColor = TextCol,
                Font = new Font("Segoe UI", 8.0f)
            };
        }

        public void ResetChecklist()
        {
            _testedBtns = 0;
            _tLsMove = false; _tRsMove = false;
            _tLtAnalog = false; _tRtAnalog = false;
            _tLpMove = false; _tRpMove = false;
            _tLpForce = false; _tRpForce = false;
            _tImu = false;
            _canvas.Invalidate();
        }

        private void PollAndInvalidate()
        {
            TritonState st;
            _hasState = _engine.TryGetRawState(out st);
            if (_hasState)
            {
                _curState = st;
                _testedBtns |= (st.Buttons & TrackedBtnMask);
                if (Math.Sqrt((st.Lsx / 32768.0) * (st.Lsx / 32768.0) + (st.Lsy / 32768.0) * (st.Lsy / 32768.0)) > 0.65) _tLsMove = true;
                if (Math.Sqrt((st.Rsx / 32768.0) * (st.Rsx / 32768.0) + (st.Rsy / 32768.0) * (st.Rsy / 32768.0)) > 0.65) _tRsMove = true;
                if (st.TrigL > 22000) _tLtAnalog = true;
                if (st.TrigR > 22000) _tRtAnalog = true;
                if ((st.Buttons & Protocol.BtnLeftPadTouch) != 0 && (Math.Abs(st.Lpx) > 12000 || Math.Abs(st.Lpy) > 12000)) _tLpMove = true;
                if ((st.Buttons & Protocol.BtnRightPadTouch) != 0 && (Math.Abs(st.Rpx) > 12000 || Math.Abs(st.Rpy) > 12000)) _tRpMove = true;
                if (st.Lpp > 10000) _tLpForce = true;
                if (st.Rpp > 10000) _tRpForce = true;
                if (Math.Abs(st.Gx / 32768.0 * 2000.0) > 60.0 || Math.Abs(st.Gy / 32768.0 * 2000.0) > 60.0 || Math.Abs(st.Gz / 32768.0 * 2000.0) > 60.0) _tImu = true;
            }
            _canvas.Invalidate();
        }

        private int CountTested(out int total)
        {
            int c = 0;
            uint m = TrackedBtnMask;
            int tot = 0;
            for (int bit = 0; bit < 32; bit++)
            {
                uint flag = 1u << bit;
                if ((m & flag) != 0)
                {
                    tot++;
                    if ((_testedBtns & flag) != 0) c++;
                }
            }
            bool[] extra = { _tLsMove, _tRsMove, _tLtAnalog, _tRtAnalog, _tLpMove, _tRpMove, _tLpForce, _tRpForce, _tImu };
            tot += extra.Length;
            for (int i = 0; i < extra.Length; i++) if (extra[i]) c++;
            total = tot;
            return c;
        }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            float d = radius * 2.0f;
            GraphicsPath gp = new GraphicsPath();
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        private void DrawCard(Graphics g, RectangleF r, string title)
        {
            using (GraphicsPath gp = RoundRect(r, 8))
            using (SolidBrush br = new SolidBrush(CardCol))
            using (Pen pen = new Pen(BorderCol, 1.0f))
            {
                g.FillPath(br, gp);
                g.DrawPath(pen, gp);
            }
            if (!string.IsNullOrEmpty(title))
            {
                using (SolidBrush tb = new SolidBrush(DimCol))
                    g.DrawString(title, _fTitle, tb, r.X + 10, r.Y + 6);
            }
        }

        private void DrawPill(Graphics g, float x, float y, float w, float h, string label, uint bit)
        {
            bool held = _hasState && (_curState.Buttons & bit) != 0;
            bool tested = (_testedBtns & bit) != 0;
            RectangleF r = new RectangleF(x, y, w, h);
            using (GraphicsPath gp = RoundRect(r, 6))
            using (SolidBrush br = new SolidBrush(held ? ActiveCol : (tested ? Color.FromArgb(26, 56, 46) : Color.FromArgb(36, 42, 54))))
            using (Pen pen = new Pen(held ? Color.White : (tested ? TestedCol : BorderCol), held ? 1.8f : 1.0f))
            {
                g.FillPath(br, gp);
                g.DrawPath(pen, gp);
            }
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (SolidBrush tb = new SolidBrush(held ? Color.FromArgb(12, 18, 26) : TextCol))
                g.DrawString(label, _fBtn, tb, r, sf);
        }

        private void DrawStick(Graphics g, float cx, float cy, float rad, short rawX, short rawY, uint touchBit, uint clickBit, bool movedTested, string title)
        {
            bool touch = _hasState && (_curState.Buttons & touchBit) != 0;
            bool click = _hasState && (_curState.Buttons & clickBit) != 0;
            bool touchTested = (_testedBtns & touchBit) != 0;
            bool clickTested = (_testedBtns & clickBit) != 0;

            float fx = rawX / 32768.0f;
            float fy = rawY / 32768.0f;

            // Cap-touch outer ring
            if (touch || touchTested)
            {
                using (Pen tp = new Pen(touch ? ActiveCol : Color.FromArgb(90, TestedCol), touch ? 3.0f : 1.5f))
                    g.DrawEllipse(tp, cx - rad - 5, cy - rad - 5, (rad + 5) * 2, (rad + 5) * 2);
            }

            // Main well
            using (SolidBrush wb = new SolidBrush(click ? Color.FromArgb(30, 82, 108) : Color.FromArgb(18, 22, 30)))
            using (Pen wp = new Pen(click ? ActiveCol : (movedTested ? TestedCol : BorderCol), click ? 2.0f : 1.2f))
            {
                g.FillEllipse(wb, cx - rad, cy - rad, rad * 2, rad * 2);
                g.DrawEllipse(wp, cx - rad, cy - rad, rad * 2, rad * 2);
            }

            // Crosshair + 12% DZ ring
            using (Pen cp = new Pen(Color.FromArgb(50, 140, 160, 190), 1.0f))
            {
                g.DrawLine(cp, cx - rad, cy, cx + rad, cy);
                g.DrawLine(cp, cx, cy - rad, cx, cy + rad);
                cp.DashStyle = DashStyle.Dash;
                float dzR = rad * Protocol.StickDeadzone;
                g.DrawEllipse(cp, cx - dzR, cy - dzR, dzR * 2, dzR * 2);
            }

            // Live dot
            float dx = cx + fx * (rad - 6);
            float dy = cy - fy * (rad - 6);
            using (SolidBrush db = new SolidBrush(click ? Color.White : (touch ? ActiveCol : Color.FromArgb(200, 215, 232))))
                g.FillEllipse(db, dx - 6, dy - 6, 12, 12);

            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
            using (SolidBrush tb = new SolidBrush(DimCol))
            {
                g.DrawString(title, _fTitle, tb, cx, cy - rad - 24, sf);
                g.DrawString(string.Format("X:{0:+0.00;-0.00; 0.00}  Y:{1:+0.00;-0.00; 0.00}", fx, fy), _fMono, tb, cx, cy + rad + 8, sf);
                string badges = string.Format("Cap:{0}  Click:{1}", touch ? "ON" : (touchTested ? "OK" : "--"), click ? "ON" : (clickTested ? "OK" : "--"));
                using (SolidBrush bb = new SolidBrush((touch || click) ? ActiveCol : DimCol))
                    g.DrawString(badges, _fMono, bb, cx, cy + rad + 22, sf);
            }
        }

        private void DrawPad(Graphics g, float x, float y, float size, short rawX, short rawY, ushort rawP, uint touchBit, uint clickBit, bool moveTested, bool forceTested, string title)
        {
            bool touch = _hasState && (_curState.Buttons & touchBit) != 0;
            bool click = _hasState && (_curState.Buttons & clickBit) != 0;
            bool clickTested = (_testedBtns & clickBit) != 0;
            float fx = rawX / 32768.0f;
            float fy = rawY / 32768.0f;
            float pf = Math.Min(1.0f, Math.Max(0.0f, rawP / 32767.0f));

            RectangleF r = new RectangleF(x, y, size, size);
            using (GraphicsPath gp = RoundRect(r, 12))
            using (SolidBrush pb = new SolidBrush(click ? Color.FromArgb(30, 82, 108) : Color.FromArgb(18, 22, 30)))
            using (Pen pp = new Pen(click ? ActiveCol : (touch ? Color.FromArgb(140, 220, 255) : (moveTested && clickTested ? TestedCol : BorderCol)), (click || touch) ? 2.0f : 1.2f))
            {
                g.FillPath(pb, gp);
                g.DrawPath(pp, gp);
            }

            float cx = x + size * 0.5f;
            float cy = y + size * 0.5f;
            using (Pen cp = new Pen(Color.FromArgb(40, 140, 160, 190), 1.0f))
            {
                g.DrawLine(cp, x + 8, cy, x + size - 8, cy);
                g.DrawLine(cp, cx, y + 8, cx, y + size - 8);
            }

            if (touch)
            {
                float px = cx + fx * (size * 0.44f);
                float py = cy - fy * (size * 0.44f);
                float rDot = 6.0f + pf * 8.0f;
                using (SolidBrush db = new SolidBrush(click ? Color.White : ActiveCol))
                    g.FillEllipse(db, px - rDot, py - rDot, rDot * 2, rDot * 2);
            }

            // Force bar below pad
            RectangleF bar = new RectangleF(x, y + size + 8, size, 12);
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(18, 22, 30)))
            using (Pen bp = new Pen(forceTested ? TestedCol : BorderCol, 1.0f))
            {
                g.FillRectangle(bb, bar);
                if (pf > 0.0f)
                    using (SolidBrush fb = new SolidBrush(ActiveCol))
                        g.FillRectangle(fb, bar.X + 1, bar.Y + 1, (bar.Width - 2) * pf, bar.Height - 2);
                g.DrawRectangle(bp, bar.X, bar.Y, bar.Width, bar.Height);
            }

            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
            using (SolidBrush tb = new SolidBrush(DimCol))
            {
                g.DrawString(title, _fTitle, tb, cx, y - 18, sf);
                g.DrawString(string.Format("Force: {0,3}%  {1}", (int)Math.Round(pf * 100), click ? "[CLICK]" : (clickTested ? "[OK]" : "")), _fMono, tb, cx, y + size + 24, sf);
            }
        }

        private void DrawTrigger(Graphics g, float x, float y, float w, short raw, uint clickBit, bool analogTested, string label)
        {
            float frac = Math.Min(1.0f, Math.Max(0.0f, raw / 32767.0f));
            bool clk = _hasState && (_curState.Buttons & clickBit) != 0;
            bool clkTested = (_testedBtns & clickBit) != 0;

            using (SolidBrush tb = new SolidBrush(DimCol))
                g.DrawString(string.Format("{0}  {1,3}%", label, (int)Math.Round(frac * 100)), _fTitle, tb, x, y - 18);

            RectangleF bar = new RectangleF(x, y, w - 58, 18);
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(18, 22, 30)))
            using (Pen bp = new Pen(analogTested ? TestedCol : BorderCol, 1.0f))
            {
                g.FillRectangle(bb, bar);
                if (frac > 0.0f)
                    using (SolidBrush fb = new SolidBrush(frac > 0.90f ? TestedCol : ActiveCol))
                        g.FillRectangle(fb, bar.X + 1, bar.Y + 1, (bar.Width - 2) * frac, bar.Height - 2);
                g.DrawRectangle(bp, bar.X, bar.Y, bar.Width, bar.Height);
            }

            DrawPill(g, x + w - 52, y - 1, 52, 20, clk ? "CLK" : (clkTested ? "CLK*" : "CLK"), clickBit);
        }

        private void OnCanvasPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BgCol);

            StatsSnapshot stats = _engine.GetStats();

            // Left / Center / Right cards
            DrawCard(g, new RectangleF(4, 4, 272, 488), "LEFT SIDE");
            DrawCard(g, new RectangleF(284, 4, 272, 488), "SYSTEM & 6-AXIS IMU");
            DrawCard(g, new RectangleF(564, 4, 272, 488), "RIGHT SIDE");

            // Triggers
            DrawTrigger(g, 18, 44, 244, _hasState ? _curState.TrigL : (short)0, Protocol.BtnLeftTrigClick, _tLtAnalog, "L2 Trigger");
            DrawTrigger(g, 578, 44, 244, _hasState ? _curState.TrigR : (short)0, Protocol.BtnRightTrigClick, _tRtAnalog, "R2 Trigger");

            // Bumpers
            DrawPill(g, 18, 72, 118, 26, "L1 Bumper", Protocol.BtnL1);
            DrawPill(g, 144, 72, 118, 26, "L-Grip Sense", Protocol.BtnLeftGripTouch);
            DrawPill(g, 578, 72, 118, 26, "R-Grip Sense", Protocol.BtnRightGripTouch);
            DrawPill(g, 704, 72, 118, 26, "R1 Bumper", Protocol.BtnR1);

            // Rear Paddles
            DrawPill(g, 18, 106, 118, 26, "L4 Paddle", Protocol.BtnL4);
            DrawPill(g, 144, 106, 118, 26, "L5 Paddle", Protocol.BtnL5);
            DrawPill(g, 578, 106, 118, 26, "R4 Paddle", Protocol.BtnR4);
            DrawPill(g, 704, 106, 118, 26, "R5 Paddle", Protocol.BtnR5);

            // Sticks
            DrawStick(g, 140, 214, 52, _hasState ? _curState.Lsx : (short)0, _hasState ? _curState.Lsy : (short)0, Protocol.BtnLeftStickTouch, Protocol.BtnL3, _tLsMove, "LEFT STICK (L3)");
            DrawStick(g, 700, 214, 52, _hasState ? _curState.Rsx : (short)0, _hasState ? _curState.Rsy : (short)0, Protocol.BtnRightStickTouch, Protocol.BtnR3, _tRsMove, "RIGHT STICK (R3)");

            // Trackpads
            DrawPad(g, 84, 336, 112, _hasState ? _curState.Lpx : (short)0, _hasState ? _curState.Lpy : (short)0, _hasState ? _curState.Lpp : (ushort)0, Protocol.BtnLeftPadTouch, Protocol.BtnLeftPadClick, _tLpMove, _tLpForce, "LEFT TRACKPAD");
            DrawPad(g, 644, 336, 112, _hasState ? _curState.Rpx : (short)0, _hasState ? _curState.Rpy : (short)0, _hasState ? _curState.Rpp : (ushort)0, Protocol.BtnRightPadTouch, Protocol.BtnRightPadClick, _tRpMove, _tRpForce, "RIGHT TRACKPAD");

            // Center Card: D-Pad + ABXY + System Buttons + IMU
            using (SolidBrush tb = new SolidBrush(DimCol))
                g.DrawString("D-PAD", _fTitle, tb, 318, 30);
            DrawPill(g, 326, 48, 38, 28, "↑", Protocol.BtnDpadUp);
            DrawPill(g, 294, 78, 38, 28, "←", Protocol.BtnDpadLeft);
            DrawPill(g, 358, 78, 38, 28, "→", Protocol.BtnDpadRight);
            DrawPill(g, 326, 108, 38, 28, "↓", Protocol.BtnDpadDown);

            using (SolidBrush tb = new SolidBrush(DimCol))
                g.DrawString("FACE (ABXY)", _fTitle, tb, 456, 30);
            DrawPill(g, 476, 48, 38, 28, "Y", Protocol.BtnY);
            DrawPill(g, 444, 78, 38, 28, "X", Protocol.BtnX);
            DrawPill(g, 508, 78, 38, 28, "B", Protocol.BtnB);
            DrawPill(g, 476, 108, 38, 28, "A", Protocol.BtnA);

            DrawPill(g, 298, 154, 116, 28, "Menu (◫)", Protocol.BtnMenu);
            DrawPill(g, 426, 154, 116, 28, "Hamburger (☰)", Protocol.BtnView);
            DrawPill(g, 298, 190, 116, 28, "STEAM", Protocol.BtnSteam);
            DrawPill(g, 426, 190, 116, 28, "QAM (...)", Protocol.BtnQam);

            // Accelerometer Tilt Bubble
            float axG = _hasState ? _curState.Ax / 32768.0f * 2.0f : 0.0f;
            float ayG = _hasState ? _curState.Ay / 32768.0f * 2.0f : 0.0f;
            float azG = _hasState ? _curState.Az / 32768.0f * 2.0f : 0.0f;
            float gxD = _hasState ? _curState.Gx / 32768.0f * 2000.0f : 0.0f;
            float gyD = _hasState ? _curState.Gy / 32768.0f * 2000.0f : 0.0f;
            float gzD = _hasState ? _curState.Gz / 32768.0f * 2000.0f : 0.0f;

            float icx = 420, icy = 294, irad = 48;
            using (SolidBrush tb = new SolidBrush(DimCol))
                g.DrawString("ACCELEROMETER (TILT)", _fTitle, tb, 352, 228);
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(18, 22, 30)))
            using (Pen wp = new Pen(_tImu ? TestedCol : BorderCol, 1.2f))
            {
                g.FillEllipse(wb, icx - irad, icy - irad, irad * 2, irad * 2);
                g.DrawEllipse(wp, icx - irad, icy - irad, irad * 2, irad * 2);
                g.DrawLine(wp, icx - irad, icy, icx + irad, icy);
                g.DrawLine(wp, icx, icy - irad, icx, icy + irad);
            }
            float bx = icx + Math.Max(-1.0f, Math.Min(1.0f, axG / 1.5f)) * (irad - 6);
            float by = icy - Math.Max(-1.0f, Math.Min(1.0f, ayG / 1.5f)) * (irad - 6);
            using (SolidBrush bb = new SolidBrush(ActiveCol))
                g.FillEllipse(bb, bx - 6, by - 6, 12, 12);
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
            using (SolidBrush tb = new SolidBrush(DimCol))
                g.DrawString(string.Format("Ax:{0:+0.00;-0.00; 0.00}g  Ay:{1:+0.00;-0.00; 0.00}g  Az:{2:+0.00;-0.00; 0.00}g", axG, ayG, azG), _fMono, tb, icx, icy + irad + 8, sf);

            // Gyro bars (±500 deg/s visual scale)
            DrawGyroBar(g, 302, 384, 236, "Gx (Pitch)", gxD);
            DrawGyroBar(g, 302, 414, 236, "Gy (Roll)", gyD);
            DrawGyroBar(g, 302, 444, 236, "Gz (Yaw)", gzD);

            // Footer bar
            int total;
            int done = CountTested(out total);
            DrawCard(g, new RectangleF(4, 498, 832, 34), null);
            string conn = stats.SteamYielded
                ? "YIELDED TO STEAM"
                : (stats.HidConnected ? Protocol.PidLabel(stats.HidPid) : "Searching / Sleeping");
            string footer = string.Format(
                "Status: {0}  |  {1} Hz  |  Seq: {2,3}  |  Btns: 0x{3:X8}  |  Tested: {4} / {5}{6}",
                conn, stats.HidHz, _hasState ? _curState.Seq : 0, _hasState ? _curState.Buttons : 0u,
                done, total, _chkIsolate.Checked ? "  |  [INPUTS ISOLATED]" : "");
            using (SolidBrush tb = new SolidBrush(stats.SteamYielded ? Color.FromArgb(245, 166, 35) : TextCol))
                g.DrawString(footer, _fMono, tb, 16, 509);
        }

        private void DrawGyroBar(Graphics g, float x, float y, float w, string label, float dps)
        {
            using (SolidBrush tb = new SolidBrush(DimCol))
                g.DrawString(string.Format("{0,-10} {1,6:+0;-0;0} °/s", label, dps), _fMono, tb, x, y - 14);
            RectangleF r = new RectangleF(x, y, w, 10);
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(18, 22, 30)))
            using (Pen bp = new Pen(_tImu ? TestedCol : BorderCol, 1.0f))
            {
                g.FillRectangle(bb, r);
                float mid = x + w * 0.5f;
                float norm = Math.Max(-1.0f, Math.Min(1.0f, dps / 500.0f));
                float len = norm * (w * 0.5f - 1);
                using (SolidBrush fb = new SolidBrush(ActiveCol))
                {
                    if (len > 0) g.FillRectangle(fb, mid, y + 1, len, r.Height - 2);
                    else if (len < 0) g.FillRectangle(fb, mid + len, y + 1, -len, r.Height - 2);
                }
                g.DrawLine(bp, mid, y, mid, y + r.Height);
                g.DrawRectangle(bp, r.X, r.Y, r.Width, r.Height);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _engine.SetTestIsolate(false);
                _timer.Stop(); _timer.Dispose();
                _burstTimer.Stop(); _burstTimer.Dispose();
                _fTitle.Dispose(); _fMono.Dispose(); _fBtn.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class ModeToastForm : Form
    {
        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly Stopwatch _animSw = new Stopwatch();
        private readonly Font _fTitle = new Font("Segoe UI", 10.0f, FontStyle.Bold);
        private readonly Font _fSub = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        private string _title = "";
        private string _subtitle = "";
        private Color _accent = Color.FromArgb(32, 168, 92);

        public ModeToastForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(320, 72);
            BackColor = Color.FromArgb(20, 24, 32);
            Opacity = 0.0;

            _animTimer = new System.Windows.Forms.Timer { Interval = 20 };
            _animTimer.Tick += OnAnimTick;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT | WS_EX_TOPMOST
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020 | 0x00000008;
                return cp;
            }
        }

        public void ShowMessage(string title, string subtitle, Color accent)
        {
            _title = title ?? "";
            _subtitle = subtitle ?? "";
            _accent = accent;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 18, wa.Bottom - Height - 18);
            Opacity = 0.0;
            if (!IsHandleCreated) CreateHandle();
            Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, Left, Top, Width, Height,
                Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW | Native.SWP_NOMOVE | Native.SWP_NOSIZE);
            _animSw.Restart();
            _animTimer.Start();
            Invalidate();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            long ms = _animSw.ElapsedMilliseconds;
            const long fadeIn = 120;
            const long hold = 1800;
            const long fadeOut = 240;
            const double peak = 0.94;

            if (ms < fadeIn)
                Opacity = peak * (ms / (double)fadeIn);
            else if (ms < fadeIn + hold)
                Opacity = peak;
            else if (ms < fadeIn + hold + fadeOut)
                Opacity = peak * (1.0 - ((ms - fadeIn - hold) / (double)fadeOut));
            else
            {
                _animTimer.Stop();
                Opacity = 0.0;
                Hide();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(20, 24, 32));

            using (Pen border = new Pen(Color.FromArgb(46, 56, 72), 1f))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            using (SolidBrush bar = new SolidBrush(_accent))
                g.FillRectangle(bar, 0, 0, 5, Height);

            // Mini status badge
            using (SolidBrush badgeBg = new SolidBrush(Color.FromArgb(45, _accent)))
                g.FillEllipse(badgeBg, 16, 19, 34, 34);
            using (Pen badgeRing = new Pen(_accent, 2.2f))
                g.DrawEllipse(badgeRing, 18, 21, 30, 30);
            using (SolidBrush core = new SolidBrush(_accent))
                g.FillEllipse(core, 28, 31, 10, 10);

            using (SolidBrush tb = new SolidBrush(Color.FromArgb(236, 242, 248)))
                g.DrawString(_title, _fTitle, tb, new RectangleF(62, 14, Width - 74, 22));
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(155, 168, 184)))
                g.DrawString(_subtitle, _fSub, sb, new RectangleF(62, 38, Width - 74, 20));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animTimer.Stop();
                _animTimer.Dispose();
                _fTitle.Dispose();
                _fSub.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class StatsForm : Form
    {
        private readonly DriverEngine _engine;
        private readonly Action _openTester;
        private readonly Action _openConfig;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly Label _lblHeader;
        private readonly Label _lblConn, _lblVigem, _lblSteam, _lblPerf, _lblGremlin, _lblOut;
        private readonly Button _btnDesktop, _btnGamepad;
        private readonly CheckBox _chkSteam, _chkTrackball, _chkHaptics, _chkToasts;
        private readonly ComboBox _cmbFriction, _cmbSens, _cmbScroll, _cmbSwitch, _cmbHoldMs;
        private bool _updatingUi = false;

        public StatsForm(DriverEngine engine, Action openTester, Action openConfig)
        {
            _engine = engine;
            _openTester = openTester;
            _openConfig = openConfig;
            Text = "Steam Controller (Xinput) — Live Stats & Trackpad Options";
            ClientSize = new Size(464, 504);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(18, 22, 28);
            ForeColor = Color.FromArgb(225, 232, 240);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Font mono = new Font("Consolas", 9.0f);
            Font hdr = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            Font lblFont = new Font("Segoe UI", 8.5f);

            _lblHeader = new Label
            {
                Text = "Steam Controller (Xinput) — Switch: " + SwitchMeta.Label(_engine.Settings.DesktopSwitch),
                Font = hdr,
                ForeColor = Color.FromArgb(90, 210, 255),
                Location = new Point(14, 10),
                Size = new Size(436, 20)
            };
            Controls.Add(_lblHeader);

            _btnDesktop = new Button { Text = "Desktop Mode (Steam Default)", Location = new Point(14, 36), Size = new Size(212, 30), FlatStyle = FlatStyle.Flat };
            _btnGamepad = new Button { Text = "Gamepad Mode (Xbox 360 Only)", Location = new Point(236, 36), Size = new Size(214, 30), FlatStyle = FlatStyle.Flat };
            _btnDesktop.Click += (s, e) => { _engine.SetStandaloneMode(true, true); RefreshNow(); };
            _btnGamepad.Click += (s, e) => { _engine.SetStandaloneMode(false, true); RefreshNow(); };
            Controls.Add(_btnDesktop);
            Controls.Add(_btnGamepad);

            _chkTrackball = new CheckBox { Text = "Trackball Inertia", Location = new Point(16, 78), Size = new Size(135, 22), ForeColor = ForeColor };
            _chkHaptics = new CheckBox { Text = "Trackpad Haptics", Location = new Point(156, 78), Size = new Size(140, 22), ForeColor = ForeColor };
            _chkSteam = new CheckBox { Text = "Yield to Steam", Location = new Point(304, 78), Size = new Size(146, 22), ForeColor = ForeColor };
            _chkTrackball.CheckedChanged += (s, e) => { if (!_updatingUi) _engine.Settings.SetTrackballEnabled(_chkTrackball.Checked); };
            _chkHaptics.CheckedChanged += (s, e) => { if (!_updatingUi) _engine.Settings.SetTrackpadHaptics(_chkHaptics.Checked); };
            _chkSteam.CheckedChanged += (s, e) => { if (!_updatingUi) _engine.Settings.SetYieldToSteam(_chkSteam.Checked); };
            Controls.Add(_chkTrackball);
            Controls.Add(_chkHaptics);
            Controls.Add(_chkSteam);

            Controls.Add(new Label { Text = "Friction:", Font = lblFont, Location = new Point(14, 114), Size = new Size(56, 18) });
            _cmbFriction = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(70, 111), Size = new Size(78, 22) };
            _cmbFriction.Items.AddRange(new object[] { "Low", "Medium", "High" });
            _cmbFriction.SelectedIndexChanged += (s, e) => { if (!_updatingUi) _engine.Settings.SetTrackballFriction((FrictionPreset)_cmbFriction.SelectedIndex); };
            Controls.Add(_cmbFriction);

            Controls.Add(new Label { Text = "Sens:", Font = lblFont, Location = new Point(158, 114), Size = new Size(38, 18) });
            _cmbSens = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(196, 111), Size = new Size(78, 22) };
            _cmbSens.Items.AddRange(new object[] { "Low", "Medium", "High" });
            _cmbSens.SelectedIndexChanged += (s, e) =>
            {
                if (_updatingUi) return;
                double v = _cmbSens.SelectedIndex == 0 ? 0.7 : (_cmbSens.SelectedIndex == 2 ? 1.4 : 1.0);
                _engine.Settings.SetTrackpadSensitivity(v);
            };
            Controls.Add(_cmbSens);

            Controls.Add(new Label { Text = "L-Pad Scroll:", Font = lblFont, Location = new Point(284, 114), Size = new Size(78, 18) });
            _cmbScroll = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(362, 111), Size = new Size(88, 22) };
            _cmbScroll.Items.AddRange(new object[] { "Circular", "Vertical" });
            _cmbScroll.SelectedIndexChanged += (s, e) => { if (!_updatingUi) _engine.Settings.SetLeftPadScrollMode((ScrollMode)_cmbScroll.SelectedIndex); };
            Controls.Add(_cmbScroll);

            Controls.Add(new Label { Text = "Switch:", Font = lblFont, Location = new Point(14, 148), Size = new Size(50, 18) });
            _cmbSwitch = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(64, 145), Size = new Size(162, 22) };
            for (int i = 0; i < SwitchMeta.All.Length; i++)
                _cmbSwitch.Items.Add(SwitchMeta.Label(SwitchMeta.All[i]));
            _cmbSwitch.SelectedIndexChanged += (s, e) =>
            {
                if (_updatingUi || _cmbSwitch.SelectedIndex < 0) return;
                _engine.Settings.SetDesktopSwitch(SwitchMeta.All[_cmbSwitch.SelectedIndex]);
                RefreshNow();
            };
            Controls.Add(_cmbSwitch);

            Controls.Add(new Label { Text = "Hold:", Font = lblFont, Location = new Point(234, 148), Size = new Size(34, 18) });
            _cmbHoldMs = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(268, 145), Size = new Size(66, 22) };
            _cmbHoldMs.Items.AddRange(new object[] { "0.50s", "0.85s", "1.20s" });
            _cmbHoldMs.SelectedIndexChanged += (s, e) =>
            {
                if (_updatingUi) return;
                int ms = _cmbHoldMs.SelectedIndex == 0 ? 500 : (_cmbHoldMs.SelectedIndex == 2 ? 1200 : 850);
                _engine.Settings.SetDesktopSwitchHoldMs(ms);
            };
            Controls.Add(_cmbHoldMs);

            _chkToasts = new CheckBox { Text = "Mode Toasts", Location = new Point(346, 147), Size = new Size(106, 22), ForeColor = ForeColor };
            _chkToasts.CheckedChanged += (s, e) => { if (!_updatingUi) _engine.Settings.SetShowModeToasts(_chkToasts.Checked); };
            Controls.Add(_chkToasts);

            _lblConn = MakeReadout(mono, 202, 24);
            _lblVigem = MakeReadout(mono, 232, 24);
            _lblSteam = MakeReadout(mono, 262, 24);
            _lblPerf = MakeReadout(mono, 294, 44);
            _lblGremlin = MakeReadout(mono, 346, 42);
            _lblOut = MakeReadout(mono, 396, 58);

            Button btnCfg = new Button
            {
                Text = "Controller Configurator...",
                Location = new Point(14, 462),
                Size = new Size(212, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(32, 130, 74),
                ForeColor = Color.White
            };
            btnCfg.Click += (s, e) => { if (_openConfig != null) _openConfig(); };
            Controls.Add(btnCfg);

            Button btnTester = new Button
            {
                Text = "Hardware Tester...",
                Location = new Point(238, 462),
                Size = new Size(212, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(28, 72, 108),
                ForeColor = Color.White
            };
            btnTester.Click += (s, e) => { if (_openTester != null) _openTester(); };
            Controls.Add(btnTester);

            _timer = new System.Windows.Forms.Timer { Interval = 100 };
            _timer.Tick += (s, e) => { if (Visible) RefreshNow(); };
            _timer.Start();

            FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };
        }

        private Label MakeReadout(Font font, int y, int h)
        {
            Label l = new Label
            {
                Font = font,
                Location = new Point(14, y),
                Size = new Size(436, h),
                ForeColor = Color.FromArgb(205, 220, 235),
                BackColor = Color.FromArgb(26, 31, 40),
                Padding = new Padding(6, 4, 6, 4)
            };
            Controls.Add(l);
            return l;
        }

        private static void StyleToggle(Button b, bool active, Color activeColor)
        {
            b.BackColor = active ? activeColor : Color.FromArgb(40, 46, 56);
            b.ForeColor = active ? Color.White : Color.FromArgb(180, 190, 200);
        }

        public void RefreshNow()
        {
            StatsSnapshot s = _engine.GetStats();
            _updatingUi = true;
            _chkSteam.Checked = _engine.Settings.YieldToSteam;
            _chkTrackball.Checked = _engine.Settings.TrackballEnabled;
            _chkHaptics.Checked = _engine.Settings.TrackpadHaptics;
            _cmbFriction.SelectedIndex = (int)_engine.Settings.TrackballFriction;
            double sens = _engine.Settings.TrackpadSensitivity;
            _cmbSens.SelectedIndex = sens < 0.85 ? 0 : (sens > 1.2 ? 2 : 1);
            _cmbScroll.SelectedIndex = (int)_engine.Settings.LeftPadScrollMode;
            DesktopSwitchBinding curSw = _engine.Settings.DesktopSwitch;
            int swIdx = Array.IndexOf(SwitchMeta.All, curSw);
            _cmbSwitch.SelectedIndex = swIdx >= 0 ? swIdx : 0;
            int holdMs = _engine.Settings.DesktopSwitchHoldMs;
            _cmbHoldMs.SelectedIndex = holdMs <= 650 ? 0 : (holdMs >= 1050 ? 2 : 1);
            _cmbHoldMs.Enabled = SwitchMeta.IsHold(curSw);
            _chkToasts.Checked = _engine.Settings.ShowModeToasts;
            _updatingUi = false;

            _lblHeader.Text = "Steam Controller (Xinput) — Switch: " + SwitchMeta.Label(curSw);
            StyleToggle(_btnDesktop, s.StandaloneDesktop, Color.FromArgb(95, 75, 195));
            StyleToggle(_btnGamepad, !s.StandaloneDesktop, Color.FromArgb(32, 130, 74));

            string batt = (s.BatteryPct >= 1 && s.BatteryPct <= 100) ? (s.BatteryPct + "%") : "--";
            _lblConn.Text = s.HidConnected
                ? string.Format("HID:     {0}  |  Batt: {1}  |  Active: {2}", Protocol.PidLabel(s.HidPid), batt, s.DesktopActiveNow ? "Desktop" : "X360")
                : "HID:     Searching / Sleeping";

            _lblVigem.Text = s.VigemPlugged
                ? string.Format("ViGEm:   Steam Controller (Xinput) (Slot #{0})", s.VigemSerial)
                : (s.SteamYielded ? "ViGEm:   Unplugged (Yielded to Steam)" : "ViGEm:   Unplugged (Controller Sleeping)");

            _lblSteam.Text = s.SteamYielded
                ? "Steam:   RUNNING — YIELDED TO STEAM"
                : (s.SteamRunning ? "Steam:   Running (yield disabled)" : "Steam:   Not running");

            _lblPerf.Text = string.Format(
                "HID Rate: {0,4} Hz | UDP Push: {1,4} pkt/s | Gaps: {2}\r\n" +
                "Latency:  avg {3:0.0} us | p95 {4:0.0} us | max {5:0.0} us",
                s.HidHz, s.UdpPps, s.SeqGaps, s.LatAvgUs, s.LatP95Us, s.LatMaxUs);

            _lblGremlin.Text = s.GremlinConnected
                ? string.Format("Client:  CONNECTED ({0})\r\nStatus:  {1}",
                    Protocol.GremlinModeLabel(s.GremlinMode), s.AppFocused ? "Game focused (pure X360)" : ("Profile: " + s.ActiveProfileName))
                : string.Format("Profile: {0} ({1})\r\nStatus:  Native X360 + UDP bus ready", s.ActiveProfileName, s.ActiveActionSetName);

            _lblOut.Text = string.Format(
                "X360: LS({0,6},{1,6}) RS({2,6},{3,6}) LT:{4,3} RT:{5,3} B:0x{6:X4}\r\n" +
                "Desktop: RPad=Trackball  LPad=Scroll  L2/R2=RMB/LMB  L4/L5=Shift/Win\r\n" +
                "         R4/R5=PgUp/PgDn  L1/R1=Ctrl/Alt  A/B/Y=Ent/Esc/Spc  Menu=Tab",
                s.OutLx, s.OutLy, s.OutRx, s.OutRy, s.OutLt, s.OutRt, s.OutButtons);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Stop(); _timer.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal sealed class TrayAppContext : ApplicationContext
    {
        private readonly DriverEngine _engine;
        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _miStatus;
        private readonly ToolStripMenuItem _miDesktop, _miGamepad;
        private readonly ToolStripMenuItem _miTrackball, _miHaptics, _miSteam, _miToasts;
        private readonly ToolStripMenuItem _miFricLow, _miFricMed, _miFricHigh;
        private readonly ToolStripMenuItem _miSensLow, _miSensMed, _miSensHigh;
        private readonly ToolStripMenuItem _miScrCirc, _miScrVert;
        private readonly ToolStripMenuItem[] _miSwitches;
        private readonly StatsForm _statsForm;
        private readonly HardwareTesterForm _testerForm;
        private readonly WebUiServer _webServer;
        private readonly ModeToastForm _toastForm;
        private readonly ToolStripMenuItem _subProfiles;
        private readonly ToolStripMenuItem _miAutoSwitch;
        private readonly System.Windows.Forms.Timer _iconTimer;
        private int _tickCount = 0;
        private string _lastIconKey = "";
        private Icon _currentIcon = null;

        public TrayAppContext(DriverEngine engine)
        {
            _engine = engine;
            _testerForm = new HardwareTesterForm(engine);
            _statsForm = new StatsForm(engine, ShowTester, ShowConfig);
            _toastForm = new ModeToastForm();
            IntPtr _forceHandle = _statsForm.Handle;
            if (_forceHandle == IntPtr.Zero) { }
            _webServer = new WebUiServer(engine, MarshalOpenTester, MarshalBrowseVdf);
            _webServer.Start();

            ContextMenuStrip menu = new ContextMenuStrip();
            _miStatus = new ToolStripMenuItem("Steam Controller (Xinput): Starting...") { Enabled = false };

            _miDesktop = new ToolStripMenuItem("Standalone: Desktop Mode (Steam Default)");
            _miGamepad = new ToolStripMenuItem("Standalone: Gamepad Mode (Xbox 360 Only)");
            _miDesktop.Click += (s, e) => { _engine.SetStandaloneMode(true, true); UpdateTray(); };
            _miGamepad.Click += (s, e) => { _engine.SetStandaloneMode(false, true); UpdateTray(); };

            ToolStripMenuItem subSwitch = new ToolStripMenuItem("Desktop Switch Trigger");
            _miSwitches = new ToolStripMenuItem[SwitchMeta.All.Length];
            for (int i = 0; i < SwitchMeta.All.Length; i++)
            {
                DesktopSwitchBinding b = SwitchMeta.All[i];
                ToolStripMenuItem mi = new ToolStripMenuItem(SwitchMeta.Label(b));
                mi.Click += (s, e) => { _engine.Settings.SetDesktopSwitch(b); UpdateTray(); };
                _miSwitches[i] = mi;
                subSwitch.DropDownItems.Add(mi);
            }

            _miToasts = new ToolStripMenuItem("Show Mode Toasts");
            _miToasts.Click += (s, e) => { _engine.Settings.SetShowModeToasts(!_engine.Settings.ShowModeToasts); UpdateTray(); };

            ToolStripMenuItem subTrackpad = new ToolStripMenuItem("Trackpad Options");
            _miTrackball = new ToolStripMenuItem("Trackball Inertia");
            _miHaptics = new ToolStripMenuItem("Trackpad Haptics");
            _miTrackball.Click += (s, e) => { _engine.Settings.SetTrackballEnabled(!_engine.Settings.TrackballEnabled); UpdateTray(); };
            _miHaptics.Click += (s, e) => { _engine.Settings.SetTrackpadHaptics(!_engine.Settings.TrackpadHaptics); UpdateTray(); };

            ToolStripMenuItem subFric = new ToolStripMenuItem("Trackball Friction");
            _miFricLow = new ToolStripMenuItem("Low");
            _miFricMed = new ToolStripMenuItem("Medium");
            _miFricHigh = new ToolStripMenuItem("High");
            _miFricLow.Click += (s, e) => { _engine.Settings.SetTrackballFriction(FrictionPreset.Low); UpdateTray(); };
            _miFricMed.Click += (s, e) => { _engine.Settings.SetTrackballFriction(FrictionPreset.Medium); UpdateTray(); };
            _miFricHigh.Click += (s, e) => { _engine.Settings.SetTrackballFriction(FrictionPreset.High); UpdateTray(); };
            subFric.DropDownItems.AddRange(new ToolStripItem[] { _miFricLow, _miFricMed, _miFricHigh });

            ToolStripMenuItem subSens = new ToolStripMenuItem("Trackpad Sensitivity");
            _miSensLow = new ToolStripMenuItem("Low (0.7x)");
            _miSensMed = new ToolStripMenuItem("Medium (1.0x)");
            _miSensHigh = new ToolStripMenuItem("High (1.4x)");
            _miSensLow.Click += (s, e) => { _engine.Settings.SetTrackpadSensitivity(0.7); UpdateTray(); };
            _miSensMed.Click += (s, e) => { _engine.Settings.SetTrackpadSensitivity(1.0); UpdateTray(); };
            _miSensHigh.Click += (s, e) => { _engine.Settings.SetTrackpadSensitivity(1.4); UpdateTray(); };
            subSens.DropDownItems.AddRange(new ToolStripItem[] { _miSensLow, _miSensMed, _miSensHigh });

            ToolStripMenuItem subScroll = new ToolStripMenuItem("Left Pad Scroll Mode");
            _miScrCirc = new ToolStripMenuItem("Circular (Steam Default)");
            _miScrVert = new ToolStripMenuItem("Vertical");
            _miScrCirc.Click += (s, e) => { _engine.Settings.SetLeftPadScrollMode(ScrollMode.Circular); UpdateTray(); };
            _miScrVert.Click += (s, e) => { _engine.Settings.SetLeftPadScrollMode(ScrollMode.Vertical); UpdateTray(); };
            subScroll.DropDownItems.AddRange(new ToolStripItem[] { _miScrCirc, _miScrVert });

            subTrackpad.DropDownItems.AddRange(new ToolStripItem[] { _miTrackball, _miHaptics, new ToolStripSeparator(), subFric, subSens, subScroll });

            _miSteam = new ToolStripMenuItem("Yield to Steam (Auto-Pause)");
            _miSteam.Click += (s, e) => { _engine.Settings.SetYieldToSteam(!_engine.Settings.YieldToSteam); UpdateTray(); };

            ToolStripMenuItem miConfig = new ToolStripMenuItem("Controller Configurator & Profiles...");
            miConfig.Font = new Font(miConfig.Font, FontStyle.Bold);
            ToolStripMenuItem miImport = new ToolStripMenuItem("Copy / Import Profile from Steam...");
            _subProfiles = new ToolStripMenuItem("Active Profile");
            _miAutoSwitch = new ToolStripMenuItem("Auto-Switch Profiles by App (.exe)");
            _miAutoSwitch.Click += (s, e) => { _engine.Settings.SetAutoSwitchProfiles(!_engine.Settings.AutoSwitchProfiles); UpdateTray(); };

            ToolStripMenuItem miTester = new ToolStripMenuItem("Controller Hardware Tester...");
            ToolStripMenuItem miStats = new ToolStripMenuItem("Live Stats & Latency...");
            ToolStripMenuItem miExit = new ToolStripMenuItem("Exit");
            miConfig.Click += (s, e) => ShowConfig();
            miImport.Click += (s, e) => AppWindowLauncher.OpenConfigurator("#browse");
            miTester.Click += (s, e) => ShowTester();
            miStats.Click += (s, e) => ShowStats();
            miExit.Click += (s, e) => ExitApp();

            menu.Items.AddRange(new ToolStripItem[]
            {
                _miStatus,
                new ToolStripSeparator(),
                miConfig,
                miImport,
                _subProfiles,
                _miAutoSwitch,
                new ToolStripSeparator(),
                _miDesktop,
                _miGamepad,
                subSwitch,
                _miToasts,
                subTrackpad,
                new ToolStripSeparator(),
                _miSteam,
                new ToolStripSeparator(),
                miTester,
                miStats,
                miExit
            });
            menu.Opening += (s, e) => UpdateTray();

            _tray = new NotifyIcon
            {
                ContextMenuStrip = menu,
                Text = "Steam Controller (Xinput)",
                Visible = true
            };
            _tray.DoubleClick += (s, e) => ShowConfig();

            _iconTimer = new System.Windows.Forms.Timer { Interval = 120 };
            _iconTimer.Tick += (s, e) =>
            {
                ToastMessage msg;
                while (_engine.TryDequeueToast(out msg))
                    _toastForm.ShowMessage(msg.Title, msg.Subtitle, msg.Accent);
                _tickCount++;
                if (_tickCount >= 4)
                {
                    _tickCount = 0;
                    UpdateTray();
                }
            };
            _iconTimer.Start();

            UpdateTray();
        }

        private void MarshalOpenTester()
        {
            if (_statsForm.InvokeRequired) _statsForm.BeginInvoke(new Action(ShowTester));
            else ShowTester();
        }

        private string MarshalBrowseVdf()
        {
            string chosen = "";
            Action dlgAct = delegate
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Filter = "Steam Controller Config (*.vdf)|*.vdf|All Files (*.*)|*.*";
                    string sr = SteamDiscovery.FindSteamRoot();
                    if (!string.IsNullOrEmpty(sr)) ofd.InitialDirectory = sr;
                    if (ofd.ShowDialog() == DialogResult.OK) chosen = ofd.FileName;
                }
            };
            if (_statsForm.InvokeRequired) _statsForm.Invoke(dlgAct);
            else dlgAct();
            return chosen;
        }

        private void ShowConfig()
        {
            AppWindowLauncher.OpenConfigurator("");
        }

        private void ShowTester()
        {
            if (!_testerForm.Visible) _testerForm.Show();
            _testerForm.BringToFront();
            _testerForm.Activate();
        }

        private void ShowStats()
        {
            _statsForm.RefreshNow();
            if (!_statsForm.Visible) _statsForm.Show();
            _statsForm.BringToFront();
            _statsForm.Activate();
        }

        private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath path = new GraphicsPath();
            float d = r * 2f;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Icon BuildStatusIcon(Color accent)
        {
            using (Bitmap master = new Bitmap(64, 64, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(master))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                using (GraphicsPath badge = RoundedRect(2f, 2f, 60f, 60f, 13f))
                {
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, 18, 25, 36)))
                        g.FillPath(bg, badge);
                    using (Pen rim = new Pen(accent, 4.5f))
                        g.DrawPath(rim, badge);
                }

                // Stylized Steam Controller silhouette
                using (GraphicsPath body = new GraphicsPath())
                {
                    PointF[] pts = new PointF[]
                    {
                        new PointF(20, 20), new PointF(44, 20), new PointF(51, 24),
                        new PointF(55, 34), new PointF(54, 46), new PointF(48, 49),
                        new PointF(42, 43), new PointF(38, 37), new PointF(26, 37),
                        new PointF(22, 43), new PointF(16, 49), new PointF(10, 46),
                        new PointF(9, 34), new PointF(13, 24)
                    };
                    body.AddClosedCurve(pts, 0.38f);
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(245, 228, 236, 246)))
                        g.FillPath(sb, body);
                }

                // Dual circular trackpads
                using (SolidBrush pd = new SolidBrush(Color.FromArgb(255, 24, 34, 48)))
                {
                    g.FillEllipse(pd, 13, 24, 13, 13);
                    g.FillEllipse(pd, 38, 24, 13, 13);
                }

                // Center status-colored XInput guide LED
                using (SolidBrush ledBg = new SolidBrush(Color.FromArgb(255, 14, 20, 28)))
                    g.FillEllipse(ledBg, 26, 25, 12, 12);
                using (SolidBrush led = new SolidBrush(accent))
                    g.FillEllipse(led, 28, 27, 8, 8);

                using (Bitmap small = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (Graphics sg = Graphics.FromImage(small))
                {
                    sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    sg.SmoothingMode = SmoothingMode.HighQuality;
                    sg.DrawImage(master, 0, 0, 32, 32);
                    IntPtr hIcon = small.GetHicon();
                    try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
                    finally { Native.DestroyIcon(hIcon); }
                }
            }
        }

        private void UpdateTray()
        {
            StatsSnapshot s = _engine.GetStats();
            _miAutoSwitch.Checked = _engine.Settings.AutoSwitchProfiles;
            _subProfiles.DropDownItems.Clear();
            ControllerProfile[] profs = _engine.Profiles.ListAll();
            for (int i = 0; i < profs.Length; i++)
            {
                ControllerProfile p = profs[i];
                ToolStripMenuItem pi = new ToolStripMenuItem(p.ToString());
                pi.Checked = string.Equals(p.Id, _engine.Settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase);
                string capId = p.Id;
                pi.Click += (snd, ev) =>
                {
                    _engine.Settings.SetActiveProfileId(capId);
                    _engine.EnqueueToast("Profile: " + p.Name, "Switched active profile", Color.FromArgb(56, 189, 248));
                    UpdateTray();
                };
                _subProfiles.DropDownItems.Add(pi);
            }
            _miDesktop.Checked = s.StandaloneDesktop;
            _miGamepad.Checked = !s.StandaloneDesktop;
            _miToasts.Checked = _engine.Settings.ShowModeToasts;
            DesktopSwitchBinding curSw = _engine.Settings.DesktopSwitch;
            for (int i = 0; i < SwitchMeta.All.Length; i++)
                _miSwitches[i].Checked = SwitchMeta.All[i] == curSw;
            _miSteam.Checked = _engine.Settings.YieldToSteam;
            _miTrackball.Checked = _engine.Settings.TrackballEnabled;
            _miHaptics.Checked = _engine.Settings.TrackpadHaptics;
            _miFricLow.Checked = _engine.Settings.TrackballFriction == FrictionPreset.Low;
            _miFricMed.Checked = _engine.Settings.TrackballFriction == FrictionPreset.Medium;
            _miFricHigh.Checked = _engine.Settings.TrackballFriction == FrictionPreset.High;
            double sens = _engine.Settings.TrackpadSensitivity;
            _miSensLow.Checked = sens < 0.85;
            _miSensMed.Checked = sens >= 0.85 && sens <= 1.2;
            _miSensHigh.Checked = sens > 1.2;
            _miScrCirc.Checked = _engine.Settings.LeftPadScrollMode == ScrollMode.Circular;
            _miScrVert.Checked = _engine.Settings.LeftPadScrollMode == ScrollMode.Vertical;

            string key;
            Color color;
            string status;
            if (s.SteamYielded)
            {
                key = "amber";
                color = Color.FromArgb(245, 166, 35);
                status = "Yielded to Steam (Paused)";
            }
            else if (!s.HidConnected)
            {
                key = "gray";
                color = Color.FromArgb(128, 138, 152);
                status = "Status: Controller Sleeping (XInput Off)";
            }
            else if (s.DesktopActiveNow)
            {
                key = "purple";
                color = Color.FromArgb(125, 95, 235);
                status = string.Format("Desktop Mode • {0} Hz", s.HidHz);
            }
            else if (s.AppFocused)
            {
                key = "green";
                color = Color.FromArgb(52, 211, 118);
                status = string.Format("Game Active • X360 • {0} Hz", s.HidHz);
            }
            else
            {
                key = "green";
                color = Color.FromArgb(52, 211, 118);
                status = string.Format("Controller Mode • {0} Hz", s.HidHz);
            }

            _miStatus.Text = status;
            string tip = "SC Xinput: " + status;
            _tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;

            if (key != _lastIconKey)
            {
                Icon next = BuildStatusIcon(color);
                Icon prev = _currentIcon;
                _currentIcon = next;
                _tray.Icon = next;
                _lastIconKey = key;
                if (prev != null) prev.Dispose();
            }
        }

        private void ExitApp()
        {
            _iconTimer.Stop();
            _tray.Visible = false;
            _webServer.Dispose();
            _testerForm.Dispose();
            _statsForm.Dispose();
            _toastForm.Dispose();
            if (_currentIcon != null) { _currentIcon.Dispose(); _currentIcon = null; }
            _tray.Dispose();
            ExitThread();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\SC_XInput_Bridge_v1", out createdNew))
            {
                if (!createdNew) return 0;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                SettingsStore settings = new SettingsStore(exeDir);
                using (DriverEngine engine = new DriverEngine(settings))
                {
                    if (!engine.Start()) return 2;
                    Application.Run(new TrayAppContext(engine));
                }
            }
            return 0;
        }
    }
}
