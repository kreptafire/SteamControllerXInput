using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SCXInputBridge
{
    internal struct StreamDisplayBounds
    {
        public string DeviceName;
        public string AdapterName;
        public int Left;
        public int Top;
        public int Width;
        public int Height;
        public bool IsVirtual;
        public bool IsPrimary;
    }

    /// <summary>
    /// Native Windows 10-finger multi-touch injector backed by Win32 InjectTouchInput.
    /// Calibrates normalized Steam Deck landscape (16:10) touch coordinates onto the active
    /// streamed display (prioritizing Apollo / SudoMaker Virtual Display, else primary monitor)
    /// using fit-aspect-ratio letterboxing/pillarboxing under PER_MONITOR_AWARE_V2 DPI.
    /// </summary>
    internal sealed class RemoteTouchInjector
    {
        private const int MaxSlots = 10;
        private const uint TouchFeedbackDefault = 0x1;
        private const uint PtTouch = 0x00000002;
        private const uint PointerFlagInRange = 0x00000002;
        private const uint PointerFlagInContact = 0x00000004;
        private const uint PointerFlagDown = 0x00010000;
        private const uint PointerFlagUpdate = 0x00020000;
        private const uint PointerFlagUp = 0x00040000;
        private const uint TouchMaskContactArea = 0x00000001;
        private const uint TouchMaskOrientation = 0x00000002;
        private const uint TouchMaskPressure = 0x00000004;
        private const byte TouchFlagClearAll = 0x02;
        private const long IdleWatchdogMs = 250;
        private const long DisplayCacheMs = 1000;
        private const int EnumCurrentSettings = -1;
        private const uint DisplayDeviceAttachedToDesktop = 0x00000001;
        private const uint DisplayDevicePrimaryDevice = 0x00000004;
        private const double DeckAspect = 1280.0 / 800.0;

        private static readonly IntPtr DpiAwarenessContextPerMonitorAwareV2 = new IntPtr(-4);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINTER_INFO
        {
            public uint pointerType;
            public uint pointerId;
            public uint frameId;
            public uint pointerFlags;
            public IntPtr sourceDevice;
            public IntPtr hwndTarget;
            public POINT ptPixelLocation;
            public POINT ptHimetricLocation;
            public POINT ptPixelLocationRaw;
            public POINT ptHimetricLocationRaw;
            public uint dwTime;
            public uint historyCount;
            public int InputData;
            public uint dwKeyStates;
            public ulong PerformanceCount;
            public int ButtonChangeType;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINTER_TOUCH_INFO
        {
            public POINTER_INFO pointerInfo;
            public uint touchFlags;
            public uint touchMask;
            public RECT rcContact;
            public RECT rcContactRaw;
            public uint orientation;
            public uint pressure;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAY_DEVICEW
        {
            public uint cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public uint StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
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

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool InitializeTouchInjection(uint maxCount, uint dwMode);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool InjectTouchInput(uint count, [In] POINTER_TOUCH_INFO[] contacts);

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevicesW(string lpDevice, uint iDevNum, ref DISPLAY_DEVICEW lpDisplayDevice, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

        private struct ActiveContactState
        {
            public bool Down;
            public int LastX;
            public int LastY;
            public uint LastPressure;
            public int LastRadius;
        }

        private const int ReinitCooldownMs = 500;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly object _touchLock = new object();
        private readonly ActiveContactState[] _contacts = new ActiveContactState[MaxSlots];
        private bool _initialized = false;
        private bool _dpiContextSupported = true;
        private int _consecutiveFailures = 0;
        private long _lastReinitMs = -1000;
        private long _injectOkCount = 0;
        private long _injectFailCount = 0;
        private int _lastWin32Error = 0;
        private long _lastPacketMs = 0;
        private long _lastDisplayScanMs = -DisplayCacheMs;
        private StreamDisplayBounds _cachedDisplay;
        private bool _hasCachedDisplay = false;
        private int _activeCount = 0;

        public long InjectOkCount { get { lock (_touchLock) return _injectOkCount; } }
        public long InjectFailCount { get { lock (_touchLock) return _injectFailCount; } }
        public int LastWin32Error { get { lock (_touchLock) return _lastWin32Error; } }

        public int ActiveCount
        {
            get { lock (_touchLock) return _activeCount; }
        }

        public string TargetDisplaySummary
        {
            get
            {
                lock (_touchLock)
                {
                    if (!_hasCachedDisplay) return "";
                    return string.Format("{0} ({1}x{2})", _cachedDisplay.DeviceName, _cachedDisplay.Width, _cachedDisplay.Height);
                }
            }
        }

        private bool EnsureInitializedLocked()
        {
            if (_initialized) return true;
            try
            {
                _initialized = InitializeTouchInjection(MaxSlots, TouchFeedbackDefault);
            }
            catch
            {
                _initialized = false;
            }
            return _initialized;
        }

        private bool InjectBatchLocked(List<POINTER_TOUCH_INFO> batch, long nowMs)
        {
            if (batch == null || batch.Count == 0) return true;
            IntPtr prevDpi = IntPtr.Zero;
            if (_dpiContextSupported)
            {
                try
                {
                    prevDpi = SetThreadDpiAwarenessContext(DpiAwarenessContextPerMonitorAwareV2);
                }
                catch
                {
                    _dpiContextSupported = false;
                    prevDpi = IntPtr.Zero;
                }
            }
            try
            {
                if (!EnsureInitializedLocked())
                {
                    _lastWin32Error = Marshal.GetLastWin32Error();
                    _injectFailCount++;
                    _consecutiveFailures++;
                    return false;
                }
                POINTER_TOUCH_INFO[] arr = batch.ToArray();
                bool ok = InjectTouchInput((uint)arr.Length, arr);
                if (ok)
                {
                    _injectOkCount++;
                    _consecutiveFailures = 0;
                    _lastWin32Error = 0;
                    return true;
                }

                _lastWin32Error = Marshal.GetLastWin32Error();
                _injectFailCount++;
                _consecutiveFailures++;
                _hasCachedDisplay = false;
                _lastDisplayScanMs = -DisplayCacheMs;

                if ((nowMs - _lastReinitMs) >= ReinitCooldownMs)
                {
                    _lastReinitMs = nowMs;
                    _initialized = false;
                    if (EnsureInitializedLocked())
                    {
                        // Retry once with UPDATE converted to DOWN so Windows creates fresh contacts
                        for (int i = 0; i < arr.Length; i++)
                        {
                            if ((arr[i].pointerInfo.pointerFlags & PointerFlagUpdate) != 0)
                            {
                                arr[i].pointerInfo.pointerFlags =
                                    (arr[i].pointerInfo.pointerFlags & ~PointerFlagUpdate) | PointerFlagDown;
                            }
                        }
                        ok = InjectTouchInput((uint)arr.Length, arr);
                        if (ok)
                        {
                            _injectOkCount++;
                            _consecutiveFailures = 0;
                            _lastWin32Error = 0;
                            return true;
                        }
                        _lastWin32Error = Marshal.GetLastWin32Error();
                    }
                }
                return false;
            }
            catch
            {
                _injectFailCount++;
                _consecutiveFailures++;
                return false;
            }
            finally
            {
                if (prevDpi != IntPtr.Zero)
                {
                    try { SetThreadDpiAwarenessContext(prevDpi); } catch { }
                }
            }
        }

        private StreamDisplayBounds ResolveStreamedDisplayBoundsLocked(long nowMs)
        {
            if (_hasCachedDisplay && (nowMs - _lastDisplayScanMs) < DisplayCacheMs)
                return _cachedDisplay;

            _lastDisplayScanMs = nowMs;
            int bestRank = -1;
            StreamDisplayBounds best = new StreamDisplayBounds
            {
                DeviceName = "DEFAULT",
                AdapterName = "",
                Left = 0,
                Top = 0,
                Width = 1920,
                Height = 1080,
                IsVirtual = false,
                IsPrimary = true
            };

            uint devSize = (uint)Marshal.SizeOf(typeof(DISPLAY_DEVICEW));
            ushort modeSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW));

            for (uint i = 0; i < 64; i++)
            {
                DISPLAY_DEVICEW dd = new DISPLAY_DEVICEW();
                dd.cb = devSize;
                if (!EnumDisplayDevicesW(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & DisplayDeviceAttachedToDesktop) == 0) continue;

                DEVMODEW dm = new DEVMODEW();
                dm.dmSize = modeSize;
                if (!EnumDisplaySettingsW(dd.DeviceName, EnumCurrentSettings, ref dm)) continue;
                if (dm.dmPelsWidth == 0 || dm.dmPelsHeight == 0) continue;

                string adapter = dd.DeviceString ?? "";
                string low = adapter.ToLowerInvariant();
                bool isPrimary = (dd.StateFlags & DisplayDevicePrimaryDevice) != 0;
                bool isApollo = low.IndexOf("sudomaker", StringComparison.Ordinal) >= 0
                    || low.IndexOf("sudovda", StringComparison.Ordinal) >= 0
                    || low.IndexOf("apollo", StringComparison.Ordinal) >= 0
                    || low.IndexOf("sunshine", StringComparison.Ordinal) >= 0;
                bool isGenericVirtual = !isApollo
                    && low.IndexOf("meta virtual", StringComparison.Ordinal) < 0
                    && (low.IndexOf("iddsample", StringComparison.Ordinal) >= 0
                        || low.IndexOf("virtual display", StringComparison.Ordinal) >= 0);

                int rank = isApollo ? 4 : (isGenericVirtual ? 3 : (isPrimary ? 2 : 1));
                if (rank > bestRank)
                {
                    bestRank = rank;
                    best.DeviceName = dd.DeviceName;
                    best.AdapterName = adapter;
                    best.Left = dm.dmPositionX;
                    best.Top = dm.dmPositionY;
                    best.Width = (int)dm.dmPelsWidth;
                    best.Height = (int)dm.dmPelsHeight;
                    best.IsVirtual = isApollo || isGenericVirtual;
                    best.IsPrimary = isPrimary;
                }
            }

            _cachedDisplay = best;
            _hasCachedDisplay = true;
            return best;
        }

        private static double Clamp01(double v)
        {
            if (v < 0.0) return 0.0;
            if (v > 1.0) return 1.0;
            return v;
        }

        /// <summary>
        /// Calibrate normalized landscape Deck touch coordinates (u,v in [0..1]) onto physical
        /// pixels of the target streamed monitor using fit-aspect-ratio letterboxing/pillarboxing.
        /// Returns false if a new touch-down landed inside an inactive black bar.
        /// </summary>
        internal static bool MapDeckToDisplay(
            double u,
            double v,
            StreamDisplayBounds mon,
            bool alreadyDown,
            out int px,
            out int py)
        {
            px = mon.Left;
            py = mon.Top;
            if (mon.Width <= 0 || mon.Height <= 0) return false;

            double rMon = (double)mon.Width / (double)mon.Height;
            double u0 = 0.0;
            double u1 = 1.0;
            double v0 = 0.0;
            double v1 = 1.0;

            if (rMon > DeckAspect + 0.005)
            {
                // Wider than 16:10 (e.g. 16:9, 21:9, 32:9): vertical letterboxing on Deck screen.
                double activeH = DeckAspect / rMon;
                v0 = 0.5 * (1.0 - activeH);
                v1 = 1.0 - v0;
            }
            else if (rMon < DeckAspect - 0.005)
            {
                // Narrower than 16:10 (e.g. 4:3, 5:4): horizontal pillarboxing on Deck screen.
                double activeW = rMon / DeckAspect;
                u0 = 0.5 * (1.0 - activeW);
                u1 = 1.0 - u0;
            }

            if (!alreadyDown && (u < u0 || u > u1 || v < v0 || v > v1))
                return false;

            double spanU = u1 - u0;
            double spanV = v1 - v0;
            double uVid = spanU > 1e-6 ? Clamp01((u - u0) / spanU) : 0.5;
            double vVid = spanV > 1e-6 ? Clamp01((v - v0) / spanV) : 0.5;

            px = mon.Left + (int)Math.Round(uVid * (mon.Width - 1));
            py = mon.Top + (int)Math.Round(vVid * (mon.Height - 1));
            return true;
        }

        private static POINTER_TOUCH_INFO BuildContact(uint pointerId, int px, int py, uint flags, uint pressure, int radius)
        {
            if (radius < 2) radius = 2;
            if (radius > 32) radius = 32;
            if (pressure > 1024) pressure = 1024;

            POINTER_TOUCH_INFO ti = new POINTER_TOUCH_INFO();
            ti.pointerInfo.pointerType = PtTouch;
            ti.pointerInfo.pointerId = pointerId;
            ti.pointerInfo.pointerFlags = flags;
            ti.pointerInfo.ptPixelLocation.X = px;
            ti.pointerInfo.ptPixelLocation.Y = py;
            // NOTE: ptPixelLocationRaw and rcContactRaw MUST stay zero for Win32 InjectTouchInput (otherwise ERROR_INVALID_PARAMETER=87).
            if ((flags & PointerFlagUp) == 0)
            {
                ti.touchFlags = 0;
                ti.touchMask = TouchMaskContactArea | TouchMaskOrientation | TouchMaskPressure;
                ti.rcContact.Left = px - radius;
                ti.rcContact.Top = py - radius;
                ti.rcContact.Right = px + radius;
                ti.rcContact.Bottom = py + radius;
                ti.orientation = 90;
                ti.pressure = pressure;
            }
            return ti;
        }

        private void ClearContactStateLocked()
        {
            for (int i = 0; i < MaxSlots; i++)
                _contacts[i].Down = false;
            _activeCount = 0;
        }

        private void ReleaseAllContactsLocked(long nowMs)
        {
            List<POINTER_TOUCH_INFO> batch = new List<POINTER_TOUCH_INFO>();
            for (int i = 0; i < MaxSlots; i++)
            {
                if (_contacts[i].Down)
                {
                    batch.Add(BuildContact(
                        (uint)i,
                        _contacts[i].LastX,
                        _contacts[i].LastY,
                        PointerFlagUp,
                        0,
                        _contacts[i].LastRadius));
                    _contacts[i].Down = false;
                }
            }
            _activeCount = 0;
            if (batch.Count > 0)
                InjectBatchLocked(batch, nowMs);
        }

        public void ReleaseAllContacts()
        {
            lock (_touchLock)
            {
                ReleaseAllContactsLocked(_clock.ElapsedMilliseconds);
            }
        }

        public void ResetForReconnect()
        {
            lock (_touchLock)
            {
                ReleaseAllContactsLocked(_clock.ElapsedMilliseconds);
                ClearContactStateLocked();
                _hasCachedDisplay = false;
                _lastDisplayScanMs = -DisplayCacheMs;
                _initialized = false;
                _consecutiveFailures = 0;
            }
        }

        public void CheckWatchdog(long nowMs)
        {
            long localNow = _clock.ElapsedMilliseconds;
            lock (_touchLock)
            {
                if (_activeCount > 0 && (localNow - _lastPacketMs) >= IdleWatchdogMs)
                    ReleaseAllContactsLocked(localNow);
            }
        }

        public void ProcessTouchPacket(byte[] data, long nowMs)
        {
            if (data == null || data.Length < 104) return;
            long localNow = _clock.ElapsedMilliseconds;
            lock (_touchLock)
            {
                _lastPacketMs = localNow;
                byte flags = data[5];
                if ((flags & TouchFlagClearAll) != 0)
                {
                    ReleaseAllContactsLocked(localNow);
                    return;
                }

                StreamDisplayBounds mon = ResolveStreamedDisplayBoundsLocked(localNow);
                bool[] seenActive = new bool[MaxSlots];
                List<POINTER_TOUCH_INFO> batch = new List<POINTER_TOUCH_INFO>();

                for (int i = 0; i < MaxSlots; i++)
                {
                    int off = 8 + i * 8;
                    int slotId = data[off];
                    if (slotId >= MaxSlots) continue;
                    bool active = data[off + 1] != 0;
                    if (!active) continue;

                    seenActive[slotId] = true;
                    ushort xU16 = BitConverter.ToUInt16(data, off + 2);
                    ushort yU16 = BitConverter.ToUInt16(data, off + 4);
                    byte pressU8 = data[off + 6];
                    byte majU8 = data[off + 7];

                    double u = xU16 / 65535.0;
                    double v = yU16 / 65535.0;
                    bool wasDown = _contacts[slotId].Down;
                    int px;
                    int py;
                    if (!MapDeckToDisplay(u, v, mon, wasDown, out px, out py))
                        continue;

                    uint pressure = pressU8 > 0 ? (uint)((pressU8 * 1024) / 255) : 512u;
                    int radius = majU8 > 0 ? (int)Math.Max(2, Math.Min(24, majU8 / 4)) : 4;
                    uint pFlags = wasDown
                        ? (PointerFlagUpdate | PointerFlagInRange | PointerFlagInContact)
                        : (PointerFlagDown | PointerFlagInRange | PointerFlagInContact);

                    _contacts[slotId].Down = true;
                    _contacts[slotId].LastX = px;
                    _contacts[slotId].LastY = py;
                    _contacts[slotId].LastPressure = pressure;
                    _contacts[slotId].LastRadius = radius;
                    batch.Add(BuildContact((uint)slotId, px, py, pFlags, pressure, radius));
                }

                int countDown = 0;
                for (int i = 0; i < MaxSlots; i++)
                {
                    if (_contacts[i].Down && !seenActive[i])
                    {
                        batch.Add(BuildContact(
                            (uint)i,
                            _contacts[i].LastX,
                            _contacts[i].LastY,
                            PointerFlagUp,
                            0,
                            _contacts[i].LastRadius));
                        _contacts[i].Down = false;
                    }
                    if (_contacts[i].Down) countDown++;
                }

                _activeCount = countDown;
                if (batch.Count > 0)
                {
                    if (!InjectBatchLocked(batch, localNow))
                        ClearContactStateLocked();
                }
            }
        }
    }
}
