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
using System.Text;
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

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowW(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, System.Text.StringBuilder lpExeName, ref uint lpdwSize);

        public static string GetForegroundProcessExeName()
        {
            string exe;
            int pid;
            GetForegroundProcessInfo(out exe, out pid);
            return exe;
        }

        public static void GetForegroundProcessInfo(out string exeName, out int pidOut)
        {
            exeName = "";
            pidOut = 0;
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return;
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return;
                pidOut = unchecked((int)pid);
                IntPtr hProc = OpenProcess(0x1000u, false, pid);
                if (hProc == IntPtr.Zero) return;
                try
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder(512);
                    uint cap = (uint)sb.Capacity;
                    if (QueryFullProcessImageNameW(hProc, 0, sb, ref cap))
                        exeName = Path.GetFileName(sb.ToString()).ToLowerInvariant();
                }
                finally { CloseHandle(hProc); }
            }
            catch { }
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

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODEW
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public ushort dmSpecVersion;
            public ushort dmDriverVersion;
            public ushort dmSize;
            public ushort dmDriverExtra;
            public uint dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public uint dmDisplayOrientation;
            public uint dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel;
            public uint dmPelsWidth;
            public uint dmPelsHeight;
            public uint dmDisplayFlags;
            public uint dmDisplayFrequency;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

        private static readonly object _mouseScaleLock = new object();
        private static readonly Stopwatch _mouseScaleClock = Stopwatch.StartNew();
        private static long _mouseScaleLastMs = -2000;
        private static double _mouseScaleCached = 1.0;

        /// <summary>
        /// Scales trackpad/joystick mouse deltas relative to primary display physical height (2160p = 1.00x).
        /// Keeps 2160p unchanged while slowing 1280x800 (~0.37x) / 1080p (~0.50x) to match native SteamOS feel.
        /// </summary>
        public static double GetDisplayMouseScale()
        {
            long now = _mouseScaleClock.ElapsedMilliseconds;
            lock (_mouseScaleLock)
            {
                if (_mouseScaleLastMs >= 0 && (now - _mouseScaleLastMs) < 1000)
                    return _mouseScaleCached;
                _mouseScaleLastMs = now;
                int h = 0;
                try
                {
                    DEVMODEW dm = new DEVMODEW();
                    dm.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW));
                    if (EnumDisplaySettingsW(null, -1, ref dm) && dm.dmPelsHeight > 0)
                        h = (int)dm.dmPelsHeight;
                }
                catch { }
                if (h <= 0)
                {
                    try
                    {
                        Screen ps = Screen.PrimaryScreen;
                        if (ps != null && ps.Bounds.Height > 0)
                            h = ps.Bounds.Height;
                    }
                    catch { }
                }
                double scale = h > 0 ? (h / 2160.0) : 1.0;
                if (scale < 0.35) scale = 0.35;
                if (scale > 1.50) scale = 1.50;
                _mouseScaleCached = scale;
                return scale;
            }
        }

        public static void SendKeyCombo(ushort modVk, ushort keyVk)
        {
            SendKey(modVk, true, false);
            SendKey(keyVk, true, false);
            SendKey(keyVk, false, false);
            SendKey(modVk, false, false);
        }
    }

    internal static class Protocol
    {
        public const int Port = 41955;
        public const int DeckStreamPort = 41957;
        public const int DeckGremlinPort = 41958;

        public const uint MagicPing = 0x53435830;   // "SCX0"
        public const uint MagicLegacy = 0x53435831; // "SCX1" (also ping reply magic)
        public const uint MagicGate = 0x53435832;   // "SCX2"
        public const uint MagicHaptic = 0x53435833; // "SCX3"
        public const uint MagicUnsub = 0x53435834;  // "SCX4"
        public const uint MagicPush = 0x52435331;   // "SCR1"

        public const uint MagicDeckDiscover = 0x53434430;      // "SCD0"
        public const uint MagicDeckDiscoverReply = 0x53434431; // "SCD1"
        public const uint MagicDeckFrame = 0x53434432;         // "SCD2" (68 B)
        public const uint MagicDeckFrameRaw = 0x53434433;      // "SCD3" (132 B, includes raw 64B Neptune HID)
        public const uint MagicDeckBye = 0x53434434;           // "SCD4" (20 B)
        public const uint MagicDeckTouch = 0x53434454;         // "SCDT" (104 B, 10-slot multi-touch snapshot)
        public const uint MagicDeckHapticRaw = 0x53434448;     // "SCDH" (68 B, PC->Deck raw 64B Valve haptic/rumble)

        public const byte FlagHidConnected = 0x01;
        public const byte FlagSteamYielded = 0x02;
        public const byte FlagWantRawNeptune = 0x04;
        public const byte FlagVigemPlugged = 0x08;
        public const byte FlagHasStateData = 0x10;
        public const byte FlagExternalXInputActive = 0x20;

        public const ushort SubFlagAppFocused = 0x0001;

        public const byte GremlinModeDesktop = 5;

        public const ushort ValveVid = 0x28DE;
        public const ushort PidNeptuneDeck = 0x1205;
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

        public static bool IsNeptunePid(ushort pid)
        {
            return pid == PidNeptuneDeck;
        }

        public static bool IsSupportedValvePid(ushort pid)
        {
            return IsTritonPid(pid) || IsNeptunePid(pid);
        }

        public static string PidLabel(ushort pid)
        {
            if (pid == PidNeptuneDeck) return "Steam Deck";
            if (pid == PidWired) return "Wired USB";
            if (pid == PidBle) return "Bluetooth LE";
            if (pid == PidProteus) return "Wireless (Proteus)";
            if (pid == PidNereid) return "Wireless (Nereid)";
            return string.Format("0x{0:X4}", pid);
        }

        public static uint Fnv1a32(byte[] data)
        {
            uint h = 0x811C9DC5u;
            if (data != null)
            {
                for (int i = 0; i < data.Length; i++)
                {
                    h ^= data[i];
                    h = unchecked(h * 0x01000193u);
                }
            }
            return h == 0 ? 1u : h;
        }

        public static ushort PinHash16(string pin)
        {
            if (string.IsNullOrEmpty(pin)) return 0;
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(pin);
            uint h = 0x811C9DC5u;
            for (int i = 0; i < bytes.Length; i++)
            {
                h ^= bytes[i];
                h = unchecked(h * 0x01000193u);
            }
            ushort folded = (ushort)((h >> 16) ^ (h & 0xFFFFu));
            return folded == 0 ? (ushort)1 : folded;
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
        private static readonly object _pathCacheLock = new object();
        private static readonly Dictionary<string, TritonSlotInfo> _pathCache = new Dictionary<string, TritonSlotInfo>(StringComparer.OrdinalIgnoreCase);

        public bool IsReadOnly { get; private set; }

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
            var presentPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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

                        presentPaths.Add(path);

                        TritonSlotInfo cachedInfo;
                        bool inCache;
                        lock (_pathCacheLock)
                        {
                            inCache = _pathCache.TryGetValue(path, out cachedInfo);
                        }
                        if (inCache)
                        {
                            if (cachedInfo != null) list.Add(cachedInfo);
                            continue;
                        }

                        TritonSlotInfo probed = null;
                        IntPtr h = Native.CreateFileW(
                            path, 0, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                            IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
                        if (h == Native.INVALID_HANDLE_VALUE || h == IntPtr.Zero)
                            continue;
                        try
                        {
                            Native.HIDD_ATTRIBUTES attr = new Native.HIDD_ATTRIBUTES();
                            attr.Size = (uint)Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
                            if (Native.HidD_GetAttributes(h, ref attr) &&
                                attr.VendorID == Protocol.ValveVid &&
                                Protocol.IsSupportedValvePid(attr.ProductID))
                            {
                                IntPtr ppd;
                                if (Native.HidD_GetPreparsedData(h, out ppd))
                                {
                                    try
                                    {
                                        Native.HIDP_CAPS caps;
                                        if (Native.HidP_GetCaps(ppd, out caps) >= 0 &&
                                            caps.UsagePage == Protocol.UsagePage &&
                                            caps.Usage == Protocol.Usage)
                                        {
                                            probed = new TritonSlotInfo
                                            {
                                                Path = path,
                                                Pid = attr.ProductID,
                                                InLen = caps.InputReportByteLength,
                                                OutLen = caps.OutputReportByteLength,
                                                FeatLen = caps.FeatureReportByteLength
                                            };
                                        }
                                    }
                                    finally
                                    {
                                        Native.HidD_FreePreparsedData(ppd);
                                    }
                                }
                            }
                        }
                        finally
                        {
                            Native.CloseHandle(h);
                        }

                        lock (_pathCacheLock)
                        {
                            _pathCache[path] = probed;
                        }
                        if (probed != null) list.Add(probed);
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

            lock (_pathCacheLock)
            {
                List<string> stale = new List<string>();
                foreach (KeyValuePair<string, TritonSlotInfo> kv in _pathCache)
                {
                    if (!presentPaths.Contains(kv.Key)) stale.Add(kv.Key);
                }
                for (int i = 0; i < stale.Count; i++) _pathCache.Remove(stale[i]);
            }

            return list.ToArray();
        }

        public bool Open()
        {
            return Open(false);
        }

        public bool Open(bool readOnly)
        {
            uint access = readOnly ? Native.GENERIC_READ : (Native.GENERIC_READ | Native.GENERIC_WRITE);
            IntPtr h = Native.CreateFileW(
                Info.Path,
                access,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero,
                Native.OPEN_EXISTING,
                Native.FILE_FLAG_OVERLAPPED,
                IntPtr.Zero);
            if (h == Native.INVALID_HANDLE_VALUE || h == IntPtr.Zero)
                return false;
            IsReadOnly = readOnly;
            _handle = h;
            _readEv = Native.CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
            _writeEv = readOnly ? IntPtr.Zero : Native.CreateEventW(IntPtr.Zero, true, false, IntPtr.Zero);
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
            if (IsReadOnly || _handle == Native.INVALID_HANDLE_VALUE || _handle == IntPtr.Zero || _writeEv == IntPtr.Zero)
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
            if (IsReadOnly || _handle == Native.INVALID_HANDLE_VALUE || _handle == IntPtr.Zero)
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
        public const ushort VidMicrosoft = 0x045E;
        public const ushort PidXbox360Default = 0x028E;
        public const ushort PidSteamController = 0x02A2;
        public const ushort PidSteamDeck = 0x02A1;
        public const string DefaultXbox360Name = "Controller (Xbox 360 For Windows)";
        public const string FriendlyControllerName = "Steam Controller (Xinput)";
        public const string FriendlyDeckName = "Steam Deck (Xinput)";

        private readonly ushort _vid;
        private readonly ushort _pid;
        private readonly string _friendlyName;
        private readonly object _ioLock = new object();
        private IntPtr _handle = Native.INVALID_HANDLE_VALUE;
        private uint _serial = 0;
        private readonly byte[] _reportBuf = new byte[20];

        public ushort VendorId { get { return _vid; } }
        public ushort ProductId { get { return _pid; } }
        public string FriendlyName { get { return _friendlyName; } }
        public uint Serial { get { lock (_ioLock) return _serial; } }
        public bool IsPluggedIn { get { lock (_ioLock) return _handle != Native.INVALID_HANDLE_VALUE && _handle != IntPtr.Zero && _serial != 0; } }

        public ViGEmX360() : this(VidMicrosoft, PidSteamController, FriendlyControllerName) { }

        public ViGEmX360(ushort vid, ushort pid, string friendlyName)
        {
            _vid = vid;
            _pid = pid;
            _friendlyName = friendlyName ?? FriendlyControllerName;
        }

        public static bool IsBusPresent()
        {
            return !string.IsNullOrEmpty(FindBusPath());
        }

        private static void WriteOemName(string subKeyPath, string oemName)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(subKeyPath))
                {
                    if (key != null)
                        key.SetValue("OEMName", oemName, RegistryValueKind.String);
                }
            }
            catch { }
        }

        public static void EnsureControllerLabel()
        {
            WriteOemName(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_045E&PID_02A2", FriendlyControllerName);
            WriteOemName(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_045E&PID_02A1", FriendlyDeckName);
            WriteOemName(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_045E&PID_028E", DefaultXbox360Name);
            VirtualAuxHidUsbipDevice.EnsureOemLabels();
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
                    Buffer.BlockCopy(BitConverter.GetBytes(_vid), 0, plugin, 12, 2);
                    Buffer.BlockCopy(BitConverter.GetBytes(_pid), 0, plugin, 14, 2);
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
        public string DeckActiveProfileId { get; private set; }
        public bool AutoSwitchProfiles { get; private set; }
        public bool RemoteDeckEnabled { get; private set; }
        public string RemoteDeckPin { get; private set; }
        public RemoteViGEmMode RemoteDeckViGEmMode { get; private set; }
        public bool EnableLegacyUdpServer { get; private set; }
        public bool EnableDsuServer { get; private set; }
        private readonly Dictionary<string, string> _deviceProfiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public SettingsStore(string _ignoredExeDir)
        {
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SteamControllerXInput");
            try { Directory.CreateDirectory(appData); } catch { }
            _path = Path.Combine(appData, "settings.ini");
            YieldToSteam = true;
            // Default to Desktop Mode on startup/wake (matching Steam Desktop Layout default)
            StandaloneDesktop = true;
            TrackballEnabled = true;
            TrackballFriction = FrictionPreset.Medium;
            TrackpadHaptics = true;
            TrackpadSensitivity = 1.0;
            LeftPadScrollMode = ScrollMode.Circular;
            DesktopSwitch = DesktopSwitchBinding.HoldHamburger;
            DesktopSwitchHoldMs = 850;
            ShowModeToasts = true;
            ActiveProfileId = "builtin_steam_desktop";
            DeckActiveProfileId = "builtin_deck_desktop";
            AutoSwitchProfiles = true;
            RemoteDeckEnabled = true;
            RemoteDeckPin = "";
            RemoteDeckViGEmMode = RemoteViGEmMode.Auto;
            EnableLegacyUdpServer = false;
            EnableDsuServer = true;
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
                            ActiveProfileId = string.Equals(val, "builtin_udp_gremlin", StringComparison.OrdinalIgnoreCase) ? "builtin_default" : val;
                        else if (key.Equals("DeckActiveProfileId", StringComparison.OrdinalIgnoreCase))
                            DeckActiveProfileId = (string.IsNullOrEmpty(val) || string.Equals(val, "builtin_deck_udp_gremlin", StringComparison.OrdinalIgnoreCase)) ? "builtin_deck_default" : val;
                        else if (key.Equals("AutoSwitchProfiles", StringComparison.OrdinalIgnoreCase))
                            AutoSwitchProfiles = ParseBool(val);
                        else if (key.Equals("RemoteDeckEnabled", StringComparison.OrdinalIgnoreCase))
                            RemoteDeckEnabled = ParseBool(val);
                        else if (key.Equals("RemoteDeckPin", StringComparison.OrdinalIgnoreCase))
                            RemoteDeckPin = val;
                        else if (key.Equals("RemoteDeckViGEmMode", StringComparison.OrdinalIgnoreCase))
                        {
                            RemoteViGEmMode vm;
                            if (Enum.TryParse(val, true, out vm)) RemoteDeckViGEmMode = vm;
                        }
                        else if (key.Equals("enable_legacy_udp_server", StringComparison.OrdinalIgnoreCase) ||
                                 key.Equals("EnableLegacyUdpServer", StringComparison.OrdinalIgnoreCase))
                        {
                            EnableLegacyUdpServer = ParseBool(val);
                        }
                        else if (key.Equals("enable_dsu_server", StringComparison.OrdinalIgnoreCase) ||
                                 key.Equals("EnableDsuServer", StringComparison.OrdinalIgnoreCase))
                        {
                            EnableDsuServer = ParseBool(val);
                        }
                        else if (key.StartsWith("DeviceProfile.", StringComparison.OrdinalIgnoreCase))
                        {
                            string devId = key.Substring("DeviceProfile.".Length).Trim();
                            if (!string.IsNullOrEmpty(devId) && !string.IsNullOrEmpty(val))
                                _deviceProfiles[devId] = val;
                        }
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
                    List<string> lines = new List<string>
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
                        "ActiveProfileId=" + (ActiveProfileId ?? "builtin_steam_desktop"),
                        "DeckActiveProfileId=" + (DeckActiveProfileId ?? "builtin_deck_desktop"),
                        "AutoSwitchProfiles=" + (AutoSwitchProfiles ? "1" : "0"),
                        "RemoteDeckEnabled=" + (RemoteDeckEnabled ? "1" : "0"),
                        "RemoteDeckPin=" + (RemoteDeckPin ?? ""),
                        "RemoteDeckViGEmMode=" + RemoteDeckViGEmMode.ToString(),
                        "enable_legacy_udp_server=" + (EnableLegacyUdpServer ? "1" : "0"),
                        "enable_dsu_server=" + (EnableDsuServer ? "1" : "0")
                    };
                    foreach (KeyValuePair<string, string> kv in _deviceProfiles)
                    {
                        if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                            lines.Add("DeviceProfile." + kv.Key + "=" + kv.Value);
                    }
                    File.WriteAllLines(_path, lines.ToArray());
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
        public void SetDeckActiveProfileId(string id) { lock (_lock) { DeckActiveProfileId = string.IsNullOrEmpty(id) ? "builtin_deck_desktop" : id; } Save(); }
        public void SetAutoSwitchProfiles(bool v) { lock (_lock) { AutoSwitchProfiles = v; } Save(); }
        public void SetRemoteDeckEnabled(bool v) { lock (_lock) { RemoteDeckEnabled = v; } Save(); }
        public void SetRemoteDeckPin(string pin) { lock (_lock) { RemoteDeckPin = pin ?? ""; } Save(); }
        public void SetRemoteDeckViGEmMode(RemoteViGEmMode v) { lock (_lock) { RemoteDeckViGEmMode = v; } Save(); }
        public void SetEnableLegacyUdpServer(bool v) { lock (_lock) { EnableLegacyUdpServer = v; } Save(); }
        public void SetEnableDsuServer(bool v) { lock (_lock) { EnableDsuServer = v; } Save(); }

        public string GetProfileForDevice(string deviceId, string controllerType)
        {
            string norm = ControllerTypes.Normalize(controllerType);
            lock (_lock)
            {
                string specific;
                if (!string.IsNullOrEmpty(deviceId) && _deviceProfiles.TryGetValue(deviceId, out specific) && !string.IsNullOrEmpty(specific))
                    return specific;
                return norm == ControllerTypes.TypeSteamDeck
                    ? (string.IsNullOrEmpty(DeckActiveProfileId) ? "builtin_deck_desktop" : DeckActiveProfileId)
                    : (string.IsNullOrEmpty(ActiveProfileId) ? "builtin_steam_desktop" : ActiveProfileId);
            }
        }

        public void SetProfileForDevice(string deviceId, string controllerType, string profileId)
        {
            string norm = ControllerTypes.Normalize(controllerType);
            string fallback = norm == ControllerTypes.TypeSteamDeck ? "builtin_deck_desktop" : "builtin_steam_desktop";
            string eff = string.IsNullOrEmpty(profileId) ? fallback : profileId;
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(deviceId))
                    _deviceProfiles[deviceId] = eff;
                if (norm == ControllerTypes.TypeSteamDeck)
                    DeckActiveProfileId = eff;
                else
                    ActiveProfileId = eff;
            }
            Save();
        }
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

            double sens = settings.TrackpadSensitivity * Native.GetDisplayMouseScale();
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
        public string ActiveProfileId;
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

        public int ConnectedDeviceCount;
        public bool DeckConnected;
        public string DeckDisplayName;
        public string DeckEndpoint;
        public int DeckBatteryPct;
        public bool DeckVigemPlugged;
        public uint DeckVigemSerial;
        public bool DeckVigemSuppressed;
        public int DeckHz;
        public bool DeckGremlinConnected;
        public bool ExternalX360Detected;
        public bool RemoteDeckEnabled;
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
        private const int MaintIntervalMs = 2500;
        private const int StatusHeartbeatMs = 200;
        private const int HidScanIntervalMs = 1500;
        private const int ExternalDetectIntervalMs = 400;

        private sealed class ConsumerBus
        {
            public readonly int Port;
            public UdpClient Udp;
            public Thread Thread;
            public volatile bool Stop;
            public readonly object SubLock = new object();
            public IPEndPoint SubEp;
            public long LastSubMs = -10000;
            public ushort SubFlags;
            public byte GremlinMode = 4;
            public ushort LastClientSeq;
            public readonly byte[] PushBuf = new byte[54];

            public ConsumerBus(int port) { Port = port; }
        }

        private sealed class HidSlotWorker
        {
            public string DeviceId;
            public TritonSlotInfo Info;
            public Thread Thread;
            public volatile bool Stop;
        }

        public readonly SettingsStore Settings;
        public readonly ProfileStore Profiles = new ProfileStore();

        private readonly object _sessionsLock = new object();
        private readonly Dictionary<string, ControllerSession> _sessions = new Dictionary<string, ControllerSession>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HidSlotWorker> _hidWorkers = new Dictionary<string, HidSlotWorker>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<uint, string> _knownDeckNames = new Dictionary<uint, string>();
        private readonly object _toastLock = new object();
        private readonly Queue<ToastMessage> _toasts = new Queue<ToastMessage>();

        public readonly DeckPairingManager DeckPairing = new DeckPairingManager();
        private readonly ConsumerBus _primaryBus = new ConsumerBus(Protocol.Port);
        private readonly ConsumerBus _deckBus = new ConsumerBus(Protocol.DeckGremlinPort);

        private volatile bool _running = false;
        private Thread _hidMgrThread;
        private Thread _remoteDeckThread;
        private Thread _watchThread;
        private UdpClient _remoteDeckUdp;
        private readonly object _remoteSendLock = new object();

        private volatile bool _steamRunning = false;
        private volatile bool _steamYielded = false;
        private long _steamYieldGraceUntilMs = 0;
        private volatile bool _testIsolate = false;
        private volatile bool _externalX360Detected = false;
        private volatile bool _streamingSessionActive = false;
        private readonly RemoteTouchInjector _remoteTouch = new RemoteTouchInjector();
        private long _touchRxCount = 0;

        public bool IsStreamingSessionActive { get { return _streamingSessionActive; } }
        public long TouchRxCount { get { return Interlocked.Read(ref _touchRxCount); } }
        public RemoteTouchInjector RemoteTouch { get { return _remoteTouch; } }
        private readonly SteamActiveProfileMonitor _steamProfileMonitor = new SteamActiveProfileMonitor();
        private readonly CemuhookDsuServer _dsuServer = new CemuhookDsuServer();
        private readonly object _extSetLock = new object();
        private string _extSetProfileId = null;
        private int _extSetIndex = -1;
        private long _extSetUntilMs = 0;

        public void SetExternalActionSet(string profileId, int setIndex, bool focused)
        {
            lock (_extSetLock)
            {
                if (!focused || string.IsNullOrEmpty(profileId) || setIndex < 0)
                {
                    _extSetProfileId = null;
                    _extSetIndex = -1;
                    _extSetUntilMs = 0;
                }
                else
                {
                    _extSetProfileId = profileId;
                    _extSetIndex = setIndex;
                    _extSetUntilMs = _sw.ElapsedMilliseconds + 60000L;
                }
            }
        }

        private int GetExternalActionSetForProfile(ControllerProfile prof, long nowMs)
        {
            lock (_extSetLock)
            {
                if (prof == null || _extSetIndex < 0 || string.IsNullOrEmpty(_extSetProfileId) || nowMs > _extSetUntilMs)
                    return -1;
                if (string.Equals(prof.Id, _extSetProfileId, StringComparison.OrdinalIgnoreCase))
                    return _extSetIndex;
                return -1;
            }
        }

        public void GetExternalActionSetDebug(out string profileId, out int setIndex)
        {
            lock (_extSetLock)
            {
                if (_extSetIndex < 0 || string.IsNullOrEmpty(_extSetProfileId) || _sw.ElapsedMilliseconds > _extSetUntilMs)
                {
                    profileId = "";
                    setIndex = -1;
                }
                else
                {
                    profileId = _extSetProfileId;
                    setIndex = _extSetIndex;
                }
            }
        }

        // Streaming Steam Big Picture Mode system button forwarding (Ctrl+1 / Ctrl+2 / Shift+Tab)
        private long _bpmLastCheckMs = -1000;
        private bool _bpmOpenCached = false;
        private bool _bpmFgCached = false;
        private IntPtr _bpmLastFgHwnd = IntPtr.Zero;
        private bool _bpmSteamDown = false;
        private bool _bpmQamDown = false;
        private bool _bpmChordSeen = false;
        private long _bpmPressStartMs = 0;
        private bool _bpmOverlayOpen = false;
        private readonly object _bpmLock = new object();

        private long _lastLegacyMs = 0;
        private bool _legacyNonZero = false;
        private readonly Stopwatch _sw = Stopwatch.StartNew();

        // Aggregate metrics
        private readonly object _metricsLock = new object();
        private int _udpCountWindow = 0;
        private int _udpPps = 0;
        private long _lastRateMs = 0;
        private readonly double[] _latRing = new double[256];
        private int _latIdx = 0;
        private int _latCount = 0;
        private double _latAvgUs = 0.0;
        private double _latP95Us = 0.0;
        private double _latMaxUs = 0.0;

        public bool IsExternalX360Detected { get { return _externalX360Detected; } }

        public bool IsDeckGremlinConnected
        {
            get
            {
                long nowMs = _sw.ElapsedMilliseconds;
                lock (_deckBus.SubLock)
                    return _deckBus.SubEp != null && (nowMs - _deckBus.LastSubMs) <= GremlinTimeoutMs;
            }
        }

        public string ActiveActionSetName
        {
            get
            {
                ControllerSession s = GetPrimarySession(true);
                return s != null ? s.Runtime.ActiveSetName : "Default";
            }
        }

        public int ActiveActionSetIndex
        {
            get
            {
                ControllerSession s = GetPrimarySession(true);
                return s != null ? s.Runtime.ActiveSetIndex : 0;
            }
        }

        public DriverEngine(SettingsStore settings)
        {
            Settings = settings;
        }

        public bool Start()
        {
            ViGEmX360.EnsureControllerLabel();
            if (!ViGEmX360.IsBusPresent())
                return false;

            _running = true;
            _lastRateMs = _sw.ElapsedMilliseconds;

            if (Settings.EnableLegacyUdpServer)
            {
                StartConsumerBus(_primaryBus, "SC_UdpPrimary41955");
                StartConsumerBus(_deckBus, "SC_UdpDeck41958");
            }
            if (Settings.EnableDsuServer)
            {
                _dsuServer.Start(() => GetDeviceSnapshots());
            }

            // Check Steam state synchronously before starting HID manager so we never race GENERIC_WRITE at launch
            bool initSteamUp = false;
            try
            {
                Process[] initPs = Process.GetProcessesByName("steam");
                initSteamUp = initPs != null && initPs.Length > 0;
            }
            catch { }
            _steamRunning = initSteamUp;
            _steamYielded = initSteamUp && Settings.YieldToSteam;
            if (_steamYielded)
                Interlocked.Exchange(ref _steamYieldGraceUntilMs, _sw.ElapsedMilliseconds + 600L);

            _watchThread = new Thread(WatcherLoop) { IsBackground = true, Name = "SC_Watcher" };
            _hidMgrThread = new Thread(HidManagerLoop) { IsBackground = true, Name = "SC_HidManager" };
            _remoteDeckThread = new Thread(RemoteDeckLoop) { IsBackground = true, Name = "SC_RemoteDeck41957" };

            _watchThread.Start();
            _hidMgrThread.Start();
            _remoteDeckThread.Start();
            return true;
        }

        private void StartConsumerBus(ConsumerBus bus, string threadName)
        {
            if (bus == null || bus.Udp != null) return;
            try
            {
                bus.Stop = false;
                bus.Udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, bus.Port));
                bus.Udp.Client.ReceiveTimeout = 50;
                bus.Thread = new Thread(() => ConsumerUdpLoop(bus)) { IsBackground = true, Name = threadName };
                bus.Thread.Start();
            }
            catch
            {
                bus.Udp = null;
            }
        }

        private void StopConsumerBus(ConsumerBus bus)
        {
            if (bus == null) return;
            bus.Stop = true;
            UdpClient u = bus.Udp;
            bus.Udp = null;
            try { if (u != null) u.Close(); } catch { }
            Thread t = bus.Thread;
            bus.Thread = null;
            try { if (t != null && t.IsAlive) t.Join(300); } catch { }
        }

        public void ApplyLegacyUdpServerSetting()
        {
            if (!_running) return;
            if (Settings.EnableLegacyUdpServer)
            {
                StartConsumerBus(_primaryBus, "SC_UdpPrimary41955");
                StartConsumerBus(_deckBus, "SC_UdpDeck41958");
            }
            if (Settings.EnableDsuServer)
            {
                _dsuServer.Start(() => GetDeviceSnapshots());
            }
            else
            {
                StopConsumerBus(_primaryBus);
                StopConsumerBus(_deckBus);
            }
        }

        private void EnsureSessionAuxAttached(ControllerSession sess)
        {
            if (sess == null || !VirtualAuxHidUsbipDevice.IsUsbipAvailable) return;
            VirtualAuxHidUsbipDevice aux;
            lock (sess.StateLock)
            {
                if (sess.AuxJoystick == null)
                    sess.AuxJoystick = new VirtualAuxHidUsbipDevice(sess.Kind == ControllerKind.SteamDeck, sess.DeviceId);
                aux = sess.AuxJoystick;
            }
            aux.EnsureAttached();
        }

        private void DetachSessionAux(ControllerSession sess)
        {
            if (sess == null) return;
            VirtualAuxHidUsbipDevice aux;
            lock (sess.StateLock)
            {
                aux = sess.AuxJoystick;
                sess.LastAuxButtons = 0UL;
                sess.SteamFilterSummary = "Waiting for stream";
            }
            if (aux != null) aux.EnsureDetached();
        }

        private void PushSessionAuxFromRuntime(ControllerSession sess, long nowMs, string filterSummary)
        {
            short[] axes = new short[8];
            ulong btns;
            sess.Runtime.CopyAuxOutput(axes, out btns);
            VirtualAuxHidUsbipDevice aux;
            lock (sess.StateLock)
            {
                Buffer.BlockCopy(axes, 0, sess.LastAuxAxes, 0, 16);
                sess.LastAuxButtons = btns;
                sess.SteamFilterSummary = filterSummary ?? "";
                aux = sess.AuxJoystick;
            }
            if (aux != null) aux.PushState(axes, btns, nowMs);
        }

        public void ApplyDsuServerSetting()
        {
            if (!_running) return;
            if (Settings.EnableDsuServer) _dsuServer.Start(() => GetDeviceSnapshots());
            else _dsuServer.Stop();
        }

        private int GetSessionDsuSlot(ControllerSession sess)
        {
            ControllerSessionSnapshot[] devs = GetDeviceSnapshots();
            for (int i = 0; i < devs.Length && i < 4; i++)
            {
                if (string.Equals(devs[i].DeviceId, sess.DeviceId, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        private void PushSessionAuxNeutral(ControllerSession sess, long nowMs, string filterSummary)
        {
            short[] neutral = new short[] { 0, 0, 0, 0, 0, 0, short.MinValue, short.MinValue };
            VirtualAuxHidUsbipDevice aux;
            lock (sess.StateLock)
            {
                Buffer.BlockCopy(neutral, 0, sess.LastAuxAxes, 0, 16);
                sess.LastAuxButtons = 0UL;
                sess.SteamFilterSummary = filterSummary ?? "";
                aux = sess.AuxJoystick;
            }
            if (aux != null) aux.PushState(neutral, 0UL, nowMs);
        }

        private ControllerProfile ResolveActiveProfileForSession(ControllerSession sess)
        {
            string autoId;
            lock (sess.StateLock) autoId = sess.AutoMatchedProfileId;
            string pid = autoId ?? Settings.GetProfileForDevice(sess.DeviceId, sess.ControllerType);
            return Profiles.GetById(pid);
        }

        private void CheckSteamBigPicture(long nowMs, out bool bpmOpen, out bool bpmFg, out IntPtr fgHwnd)
        {
            fgHwnd = IntPtr.Zero;
            lock (_bpmLock)
            {
                if ((nowMs - _bpmLastCheckMs) < 250)
                {
                    bpmOpen = _bpmOpenCached;
                    bpmFg = _bpmFgCached;
                    fgHwnd = _bpmLastFgHwnd;
                    return;
                }
                _bpmLastCheckMs = nowMs;
            }
            bool open = false;
            bool fg = false;
            IntPtr curFg = IntPtr.Zero;
            try
            {
                IntPtr bpmHwnd = Native.FindWindowW(null, "Steam Big Picture Mode");
                open = (bpmHwnd != IntPtr.Zero && Native.IsWindowVisible(bpmHwnd));
                curFg = Native.GetForegroundWindow();
                if (open && curFg != IntPtr.Zero)
                {
                    if (curFg == bpmHwnd)
                    {
                        fg = true;
                    }
                    else
                    {
                        string exe;
                        int pid;
                        Native.GetForegroundProcessInfo(out exe, out pid);
                        if (exe == "steamwebhelper.exe" || exe == "steam.exe")
                            fg = true;
                    }
                }
            }
            catch { }
            lock (_bpmLock)
            {
                if (curFg != _bpmLastFgHwnd)
                    _bpmOverlayOpen = false;
                _bpmLastFgHwnd = curFg;
                _bpmOpenCached = open;
                _bpmFgCached = fg;
            }
            bpmOpen = open;
            bpmFg = fg;
            fgHwnd = curFg;
        }

        private static bool HasExplicitSlotBinding(ControllerProfile prof, ControlSlot slot)
        {
            if (prof == null || prof.ActionSets == null || prof.ActionSets.Count == 0) return false;
            ButtonBinding b = prof.ActionSets[0].GetButton(slot);
            if (b == null || b.Activators == null) return false;
            for (int i = 0; i < b.Activators.Count; i++)
            {
                ActivatorEntry act = b.Activators[i];
                if (act != null && act.Target != null && act.Target.Kind != OutputKind.None)
                    return true;
            }
            return false;
        }

        private void HandleStreamingBigPictureSystemButtons(ControllerSession sess, ControllerProfile auxProf, ref TritonState auxSt, long nowMs)
        {
            if (!_steamRunning) return;
            bool bpmOpen;
            bool bpmFg;
            IntPtr fgHwnd;
            CheckSteamBigPicture(nowMs, out bpmOpen, out bpmFg, out fgHwnd);
            if (!bpmOpen)
            {
                lock (_bpmLock)
                {
                    _bpmSteamDown = false;
                    _bpmQamDown = false;
                    _bpmChordSeen = false;
                }
                return;
            }

            bool steamBound = HasExplicitSlotBinding(auxProf, ControlSlot.Steam);
            bool qamBound = HasExplicitSlotBinding(auxProf, ControlSlot.Qam);
            bool steamDown = !steamBound && ((auxSt.Buttons & Protocol.BtnSteam) != 0);
            bool qamDown = !qamBound && ((auxSt.Buttons & Protocol.BtnQam) != 0);

            bool fireSteam = false;
            bool fireQam = false;
            bool fireOverlayForQam = false;

            lock (_bpmLock)
            {
                bool anyPrev = _bpmSteamDown || _bpmQamDown;
                bool anyNow = steamDown || qamDown;
                if (anyNow && !anyPrev)
                    _bpmPressStartMs = nowMs;

                if (steamDown && qamDown)
                    _bpmChordSeen = true;

                long heldMs = nowMs - _bpmPressStartMs;
                if (!steamDown && _bpmSteamDown && !_bpmChordSeen && heldMs <= 650)
                {
                    fireSteam = true;
                    if (!bpmFg) _bpmOverlayOpen = !_bpmOverlayOpen;
                }
                if (!qamDown && _bpmQamDown && !_bpmChordSeen && heldMs <= 650)
                {
                    fireQam = true;
                    if (!bpmFg && !_bpmOverlayOpen)
                    {
                        _bpmOverlayOpen = true;
                        fireOverlayForQam = true;
                    }
                }

                _bpmSteamDown = steamDown;
                _bpmQamDown = qamDown;
                if (!anyNow) _bpmChordSeen = false;
            }

            if (fireSteam)
            {
                if (bpmFg)
                    Native.SendKeyCombo(Native.VK_LCONTROL, 0x31);
                else
                    Native.SendKeyCombo(Native.VK_LSHIFT, Native.VK_TAB);
            }
            if (fireQam)
            {
                if (bpmFg || !fireOverlayForQam)
                {
                    Native.SendKeyCombo(Native.VK_LCONTROL, 0x32);
                }
                else
                {
                    Native.SendKeyCombo(Native.VK_LSHIFT, Native.VK_TAB);
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        Thread.Sleep(140);
                        Native.SendKeyCombo(Native.VK_LCONTROL, 0x32);
                    });
                }
            }

            if (!steamBound) auxSt.Buttons &= ~Protocol.BtnSteam;
            if (!qamBound) auxSt.Buttons &= ~Protocol.BtnQam;
        }

        private void DriveSessionAuxOnly(ControllerSession sess, ControllerProfile auxProf, ref TritonState auxSt, long nowMs, string filterSummary)
        {
            uint prevBtns;
            lock (sess.StateLock) prevBtns = sess.PrevRawBtns;
            ushort dummyBtns;
            byte dummyLt, dummyRt;
            short dummyLx, dummyLy, dummyRx, dummyRy;
            sess.Runtime.Process(
                auxProf,
                ref auxSt,
                prevBtns,
                nowMs / 1000.0,
                nowMs,
                0u,
                null,
                null,
                out dummyBtns, out dummyLt, out dummyRt,
                out dummyLx, out dummyLy, out dummyRx, out dummyRy,
                true);
            PushSessionAuxFromRuntime(sess, nowMs, filterSummary);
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

        private ControllerSession GetSessionById(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return null;
            lock (_sessionsLock)
            {
                ControllerSession s;
                return _sessions.TryGetValue(deviceId, out s) ? s : null;
            }
        }

        // Returns preferred primary connected session (Steam Controller first, else Steam Deck).
        private ControllerSession GetPrimarySession(bool allowDisconnected)
        {
            lock (_sessionsLock)
            {
                ControllerSession firstConnSc = null;
                ControllerSession firstConnDeck = null;
                ControllerSession firstAny = null;
                foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                {
                    ControllerSession s = kv.Value;
                    if (firstAny == null) firstAny = s;
                    if (s.Connected)
                    {
                        if (s.Kind == ControllerKind.SteamController && firstConnSc == null) firstConnSc = s;
                        if (s.Kind == ControllerKind.SteamDeck && firstConnDeck == null) firstConnDeck = s;
                    }
                }
                if (firstConnSc != null) return firstConnSc;
                if (firstConnDeck != null) return firstConnDeck;
                return allowDisconnected ? firstAny : null;
            }
        }

        private ControllerSession GetActiveDeckSession()
        {
            lock (_sessionsLock)
            {
                ControllerSession best = null;
                foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                {
                    ControllerSession s = kv.Value;
                    if (s.Kind == ControllerKind.SteamDeck && s.Connected)
                    {
                        if (best == null || s.LastPacketMs > best.LastPacketMs) best = s;
                    }
                }
                return best;
            }
        }

        private int CountConnectedLocked()
        {
            int n = 0;
            foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                if (kv.Value.Connected) n++;
            return n;
        }

        private string MakeUniqueDisplayNameLocked(ControllerKind kind, string hintName)
        {
            int idx = 1;
            foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
            {
                if (kv.Value.Kind == kind) idx++;
            }
            if (kind == ControllerKind.SteamDeck)
            {
                string baseName = string.IsNullOrEmpty(hintName) ? ("Steam Deck #" + idx) : ("Steam Deck — " + hintName);
                return baseName;
            }
            return "Steam Controller #" + idx;
        }

        private static bool ProfileHasDesktopSet(ControllerProfile p)
        {
            if (p == null || p.ActionSets == null) return false;
            for (int i = 0; i < p.ActionSets.Count; i++)
            {
                if (string.Equals(p.ActionSets[i].Name, "Desktop", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool ProfileHasDesktopAndGamepadSets(ControllerProfile p)
        {
            if (!ProfileHasDesktopSet(p)) return false;
            for (int i = 0; i < p.ActionSets.Count; i++)
            {
                if (string.Equals(p.ActionSets[i].Name, "Gamepad", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void SyncSessionDesktopActionSet(ControllerSession sess, bool desktop)
        {
            string effId = sess.AutoMatchedProfileId ?? Settings.GetProfileForDevice(sess.DeviceId, sess.ControllerType);
            ControllerProfile p = Profiles.GetById(effId);
            if (p != null)
            {
                if (!sess.Runtime.SelectActionSetByName(p, desktop ? "Desktop" : "Gamepad"))
                {
                    if (desktop)
                    {
                        ControllerProfile desk = Profiles.GetDesktopProfile(sess.ControllerType);
                        sess.Runtime.SelectActionSetByName(desk, "Desktop");
                    }
                    else
                    {
                        sess.Runtime.SelectActionSetByIndex(p, 0);
                    }
                }
            }
        }

        private void ShowModeToastForSession(ControllerSession sess, bool desktop)
        {
            bool multi;
            lock (_sessionsLock) multi = CountConnectedLocked() > 1;
            string prefix = multi ? (sess.DisplayName + " — ") : "";
            if (desktop)
                EnqueueToast(prefix + "Desktop Mode", "Trackpad mouse & shortcuts active", Color.FromArgb(56, 189, 248));
            else
                EnqueueToast(prefix + "Gamepad Mode", sess.VigemSuppressedByExternal ? "Augmented UDP active (Apollo/Sunshine 360)" : (sess.Pad.FriendlyName + " active"), Color.FromArgb(52, 211, 153));
        }

        private void FlipSessionStandaloneMode(ControllerSession sess, long nowMs)
        {
            bool next = !sess.StandaloneDesktop;
            SetDeviceStandaloneMode(sess.DeviceId, next, true);
            FireSessionHaptic(sess, new HapticEvent { Fire = true, Side = Protocol.HapticSideBoth, Cmd = Protocol.HapticCmdClick, GainDb = 0 });
            if (next)
                lock (sess.StateLock) { sess.SecondFlipHapticAtMs = nowMs + 115; }
            else
                lock (sess.StateLock) { sess.SecondFlipHapticAtMs = 0; }
        }

        public void SetStandaloneMode(bool desktop, bool showToast)
        {
            Settings.SetStandaloneDesktop(desktop);
            ControllerSession primary = GetPrimarySession(true);
            if (primary != null)
                SetDeviceStandaloneMode(primary.DeviceId, desktop, showToast);
            else if (showToast)
                EnqueueToast(desktop ? "Desktop Mode" : "Gamepad Mode", "Applied as default", desktop ? Color.FromArgb(56, 189, 248) : Color.FromArgb(52, 211, 153));
        }

        public void SetDeviceStandaloneMode(string deviceId, bool desktop, bool showToast)
        {
            ControllerSession sess = GetSessionById(deviceId) ?? GetPrimarySession(true);
            if (sess == null)
            {
                Settings.SetStandaloneDesktop(desktop);
                return;
            }
            bool changed;
            lock (sess.StateLock)
            {
                bool hasAuto = !string.IsNullOrEmpty(sess.AutoMatchedProfileId);
                changed = (sess.StandaloneDesktop != desktop);
                sess.StandaloneDesktop = desktop;
                sess.DesktopActiveNow = desktop && !hasAuto;
            }
            if (sess == GetPrimarySession(true))
                Settings.SetStandaloneDesktop(desktop);
            if (changed)
            {
                sess.Runtime.ReleaseAll();
                sess.Desktop.ReleaseAll();
                if (desktop) sess.ZeroPad(false);
            }
            SyncSessionDesktopActionSet(sess, desktop);
            if (changed && showToast) ShowModeToastForSession(sess, desktop);
        }

        public void SelectActionSet(ControllerProfile profile, int idx)
        {
            SelectDeviceActionSet(null, profile, idx);
        }

        public void SelectDeviceActionSet(string deviceId, ControllerProfile profile, int idx)
        {
            ControllerSession sess = GetSessionById(deviceId) ?? GetPrimarySession(true);
            if (sess == null) return;
            sess.Runtime.SelectActionSetByIndex(profile, idx);
            if (profile != null && idx >= 0 && idx < profile.ActionSets.Count && ProfileHasDesktopAndGamepadSets(profile))
            {
                string sName = profile.ActionSets[idx].Name;
                if (string.Equals(sName, "Desktop", StringComparison.OrdinalIgnoreCase))
                {
                    lock (sess.StateLock)
                    {
                        sess.StandaloneDesktop = true;
                        sess.DesktopActiveNow = string.IsNullOrEmpty(sess.AutoMatchedProfileId);
                    }
                    if (sess == GetPrimarySession(true)) Settings.SetStandaloneDesktop(true);
                    sess.ZeroPad(false);
                }
                else if (string.Equals(sName, "Gamepad", StringComparison.OrdinalIgnoreCase))
                {
                    lock (sess.StateLock)
                    {
                        sess.StandaloneDesktop = false;
                        sess.DesktopActiveNow = false;
                    }
                    if (sess == GetPrimarySession(true)) Settings.SetStandaloneDesktop(false);
                }
            }
        }

        public void ClearAutoProfileOverride()
        {
            ClearAutoProfileOverride(null);
        }

        public void ClearAutoProfileOverride(string deviceId)
        {
            if (!string.IsNullOrEmpty(deviceId))
            {
                ControllerSession sess = GetSessionById(deviceId);
                if (sess != null) lock (sess.StateLock) sess.AutoMatchedProfileId = null;
                return;
            }
            lock (_sessionsLock)
            {
                foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                    lock (kv.Value.StateLock) kv.Value.AutoMatchedProfileId = null;
            }
        }

        public void SelectDeviceProfile(string deviceId, string controllerType, string profileId)
        {
            string normType = ControllerTypes.Normalize(controllerType);
            ControllerSession sess = GetSessionById(deviceId);
            if (sess != null) normType = sess.ControllerType;

            Settings.SetProfileForDevice(deviceId, normType, profileId);
            if (sess != null)
            {
                lock (sess.StateLock) sess.AutoMatchedProfileId = null;
                ControllerProfile p = Profiles.GetById(profileId);
                SyncSessionDesktopActionSet(sess, sess.StandaloneDesktop);
                EnqueueToast(sess.DisplayName + ": " + p.Name, "Switched active profile", Color.FromArgb(56, 189, 248));
            }
            else
            {
                ControllerProfile p = Profiles.GetById(profileId);
                lock (_sessionsLock)
                {
                    foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                    {
                        if (kv.Value.ControllerType == normType)
                        {
                            lock (kv.Value.StateLock) kv.Value.AutoMatchedProfileId = null;
                            SyncSessionDesktopActionSet(kv.Value, kv.Value.StandaloneDesktop);
                        }
                    }
                }
                EnqueueToast("Profile: " + p.Name, "Set default for " + ControllerTypes.Label(normType), Color.FromArgb(56, 189, 248));
            }
        }

        public void SetTestIsolate(bool on)
        {
            _testIsolate = on;
            if (on)
            {
                lock (_sessionsLock)
                {
                    foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                    {
                        kv.Value.Desktop.ReleaseAll();
                        kv.Value.Runtime.ReleaseAll();
                        lock (kv.Value.StateLock) kv.Value.DesktopActiveNow = false;
                        kv.Value.ZeroPad(false);
                    }
                }
            }
        }

        public string BuildNavInputJson()
        {
            bool fg = AppWindowLauncher.IsConfiguratorForegroundCached();
            ushort btns;
            byte lt, rt;
            short lx, ly, rx, ry;
            bool any = ExternalX360Detector.ReadMergedXInput(out btns, out lt, out rt, out lx, out ly, out rx, out ry);

            long nowMs = _sw.ElapsedMilliseconds;
            List<ControllerSession> list = new List<ControllerSession>();
            lock (_sessionsLock)
            {
                foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                    list.Add(kv.Value);
            }
            for (int i = 0; i < list.Count; i++)
            {
                ControllerSession sess = list[i];
                bool nativeSteam = (sess.VirtualSteamInput != null && sess.VirtualSteamInput.IsAttached);
                lock (sess.StateLock)
                {
                    if (!sess.HasRawState || (nowMs - sess.LastPacketMs) > 1500) continue;
                    any = true;
                    TritonState st = sess.LastRawState;
                    uint b = st.Buttons;
                    if ((b & Protocol.BtnDpadUp) != 0) btns |= Protocol.XusbDpadUp;
                    if ((b & Protocol.BtnDpadDown) != 0) btns |= Protocol.XusbDpadDown;
                    if ((b & Protocol.BtnDpadLeft) != 0) btns |= Protocol.XusbDpadLeft;
                    if ((b & Protocol.BtnDpadRight) != 0) btns |= Protocol.XusbDpadRight;
                    if ((b & Protocol.BtnView) != 0) btns |= Protocol.XusbStart;
                    if ((b & Protocol.BtnMenu) != 0) btns |= Protocol.XusbBack;
                    if ((b & Protocol.BtnL3) != 0) btns |= Protocol.XusbLeftThumb;
                    if ((b & Protocol.BtnR3) != 0) btns |= Protocol.XusbRightThumb;
                    if ((b & Protocol.BtnL1) != 0) btns |= Protocol.XusbLeftShoulder;
                    if ((b & Protocol.BtnR1) != 0) btns |= Protocol.XusbRightShoulder;
                    if ((b & Protocol.BtnA) != 0) btns |= Protocol.XusbA;
                    if ((b & Protocol.BtnB) != 0) btns |= Protocol.XusbB;
                    if ((b & Protocol.BtnX) != 0) btns |= Protocol.XusbX;
                    if ((b & Protocol.BtnY) != 0) btns |= Protocol.XusbY;

                    if (Math.Abs((int)st.Lsx) > Math.Abs((int)lx)) lx = st.Lsx;
                    if (Math.Abs((int)st.Lsy) > Math.Abs((int)ly)) ly = st.Lsy;
                    if (Math.Abs((int)st.Rsx) > Math.Abs((int)rx)) rx = st.Rsx;
                    if (Math.Abs((int)st.Rsy) > Math.Abs((int)ry)) ry = st.Rsy;

                    if (!(sess.DesktopActiveNow && !sess.VigemSuppressedByExternal && !nativeSteam))
                    {
                        byte tlt = Protocol.MapTriggerToByte(st.TrigL);
                        byte trt = Protocol.MapTriggerToByte(st.TrigR);
                        if (tlt > lt) lt = tlt;
                        if (trt > rt) rt = trt;
                    }
                }
            }

            StringBuilder sb = new StringBuilder(128);
            sb.Append("{\"fg\":").Append(fg ? "true" : "false");
            sb.Append(",\"active\":").Append(any ? "true" : "false");
            sb.Append(",\"btns\":").Append(btns);
            sb.Append(",\"lt\":").Append(lt);
            sb.Append(",\"rt\":").Append(rt);
            sb.Append(",\"lx\":").Append(lx);
            sb.Append(",\"ly\":").Append(ly);
            sb.Append(",\"rx\":").Append(rx);
            sb.Append(",\"ry\":").Append(ry);
            sb.Append('}');
            return sb.ToString();
        }

        public bool TryGetRawState(out TritonState st)
        {
            ControllerSession primary = GetPrimarySession(true);
            if (primary != null)
            {
                lock (primary.StateLock)
                {
                    st = primary.LastRawState;
                    return primary.HasRawState;
                }
            }
            st = new TritonState();
            return false;
        }

        public bool TryGetLiveState(string deviceId, out TritonState st, out ushort pid, out byte batt, out bool vigem, out uint serial, out string displayName, out int hz, out bool suppressed)
        {
            ControllerSession s = GetSessionById(deviceId) ?? GetPrimarySession(true);
            if (s != null)
            {
                lock (s.StateLock)
                {
                    st = s.LastRawState;
                    pid = s.HidPid;
                    batt = s.BatteryPct;
                    vigem = s.Pad.IsPluggedIn;
                    serial = s.Pad.Serial;
                    displayName = s.DisplayName;
                    hz = s.HidHz;
                    suppressed = s.VigemSuppressedByExternal;
                    return s.HasRawState;
                }
            }
            st = new TritonState();
            pid = 0; batt = 255; vigem = false; serial = 0; displayName = "No Controller"; hz = 0; suppressed = false;
            return false;
        }

        private void FireSessionHaptic(ControllerSession sess, HapticEvent hap)
        {
            if (sess == null || !hap.Fire) return;
            if (sess.Transport != DeviceTransport.RemoteUdp && _steamYielded) return;
            SendRawHapticToSession(sess, hap.Side, hap.Cmd, unchecked((byte)hap.GainDb));
        }

        private void SendRawHapticToSession(ControllerSession sess, byte side, byte cmd, byte gainU8)
        {
            if (sess == null) return;
            if (sess.Transport == DeviceTransport.RemoteUdp)
            {
                IPEndPoint ep;
                lock (sess.StateLock) ep = sess.RemoteEndPoint;
                if (ep != null)
                    SendRemoteDeckHaptic(ep, side, cmd, unchecked((sbyte)gainU8));
                return;
            }
            lock (sess.HidOpLock)
            {
                if (sess.HidDevice != null && sess.Kind == ControllerKind.SteamController)
                    sess.HidDevice.SendHapticClick(side, cmd, gainU8);
            }
        }

        public void SendRemoteDeckHaptic(IPEndPoint ep, byte side, byte cmd, sbyte gainDb)
        {
            if (ep == null) return;
            byte[] pkt = new byte[8];
            Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicHaptic), 0, pkt, 0, 4);
            pkt[4] = side;
            pkt[5] = cmd;
            pkt[6] = unchecked((byte)gainDb);
            pkt[7] = 0;
            lock (_remoteSendLock)
            {
                try { if (_remoteDeckUdp != null) _remoteDeckUdp.Send(pkt, pkt.Length, ep); } catch { }
            }
        }

        public void SendRemoteDeckRawHapticFeature(IPEndPoint ep, byte[] feat64)
        {
            if (ep == null || feat64 == null || feat64.Length < 64) return;
            byte op = feat64[0];
            // Strictly whitelist tactile feedback opcodes only; never send config opcodes (0x81/0x85/0x87/etc.) to Deck.
            if (op != 0x8F && op != 0xEA && op != 0xEB) return;
            byte[] pkt = new byte[68];
            Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicDeckHapticRaw), 0, pkt, 0, 4);
            Buffer.BlockCopy(feat64, 0, pkt, 4, 64);
            lock (_remoteSendLock)
            {
                try { if (_remoteDeckUdp != null) _remoteDeckUdp.Send(pkt, pkt.Length, ep); } catch { }
            }
        }

        public void TriggerTestHaptic(byte side, byte cmd, sbyte gainDb)
        {
            TriggerTestHaptic(side, cmd, gainDb, null);
        }

        public void TriggerTestHaptic(byte side, byte cmd, sbyte gainDb, string deviceId)
        {
            ControllerSession sess = GetSessionById(deviceId) ?? GetPrimarySession(true);
            if (sess != null)
                FireSessionHaptic(sess, new HapticEvent { Fire = true, Side = side, Cmd = cmd, GainDb = gainDb });
        }

        public ControllerSessionSnapshot[] GetDeviceSnapshots()
        {
            long nowMs = _sw.ElapsedMilliseconds;
            bool primaryFocused;
            bool deckFocused;
            lock (_primaryBus.SubLock)
                primaryFocused = _primaryBus.SubEp != null && (nowMs - _primaryBus.LastSubMs) <= GremlinTimeoutMs && ((_primaryBus.SubFlags & Protocol.SubFlagAppFocused) != 0);
            lock (_deckBus.SubLock)
                deckFocused = _deckBus.SubEp != null && (nowMs - _deckBus.LastSubMs) <= GremlinTimeoutMs && ((_deckBus.SubFlags & Protocol.SubFlagAppFocused) != 0);

            ControllerSession primary = GetPrimarySession(false);
            List<ControllerSession> snapList = new List<ControllerSession>();
            lock (_sessionsLock)
            {
                foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                {
                    ControllerSession cs = kv.Value;
                    if (!cs.Connected && cs.Transport == DeviceTransport.RemoteUdp) continue;
                    if (!cs.Connected && cs.Transport == DeviceTransport.HidWireless && cs.LastPacketMs <= 0) continue;
                    snapList.Add(cs);
                }
            }

            List<ControllerSessionSnapshot> outList = new List<ControllerSessionSnapshot>();
            for (int i = 0; i < snapList.Count; i++)
            {
                ControllerSession s = snapList[i];
                bool focused = (s == primary && primaryFocused) || (s.Kind == ControllerKind.SteamDeck && deckFocused);
                outList.Add(s.BuildSnapshot(Settings, Profiles, _steamYielded, focused));
            }
            outList.Sort((a, b) =>
            {
                if (a.Connected != b.Connected) return a.Connected ? -1 : 1;
                if (a.Kind != b.Kind) return a.Kind.CompareTo(b.Kind);
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });
            return outList.ToArray();
        }

        public StatsSnapshot GetStats()
        {
            long nowMs = _sw.ElapsedMilliseconds;
            StatsSnapshot s = new StatsSnapshot();
            s.SeqGaps = 0;
            ControllerSession primary = GetPrimarySession(true);
            ControllerSession deck = GetActiveDeckSession();

            lock (_sessionsLock) s.ConnectedDeviceCount = CountConnectedLocked();

            if (primary != null)
            {
                lock (primary.StateLock)
                {
                    s.HidConnected = primary.Connected;
                    s.HidPid = primary.HidPid;
                    s.BatteryPct = primary.BatteryPct;
                    s.VigemPlugged = primary.Pad.IsPluggedIn;
                    s.VigemSerial = primary.Pad.Serial;
                    s.StandaloneDesktop = primary.StandaloneDesktop;
                    s.DesktopActiveNow = primary.DesktopActiveNow;
                    s.OutButtons = primary.OutBtns;
                    s.OutLt = primary.OutLt;
                    s.OutRt = primary.OutRt;
                    s.OutLx = primary.OutLx;
                    s.OutLy = primary.OutLy;
                    s.OutRx = primary.OutRx;
                    s.OutRy = primary.OutRy;
                    s.HidHz = primary.HidHz;
                    string effId = primary.AutoMatchedProfileId ?? Settings.GetProfileForDevice(primary.DeviceId, primary.ControllerType);
                    s.ActiveProfileId = effId;
                    s.ActiveProfileName = primary.DesktopActiveNow ? "Desktop (Steam Default)" : Profiles.GetById(effId).Name;
                    s.ActiveActionSetName = primary.Runtime.ActiveSetName;
                }
            }
            else
            {
                s.BatteryPct = 255;
                s.StandaloneDesktop = Settings.StandaloneDesktop;
                s.ActiveProfileId = Settings.ActiveProfileId;
                s.ActiveProfileName = Profiles.GetById(Settings.ActiveProfileId).Name;
                s.ActiveActionSetName = "Default";
            }

            if (deck != null)
            {
                lock (deck.StateLock)
                {
                    s.DeckConnected = deck.Connected;
                    s.DeckDisplayName = deck.DisplayName;
                    s.DeckEndpoint = deck.EndpointInfo;
                    s.DeckBatteryPct = deck.BatteryPct;
                    s.DeckVigemPlugged = deck.Pad.IsPluggedIn;
                    s.DeckVigemSerial = deck.Pad.Serial;
                    s.DeckVigemSuppressed = deck.VigemSuppressedByExternal;
                    s.DeckHz = deck.HidHz;
                }
            }
            else
            {
                s.DeckBatteryPct = 255;
            }

            s.SteamRunning = _steamRunning;
            s.SteamYielded = _steamYielded;
            s.ExternalX360Detected = _externalX360Detected;
            s.RemoteDeckEnabled = Settings.RemoteDeckEnabled;
            s.DeckGremlinConnected = IsDeckGremlinConnected;

            lock (_metricsLock)
            {
                s.UdpPps = _udpPps;
                s.LatAvgUs = _latAvgUs;
                s.LatP95Us = _latP95Us;
                s.LatMaxUs = _latMaxUs;
            }
            lock (_primaryBus.SubLock)
            {
                s.GremlinConnected = _primaryBus.SubEp != null && (nowMs - _primaryBus.LastSubMs) <= GremlinTimeoutMs;
                s.GremlinMode = _primaryBus.GremlinMode;
                s.AppFocused = s.GremlinConnected && ((_primaryBus.SubFlags & Protocol.SubFlagAppFocused) != 0);
            }
            return s;
        }

        private void RecordLatencyUs(double us)
        {
            lock (_metricsLock)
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
            lock (_metricsLock)
            {
                double dtSec = Math.Max(0.25, (nowMs - _lastRateMs) / 1000.0);
                _udpPps = (int)Math.Round(_udpCountWindow / dtSec);
                _udpCountWindow = 0;
                _lastRateMs = nowMs;

                if (_latCount > 0)
                {
                    double[] tmp = new double[_latCount];
                    double sum = 0.0;
                    for (int i = 0; i < _latCount; i++) { tmp[i] = _latRing[i]; sum += _latRing[i]; }
                    Array.Sort(tmp);
                    _latAvgUs = sum / _latCount;
                    _latP95Us = tmp[Math.Min(_latCount - 1, (int)(_latCount * 0.95))];
                }
            }
        }

        private byte FlagsForSession(ControllerSession sess, bool hasState)
        {
            byte f = 0;
            if (sess != null && sess.Connected) f |= Protocol.FlagHidConnected;
            if (sess != null && sess.Transport != DeviceTransport.RemoteUdp && _steamYielded) f |= Protocol.FlagSteamYielded;
            if (sess != null && sess.Pad.IsPluggedIn) f |= Protocol.FlagVigemPlugged;
            if (hasState) f |= Protocol.FlagHasStateData;
            if (sess != null && (sess.ExternalFlagFromRemote || sess.VigemSuppressedByExternal)) f |= Protocol.FlagExternalXInputActive;
            return f;
        }

        private void PushToBus(ConsumerBus bus, ControllerSession sess, ref TritonState st)
        {
            if (bus.Udp == null) return;
            IPEndPoint ep;
            ushort echo;
            long nowMs = _sw.ElapsedMilliseconds;
            lock (bus.SubLock)
            {
                if (bus.SubEp == null || (nowMs - bus.LastSubMs) > GremlinTimeoutMs) return;
                ep = bus.SubEp;
                echo = bus.LastClientSeq;
            }
            byte[] buf = bus.PushBuf;
            Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicPush), 0, buf, 0, 4);
            buf[4] = FlagsForSession(sess, true);
            buf[5] = st.ReportId;
            buf[6] = st.Seq;
            buf[7] = sess != null ? sess.BatteryPct : (byte)255;
            Buffer.BlockCopy(BitConverter.GetBytes(st.Buttons), 0, buf, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(st.TrigL), 0, buf, 12, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.TrigR), 0, buf, 14, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lsx), 0, buf, 16, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lsy), 0, buf, 18, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rsx), 0, buf, 20, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rsy), 0, buf, 22, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lpx), 0, buf, 24, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lpy), 0, buf, 26, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Lpp), 0, buf, 28, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rpx), 0, buf, 30, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rpy), 0, buf, 32, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Rpp), 0, buf, 34, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.ImuTs), 0, buf, 36, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Ax), 0, buf, 40, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Ay), 0, buf, 42, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Az), 0, buf, 44, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Gx), 0, buf, 46, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Gy), 0, buf, 48, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(st.Gz), 0, buf, 50, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(echo), 0, buf, 52, 2);
            try { bus.Udp.Send(buf, buf.Length, ep); lock (_metricsLock) { _udpCountWindow++; } } catch { }
        }

        private void PushHeartbeatToBus(ConsumerBus bus, ControllerSession sess)
        {
            if (bus.Udp == null) return;
            IPEndPoint ep;
            ushort echo;
            long nowMs = _sw.ElapsedMilliseconds;
            lock (bus.SubLock)
            {
                if (bus.SubEp == null || (nowMs - bus.LastSubMs) > GremlinTimeoutMs) return;
                ep = bus.SubEp;
                echo = bus.LastClientSeq;
            }
            byte[] hb = new byte[54];
            Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicPush), 0, hb, 0, 4);
            hb[4] = FlagsForSession(sess, false);
            hb[7] = sess != null ? sess.BatteryPct : (byte)255;
            Buffer.BlockCopy(BitConverter.GetBytes(echo), 0, hb, 52, 2);
            try { bus.Udp.Send(hb, hb.Length, ep); } catch { }
        }

        private void ProcessSessionPacket(ControllerSession sess, ref TritonState st, long readDoneTicks, long nowMs)
        {
            bool isRemoteDeck = (sess.Kind == ControllerKind.SteamDeck && sess.Transport == DeviceTransport.RemoteUdp);
            bool suppressed;
            if (isRemoteDeck)
            {
                // Remote Deck explicitly sets ExternalFlagFromRemote (0x20) during automatic background
                // forwarding (Steam Play / Moonlight) and clears it (0) only when the user manually turns
                // ON the Decky "Connect" full-controller toggle.
                suppressed = sess.ExternalFlagFromRemote ||
                             Settings.RemoteDeckViGEmMode == RemoteViGEmMode.Never;
            }
            else
            {
                suppressed = false;
            }

            bool wasConnected;
            lock (sess.StateLock)
            {
                wasConnected = sess.Connected;
                sess.Connected = true;
                sess.LastPacketMs = nowMs;
                sess.HasRawState = true;
                sess.LastRawState = st;
                sess.PacketCountWindow++;
                sess.VigemSuppressedByExternal = suppressed;
            }

            if (!wasConnected)
            {
                bool wakeDesk = Settings.StandaloneDesktop;
                lock (sess.StateLock)
                {
                    sess.StandaloneDesktop = wakeDesk;
                    sess.DesktopActiveNow = string.IsNullOrEmpty(sess.AutoMatchedProfileId) && wakeDesk;
                }
                SyncSessionDesktopActionSet(sess, wakeDesk);
            }

            bool wantRemoteNativeSteam = isRemoteDeck && !suppressed && _steamYielded && !_testIsolate && VirtualSteamDeckUsbipDevice.IsUsbipAvailable;

            if (!wasConnected && isRemoteDeck)
            {
                string connMsg = wantRemoteNativeSteam
                    ? "Native Steam Input (28DE:1205) active"
                    : (suppressed ? "Augmented UDP active (Steam Play / Moonlight)" : "Steam Deck (Xinput) ready");
                EnqueueToast(sess.DisplayName + " Connected", connMsg, Color.FromArgb(56, 189, 248));
            }

            ControllerSession primary = GetPrimarySession(false);
            bool isPrimary = (primary == sess);

            // Streaming-mode remote Deck: only attach Aux / stream DSU when a stream session is actually active
            if (isRemoteDeck && sess.ExternalFlagFromRemote && !_streamingSessionActive)
            {
                DetachSessionAux(sess);
                sess.ZeroPad(true);
                sess.Desktop.ReleaseAll();
                return;
            }

            // Always keep the generic Aux HID Flight Joystick attached while controller is connected (or stream active)
            EnsureSessionAuxAttached(sess);

            // Feed built-in Cemuhook DSU v1001 Motion Server (zero-alloc when no client subscribed)
            if (Settings.EnableDsuServer && _dsuServer.IsListening)
            {
                int dsuSlot = GetSessionDsuSlot(sess);
                if (dsuSlot >= 0)
                {
                    long nowUs = (long)((readDoneTicks * 1000000.0) / Stopwatch.Frequency);
                    _dsuServer.PushControllerState(dsuSlot, sess.DeviceId, sess.Transport, sess.BatteryPct, ref st, nowMs, nowUs);
                }
            }

            // Stream to optional localhost consumer buses only when explicitly enabled
            if (Settings.EnableLegacyUdpServer)
            {
                if (isPrimary)
                    PushToBus(_primaryBus, sess, ref st);
                if (sess.Kind == ControllerKind.SteamDeck)
                    PushToBus(_deckBus, sess, ref st);
            }

            if (wantRemoteNativeSteam)
            {
                sess.Desktop.ReleaseAll();
                sess.ZeroPad(true);

                VirtualSteamDeckUsbipDevice vdev;
                byte[] report64 = new byte[64];
                lock (sess.StateLock)
                {
                    if (sess.VirtualSteamInput == null)
                    {
                        ControllerSession capSess = sess;
                        sess.VirtualSteamInput = new VirtualSteamDeckUsbipDevice(
                            sess.RemoteDeviceId,
                            feat =>
                            {
                                IPEndPoint rep;
                                lock (capSess.StateLock) rep = capSess.RemoteEndPoint;
                                if (rep != null) SendRemoteDeckRawHapticFeature(rep, feat);
                            });
                    }
                    vdev = sess.VirtualSteamInput;
                    if (sess.HasRawNeptune64)
                    {
                        Buffer.BlockCopy(sess.LastRawNeptune64, 0, report64, 0, 64);
                    }
                    else
                    {
                        sess.VirtualSeq32++;
                        NeptuneHidSynthesizer.BuildFromTritonState(ref st, sess.VirtualSeq32, report64);
                    }
                }
                vdev.EnsureAttached();
                vdev.PushReport64(report64);

                ControllerProfile auxProfA = ProfilePresets.GetDefaultSteamOpenAuxProfile(true);
                SteamInputUsageMask maskA = _steamProfileMonitor.GetMask(true);
                TritonState auxStA = st;
                if (maskA != null && maskA.Valid) maskA.FilterTritonState(ref auxStA);
                else auxStA.Buttons &= ~(Protocol.BtnSteam | Protocol.BtnQam);
                DriveSessionAuxOnly(sess, auxProfA, ref auxStA, nowMs, (maskA != null && maskA.Valid) ? maskA.ActiveProfileSummary : "Steam active");
                lock (sess.StateLock) sess.PrevRawBtns = st.Buttons;
                return;
            }
            else if (isRemoteDeck && sess.VirtualSteamInput != null)
            {
                sess.VirtualSteamInput.EnsureDetached();
            }

            if (isRemoteDeck && suppressed)
            {
                sess.Desktop.ReleaseAll();
                sess.ZeroPad(true);
                ControllerProfile userProfB = ResolveActiveProfileForSession(sess);
                ControllerProfile auxProfB = (userProfB != null && userProfB.UsesAuxJoystick())
                    ? userProfB
                    : ProfilePresets.GetDefaultSteamOpenAuxProfile(true);
                TritonState auxStB = st;
                auxStB.Buttons &= ~(Protocol.BtnA | Protocol.BtnB | Protocol.BtnX | Protocol.BtnY |
                                    Protocol.BtnDpadUp | Protocol.BtnDpadDown | Protocol.BtnDpadLeft | Protocol.BtnDpadRight |
                                    Protocol.BtnL1 | Protocol.BtnR1 | Protocol.BtnL3 | Protocol.BtnR3 |
                                    Protocol.BtnView | Protocol.BtnMenu);
                auxStB.Lsx = 0; auxStB.Lsy = 0;
                auxStB.Rsx = 0; auxStB.Rsy = 0;
                auxStB.TrigL = 0; auxStB.TrigR = 0;
                HandleStreamingBigPictureSystemButtons(sess, auxProfB, ref auxStB, nowMs);
                DriveSessionAuxOnly(sess, auxProfB, ref auxStB, nowMs, "Streaming Aux (X360 muted)");
                lock (sess.StateLock) sess.PrevRawBtns = st.Buttons;
                return;
            }

            if (!isRemoteDeck && _steamYielded)
            {
                sess.Desktop.ReleaseAll();
                sess.ZeroPad(true);
                bool isDeckLocal = (sess.Kind == ControllerKind.SteamDeck);
                ControllerProfile auxProfC = ProfilePresets.GetDefaultSteamOpenAuxProfile(isDeckLocal);
                SteamInputUsageMask maskC = _steamProfileMonitor.GetMask(isDeckLocal);
                TritonState auxStC = st;
                if (maskC != null && maskC.Valid) maskC.FilterTritonState(ref auxStC);
                else auxStC.Buttons &= ~(Protocol.BtnSteam | Protocol.BtnQam);
                DriveSessionAuxOnly(sess, auxProfC, ref auxStC, nowMs, (maskC != null && maskC.Valid) ? maskC.ActiveProfileSummary : "Steam active");
                lock (sess.StateLock) sess.PrevRawBtns = st.Buttons;
                return;
            }

            if (_testIsolate)
            {
                sess.Runtime.ReleaseAll();
                sess.Desktop.ReleaseAll();
                sess.ZeroPad(false);
                PushSessionAuxNeutral(sess, nowMs, "Test isolate");
                return;
            }

            // Pick active consumer bus for focus/mode state
            ConsumerBus bus = isPrimary ? _primaryBus : (sess.Kind == ControllerKind.SteamDeck ? _deckBus : _primaryBus);
            bool clientConnected;
            bool appFocused;
            byte gMode;
            lock (bus.SubLock)
            {
                clientConnected = bus.SubEp != null && (nowMs - bus.LastSubMs) <= GremlinTimeoutMs;
                appFocused = clientConnected && ((bus.SubFlags & Protocol.SubFlagAppFocused) != 0);
                gMode = bus.GremlinMode;
            }

            string autoProfId;
            bool standaloneDesktop;
            uint prevBtns;
            bool prevDesktopActive;
            lock (sess.StateLock)
            {
                autoProfId = sess.AutoMatchedProfileId;
                standaloneDesktop = sess.StandaloneDesktop;
                prevBtns = sess.PrevRawBtns;
                sess.PrevRawBtns = st.Buttons;
                prevDesktopActive = sess.DesktopActiveNow;
            }

            bool hasAppProfile = !string.IsNullOrEmpty(autoProfId);
            bool inGameContext = appFocused || hasAppProfile;
            bool useDesktop = (!inGameContext) && standaloneDesktop;

            if (useDesktop != prevDesktopActive)
            {
                lock (sess.StateLock) sess.DesktopActiveNow = useDesktop;
                sess.Runtime.ReleaseAll();
                if (useDesktop) sess.ZeroPad(false);
                else sess.Desktop.ReleaseAll();
                if (!inGameContext) SyncSessionDesktopActionSet(sess, useDesktop);
            }

            // Customizable Desktop <-> Controller switch when no game client or AppExe profile is active
            uint suppressTritonMask = 0;
            if (!inGameContext)
            {
                DesktopSwitchBinding swBind = Settings.DesktopSwitch;
                uint swMask = SwitchMeta.ButtonMask(swBind);
                if (swMask != 0)
                {
                    bool allDown = (st.Buttons & swMask) == swMask;
                    if (SwitchMeta.IsHold(swBind))
                    {
                        if (allDown)
                        {
                            suppressTritonMask |= swMask;
                            if (!sess.SwitchDown)
                            {
                                sess.SwitchDown = true;
                                sess.SwitchDownMs = nowMs;
                                sess.SwitchFired = false;
                            }
                            else if (!sess.SwitchFired && (nowMs - sess.SwitchDownMs) >= Settings.DesktopSwitchHoldMs)
                            {
                                sess.SwitchFired = true;
                                FlipSessionStandaloneMode(sess, nowMs);
                            }
                        }
                        else if (sess.SwitchDown)
                        {
                            bool wasTap = !sess.SwitchFired;
                            sess.SwitchDown = false;
                            sess.SwitchFired = false;
                            if (wasTap)
                            {
                                sess.TapPulseTritonMask = swMask;
                                sess.TapPulseUntilMs = nowMs + 60;
                            }
                        }
                    }
                    else
                    {
                        bool anyEdge = ((st.Buttons & swMask) & ~(prevBtns & swMask)) != 0;
                        if (allDown && anyEdge)
                        {
                            FlipSessionStandaloneMode(sess, nowMs);
                            sess.SuppressMask = swMask;
                        }
                        if ((st.Buttons & sess.SuppressMask) != 0)
                            suppressTritonMask |= sess.SuppressMask;
                        else
                            sess.SuppressMask = 0;
                    }
                }
            }
            else
            {
                sess.SwitchDown = false;
                sess.SwitchFired = false;
                sess.SuppressMask = 0;
                sess.TapPulseTritonMask = 0;
                sess.TapPulseUntilMs = 0;
            }

            lock (sess.StateLock)
            {
                standaloneDesktop = sess.StandaloneDesktop;
                useDesktop = (!inGameContext) && standaloneDesktop;
                sess.DesktopActiveNow = useDesktop;
            }

            if (appFocused && !hasAppProfile)
            {
                sess.Runtime.ReleaseAll();
                sess.ApplyRawToX360(ref st, readDoneTicks, nowMs, SwitchMeta.TritonMaskToXusb(suppressTritonMask), true, suppressed, RecordLatencyUs);
                PushSessionAuxNeutral(sess, nowMs, "Raw X360 client");
            }
            else
            {
                ControllerProfile effProf = Profiles.GetById(autoProfId ?? Settings.GetProfileForDevice(sess.DeviceId, sess.ControllerType));
                bool desktopNow = useDesktop;
                if (desktopNow)
                {
                    if (!ProfileHasDesktopSet(effProf))
                        effProf = Profiles.GetDesktopProfile(sess.ControllerType);
                    if (ProfileHasDesktopSet(effProf) && !string.Equals(sess.Runtime.ActiveSetName, "Desktop", StringComparison.OrdinalIgnoreCase))
                        sess.Runtime.SelectActionSetByName(effProf, "Desktop");
                }
                else if (!inGameContext)
                {
                    if (ProfileHasDesktopAndGamepadSets(effProf) && string.Equals(sess.Runtime.ActiveSetName, "Desktop", StringComparison.OrdinalIgnoreCase))
                        sess.Runtime.SelectActionSetByName(effProf, "Gamepad");
                }

                int extSetIdx = GetExternalActionSetForProfile(effProf, nowMs);
                if (extSetIdx >= 0 && effProf != null && effProf.ActionSets.Count > 1 && extSetIdx < effProf.ActionSets.Count)
                    sess.Runtime.SelectActionSetByIndex(effProf, extSetIdx);
                else if (clientConnected && appFocused && effProf != null && effProf.ActionSets.Count > 1 && gMode < effProf.ActionSets.Count)
                    sess.Runtime.SelectActionSetByIndex(effProf, gMode);

                TritonState stForProfile = st;
                uint effSuppress = suppressTritonMask;
                if (sess.TapPulseTritonMask != 0 && nowMs < sess.TapPulseUntilMs)
                {
                    stForProfile.Buttons |= sess.TapPulseTritonMask;
                    effSuppress &= ~sess.TapPulseTritonMask;
                }
                else if (sess.TapPulseTritonMask != 0)
                {
                    sess.TapPulseTritonMask = 0;
                }

                if (desktopNow && !suppressed && !_steamYielded && AppWindowLauncher.IsConfiguratorForegroundCached())
                {
                    effSuppress |= Protocol.BtnA | Protocol.BtnB | Protocol.BtnX | Protocol.BtnY |
                                   Protocol.BtnL1 | Protocol.BtnR1 |
                                   Protocol.BtnDpadUp | Protocol.BtnDpadDown | Protocol.BtnDpadLeft | Protocol.BtnDpadRight;
                    stForProfile.Lsx = 0;
                    stForProfile.Lsy = 0;
                    stForProfile.Rsx = 0;
                    stForProfile.Rsy = 0;
                }

                ushort pb;
                byte plt, prt;
                short plx, ply, prx, pry;
                double nowSec = nowMs / 1000.0;
                sess.Runtime.Process(
                    effProf,
                    ref stForProfile,
                    prevBtns,
                    nowSec,
                    nowMs,
                    effSuppress,
                    hap => FireSessionHaptic(sess, hap),
                    setName =>
                    {
                        if (!inGameContext && ProfileHasDesktopAndGamepadSets(effProf))
                        {
                            if (string.Equals(setName, "Desktop", StringComparison.OrdinalIgnoreCase))
                            {
                                lock (sess.StateLock) { sess.StandaloneDesktop = true; sess.DesktopActiveNow = true; }
                                if (isPrimary) Settings.SetStandaloneDesktop(true);
                                sess.ZeroPad(false);
                            }
                            else if (string.Equals(setName, "Gamepad", StringComparison.OrdinalIgnoreCase))
                            {
                                lock (sess.StateLock) { sess.StandaloneDesktop = false; sess.DesktopActiveNow = false; }
                                if (isPrimary) Settings.SetStandaloneDesktop(false);
                            }
                        }
                        if (Settings.ShowModeToasts) EnqueueToast(sess.DisplayName + ": " + setName, effProf.Name, Color.FromArgb(56, 189, 248));
                    },
                    out pb, out plt, out prt, out plx, out ply, out prx, out pry);

                sess.SubmitX360(pb, plt, prt, plx, ply, prx, pry, nowMs, true, suppressed, RecordLatencyUs, readDoneTicks);
                PushSessionAuxFromRuntime(sess, nowMs, "");
            }
        }

        private void HidManagerLoop()
        {
            while (_running)
            {
                try
                {
                    TritonSlotInfo[] found = TritonHidDevice.FindDevices();
                    HashSet<string> presentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    for (int i = 0; i < found.Length; i++)
                    {
                        TritonSlotInfo info = found[i];
                        string devId = "hid_" + Protocol.Fnv1a32(Encoding.UTF8.GetBytes(info.Path.ToLowerInvariant())).ToString("x8");
                        presentIds.Add(devId);

                        bool exists;
                        lock (_sessionsLock) exists = _hidWorkers.ContainsKey(devId);
                        if (!exists)
                        {
                            bool isDeck = Protocol.IsNeptunePid(info.Pid);
                            ControllerKind kind = isDeck ? ControllerKind.SteamDeck : ControllerKind.SteamController;
                            DeviceTransport tr = isDeck ? DeviceTransport.HidDirectDeck
                                : (info.Pid == Protocol.PidWired ? DeviceTransport.HidWired
                                : (info.Pid == Protocol.PidBle ? DeviceTransport.HidBle : DeviceTransport.HidWireless));

                            ControllerSession sess;
                            lock (_sessionsLock)
                            {
                                string name = MakeUniqueDisplayNameLocked(kind, isDeck ? "USB" : null);
                                sess = new ControllerSession(devId, kind, tr, name, Protocol.PidLabel(info.Pid), info.Pid);
                                _sessions[devId] = sess;
                            }

                            HidSlotWorker worker = new HidSlotWorker { DeviceId = devId, Info = info };
                            worker.Thread = new Thread(() => HidSlotLoop(worker, sess)) { IsBackground = true, Name = "SC_Hid_" + devId };
                            lock (_sessionsLock) _hidWorkers[devId] = worker;
                            worker.Thread.Start();
                        }
                    }

                    // Stop workers whose HID paths vanished
                    List<string> stale = new List<string>();
                    lock (_sessionsLock)
                    {
                        foreach (KeyValuePair<string, HidSlotWorker> kv in _hidWorkers)
                            if (!presentIds.Contains(kv.Key)) stale.Add(kv.Key);
                    }
                    for (int i = 0; i < stale.Count; i++)
                    {
                        string id = stale[i];
                        HidSlotWorker w = null;
                        ControllerSession s = null;
                        lock (_sessionsLock)
                        {
                            if (_hidWorkers.TryGetValue(id, out w)) { w.Stop = true; _hidWorkers.Remove(id); }
                            if (_sessions.TryGetValue(id, out s)) _sessions.Remove(id);
                        }
                        if (w != null && w.Thread != null && w.Thread.IsAlive) w.Thread.Join(300);
                        if (s != null) s.Dispose();
                    }
                }
                catch { }

                for (int i = 0; i < HidScanIntervalMs && _running; i += 100)
                    Thread.Sleep(100);
            }
        }

        private bool HasConnectedWirelessController()
        {
            lock (_sessionsLock)
            {
                foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                {
                    if (kv.Value.Transport == DeviceTransport.HidWireless && kv.Value.Connected)
                        return true;
                }
            }
            return false;
        }

        private static void CloseSlotHid(ControllerSession sess, ref TritonHidDevice dev)
        {
            if (dev != null)
            {
                lock (sess.HidOpLock)
                {
                    if (sess.HidDevice == dev) sess.HidDevice = null;
                }
                dev.Dispose();
                dev = null;
            }
        }

        private void HidSlotLoop(HidSlotWorker worker, ControllerSession sess)
        {
            TritonHidDevice dev = null;
            bool isTriton = sess.Kind == ControllerKind.SteamController;
            bool isWirelessDongle = (sess.Transport == DeviceTransport.HidWireless || worker.Info.Pid == Protocol.PidProteus || worker.Info.Pid == 0x1142);
            bool isDockedMgmtSlot = isWirelessDongle && (worker.Info.Path != null && worker.Info.Path.IndexOf("mi_06", StringComparison.OrdinalIgnoreCase) >= 0);
            int probeJitterMs = (int)(Math.Abs(worker.DeviceId.GetHashCode()) % 700);
            long lastMaintMs = 0;
            long lastProbeMs = -5000;
            bool prevYielded = _steamYielded;

            try
            {
                while (_running && !worker.Stop)
                {
                    long nowMs = _sw.ElapsedMilliseconds;
                    bool yielded = _steamYielded;

                    // Give Steam exclusive zero-handle access during initial launch handshake
                    if (yielded && nowMs < Interlocked.Read(ref _steamYieldGraceUntilMs))
                    {
                        CloseSlotHid(sess, ref dev);
                        prevYielded = yielded;
                        Thread.Sleep(100);
                        continue;
                    }

                    // Switch handle access mode immediately on Steam yield transitions
                    if (yielded && dev != null && !dev.IsReadOnly)
                        CloseSlotHid(sess, ref dev);
                    else if (!yielded && dev != null && dev.IsReadOnly)
                        CloseSlotHid(sess, ref dev);

                    byte[] buf = null;
                    int n = 0;
                    bool slotConnNow;
                    lock (sess.StateLock) slotConnNow = sess.Connected;

                    if (yielded)
                    {
                        prevYielded = yielded;
                        if (isWirelessDongle)
                        {
                            if (!slotConnNow)
                            {
                                CloseSlotHid(sess, ref dev);
                                if (isDockedMgmtSlot && HasConnectedWirelessController())
                                {
                                    Thread.Sleep(400);
                                    continue;
                                }
                                if ((nowMs - lastProbeMs) < (2000 + probeJitterMs))
                                {
                                    Thread.Sleep(150);
                                    continue;
                                }
                                lastProbeMs = nowMs;

                                TritonHidDevice probe = new TritonHidDevice(worker.Info);
                                if (!probe.Open(true))
                                {
                                    probe.Dispose();
                                    Thread.Sleep(200);
                                    continue;
                                }
                                int pn = probe.ReadPacket(20, out buf);
                                if (pn <= 0)
                                {
                                    probe.Dispose();
                                    continue;
                                }
                                dev = probe;
                                lock (sess.HidOpLock) sess.HidDevice = dev;
                                n = pn;
                            }
                            else
                            {
                                if (dev == null)
                                {
                                    dev = new TritonHidDevice(worker.Info);
                                    if (!dev.Open(true))
                                    {
                                        dev.Dispose();
                                        dev = null;
                                        Thread.Sleep(200);
                                        continue;
                                    }
                                    lock (sess.HidOpLock) sess.HidDevice = dev;
                                }
                                n = dev.ReadPacket(100, out buf);
                                if (n < 0)
                                {
                                    CloseSlotHid(sess, ref dev);
                                    Thread.Sleep(200);
                                    continue;
                                }
                                if (n == 0 || buf == null)
                                    continue;
                            }
                        }
                        else
                        {
                            if (dev == null)
                            {
                                dev = new TritonHidDevice(worker.Info);
                                if (!dev.Open(true))
                                {
                                    dev.Dispose();
                                    dev = null;
                                    Thread.Sleep(250);
                                    continue;
                                }
                                lock (sess.HidOpLock) sess.HidDevice = dev;
                            }
                            n = dev.ReadPacket(100, out buf);
                            if (n < 0)
                                break;
                            if (n == 0 || buf == null)
                                continue;
                        }
                    }
                    else
                    {
                        // Standalone mode (Steam closed): full read/write for haptics + IMU maintenance
                        if (dev == null)
                        {
                            dev = new TritonHidDevice(worker.Info);
                            if (!dev.Open(false))
                            {
                                dev.Dispose();
                                dev = null;
                                Thread.Sleep(250);
                                continue;
                            }
                            lock (sess.HidOpLock) sess.HidDevice = dev;
                            if (isTriton && !isWirelessDongle)
                            {
                                try { dev.SendMaintenance(true); } catch { }
                                lastMaintMs = nowMs;
                            }
                        }

                        if (isTriton && (!isWirelessDongle || slotConnNow))
                        {
                            if ((prevYielded && !yielded) || (nowMs - lastMaintMs) >= MaintIntervalMs)
                            {
                                try { dev.SendMaintenance(true); } catch { }
                                lastMaintMs = nowMs;
                            }
                        }
                        prevYielded = yielded;

                        n = dev.ReadPacket(100, out buf);
                        if (n < 0)
                            break; // device removed
                        if (n == 0 || buf == null)
                            continue;

                        if (isTriton && isWirelessDongle && !slotConnNow)
                        {
                            try { dev.SendMaintenance(true); } catch { }
                            lastMaintMs = _sw.ElapsedMilliseconds;
                        }
                    }

                    long readTicks = Stopwatch.GetTimestamp();
                    nowMs = _sw.ElapsedMilliseconds;

                    TritonState st;
                    byte batt;
                    bool parsed = isTriton
                        ? TritonHidDevice.ParsePacket(buf, n, out st, out batt)
                        : NeptuneHidParser.ParsePacket(buf, n, out st, out batt);

                    if (batt != 255)
                        lock (sess.StateLock) sess.BatteryPct = batt;

                    if (parsed)
                        ProcessSessionPacket(sess, ref st, readTicks, nowMs);
                }
            }
            finally
            {
                CloseSlotHid(sess, ref dev);
                sess.Runtime.ReleaseAll();
                sess.Desktop.ReleaseAll();
                sess.ZeroPad(true);
                lock (sess.StateLock) sess.Connected = false;
            }
        }

        private ControllerSession GetOrCreateRemoteDeckSession(uint remoteDeviceId, string hintName, IPEndPoint ep)
        {
            string devId = "deck_" + remoteDeviceId.ToString("x8");
            lock (_sessionsLock)
            {
                if (string.IsNullOrEmpty(hintName))
                    _knownDeckNames.TryGetValue(remoteDeviceId, out hintName);
                else
                    _knownDeckNames[remoteDeviceId] = hintName;

                ControllerSession s;
                if (_sessions.TryGetValue(devId, out s))
                {
                    lock (s.StateLock)
                    {
                        s.RemoteEndPoint = new IPEndPoint(ep.Address, ep.Port);
                        s.EndpointInfo = ep.Address.ToString() + ":" + ep.Port;
                        if (!string.IsNullOrEmpty(hintName))
                            s.DisplayName = "Steam Deck — " + hintName;
                    }
                    return s;
                }
                string name = MakeUniqueDisplayNameLocked(ControllerKind.SteamDeck, hintName);
                s = new ControllerSession(devId, ControllerKind.SteamDeck, DeviceTransport.RemoteUdp, name, ep.Address.ToString() + ":" + ep.Port, Protocol.PidNeptuneDeck);
                s.RemoteDeviceId = remoteDeviceId;
                s.RemoteEndPoint = new IPEndPoint(ep.Address, ep.Port);
                _sessions[devId] = s;
                return s;
            }
        }

        private void RemoteDeckLoop()
        {
            IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                if (!Settings.RemoteDeckEnabled)
                {
                    CloseRemoteDeckUdp();
                    Thread.Sleep(250);
                    continue;
                }

                if (_remoteDeckUdp == null)
                {
                    try
                    {
                        UdpClient u = new UdpClient(new IPEndPoint(IPAddress.Any, Protocol.DeckStreamPort));
                        u.Client.ReceiveTimeout = 100;
                        try { u.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.TypeOfService, 0xB8); } catch { }
                        lock (_remoteSendLock) _remoteDeckUdp = u;
                    }
                    catch
                    {
                        Thread.Sleep(1000);
                        continue;
                    }
                }

                try
                {
                    byte[] data = _remoteDeckUdp.Receive(ref remote);
                    if (data == null || data.Length < 4) continue;
                    uint magic = BitConverter.ToUInt32(data, 0);
                    long readTicks = Stopwatch.GetTimestamp();
                    long nowMs = _sw.ElapsedMilliseconds;

                    if (magic == Protocol.MagicDeckDiscover && data.Length >= 8)
                    {
                        uint nonce = BitConverter.ToUInt32(data, 4);
                        uint devId = data.Length >= 12 ? BitConverter.ToUInt32(data, 8) : Protocol.Fnv1a32(remote.Address.GetAddressBytes());
                        if (devId == 0) devId = 1;
                        string hintName = "";
                        if (data.Length >= 44)
                            hintName = Encoding.UTF8.GetString(data, 12, 32).TrimEnd('\0').Trim();
                        if (!string.IsNullOrEmpty(hintName))
                        {
                            lock (_sessionsLock)
                            {
                                _knownDeckNames[devId] = hintName;
                                ControllerSession existing;
                                if (_sessions.TryGetValue("deck_" + devId.ToString("x8"), out existing))
                                    lock (existing.StateLock) { existing.DisplayName = "Steam Deck — " + hintName; }
                            }
                        }

                        ControllerSession sess = GetSessionById("deck_" + devId.ToString("x8"));
                        bool vigemPlugged = sess != null && sess.Pad.IsPluggedIn;
                        byte vigemSerial = sess != null ? (byte)sess.Pad.Serial : (byte)0;
                        byte replyFlags = DeckPairingManager.ReplyFlagPinRequired;
                        if (DeckPairing.IsPaired(devId)) replyFlags |= DeckPairingManager.ReplyFlagIsPaired;
                        bool extSup = (sess != null && sess.VigemSuppressedByExternal) ||
                                      Settings.RemoteDeckViGEmMode == RemoteViGEmMode.Never;
                        if (extSup) replyFlags |= DeckPairingManager.ReplyFlagExternalX360Suppressed;
                        if (_externalX360Detected) replyFlags |= DeckPairingManager.ReplyFlagExternalX360Present;
                        if (_streamingSessionActive) replyFlags |= DeckPairingManager.ReplyFlagStreamActive;
                        if (_steamYielded && Settings.RemoteDeckViGEmMode != RemoteViGEmMode.Never && VirtualSteamDeckUsbipDevice.IsUsbipAvailable)
                            replyFlags |= DeckPairingManager.ReplyFlagWantRawNeptune;

                        byte[] reply = new byte[44];
                        Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicDeckDiscoverReply), 0, reply, 0, 4);
                        Buffer.BlockCopy(BitConverter.GetBytes(nonce), 0, reply, 4, 4);
                        reply[8] = vigemPlugged ? (byte)1 : (byte)0;
                        reply[9] = vigemSerial;
                        reply[10] = replyFlags;
                        reply[11] = 2; // protocol_ver = 2 (PIN pairing + HMAC)
                        byte[] hostBytes = Encoding.UTF8.GetBytes(Environment.MachineName ?? "PC");
                        Buffer.BlockCopy(hostBytes, 0, reply, 12, Math.Min(32, hostBytes.Length));
                        lock (_remoteSendLock) { _remoteDeckUdp.Send(reply, reply.Length, remote); }
                    }
                    else if (magic == DeckPairingManager.MagicPairReq && data.Length >= 312)
                    {
                        bool isNew;
                        string deckName;
                        if (DeckPairing.HandlePairRequest(data, data.Length, remote, out isNew, out deckName) && isNew)
                        {
                            EnqueueToast(
                                "Steam Deck Pairing Request",
                                deckName + " (" + remote.Address.ToString() + ") — Right-click tray → Enter PIN...",
                                Color.FromArgb(26, 159, 255));
                        }
                    }
                    else if (magic == DeckPairingManager.MagicPairConfirm && data.Length >= 52)
                    {
                        PairedDeckInfo paired;
                        if (DeckPairing.HandlePairConfirm(data, data.Length, remote, out paired))
                        {
                            lock (_sessionsLock) { _knownDeckNames[paired.DeviceId] = paired.DeviceName; }
                            byte[] ack = new byte[44];
                            Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicDeckDiscoverReply), 0, ack, 0, 4);
                            Buffer.BlockCopy(BitConverter.GetBytes((uint)0), 0, ack, 4, 4);
                            ack[8] = 0;
                            ack[9] = 0;
                            ack[10] = (byte)(DeckPairingManager.ReplyFlagPinRequired | DeckPairingManager.ReplyFlagIsPaired |
                                (_externalX360Detected ? DeckPairingManager.ReplyFlagExternalX360Present : 0) |
                                (_streamingSessionActive ? DeckPairingManager.ReplyFlagStreamActive : 0) |
                                ((_steamYielded && Settings.RemoteDeckViGEmMode != RemoteViGEmMode.Never && VirtualSteamDeckUsbipDevice.IsUsbipAvailable) ? DeckPairingManager.ReplyFlagWantRawNeptune : 0));
                            ack[11] = 2;
                            byte[] hostBytes = Encoding.UTF8.GetBytes(Environment.MachineName ?? "PC");
                            Buffer.BlockCopy(hostBytes, 0, ack, 12, Math.Min(32, hostBytes.Length));
                            lock (_remoteSendLock) { _remoteDeckUdp.Send(ack, ack.Length, remote); }
                            EnqueueToast(
                                "Paired with " + paired.DeviceName,
                                "Authenticated remote connection active (" + remote.Address.ToString() + ")",
                                Color.FromArgb(52, 211, 118));
                        }
                    }
                    else if (magic == DeckPairingManager.MagicPairReject && data.Length >= 24)
                    {
                        DeckPairing.HandlePairReject(data, data.Length);
                    }
                    else if ((magic == Protocol.MagicDeckFrame && data.Length == 68) ||
                             (magic == Protocol.MagicDeckFrameRaw && data.Length == 132))
                    {
                        uint devId;
                        bool notPaired;
                        if (!DeckPairing.VerifyAuthenticatedFrame(data, data.Length, remote, out devId, out notPaired))
                        {
                            if (DeckPairing.ShouldSendUnpaired(remote))
                            {
                                uint reason = notPaired ? DeckPairingManager.UnpairedReasonNotPaired : DeckPairingManager.UnpairedReasonInvalidMac;
                                byte[] scdu = DeckPairingManager.BuildUnpairedPacket(devId, reason);
                                lock (_remoteSendLock) { _remoteDeckUdp.Send(scdu, scdu.Length, remote); }
                            }
                            continue;
                        }
                        if (devId == 0) devId = 1;
                        ControllerSession sess = GetOrCreateRemoteDeckSession(devId, null, remote);

                        byte flags = data[4];
                        byte rid = data[5];
                        byte seq = data[6];
                        byte batt = data[7];
                        lock (sess.StateLock)
                        {
                            if (batt != 255) sess.BatteryPct = batt;
                            sess.ExternalFlagFromRemote = (flags & Protocol.FlagExternalXInputActive) != 0;
                            if (magic == Protocol.MagicDeckFrameRaw)
                            {
                                Buffer.BlockCopy(data, 52, sess.LastRawNeptune64, 0, 64);
                                sess.HasRawNeptune64 = true;
                            }
                            else
                            {
                                sess.HasRawNeptune64 = false;
                            }
                        }

                        TritonState st = new TritonState();
                        st.ReportId = rid;
                        st.Seq = seq;
                        st.Buttons = BitConverter.ToUInt32(data, 8);
                        st.TrigL = BitConverter.ToInt16(data, 12);
                        st.TrigR = BitConverter.ToInt16(data, 14);
                        st.Lsx = BitConverter.ToInt16(data, 16);
                        st.Lsy = BitConverter.ToInt16(data, 18);
                        st.Rsx = BitConverter.ToInt16(data, 20);
                        st.Rsy = BitConverter.ToInt16(data, 22);
                        st.Lpx = BitConverter.ToInt16(data, 24);
                        st.Lpy = BitConverter.ToInt16(data, 26);
                        st.Lpp = BitConverter.ToUInt16(data, 28);
                        st.Rpx = BitConverter.ToInt16(data, 30);
                        st.Rpy = BitConverter.ToInt16(data, 32);
                        st.Rpp = BitConverter.ToUInt16(data, 34);
                        st.ImuTs = BitConverter.ToUInt32(data, 36);
                        st.Ax = BitConverter.ToInt16(data, 40);
                        st.Ay = BitConverter.ToInt16(data, 42);
                        st.Az = BitConverter.ToInt16(data, 44);
                        st.Gx = BitConverter.ToInt16(data, 46);
                        st.Gy = BitConverter.ToInt16(data, 48);
                        st.Gz = BitConverter.ToInt16(data, 50);

                        ProcessSessionPacket(sess, ref st, readTicks, nowMs);
                    }
                    else if (magic == Protocol.MagicDeckTouch && data.Length == 104)
                    {
                        uint devId;
                        bool notPaired;
                        if (!DeckPairing.VerifyAuthenticatedFrame(data, data.Length, remote, out devId, out notPaired))
                        {
                            if (DeckPairing.ShouldSendUnpaired(remote))
                            {
                                uint reason = notPaired ? DeckPairingManager.UnpairedReasonNotPaired : DeckPairingManager.UnpairedReasonInvalidMac;
                                byte[] scdu = DeckPairingManager.BuildUnpairedPacket(devId, reason);
                                lock (_remoteSendLock) { _remoteDeckUdp.Send(scdu, scdu.Length, remote); }
                            }
                            continue;
                        }
                        if (!_streamingSessionActive) continue;
                        Interlocked.Increment(ref _touchRxCount);
                        _remoteTouch.ProcessTouchPacket(data, nowMs);
                    }
                    else if (magic == Protocol.MagicDeckBye && data.Length >= 8)
                    {
                        uint devId;
                        if (!DeckPairing.VerifyAuthenticatedBye(data, data.Length, out devId))
                            continue;

                        string key = "deck_" + devId.ToString("x8");
                        ControllerSession gone = null;
                        lock (_sessionsLock)
                        {
                            if (_sessions.TryGetValue(key, out gone))
                                _sessions.Remove(key);
                        }
                        if (gone != null)
                        {
                            _remoteTouch.ResetForReconnect();
                            EnqueueToast(gone.DisplayName + " Disconnected", "Virtual controller removed", Color.FromArgb(148, 163, 184));
                            gone.Dispose();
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
                    Thread.Sleep(10);
                }
            }
            CloseRemoteDeckUdp();
        }

        public bool SubmitDeckPin(uint deviceIdOrZero, string pin4, out string error)
        {
            return DeckPairing.BeginSubmitPin(deviceIdOrZero, pin4, SendRemoteDeckRaw, out error);
        }

        private void SendRemoteDeckRaw(IPEndPoint ep, byte[] pkt)
        {
            lock (_remoteSendLock)
            {
                try { if (_remoteDeckUdp != null && ep != null) _remoteDeckUdp.Send(pkt, pkt.Length, ep); } catch { }
            }
        }

        private void CloseRemoteDeckUdp()
        {
            lock (_remoteSendLock)
            {
                try { if (_remoteDeckUdp != null) _remoteDeckUdp.Close(); } catch { }
                _remoteDeckUdp = null;
            }
        }

        private void ConsumerUdpLoop(ConsumerBus bus)
        {
            IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
            while (_running && !bus.Stop && bus.Udp != null)
            {
                long nowMs = _sw.ElapsedMilliseconds;
                try
                {
                    byte[] data = bus.Udp.Receive(ref remote);
                    nowMs = _sw.ElapsedMilliseconds;
                    if (data == null || data.Length < 4) continue;
                    uint magic = BitConverter.ToUInt32(data, 0);

                    ControllerSession targetSess = (bus == _deckBus) ? GetActiveDeckSession() : GetPrimarySession(true);

                    if (magic == Protocol.MagicPing && data.Length == 4)
                    {
                        byte[] reply = new byte[8];
                        Buffer.BlockCopy(BitConverter.GetBytes(Protocol.MagicLegacy), 0, reply, 0, 4);
                        reply[4] = (targetSess != null) ? (byte)targetSess.Pad.Serial : (byte)0;
                        reply[5] = FlagsForSession(targetSess, false);
                        reply[6] = 0; reply[7] = 0;
                        bus.Udp.Send(reply, reply.Length, remote);
                    }
                    else if (magic == Protocol.MagicGate && data.Length == 12)
                    {
                        ushort subFlags = BitConverter.ToUInt16(data, 4);
                        byte gMode = data[7];
                        ushort seq = BitConverter.ToUInt16(data, 8);
                        lock (bus.SubLock)
                        {
                            bus.SubEp = new IPEndPoint(remote.Address, remote.Port);
                            bus.LastSubMs = nowMs;
                            bus.SubFlags = subFlags;
                            bus.GremlinMode = gMode;
                            bus.LastClientSeq = seq;
                        }
                    }
                    else if (magic == Protocol.MagicHaptic && data.Length == 8)
                    {
                        if (targetSess != null)
                            SendRawHapticToSession(targetSess, data[4], data[5], data[6]);
                    }
                    else if (magic == Protocol.MagicUnsub && data.Length == 4)
                    {
                        lock (bus.SubLock)
                        {
                            bus.SubEp = null;
                            bus.LastSubMs = -10000;
                            bus.SubFlags = 0;
                            bus.GremlinMode = 4;
                        }
                    }
                    else if (bus == _primaryBus && magic == Protocol.MagicLegacy && data.Length == 12)
                    {
                        if (targetSess != null && !targetSess.Connected && !_steamYielded && targetSess.Pad.IsPluggedIn)
                        {
                            short lx = BitConverter.ToInt16(data, 4);
                            short ly = BitConverter.ToInt16(data, 6);
                            short rx = BitConverter.ToInt16(data, 8);
                            short ry = BitConverter.ToInt16(data, 10);
                            _lastLegacyMs = nowMs;
                            _legacyNonZero = (lx != 0 || ly != 0 || rx != 0 || ry != 0);
                            lock (targetSess.StateLock)
                            {
                                targetSess.OutBtns = 0; targetSess.OutLt = 0; targetSess.OutRt = 0;
                                targetSess.OutLx = lx; targetSess.OutLy = ly; targetSess.OutRx = rx; targetSess.OutRy = ry;
                            }
                            targetSess.Pad.SubmitReport(0, 0, 0, lx, ly, rx, ry);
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

                if (bus == _primaryBus && _legacyNonZero && (nowMs - _lastLegacyMs) >= WatchdogMs)
                {
                    _legacyNonZero = false;
                    ControllerSession p = GetPrimarySession(true);
                    if (p != null && !p.Connected) p.ZeroPad(true);
                }
            }
        }

        private void WatcherLoop()
        {
            bool prevYielded = _steamYielded;
            long lastExtDetectMs = -10000;
            long lastHeartbeatMs = 0;

            while (_running)
            {
                long nowMs = _sw.ElapsedMilliseconds;
                bool steamUp = false;
                try
                {
                    Process[] ps = Process.GetProcessesByName("steam");
                    steamUp = ps != null && ps.Length > 0;
                }
                catch { }
                _steamRunning = steamUp;
                bool yieldNow = steamUp && Settings.YieldToSteam;
                if (yieldNow && !prevYielded)
                    Interlocked.Exchange(ref _steamYieldGraceUntilMs, nowMs + 1200L);
                _steamYielded = yieldNow;

                // External virtual Xbox 360 detection (Sunshine / Apollo / Parsec / Steam Remote Play)
                if ((nowMs - lastExtDetectMs) >= ExternalDetectIntervalMs)
                {
                    lastExtDetectMs = nowMs;
                    int our028e = 0;
                    int ourTotalViGEm = 0;
                    List<ControllerSession> remoteToDetach = null;
                    lock (_sessionsLock)
                    {
                        foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                        {
                            if (kv.Value.Pad.IsPluggedIn)
                            {
                                ourTotalViGEm++;
                                if (kv.Value.Pad.ProductId == ViGEmX360.PidXbox360Default)
                                    our028e++;
                            }
                        }
                    }
                    bool prevExt = _externalX360Detected;
                    bool nowExt = ExternalX360Detector.IsExternalVirtualX360Present(our028e, ourTotalViGEm);
                    _externalX360Detected = nowExt;
                    bool prevStream = _streamingSessionActive;
                    bool nowStream = nowExt || ExternalX360Detector.IsApolloSunshineStreamActive();
                    _streamingSessionActive = nowStream;
                    if (prevStream != nowStream || prevExt != nowExt)
                    {
                        _remoteTouch.ResetForReconnect();
                        if (!nowStream)
                        {
                            remoteToDetach = new List<ControllerSession>();
                            lock (_sessionsLock)
                            {
                                foreach (KeyValuePair<string, ControllerSession> kv in _sessions)
                                {
                                    bool isExtRemote = false;
                                    lock (kv.Value.StateLock)
                                    {
                                        isExtRemote = (kv.Value.Transport == DeviceTransport.RemoteUdp && kv.Value.ExternalFlagFromRemote);
                                    }
                                    if (isExtRemote) remoteToDetach.Add(kv.Value);
                                }
                            }
                            for (int di = 0; di < remoteToDetach.Count; di++)
                                DetachSessionAux(remoteToDetach[di]);
                        }
                    }
                }

                // Foreground app name + Steam active profile refresh once per tick
                string fgExe = "";
                int fgPid = 0;
                if (Settings.AutoSwitchProfiles || yieldNow)
                {
                    string tmpExe;
                    Native.GetForegroundProcessInfo(out tmpExe, out fgPid);
                    if (Settings.AutoSwitchProfiles) fgExe = tmpExe;
                    if (yieldNow) _steamProfileMonitor.Refresh(tmpExe, fgPid);
                }

                // Snapshot sessions to inspect outside _sessionsLock
                List<ControllerSession> list;
                List<ControllerSession> removeRemote = new List<ControllerSession>();
                lock (_sessionsLock)
                {
                    list = new List<ControllerSession>(_sessions.Values);
                }

                for (int i = 0; i < list.Count; i++)
                {
                    ControllerSession sess = list[i];
                    sess.UpdateRate(nowMs);

                    // Steam yield transitions: local HID releases hardware; remote Deck detaches virtual Steam Input when Steam closes
                    if (yieldNow != prevYielded)
                    {
                        if (sess.Transport != DeviceTransport.RemoteUdp)
                        {
                            if (yieldNow)
                            {
                                sess.Runtime.ReleaseAll();
                                sess.Desktop.ReleaseAll();
                                sess.ZeroPad(true);
                            }
                        }
                        else if (!yieldNow && sess.VirtualSteamInput != null)
                        {
                            sess.VirtualSteamInput.EnsureDetached();
                        }
                    }

                    // Double-pulse haptic for Desktop mode switch confirmation
                    long secondAt;
                    lock (sess.StateLock) secondAt = sess.SecondFlipHapticAtMs;
                    if (secondAt > 0 && nowMs >= secondAt)
                    {
                        lock (sess.StateLock) sess.SecondFlipHapticAtMs = 0;
                        FireSessionHaptic(sess, new HapticEvent { Fire = true, Side = Protocol.HapticSideBoth, Cmd = Protocol.HapticCmdClick, GainDb = 0 });
                    }

                    // Tick idle coasting & tap-replay cleanup (skip when yielded to Steam / native Steam Input)
                    bool skipIdleTick = (sess.Transport != DeviceTransport.RemoteUdp && yieldNow) ||
                                        (sess.VirtualSteamInput != null && sess.VirtualSteamInput.IsAttached);
                    if (sess.Connected && !skipIdleTick)
                    {
                        ControllerProfile idleProf = Profiles.GetById(sess.AutoMatchedProfileId ?? Settings.GetProfileForDevice(sess.DeviceId, sess.ControllerType));
                        bool idleDesk;
                        lock (sess.StateLock) idleDesk = sess.DesktopActiveNow;
                        if (idleDesk && !ProfileHasDesktopSet(idleProf))
                            idleProf = Profiles.GetDesktopProfile(sess.ControllerType);
                        sess.Runtime.TickIdle(idleProf, nowMs / 1000.0, nowMs, hap => FireSessionHaptic(sess, hap));
                    }

                    // 2000 ms silence timeout -> depopulate ViGEm controller
                    bool timedOut;
                    lock (sess.StateLock)
                    {
                        timedOut = sess.Connected && (nowMs - sess.LastPacketMs) >= ControllerSession.SleepTimeoutMs;
                    }
                    if (timedOut)
                    {
                        sess.Runtime.ReleaseAll();
                        sess.Desktop.ReleaseAll();
                        if (sess.VirtualSteamInput != null) sess.VirtualSteamInput.EnsureDetached();
                        if (sess.AuxJoystick != null)
                        {
                            sess.AuxJoystick.ResetNeutral(nowMs);
                            sess.AuxJoystick.EnsureDetached();
                        }
                        sess.ZeroPad(true);
                        lock (sess.StateLock)
                        {
                            sess.Connected = false;
                            sess.StandaloneDesktop = true;
                            sess.DesktopActiveNow = false;
                        }
                        if (sess == GetPrimarySession(true))
                            Settings.SetStandaloneDesktop(true);
                        if (sess.Transport == DeviceTransport.RemoteUdp)
                            removeRemote.Add(sess);
                    }

                    // Per-app profile auto-switching (tracks foreground app even while sleeping so wake starts on the right profile)
                    if (Settings.AutoSwitchProfiles)
                    {
                        ControllerProfile match = Profiles.FindByAppExe(fgExe, sess.ControllerType);
                        string nextAuto = match != null ? match.Id : null;
                        string prevAuto;
                        bool isConn;
                        lock (sess.StateLock)
                        {
                            prevAuto = sess.AutoMatchedProfileId;
                            isConn = sess.Connected;
                            sess.AutoMatchedProfileId = nextAuto;
                        }
                        if (!string.Equals(nextAuto, prevAuto, StringComparison.OrdinalIgnoreCase) && isConn)
                        {
                            ControllerProfile nowP = Profiles.GetById(nextAuto ?? Settings.GetProfileForDevice(sess.DeviceId, sess.ControllerType));
                            EnqueueToast(sess.DisplayName + ": " + nowP.Name, match != null ? ("Auto-switched for " + fgExe) : "Restored default profile", Color.FromArgb(56, 189, 248));
                        }
                    }
                    else
                    {
                        lock (sess.StateLock) sess.AutoMatchedProfileId = null;
                    }
                }

                for (int i = 0; i < removeRemote.Count; i++)
                {
                    ControllerSession gone = removeRemote[i];
                    lock (_sessionsLock) _sessions.Remove(gone.DeviceId);
                    gone.Dispose();
                }
                if (removeRemote.Count > 0)
                    _remoteTouch.ReleaseAllContacts();
                _remoteTouch.CheckWatchdog(nowMs);

                if ((nowMs - lastHeartbeatMs) >= StatusHeartbeatMs)
                {
                    lastHeartbeatMs = nowMs;
                    PushHeartbeatToBus(_primaryBus, GetPrimarySession(false));
                    PushHeartbeatToBus(_deckBus, GetActiveDeckSession());
                }

                RefreshRateMetrics(nowMs);
                prevYielded = yieldNow;
                Thread.Sleep(50);
            }
        }

        public void Dispose()
        {
            _running = false;
            _remoteTouch.ReleaseAllContacts();
            CloseRemoteDeckUdp();
            try { _dsuServer.Dispose(); } catch { }
            try { if (_primaryBus.Udp != null) _primaryBus.Udp.Close(); } catch { }
            try { if (_deckBus.Udp != null) _deckBus.Udp.Close(); } catch { }

            if (_hidMgrThread != null && _hidMgrThread.IsAlive) _hidMgrThread.Join(800);
            if (_remoteDeckThread != null && _remoteDeckThread.IsAlive) _remoteDeckThread.Join(600);
            if (_watchThread != null && _watchThread.IsAlive) _watchThread.Join(600);
            if (_primaryBus.Thread != null && _primaryBus.Thread.IsAlive) _primaryBus.Thread.Join(500);
            if (_deckBus.Thread != null && _deckBus.Thread.IsAlive) _deckBus.Thread.Join(500);

            List<ControllerSession> all;
            lock (_sessionsLock)
            {
                all = new List<ControllerSession>(_sessions.Values);
                _sessions.Clear();
                _hidWorkers.Clear();
            }
            for (int i = 0; i < all.Count; i++)
                all[i].Dispose();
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
        private readonly ComboBox _cmbDevice;
        private readonly TestCanvas _canvas;
        private string _selectedDeviceId = "";
        private string _lastDeviceListSig = "";
        private bool _updatingDevList = false;

        private TritonState _curState;
        private bool _hasState;
        private string _curDeviceLabel = "";
        private int _curHz = 0;
        private int _curBattery = 255;
        private bool _curVigem = false;
        private uint _curSerial = 0;
        private bool _curSuppressed = false;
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
                Text = "Isolate inputs",
                Checked = true,
                Location = new Point(14, 10),
                Size = new Size(108, 22),
                ForeColor = TextCol,
                Font = new Font("Segoe UI", 8.5f)
            };
            _chkIsolate.CheckedChanged += (s, e) => { if (Visible) _engine.SetTestIsolate(_chkIsolate.Checked); };
            Controls.Add(_chkIsolate);

            _cmbDevice = new ComboBox
            {
                Location = new Point(126, 9),
                Size = new Size(192, 23),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = CardCol,
                ForeColor = TextCol,
                Font = new Font("Segoe UI", 8.2f)
            };
            _cmbDevice.SelectedIndexChanged += (s, e) =>
            {
                if (_updatingDevList) return;
                DevComboItem it = _cmbDevice.SelectedItem as DevComboItem;
                if (it != null) { _selectedDeviceId = it.DeviceId; ResetChecklist(); }
            };
            Controls.Add(_cmbDevice);

            Button btnReset = MakeTopBtn("Reset", 324, 58);
            btnReset.Click += (s, e) => ResetChecklist();
            Controls.Add(btnReset);

            Controls.Add(new Label
            {
                Text = "Haptics:",
                Location = new Point(392, 12),
                Size = new Size(52, 18),
                ForeColor = DimCol,
                Font = new Font("Segoe UI", 8.5f)
            });

            Button bLt = MakeTopBtn("L Tick", 446, 62);
            Button bLc = MakeTopBtn("L Click", 514, 64);
            Button bRt = MakeTopBtn("R Tick", 584, 62);
            Button bRc = MakeTopBtn("R Click", 652, 64);
            Button bBb = MakeTopBtn("Both Burst", 722, 88);
            bLt.Click += (s, e) => _engine.TriggerTestHaptic(Protocol.HapticSideLeft, Protocol.HapticCmdTick, -8, _selectedDeviceId);
            bLc.Click += (s, e) => _engine.TriggerTestHaptic(Protocol.HapticSideLeft, Protocol.HapticCmdClick, -6, _selectedDeviceId);
            bRt.Click += (s, e) => _engine.TriggerTestHaptic(Protocol.HapticSideRight, Protocol.HapticCmdTick, -8, _selectedDeviceId);
            bRc.Click += (s, e) => _engine.TriggerTestHaptic(Protocol.HapticSideRight, Protocol.HapticCmdClick, -6, _selectedDeviceId);
            bBb.Click += (s, e) =>
            {
                _engine.TriggerTestHaptic(Protocol.HapticSideBoth, Protocol.HapticCmdClick, -6, _selectedDeviceId);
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
                _engine.TriggerTestHaptic(Protocol.HapticSideBoth, Protocol.HapticCmdClick, -6, _selectedDeviceId);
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

        private sealed class DevComboItem
        {
            public string DeviceId;
            public string Label;
            public override string ToString() { return Label; }
        }

        public void SelectDevice(string deviceId)
        {
            _selectedDeviceId = deviceId ?? "";
            RefreshDeviceList();
            ResetChecklist();
        }

        private void RefreshDeviceList()
        {
            ControllerSessionSnapshot[] devs = _engine.GetDeviceSnapshots();
            StringBuilder sig = new StringBuilder();
            for (int i = 0; i < devs.Length; i++)
                sig.Append(devs[i].DeviceId).Append('|').Append(devs[i].DisplayName).Append('|').Append(devs[i].Connected ? '1' : '0').Append(';');
            string curSig = sig.ToString();
            if (curSig == _lastDeviceListSig) return;
            _lastDeviceListSig = curSig;
            _updatingDevList = true;
            try
            {
                _cmbDevice.Items.Clear();
                int selIdx = -1;
                for (int i = 0; i < devs.Length; i++)
                {
                    string lbl = devs[i].DisplayName + (devs[i].Connected ? "" : " (Sleeping)");
                    _cmbDevice.Items.Add(new DevComboItem { DeviceId = devs[i].DeviceId, Label = lbl });
                    if (string.Equals(devs[i].DeviceId, _selectedDeviceId, StringComparison.OrdinalIgnoreCase))
                        selIdx = i;
                }
                if (_cmbDevice.Items.Count > 0)
                {
                    if (selIdx < 0) selIdx = 0;
                    _cmbDevice.SelectedIndex = selIdx;
                    _selectedDeviceId = ((DevComboItem)_cmbDevice.Items[selIdx]).DeviceId;
                }
                else
                {
                    _selectedDeviceId = "";
                }
            }
            finally { _updatingDevList = false; }
        }

        private void PollAndInvalidate()
        {
            RefreshDeviceList();
            TritonState st;
            ushort pid;
            byte batt;
            bool vigem;
            uint serial;
            string dName;
            int hz;
            bool sup;
            _hasState = _engine.TryGetLiveState(_selectedDeviceId, out st, out pid, out batt, out vigem, out serial, out dName, out hz, out sup);
            _curDeviceLabel = dName;
            _curHz = hz;
            _curBattery = batt;
            _curVigem = vigem;
            _curSerial = serial;
            _curSuppressed = sup;
            Text = "Hardware Tester — " + dName + (sup ? " (Augmented UDP)" : "");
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
            stats.BatteryPct = _curBattery;
            stats.HidHz = _curHz;
            stats.VigemPlugged = _curVigem;
            stats.VigemSerial = _curSerial;
            if (!string.IsNullOrEmpty(_curDeviceLabel))
                stats.ActiveProfileName = _curDeviceLabel + (_curSuppressed ? " (Streaming Aux)" : "");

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

            _lblHeader.Text = ((s.DeckConnected && s.ConnectedDeviceCount == 1)
                ? (s.DeckVigemSuppressed ? "Steam Deck (Streaming Aux) — Switch: " : "Steam Deck (Xinput) — Switch: ")
                : "Steam Controller (Xinput) — Switch: ") + SwitchMeta.Label(curSw);
            StyleToggle(_btnDesktop, s.StandaloneDesktop, Color.FromArgb(95, 75, 195));
            StyleToggle(_btnGamepad, !s.StandaloneDesktop, Color.FromArgb(32, 130, 74));

            string batt = (s.BatteryPct >= 1 && s.BatteryPct <= 100) ? (s.BatteryPct + "%") : "--";
            ControllerSessionSnapshot[] devs = _engine.GetDeviceSnapshots();
            StringBuilder connSb = new StringBuilder();
            if (devs.Length == 0) connSb.Append("Devices: Searching / Sleeping");
            else
            {
                for (int i = 0; i < devs.Length; i++)
                {
                    if (i > 0) connSb.Append("  |  ");
                    ControllerSessionSnapshot d = devs[i];
                    string db = (d.BatteryPct >= 1 && d.BatteryPct <= 100) ? (d.BatteryPct + "%") : "--";
                    connSb.Append(string.Format("{0} [{1}, {2}, {3}Hz]", d.DisplayName, d.TransportLabel, db, d.HidHz));
                }
            }
            _lblConn.Text = connSb.ToString();

            _lblVigem.Text = s.DeckConnected
                ? (s.ConnectedDeviceCount == 1
                    ? string.Format("ViGEm:   Deck: {0}",
                        s.DeckVigemSuppressed ? "Streaming Aux (Apollo/Sunshine)" : (s.DeckVigemPlugged ? ("Steam Deck (Xinput) (#" + s.DeckVigemSerial + ")") : "Off"))
                    : string.Format("ViGEm:   SC:{0} | Deck:{1}",
                        s.VigemPlugged ? ("#" + s.VigemSerial) : "Off",
                        s.DeckVigemSuppressed ? "Streaming Aux (Apollo/Sunshine)" : (s.DeckVigemPlugged ? ("#" + s.DeckVigemSerial) : "Off")))
                : (s.VigemPlugged
                    ? string.Format("ViGEm:   Steam Controller (Xinput) (Slot #{0})  [Batt: {1}]", s.VigemSerial, batt)
                    : (s.SteamYielded ? "ViGEm:   Unplugged (Yielded to Steam)" : "ViGEm:   Unplugged (Controller Sleeping)"));

            _lblSteam.Text = s.SteamYielded
                ? "Steam:   RUNNING — YIELDED TO STEAM (local HID only)"
                : (s.SteamRunning ? "Steam:   Running (yield disabled)" : "Steam:   Not running");

            _lblPerf.Text = string.Format(
                "Primary:  {0,4} Hz | UDP: {1,4} pps | Deck: {2,4} Hz | Ext360: {3}\r\n" +
                "Latency:  avg {4:0.0} us | p95 {5:0.0} us | max {6:0.0} us",
                s.HidHz, s.UdpPps, s.DeckHz, s.ExternalX360Detected ? "YES" : "No", s.LatAvgUs, s.LatP95Us, s.LatMaxUs);

            _lblGremlin.Text = string.Format(
                "Bus :41955: {0}  |  Deck Bus :41958: {1}  |  Remote :41957: {2}\r\n" +
                "Profile:    {3} ({4})",
                s.GremlinConnected ? (s.AppFocused ? "GAME FOCUSED" : "CONNECTED") : "Ready",
                s.DeckGremlinConnected ? "CONNECTED" : "Ready",
                s.RemoteDeckEnabled ? (s.DeckConnected ? "STREAMING" : "Listening") : "Disabled",
                s.ActiveProfileName, s.ActiveActionSetName);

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

    internal static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "SteamControllerXInput";
        private static readonly string[] LegacyShortcutNames = new[] { "SC XInput Bridge.lnk", "Steam Controller XInput.lnk" };

        private static bool HasAnyShortcut()
        {
            Environment.SpecialFolder[] folders = new[]
            {
                Environment.SpecialFolder.Startup,
                Environment.SpecialFolder.CommonStartup
            };
            for (int f = 0; f < folders.Length; f++)
            {
                string dir;
                try { dir = Environment.GetFolderPath(folders[f]); }
                catch { continue; }
                if (string.IsNullOrEmpty(dir)) continue;
                for (int n = 0; n < LegacyShortcutNames.Length; n++)
                {
                    if (File.Exists(Path.Combine(dir, LegacyShortcutNames[n])))
                        return true;
                }
            }
            return false;
        }

        private static void DeleteShortcuts(Environment.SpecialFolder folder)
        {
            string dir;
            try { dir = Environment.GetFolderPath(folder); }
            catch { return; }
            if (string.IsNullOrEmpty(dir)) return;
            for (int n = 0; n < LegacyShortcutNames.Length; n++)
            {
                string p = Path.Combine(dir, LegacyShortcutNames[n]);
                if (File.Exists(p))
                {
                    try { File.Delete(p); } catch { }
                }
            }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (k != null)
                    {
                        string v = k.GetValue(RunValueName) as string;
                        if (!string.IsNullOrEmpty(v)) return true;
                    }
                }
            }
            catch { }
            return HasAnyShortcut();
        }

        public static bool SetEnabled(bool enable)
        {
            try
            {
                if (enable)
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                    {
                        if (k != null)
                            k.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                    }
                }
                else
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                    {
                        if (k != null)
                            k.DeleteValue(RunValueName, false);
                    }
                    DeleteShortcuts(Environment.SpecialFolder.Startup);
                    DeleteShortcuts(Environment.SpecialFolder.CommonStartup);
                }
            }
            catch { }
            return IsEnabled() == enable;
        }
    }

    internal sealed class TrayAppContext : ApplicationContext
    {
        private readonly DriverEngine _engine;
        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _miStatus;
        private readonly ToolStripMenuItem _miDesktop, _miGamepad;
        private readonly ToolStripMenuItem _miTrackball, _miHaptics, _miSteam, _miToasts, _miStartup, _miDsuServer, _miLegacyUdp;
        private readonly ToolStripMenuItem _miFricLow, _miFricMed, _miFricHigh;
        private readonly ToolStripMenuItem _miSensLow, _miSensMed, _miSensHigh;
        private readonly ToolStripMenuItem _miScrCirc, _miScrVert;
        private readonly ToolStripMenuItem[] _miSwitches;
        private readonly StatsForm _statsForm;
        private readonly HardwareTesterForm _testerForm;
        private readonly WebUiServer _webServer;
        private readonly ModeToastForm _toastForm;
        private readonly ToolStripMenuItem _subControllers;
        private readonly ToolStripMenuItem _miEnterPin;
        private readonly ToolStripMenuItem _subProfiles;
        private readonly ToolStripMenuItem _miAutoSwitch;
        private DeckPinDialog _pinDialog = null;
        private readonly System.Windows.Forms.Timer _iconTimer;
        private int _tickCount = 0;
        private string _lastIconKey = "";
        private string _lastControllersSig = "";
        private string _lastProfilesSig = "";
        private string _lastPinMenuText = "";
        private Icon _currentIcon = null;

        public TrayAppContext(DriverEngine engine)
        {
            _engine = engine;
            _testerForm = new HardwareTesterForm(engine);
            _statsForm = new StatsForm(engine, ShowTester, ShowConfig);
            _toastForm = new ModeToastForm();
            IntPtr _forceHandle = _statsForm.Handle;
            if (_forceHandle == IntPtr.Zero) { }
            _webServer = new WebUiServer(engine, MarshalOpenTester, MarshalBrowseVdf, MarshalOpenEnterPin);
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

            _miStartup = new ToolStripMenuItem("Run on Startup");
            _miStartup.Click += (s, e) =>
            {
                bool want = !StartupManager.IsEnabled();
                StartupManager.SetEnabled(want);
                UpdateTray();
            };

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
            _miDsuServer = new ToolStripMenuItem("Cemuhook DSU Motion Server (:26760)");
            _miDsuServer.Click += (s, e) => { _engine.Settings.SetEnableDsuServer(!_engine.Settings.EnableDsuServer); _engine.ApplyDsuServerSetting(); UpdateTray(); };
            _miLegacyUdp = new ToolStripMenuItem("Legacy Localhost UDP Server (:41955/:41958)");
            _miLegacyUdp.Click += (s, e) => { _engine.Settings.SetEnableLegacyUdpServer(!_engine.Settings.EnableLegacyUdpServer); _engine.ApplyLegacyUdpServerSetting(); UpdateTray(); };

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

            _subControllers = new ToolStripMenuItem("Controllers (0 Connected)");
            _miEnterPin = new ToolStripMenuItem("Enter PIN...");
            _miEnterPin.Click += (s, e) => ShowEnterPin();
            menu.Items.AddRange(new ToolStripItem[]
            {
                _miStatus,
                _subControllers,
                _miEnterPin,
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
                _miStartup,
                subTrackpad,
                new ToolStripSeparator(),
                _miSteam,
                _miDsuServer,
                _miLegacyUdp,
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
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowConfig(); };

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

        private void MarshalOpenEnterPin()
        {
            if (_statsForm.InvokeRequired) _statsForm.BeginInvoke(new Action(ShowEnterPin));
            else ShowEnterPin();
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

        private void ShowConfigForDevice(string deviceId)
        {
            _webServer.RequestFocusDevice(deviceId);
            AppWindowLauncher.OpenConfigurator("#device=" + Uri.EscapeDataString(deviceId ?? ""));
        }

        private void ShowConfigForType(string controllerType)
        {
            _webServer.RequestFocusType(controllerType);
            AppWindowLauncher.OpenConfigurator("#type=" + Uri.EscapeDataString(controllerType ?? ControllerTypes.TypeSteamController));
        }

        private void ShowTester()
        {
            if (!_testerForm.Visible) _testerForm.Show();
            _testerForm.BringToFront();
            _testerForm.Activate();
        }

        private void ShowTesterForDevice(string deviceId)
        {
            _testerForm.SelectDevice(deviceId);
            ShowTester();
        }

        private void ShowEnterPin()
        {
            if (_pinDialog == null || _pinDialog.IsDisposed)
            {
                _pinDialog = new DeckPinDialog(_engine.DeckPairing, (devId, pin) =>
                {
                    string err;
                    bool ok = _engine.SubmitDeckPin(devId, pin, out err);
                    return Tuple.Create(ok, err);
                });
            }
            if (!_pinDialog.Visible) _pinDialog.Show();
            _pinDialog.BringToFront();
            _pinDialog.Activate();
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
            ControllerSessionSnapshot[] devs = _engine.GetDeviceSnapshots();
            bool menuOpen = (_tray.ContextMenuStrip != null && _tray.ContextMenuStrip.Visible);
            int connCount = 0;
            StringBuilder devSig = new StringBuilder();
            for (int i = 0; i < devs.Length; i++)
            {
                if (devs[i].Connected) connCount++;
                devSig.Append(devs[i].DeviceId).Append('|').Append(devs[i].DisplayName).Append('|')
                      .Append(devs[i].Connected ? '1' : '0').Append('|').Append(devs[i].BatteryPct).Append('|')
                      .Append(devs[i].DesktopActiveNow ? 'D' : 'G').Append('|').Append(devs[i].VigemSerial).Append('|')
                      .Append(devs[i].VigemSuppressedByExternal ? 'S' : 'V').Append('|').Append(devs[i].ActiveProfileId).Append(';');
            }
            _subControllers.Text = string.Format("Controllers ({0} Connected)", connCount);
            string curDevSig = devSig.ToString();
            if (!menuOpen && curDevSig != _lastControllersSig)
            {
                _lastControllersSig = curDevSig;
                _subControllers.DropDownItems.Clear();
                bool anySc = false;
                bool anyDeck = false;
                for (int i = 0; i < devs.Length; i++)
                {
                    ControllerSessionSnapshot d = devs[i];
                    if (d.Kind == ControllerKind.SteamController) anySc = true;
                    if (d.Kind == ControllerKind.SteamDeck) anyDeck = true;
                    string battTxt = (d.BatteryPct >= 1 && d.BatteryPct <= 100) ? (d.BatteryPct + "%") : "";
                    string modeTxt = !d.Connected ? "Sleeping" : (d.VigemSuppressedByExternal ? "Streaming Aux" : (d.DesktopActiveNow ? "Desktop" : "X360"));
                    string label = string.Format("{0}  [{1}{2} • {3}]",
                        d.DisplayName,
                        d.TransportLabel,
                        string.IsNullOrEmpty(battTxt) ? "" : (" • " + battTxt),
                        modeTxt);
                    ToolStripMenuItem item = new ToolStripMenuItem(label);
                    string capId = d.DeviceId;
                    string capType = d.ControllerType;

                    ToolStripMenuItem miCfgDev = new ToolStripMenuItem("Configure " + d.DisplayName + "...");
                    miCfgDev.Font = new Font(miCfgDev.Font, FontStyle.Bold);
                    miCfgDev.Click += (snd, ev) => ShowConfigForDevice(capId);
                    item.DropDownItems.Add(miCfgDev);

                    ToolStripMenuItem subDevProf = new ToolStripMenuItem("Active Profile");
                    ControllerProfile[] typeProfs = _engine.Profiles.ListForType(capType);
                    for (int pi = 0; pi < typeProfs.Length; pi++)
                    {
                        ControllerProfile tp = typeProfs[pi];
                        ToolStripMenuItem pItem = new ToolStripMenuItem(tp.ToString());
                        pItem.Checked = string.Equals(tp.Id, d.ActiveProfileId, StringComparison.OrdinalIgnoreCase);
                        string capProfId = tp.Id;
                        pItem.Click += (snd, ev) => { _engine.SelectDeviceProfile(capId, capType, capProfId); UpdateTray(); };
                        subDevProf.DropDownItems.Add(pItem);
                    }
                    item.DropDownItems.Add(subDevProf);

                    ToolStripMenuItem miModeGame = new ToolStripMenuItem("Mode: Gamepad (Xbox 360)") { Checked = !d.StandaloneDesktop };
                    ToolStripMenuItem miModeDesk = new ToolStripMenuItem("Mode: Desktop") { Checked = d.StandaloneDesktop };
                    miModeGame.Click += (snd, ev) => { _engine.SetDeviceStandaloneMode(capId, false, true); UpdateTray(); };
                    miModeDesk.Click += (snd, ev) => { _engine.SetDeviceStandaloneMode(capId, true, true); UpdateTray(); };
                    item.DropDownItems.Add(new ToolStripSeparator());
                    item.DropDownItems.Add(miModeGame);
                    item.DropDownItems.Add(miModeDesk);

                    ToolStripMenuItem miTestDev = new ToolStripMenuItem("Hardware Tester...");
                    miTestDev.Click += (snd, ev) => ShowTesterForDevice(capId);
                    item.DropDownItems.Add(new ToolStripSeparator());
                    item.DropDownItems.Add(miTestDev);

                    _subControllers.DropDownItems.Add(item);
                }

                if (!anySc || !anyDeck)
                {
                    if (_subControllers.DropDownItems.Count > 0)
                        _subControllers.DropDownItems.Add(new ToolStripSeparator());
                    if (!anySc)
                    {
                        ToolStripMenuItem miSc = new ToolStripMenuItem("Configure Steam Controller Profiles...");
                        miSc.Click += (snd, ev) => ShowConfigForType(ControllerTypes.TypeSteamController);
                        _subControllers.DropDownItems.Add(miSc);
                    }
                    if (!anyDeck)
                    {
                        ToolStripMenuItem miDk = new ToolStripMenuItem("Configure Steam Deck Profiles...");
                        miDk.Click += (snd, ev) => ShowConfigForType(ControllerTypes.TypeSteamDeck);
                        _subControllers.DropDownItems.Add(miDk);
                    }
                }
            }

            _miAutoSwitch.Checked = _engine.Settings.AutoSwitchProfiles;
            if (!menuOpen)
            {
                string primaryType = ControllerTypes.TypeSteamController;
                for (int i = 0; i < devs.Length; i++)
                {
                    if (devs[i].Connected) { primaryType = devs[i].ControllerType; break; }
                }
                ControllerProfile[] profs = _engine.Profiles.ListForType(primaryType);
                string curProfId = primaryType == ControllerTypes.TypeSteamDeck
                    ? _engine.Settings.DeckActiveProfileId
                    : _engine.Settings.ActiveProfileId;
                StringBuilder pSig = new StringBuilder();
                pSig.Append(primaryType).Append('|').Append(curProfId ?? "").Append('|');
                for (int i = 0; i < profs.Length; i++)
                    pSig.Append(profs[i].Id).Append('=').Append(profs[i].Name).Append(';');
                string curPSig = pSig.ToString();
                if (curPSig != _lastProfilesSig)
                {
                    _lastProfilesSig = curPSig;
                    _subProfiles.DropDownItems.Clear();
                    for (int i = 0; i < profs.Length; i++)
                    {
                        ControllerProfile p = profs[i];
                        ToolStripMenuItem pi = new ToolStripMenuItem(p.ToString());
                        pi.Checked = string.Equals(p.Id, curProfId, StringComparison.OrdinalIgnoreCase);
                        string capId = p.Id;
                        string capType = p.ControllerType;
                        pi.Click += (snd, ev) =>
                        {
                            _engine.SelectDeviceProfile(null, capType, capId);
                            _lastProfilesSig = "";
                            UpdateTray();
                        };
                        _subProfiles.DropDownItems.Add(pi);
                    }
                }
            }
            _miDesktop.Checked = s.StandaloneDesktop;
            _miGamepad.Checked = !s.StandaloneDesktop;
            _miToasts.Checked = _engine.Settings.ShowModeToasts;
            _miStartup.Checked = StartupManager.IsEnabled();
            DesktopSwitchBinding curSw = _engine.Settings.DesktopSwitch;
            for (int i = 0; i < SwitchMeta.All.Length; i++)
                _miSwitches[i].Checked = SwitchMeta.All[i] == curSw;
            _miSteam.Checked = _engine.Settings.YieldToSteam;
            _miDsuServer.Checked = _engine.Settings.EnableDsuServer;
            _miLegacyUdp.Checked = _engine.Settings.EnableLegacyUdpServer;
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

            string pendingDeckName;
            bool hasPendingPin = _engine.DeckPairing.HasPendingRequest(out pendingDeckName);
            string pinMenuText = hasPendingPin ? ("Enter PIN (" + pendingDeckName + ")...") : "Enter PIN...";
            if (pinMenuText != _lastPinMenuText)
            {
                _lastPinMenuText = pinMenuText;
                _miEnterPin.Text = pinMenuText;
                Font oldFont = _miEnterPin.Font;
                _miEnterPin.Font = new Font(oldFont, hasPendingPin ? FontStyle.Bold : FontStyle.Regular);
                _miEnterPin.ForeColor = hasPendingPin ? Color.FromArgb(26, 159, 255) : SystemColors.MenuText;
            }

            string key;
            Color color;
            string status;
            if (s.ConnectedDeviceCount > 1)
            {
                key = "green";
                color = Color.FromArgb(52, 211, 118);
                status = (s.DeckConnected && s.HidConnected)
                    ? string.Format("{0} Connected: SC + Deck", s.ConnectedDeviceCount)
                    : string.Format("{0} Controllers Connected", s.ConnectedDeviceCount);
            }
            else if (s.DeckConnected && !s.SteamYielded)
            {
                key = "green";
                color = Color.FromArgb(56, 189, 248);
                status = s.DeckVigemSuppressed
                    ? string.Format("Steam Deck (Aux) • Streaming • {0} Hz", s.DeckHz)
                    : string.Format("Steam Deck (Xinput) • {0} Hz", s.DeckHz);
            }
            else if (s.SteamYielded)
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
                status = string.Format("Gamepad Mode • {0} Hz", s.HidHz);
            }

            _miStatus.Text = status;
            string tipPrefix = (s.DeckConnected && s.ConnectedDeviceCount == 1) ? "Steam Deck: " : "SC Xinput: ";
            string tip = tipPrefix + status;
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
