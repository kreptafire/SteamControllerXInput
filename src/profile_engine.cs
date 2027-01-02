using System;
using System.Collections.Generic;

namespace SCXInputBridge
{
    internal sealed class ProfileRuntime
    {
        private sealed class ActState
        {
            public bool PrevRaw;
            public long DownMs;
            public bool LongFired;
            public long LastTapUpMs;
            public bool DoubleActive;
            public bool ToggleOn;
            public long NextTurboMs;
            public bool TurboPulseOn;
            public long PulseUntilMs;
            public bool ActiveOut;
            public bool PrevTriggered;
            public long DeferredReleaseAtMs;
        }

        private sealed class PadState
        {
            public readonly TrackballPhysics Ball = new TrackballPhysics();
            public bool PrevTouch;
            public short PrevX;
            public short PrevY;
            public double MouseRemX;
            public double MouseRemY;
            public bool HasScrollAngle;
            public double PrevScrollAngle;
            public double ScrollAccum;
            public short PrevScrollY;
            public long LastTouchDownMs;
            public long DoubleTapUntilMs;
            public double HoldAuxX;
            public double HoldAuxY;
            public bool PrevClick;
        }

        private readonly Dictionary<string, ActState> _actStates = new Dictionary<string, ActState>();
        private readonly PadState _leftPad = new PadState();
        private readonly PadState _rightPad = new PadState();
        private readonly HashSet<ushort> _heldKeys = new HashSet<ushort>();
        private readonly bool[] _heldMouse = new bool[5];
        private readonly HashSet<ushort> _frameKeys = new HashSet<ushort>();
        private readonly bool[] _frameMouse = new bool[5];
        private readonly short[] _auxAxes = new short[8];
        private ulong _auxButtons = 0UL;
        private bool _auxOnlyNow = false;

        private string _activeProfileId = "";
        private int _baseSetIdx = 0;
        private int _holdSetIdx = -1;
        private string _activeSetName = "Default";

        private bool _gyroToggleOn = false;
        private bool _prevGyroBtn = false;
        private double _gyroRemX = 0.0;
        private double _gyroRemY = 0.0;
        private double _stickMouseRemX = 0.0;
        private double _stickMouseRemY = 0.0;
        private double _stickScrollAccum = 0.0;
        private bool _ltSoftFired = false;
        private bool _rtSoftFired = false;
        private bool _ltFullLatch = false;
        private bool _rtFullLatch = false;

        public string ActiveSetName { get { return _activeSetName; } }
        public int ActiveSetIndex { get { return _holdSetIdx >= 0 ? _holdSetIdx : _baseSetIdx; } }
        public bool IsCoasting { get { return _leftPad.Ball.IsCoasting || _rightPad.Ball.IsCoasting; } }

        public void CopyAuxOutput(short[] dest8, out ulong buttons64)
        {
            if (dest8 != null)
            {
                int n = Math.Min(8, dest8.Length);
                for (int i = 0; i < n; i++) dest8[i] = _auxAxes[i];
            }
            buttons64 = _auxButtons;
        }

        private void SetAuxAxis(AuxAxisId ax, int signedVal)
        {
            int idx = (int)ax - 1;
            if (idx < 0 || idx >= 8) return;
            if (signedVal < -32768) signedVal = -32768;
            if (signedVal > 32767) signedVal = 32767;
            _auxAxes[idx] = (short)signedVal;
        }

        private void ResetAuxFrame()
        {
            for (int i = 0; i < 6; i++) _auxAxes[i] = 0;
            _auxAxes[6] = short.MinValue; // Left Pad Force (Slider): 0% at rest
            _auxAxes[7] = short.MinValue; // Right Pad Force (Dial): 0% at rest
            _auxButtons = 0UL;
        }

        private void SetAuxButton(int btn1Based)
        {
            if (btn1Based < 1 || btn1Based > 16) return;
            _auxButtons |= (1UL << (btn1Based - 1));
        }

        private static bool HasNonEmptyBinding(ButtonBinding b)
        {
            if (b == null || b.Activators == null) return false;
            for (int i = 0; i < b.Activators.Count; i++)
            {
                ActivatorEntry ae = b.Activators[i];
                if (ae != null && ae.Target != null && ae.Target.Kind != OutputKind.None)
                    return true;
            }
            return false;
        }

        public void SelectActionSetByIndex(ControllerProfile profile, int idx)
        {
            if (profile == null || profile.ActionSets.Count == 0) return;
            SyncProfile(profile);
            if (idx < 0) idx = 0;
            if (idx >= profile.ActionSets.Count) idx = profile.ActionSets.Count - 1;
            _baseSetIdx = idx;
            _holdSetIdx = -1;
            _activeSetName = profile.ActionSets[idx].Name;
        }

        public bool SelectActionSetByName(ControllerProfile profile, string name)
        {
            if (profile == null || string.IsNullOrEmpty(name)) return false;
            SyncProfile(profile);
            for (int i = 0; i < profile.ActionSets.Count; i++)
            {
                if (string.Equals(profile.ActionSets[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    _baseSetIdx = i;
                    _holdSetIdx = -1;
                    _activeSetName = profile.ActionSets[i].Name;
                    return true;
                }
            }
            return false;
        }

        private static sbyte HapticGainDb(HapticStrength s)
        {
            if (s == HapticStrength.Low) return -12;
            if (s == HapticStrength.Medium) return -6;
            if (s == HapticStrength.High) return 0;
            return -12;
        }

        private static void EmitHaptic(Action<HapticEvent> onHaptic, byte side, HapticStrength strength)
        {
            if (onHaptic == null || strength == HapticStrength.Off) return;
            HapticEvent ev = new HapticEvent();
            ev.Fire = true;
            ev.Side = side;
            ev.Cmd = Protocol.HapticCmdClick;
            ev.GainDb = HapticGainDb(strength);
            onHaptic(ev);
        }

        private ActState GetActState(string key)
        {
            ActState st;
            if (!_actStates.TryGetValue(key, out st))
            {
                st = new ActState();
                _actStates[key] = st;
            }
            return st;
        }

        public void ReleaseAll()
        {
            foreach (ushort vk in _heldKeys)
            {
                try { Native.SendKey(vk, false, KeyCatalog.IsExtended(vk)); } catch { }
            }
            _heldKeys.Clear();
            for (int i = 0; i < _heldMouse.Length; i++)
            {
                if (_heldMouse[i])
                {
                    try { Native.SendMouseButton(i, false); } catch { }
                    _heldMouse[i] = false;
                }
            }
            _actStates.Clear();
            _leftPad.Ball.Reset();
            _rightPad.Ball.Reset();
            _leftPad.PrevTouch = false;
            _rightPad.PrevTouch = false;
            _leftPad.HasScrollAngle = false;
            _rightPad.HasScrollAngle = false;
            _leftPad.HoldAuxX = 0; _leftPad.HoldAuxY = 0; _leftPad.PrevClick = false;
            _rightPad.HoldAuxX = 0; _rightPad.HoldAuxY = 0; _rightPad.PrevClick = false;
            _gyroToggleOn = false;
            _prevGyroBtn = false;
            _gyroRemX = 0; _gyroRemY = 0;
            _stickMouseRemX = 0; _stickMouseRemY = 0;
            _stickScrollAccum = 0;
            _ltSoftFired = false; _rtSoftFired = false;
            _ltFullLatch = false; _rtFullLatch = false;
            _holdSetIdx = -1;
            ResetAuxFrame();
        }

        private void SyncProfile(ControllerProfile profile)
        {
            string pid = profile != null ? (profile.Id ?? "") : "";
            if (!string.Equals(pid, _activeProfileId, StringComparison.OrdinalIgnoreCase))
            {
                ReleaseAll();
                _activeProfileId = pid;
                _baseSetIdx = 0;
                _holdSetIdx = -1;
            }
            if (profile != null && profile.ActionSets.Count > 0)
            {
                if (_baseSetIdx >= profile.ActionSets.Count) _baseSetIdx = 0;
                if (_holdSetIdx >= profile.ActionSets.Count) _holdSetIdx = -1;
            }
        }

        public void TickIdle(ControllerProfile profile, double nowSec, long nowMs, Action<HapticEvent> onHaptic)
        {
            if (profile == null) return;
            SyncProfile(profile);
            ActionSetConfig set = profile.ActionSets[_holdSetIdx >= 0 ? _holdSetIdx : _baseSetIdx];
            TickPadCoast(_leftPad, set.LeftPad, Protocol.HapticSideLeft, nowSec, onHaptic);
            TickPadCoast(_rightPad, set.RightPad, Protocol.HapticSideRight, nowSec, onHaptic);

            // Clear expired short pulses / deferred single-taps and release any keys/mouse held solely for them
            bool anyExpired = false;
            foreach (KeyValuePair<string, ActState> kv in _actStates)
            {
                ActState st = kv.Value;
                if (st.PulseUntilMs > 0 && nowMs >= st.PulseUntilMs)
                {
                    st.PulseUntilMs = 0;
                    st.ActiveOut = false;
                    st.PrevTriggered = false;
                    anyExpired = true;
                }
                if (st.DeferredReleaseAtMs > 0 && nowMs >= st.DeferredReleaseAtMs)
                {
                    st.DeferredReleaseAtMs = 0;
                    st.PulseUntilMs = nowMs + 55;
                    anyExpired = true;
                }
            }
            if (anyExpired && (_heldKeys.Count > 0 || _heldMouse[0] || _heldMouse[1] || _heldMouse[2] || _heldMouse[3] || _heldMouse[4]))
            {
                bool anyActive = false;
                foreach (KeyValuePair<string, ActState> kv in _actStates)
                {
                    if (kv.Value.ActiveOut || (kv.Value.PulseUntilMs > 0 && nowMs < kv.Value.PulseUntilMs))
                    {
                        anyActive = true;
                        break;
                    }
                }
                if (!anyActive)
                {
                    foreach (ushort vk in _heldKeys)
                    {
                        try { Native.SendKey(vk, false, KeyCatalog.IsExtended(vk)); } catch { }
                    }
                    _heldKeys.Clear();
                    for (int i = 0; i < _heldMouse.Length; i++)
                    {
                        if (_heldMouse[i])
                        {
                            try { Native.SendMouseButton(i, false); } catch { }
                            _heldMouse[i] = false;
                        }
                    }
                }
            }
        }

        private static void TickPadCoast(PadState ps, TrackpadConfig cfg, byte side, double nowSec, Action<HapticEvent> onHaptic)
        {
            if (cfg.Mode != PadMode.AsMouse || !ps.Ball.IsCoasting) return;
            double odx, ody;
            HapticEvent hap;
            ps.Ball.Update(nowSec, false, 0, 0, cfg.Trackball, cfg.Friction, cfg.Haptic != HapticStrength.Off, out odx, out ody, out hap);
            if (hap.Fire && onHaptic != null)
            {
                hap.Side = side;
                onHaptic(hap);
            }
            ps.MouseRemX += odx * cfg.Sensitivity;
            ps.MouseRemY += ody * cfg.Sensitivity;
            int ix = (int)Math.Truncate(ps.MouseRemX);
            int iy = (int)Math.Truncate(ps.MouseRemY);
            if (ix != 0 || iy != 0)
            {
                ps.MouseRemX -= ix;
                ps.MouseRemY -= iy;
                Native.SendMouseMove(ix, iy);
            }
        }

        public void Process(
            ControllerProfile profile,
            ref TritonState st,
            uint prevBtns,
            double nowSec,
            long nowMs,
            uint suppressTritonBtns,
            Action<HapticEvent> onHaptic,
            Action<string> onActionSetChanged,
            out ushort outXusbBtns,
            out byte outLt,
            out byte outRt,
            out short outLx,
            out short outLy,
            out short outRx,
            out short outRy)
        {
            Process(profile, ref st, prevBtns, nowSec, nowMs, suppressTritonBtns, onHaptic, onActionSetChanged,
                out outXusbBtns, out outLt, out outRt, out outLx, out outLy, out outRx, out outRy, false);
        }

        public void Process(
            ControllerProfile profile,
            ref TritonState st,
            uint prevBtns,
            double nowSec,
            long nowMs,
            uint suppressTritonBtns,
            Action<HapticEvent> onHaptic,
            Action<string> onActionSetChanged,
            out ushort outXusbBtns,
            out byte outLt,
            out byte outRt,
            out short outLx,
            out short outLy,
            out short outRx,
            out short outRy,
            bool auxOnlyMode)
        {
            outXusbBtns = 0;
            outLt = 0; outRt = 0;
            outLx = 0; outLy = 0; outRx = 0; outRy = 0;
            ResetAuxFrame();
            _auxOnlyNow = auxOnlyMode;
            if (profile == null || profile.ActionSets.Count == 0) return;

            SyncProfile(profile);
            _frameKeys.Clear();
            for (int i = 0; i < _frameMouse.Length; i++) _frameMouse[i] = false;
            _holdSetIdx = -1;

            int setIdx = _baseSetIdx;
            if (setIdx < 0 || setIdx >= profile.ActionSets.Count) setIdx = 0;
            ActionSetConfig set = profile.ActionSets[setIdx];
            _activeSetName = set.Name;
            int prevBaseSetIdx = _baseSetIdx;

            uint effBtns = st.Buttons & ~suppressTritonBtns;
            double outLxF = 0, outLyF = 0, outRxF = 0, outRyF = 0;
            byte lTrigVal = Protocol.MapTriggerToByte(st.TrigL);
            byte rTrigVal = Protocol.MapTriggerToByte(st.TrigR);
            double ltNorm = lTrigVal / 255.0;
            double rtNorm = rTrigVal / 255.0;
            bool ltClick = (effBtns & Protocol.BtnLeftTrigClick) != 0;
            bool rtClick = (effBtns & Protocol.BtnRightTrigClick) != 0;

            // 1. Digital buttons & back grips
            EvalSlot(profile, set, ControlSlot.A, (effBtns & Protocol.BtnA) != 0, nowMs, Protocol.HapticSideBoth, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.B, (effBtns & Protocol.BtnB) != 0, nowMs, Protocol.HapticSideBoth, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.X, (effBtns & Protocol.BtnX) != 0, nowMs, Protocol.HapticSideBoth, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.Y, (effBtns & Protocol.BtnY) != 0, nowMs, Protocol.HapticSideBoth, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.L1, (effBtns & Protocol.BtnL1) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.R1, (effBtns & Protocol.BtnR1) != 0, nowMs, Protocol.HapticSideRight, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.View, (effBtns & Protocol.BtnView) != 0, nowMs, Protocol.HapticSideBoth, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.Menu, (effBtns & Protocol.BtnMenu) != 0, nowMs, Protocol.HapticSideBoth, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.Steam, (effBtns & Protocol.BtnSteam) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.Qam, (effBtns & Protocol.BtnQam) != 0, nowMs, Protocol.HapticSideRight, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.L4, (effBtns & Protocol.BtnL4) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.L5, (effBtns & Protocol.BtnL5) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.R4, (effBtns & Protocol.BtnR4) != 0, nowMs, Protocol.HapticSideRight, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.R5, (effBtns & Protocol.BtnR5) != 0, nowMs, Protocol.HapticSideRight, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.LeftGripTouch, (effBtns & Protocol.BtnLeftGripTouch) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalSlot(profile, set, ControlSlot.RightGripTouch, (effBtns & Protocol.BtnRightGripTouch) != 0, nowMs, Protocol.HapticSideRight, onHaptic, ref outXusbBtns, ref outLt, ref outRt);

            // Auto-Aux: any extra physical button NOT bound in the active profile automatically fires its canonical Aux button
            if (!HasNonEmptyBinding(set.GetButton(ControlSlot.L4)) && (effBtns & Protocol.BtnL4) != 0) SetAuxButton(1);
            if (!HasNonEmptyBinding(set.GetButton(ControlSlot.R4)) && (effBtns & Protocol.BtnR4) != 0) SetAuxButton(2);
            if (!HasNonEmptyBinding(set.GetButton(ControlSlot.L5)) && (effBtns & Protocol.BtnL5) != 0) SetAuxButton(3);
            if (!HasNonEmptyBinding(set.GetButton(ControlSlot.R5)) && (effBtns & Protocol.BtnR5) != 0) SetAuxButton(4);
            if (!HasNonEmptyBinding(set.GetButton(ControlSlot.LeftGripTouch)) && (effBtns & Protocol.BtnLeftGripTouch) != 0) SetAuxButton(11);
            if (!HasNonEmptyBinding(set.GetButton(ControlSlot.RightGripTouch)) && (effBtns & Protocol.BtnRightGripTouch) != 0) SetAuxButton(12);
            if (!HasNonEmptyBinding(set.GetButton(ControlSlot.Steam)) && (effBtns & Protocol.BtnSteam) != 0) SetAuxButton(13);
            if (!HasNonEmptyBinding(set.GetButton(ControlSlot.Qam)) && (effBtns & Protocol.BtnQam) != 0) SetAuxButton(14);

            // Stick clicks handled here only if stick doesn't override ClickAction separately
            if (set.LeftStick.ClickAction.Primary.Target.Kind == OutputKind.None)
                EvalSlot(profile, set, ControlSlot.L3, (effBtns & Protocol.BtnL3) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            if (set.RightStick.ClickAction.Primary.Target.Kind == OutputKind.None)
                EvalSlot(profile, set, ControlSlot.R3, (effBtns & Protocol.BtnR3) != 0, nowMs, Protocol.HapticSideRight, onHaptic, ref outXusbBtns, ref outLt, ref outRt);

            // 2. D-Pad
            if (!set.DpadUdpOverride)
            {
                EvalSlot(profile, set, ControlSlot.DpadUp, (effBtns & Protocol.BtnDpadUp) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
                EvalSlot(profile, set, ControlSlot.DpadDown, (effBtns & Protocol.BtnDpadDown) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
                EvalSlot(profile, set, ControlSlot.DpadLeft, (effBtns & Protocol.BtnDpadLeft) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
                EvalSlot(profile, set, ControlSlot.DpadRight, (effBtns & Protocol.BtnDpadRight) != 0, nowMs, Protocol.HapticSideLeft, onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            }

            // 3. Dual-stage triggers
            EvalTrigger(profile, set.LeftTrigger, "LT", ltNorm, lTrigVal, ltClick, ref _ltSoftFired, ref _ltFullLatch, Protocol.HapticSideLeft, nowMs, _auxOnlyNow ? null : onHaptic, ref outXusbBtns, ref outLt, ref outRt);
            EvalTrigger(profile, set.RightTrigger, "RT", rtNorm, rTrigVal, rtClick, ref _rtSoftFired, ref _rtFullLatch, Protocol.HapticSideRight, nowMs, _auxOnlyNow ? null : onHaptic, ref outXusbBtns, ref outLt, ref outRt);

            // 4. Joysticks
            EvalStick(profile, set.LeftStick, "LS", st.Lsx, st.Lsy, (effBtns & Protocol.BtnL3) != 0, (effBtns & Protocol.BtnLeftStickTouch) != 0, Protocol.HapticSideLeft, nowMs, _auxOnlyNow ? null : onHaptic, ref outXusbBtns, ref outLt, ref outRt, ref outLxF, ref outLyF, ref outRxF, ref outRyF);
            EvalStick(profile, set.RightStick, "RS", st.Rsx, st.Rsy, (effBtns & Protocol.BtnR3) != 0, (effBtns & Protocol.BtnRightStickTouch) != 0, Protocol.HapticSideRight, nowMs, _auxOnlyNow ? null : onHaptic, ref outXusbBtns, ref outLt, ref outRt, ref outLxF, ref outLyF, ref outRxF, ref outRyF);

            // 5. Trackpads
            EvalPad(profile, _leftPad, set.LeftPad, "LP", (effBtns & Protocol.BtnLeftPadTouch) != 0, (effBtns & Protocol.BtnLeftPadClick) != 0, st.Lpx, st.Lpy, st.Lpp, Protocol.HapticSideLeft, nowSec, nowMs, _auxOnlyNow ? null : onHaptic, ref outXusbBtns, ref outLt, ref outRt, ref outLxF, ref outLyF, ref outRxF, ref outRyF);
            EvalPad(profile, _rightPad, set.RightPad, "RP", (effBtns & Protocol.BtnRightPadTouch) != 0, (effBtns & Protocol.BtnRightPadClick) != 0, st.Rpx, st.Rpy, st.Rpp, Protocol.HapticSideRight, nowSec, nowMs, _auxOnlyNow ? null : onHaptic, ref outXusbBtns, ref outLt, ref outRt, ref outLxF, ref outLyF, ref outRxF, ref outRyF);

            // 6. Gyroscope
            EvalGyro(set.Gyro, ref st, ltNorm, rtNorm, ltClick, rtClick, ref outLxF, ref outLyF, ref outRxF, ref outRyF);

            if (_auxOnlyNow)
            {
                if (_baseSetIdx != prevBaseSetIdx && _baseSetIdx >= 0 && _baseSetIdx < profile.ActionSets.Count)
                {
                    _activeSetName = profile.ActionSets[_baseSetIdx].Name;
                    if (onActionSetChanged != null) onActionSetChanged(_activeSetName);
                }
                return;
            }

            // Clamp combined analog axes
            outLx = ClampAxis(outLxF);
            outLy = ClampAxis(outLyF);
            outRx = ClampAxis(outRxF);
            outRy = ClampAxis(outRyF);

            // Diff & emit held keyboard keys
            List<ushort> toRelease = null;
            foreach (ushort vk in _heldKeys)
            {
                if (!_frameKeys.Contains(vk))
                {
                    if (toRelease == null) toRelease = new List<ushort>();
                    toRelease.Add(vk);
                }
            }
            if (toRelease != null)
            {
                for (int i = 0; i < toRelease.Count; i++)
                {
                    ushort vk = toRelease[i];
                    _heldKeys.Remove(vk);
                    Native.SendKey(vk, false, KeyCatalog.IsExtended(vk));
                }
            }
            foreach (ushort vk in _frameKeys)
            {
                if (!_heldKeys.Contains(vk))
                {
                    _heldKeys.Add(vk);
                    Native.SendKey(vk, true, KeyCatalog.IsExtended(vk));
                }
            }

            // Diff & emit held mouse buttons
            for (int i = 0; i < _frameMouse.Length; i++)
            {
                if (_frameMouse[i] != _heldMouse[i])
                {
                    _heldMouse[i] = _frameMouse[i];
                    Native.SendMouseButton(i, _frameMouse[i]);
                }
            }

            // Update active action set name & notify caller if a profile ActionSet binding flipped sets
            if (_holdSetIdx >= 0 && _holdSetIdx < profile.ActionSets.Count)
                _activeSetName = profile.ActionSets[_holdSetIdx].Name;
            else if (_baseSetIdx >= 0 && _baseSetIdx < profile.ActionSets.Count)
            {
                _activeSetName = profile.ActionSets[_baseSetIdx].Name;
                if (_baseSetIdx != prevBaseSetIdx && onActionSetChanged != null)
                    onActionSetChanged(_activeSetName);
            }
        }

        private static short ClampAxis(double norm)
        {
            if (norm > 1.0) norm = 1.0;
            else if (norm < -1.0) norm = -1.0;
            return (short)Math.Round(norm * 32767.0);
        }

        private void EvalSlot(ControllerProfile profile, ActionSetConfig set, ControlSlot slot, bool rawDown, long nowMs, byte hapSide, Action<HapticEvent> onHaptic, ref ushort outBtns, ref byte outLt, ref byte outRt)
        {
            EvalBinding(profile, "B_" + slot.ToString(), set.GetButton(slot), rawDown, nowMs, hapSide, onHaptic, ref outBtns, ref outLt, ref outRt);
        }

        private void EvalBinding(ControllerProfile profile, string idPrefix, ButtonBinding binding, bool rawDown, long nowMs, byte hapSide, Action<HapticEvent> onHaptic, ref ushort outBtns, ref byte outLt, ref byte outRt)
        {
            if (binding == null || binding.Activators == null) return;

            bool hasLong = false;
            int minLongMs = int.MaxValue;
            bool hasDouble = false;
            int maxDoubleMs = 250;
            for (int i = 0; i < binding.Activators.Count; i++)
            {
                ActivatorEntry check = binding.Activators[i];
                if (check == null || check.Target == null || check.Target.Kind == OutputKind.None)
                    continue;
                if (_auxOnlyNow && check.Target.Kind != OutputKind.AuxButton && check.Target.Kind != OutputKind.UdpPlugin && check.Target.Kind != OutputKind.ActionSet)
                    continue;
                if (check.Kind == ActivatorKind.LongPress)
                {
                    hasLong = true;
                    int lm = Math.Max(120, check.HoldOrWindowMs);
                    if (lm < minLongMs) minLongMs = lm;
                }
                else if (check.Kind == ActivatorKind.DoublePress)
                {
                    hasDouble = true;
                    int dm = Math.Max(120, check.HoldOrWindowMs);
                    if (dm > maxDoubleMs) maxDoubleMs = dm;
                }
            }

            for (int i = 0; i < binding.Activators.Count; i++)
            {
                ActivatorEntry ae = binding.Activators[i];
                if (ae == null || ae.Target == null || ae.Target.Kind == OutputKind.None)
                    continue;
                if (_auxOnlyNow && ae.Target.Kind != OutputKind.AuxButton && ae.Target.Kind != OutputKind.UdpPlugin && ae.Target.Kind != OutputKind.ActionSet)
                    continue;

                ActState s = GetActState(idPrefix + "_" + i);
                bool prev = s.PrevRaw;
                s.PrevRaw = rawDown;
                bool rising = rawDown && !prev;
                bool falling = !rawDown && prev;
                bool triggered = false;

                switch (ae.Kind)
                {
                    case ActivatorKind.Regular:
                        if (hasLong)
                        {
                            // Defer Regular press until release so holding for LongPress never leaks the tap action
                            if (rising) { s.DownMs = nowMs; s.LongFired = false; s.DeferredReleaseAtMs = 0; }
                            if (rawDown && (nowMs - s.DownMs) >= minLongMs) s.LongFired = true;
                            if (falling && !s.LongFired) s.PulseUntilMs = nowMs + 55;
                            triggered = s.PulseUntilMs > 0 && nowMs < s.PulseUntilMs;
                        }
                        else if (hasDouble)
                        {
                            // Defer Regular press until double-tap window expires without a second press
                            if (rising)
                            {
                                if (s.DeferredReleaseAtMs > 0 && nowMs < s.DeferredReleaseAtMs)
                                {
                                    s.DeferredReleaseAtMs = 0;
                                    s.DoubleActive = true;
                                }
                                else
                                {
                                    s.DoubleActive = false;
                                }
                            }
                            if (falling)
                            {
                                if (!s.DoubleActive) s.DeferredReleaseAtMs = nowMs + maxDoubleMs;
                                s.DoubleActive = false;
                            }
                            if (s.DeferredReleaseAtMs > 0 && nowMs >= s.DeferredReleaseAtMs)
                            {
                                s.DeferredReleaseAtMs = 0;
                                s.PulseUntilMs = nowMs + 55;
                            }
                            triggered = s.PulseUntilMs > 0 && nowMs < s.PulseUntilMs;
                        }
                        else
                        {
                            triggered = rawDown;
                        }
                        break;
                    case ActivatorKind.LongPress:
                        if (rising) { s.DownMs = nowMs; s.LongFired = false; }
                        if (rawDown && (nowMs - s.DownMs) >= Math.Max(120, ae.HoldOrWindowMs))
                        {
                            if (!s.LongFired) { s.LongFired = true; EmitHaptic(onHaptic, hapSide, ae.Haptic); }
                            triggered = true;
                        }
                        if (falling) s.LongFired = false;
                        break;
                    case ActivatorKind.DoublePress:
                        if (rising)
                        {
                            if (s.LastTapUpMs > 0 && (nowMs - s.LastTapUpMs) <= Math.Max(120, ae.HoldOrWindowMs))
                                s.DoubleActive = true;
                        }
                        if (falling)
                        {
                            s.LastTapUpMs = s.DoubleActive ? 0 : nowMs;
                            s.DoubleActive = false;
                        }
                        triggered = rawDown && s.DoubleActive;
                        break;
                    case ActivatorKind.StartPress:
                        if (rising) s.PulseUntilMs = nowMs + 45;
                        triggered = s.PulseUntilMs > 0 && nowMs < s.PulseUntilMs;
                        break;
                    case ActivatorKind.ReleasePress:
                        if (falling) s.PulseUntilMs = nowMs + 45;
                        triggered = s.PulseUntilMs > 0 && nowMs < s.PulseUntilMs;
                        break;
                }

                if (ae.Toggle)
                {
                    if (triggered && !s.ActiveOut)
                    {
                        s.ToggleOn = !s.ToggleOn;
                        EmitHaptic(onHaptic, hapSide, ae.Haptic);
                    }
                    s.ActiveOut = triggered;
                    triggered = s.ToggleOn;
                }
                else
                {
                    if (triggered && !s.ActiveOut && ae.Kind != ActivatorKind.LongPress)
                        EmitHaptic(onHaptic, hapSide, ae.Haptic);
                    s.ActiveOut = triggered;
                }

                if (ae.Turbo && triggered)
                {
                    int rate = Math.Max(20, ae.TurboRateMs);
                    if (nowMs >= s.NextTurboMs)
                    {
                        s.TurboPulseOn = !s.TurboPulseOn;
                        s.NextTurboMs = nowMs + rate;
                    }
                    triggered = s.TurboPulseOn;
                }
                else if (!triggered)
                {
                    s.TurboPulseOn = false;
                    s.NextTurboMs = 0;
                }

                bool actEdge = triggered && !s.PrevTriggered;
                s.PrevTriggered = triggered;
                if (triggered)
                    ApplyTarget(profile, idPrefix, ae.Target, actEdge, ref outBtns, ref outLt, ref outRt);
            }
        }

        private void ApplyTarget(ControllerProfile profile, string idPrefix, BindingTarget t, bool isEdge, ref ushort outBtns, ref byte outLt, ref byte outRt)
        {
            if (t == null) return;
            switch (t.Kind)
            {
                case OutputKind.AuxButton:
                case OutputKind.UdpPlugin:
                    int btn = t.AuxButton > 0 ? t.AuxButton : AuxChannelMeta.DefaultButtonForControl(idPrefix);
                    SetAuxButton(btn);
                    break;
                case OutputKind.Gamepad:
                    if (_auxOnlyNow) return;
                    switch (t.Gamepad)
                    {
                        case GamepadButton.A: outBtns |= Protocol.XusbA; break;
                        case GamepadButton.B: outBtns |= Protocol.XusbB; break;
                        case GamepadButton.X: outBtns |= Protocol.XusbX; break;
                        case GamepadButton.Y: outBtns |= Protocol.XusbY; break;
                        case GamepadButton.LB: outBtns |= Protocol.XusbLeftShoulder; break;
                        case GamepadButton.RB: outBtns |= Protocol.XusbRightShoulder; break;
                        case GamepadButton.Back: outBtns |= Protocol.XusbBack; break;
                        case GamepadButton.Start: outBtns |= Protocol.XusbStart; break;
                        case GamepadButton.L3: outBtns |= Protocol.XusbLeftThumb; break;
                        case GamepadButton.R3: outBtns |= Protocol.XusbRightThumb; break;
                        case GamepadButton.DpadUp: outBtns |= Protocol.XusbDpadUp; break;
                        case GamepadButton.DpadDown: outBtns |= Protocol.XusbDpadDown; break;
                        case GamepadButton.DpadLeft: outBtns |= Protocol.XusbDpadLeft; break;
                        case GamepadButton.DpadRight: outBtns |= Protocol.XusbDpadRight; break;
                        case GamepadButton.LeftTriggerFull: outLt = 255; break;
                        case GamepadButton.RightTriggerFull: outRt = 255; break;
                    }
                    break;
                case OutputKind.Keyboard:
                    if (_auxOnlyNow) return;
                    if (t.KeyCtrl) _frameKeys.Add(0xA2);
                    if (t.KeyShift) _frameKeys.Add(0xA0);
                    if (t.KeyAlt) _frameKeys.Add(0xA4);
                    if (t.KeyWin) _frameKeys.Add(0x5B);
                    if (t.KeyVk != 0) _frameKeys.Add(t.KeyVk);
                    break;
                case OutputKind.Mouse:
                    if (_auxOnlyNow) return;
                    switch (t.Mouse)
                    {
                        case MouseAction.LeftClick: _frameMouse[0] = true; break;
                        case MouseAction.RightClick: _frameMouse[1] = true; break;
                        case MouseAction.MiddleClick: _frameMouse[2] = true; break;
                        case MouseAction.XButton1: _frameMouse[3] = true; break;
                        case MouseAction.XButton2: _frameMouse[4] = true; break;
                        case MouseAction.WheelUp: if (isEdge) Native.SendMouseWheel(120); break;
                        case MouseAction.WheelDown: if (isEdge) Native.SendMouseWheel(-120); break;
                    }
                    break;
                case OutputKind.ActionSet:
                    if (!string.IsNullOrEmpty(t.ActionSetName) && profile != null)
                    {
                        for (int i = 0; i < profile.ActionSets.Count; i++)
                        {
                            if (string.Equals(profile.ActionSets[i].Name, t.ActionSetName, StringComparison.OrdinalIgnoreCase))
                            {
                                if (t.ActionSetHold) _holdSetIdx = i;
                                else if (isEdge) _baseSetIdx = i;
                                break;
                            }
                        }
                    }
                    break;
            }
        }

        private void EvalTrigger(
            ControllerProfile profile,
            TriggerConfig tc,
            string tag,
            double norm,
            byte rawByte,
            bool fullClick,
            ref bool softFired,
            ref bool fullLatch,
            byte side,
            long nowMs,
            Action<HapticEvent> onHaptic,
            ref ushort outBtns,
            ref byte outLt,
            ref byte outRt)
        {
            bool softActive = (tc.ThresholdStyle == TriggerThresholdStyle.HairTrigger)
                ? (norm >= Math.Max(0.05, tc.SoftThreshold * 0.65))
                : (norm >= tc.SoftThreshold);
            if (softActive && !softFired) EmitHaptic(onHaptic, side, tc.Haptic);
            softFired = softActive;

            if (fullClick && !fullLatch) EmitHaptic(onHaptic, side, tc.Haptic);
            fullLatch = fullClick;

            bool suppressSoft = (tc.FullPullStyle == TriggerFullPullStyle.Exclusive && fullClick);
            if (!suppressSoft)
                EvalBinding(profile, tag + "_S", tc.SoftPull, softActive, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
            EvalBinding(profile, tag + "_F", tc.FullPull, fullClick, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
            if (!HasNonEmptyBinding(tc.FullPull) && fullClick)
                SetAuxButton(tag == "RT" ? 16 : 15);

            if (tc.AnalogMode == TriggerAnalogMode.AuxAxis || tc.AnalogMode == TriggerAnalogMode.UdpPlugin)
            {
                int scaled = (rawByte * 65535 / 255) - 32768;
                SetAuxAxis(tc.AuxAxis, scaled);
                return;
            }
            if (_auxOnlyNow) return;

            if (tc.AnalogMode == TriggerAnalogMode.LeftTrigger)
            {
                if (rawByte > outLt) outLt = rawByte;
            }
            else if (tc.AnalogMode == TriggerAnalogMode.RightTrigger)
            {
                if (rawByte > outRt) outRt = rawByte;
            }
        }

        private static void ShapeStick(short rawX, short rawY, StickConfig cfg, out double ox, out double oy, out double mag)
        {
            double nx = rawX / 32767.0;
            double ny = rawY / 32767.0;
            if (cfg.InvertX) nx = -nx;
            if (cfg.InvertY) ny = -ny;

            double dzIn = cfg.InnerDeadzone;
            double dzOut = cfg.OuterDeadzone;
            if (dzOut <= dzIn + 0.05) dzOut = dzIn + 0.05;

            if (cfg.DeadzoneShape == DeadzoneShape.Cross)
            {
                ox = Math.Abs(nx) < dzIn ? 0.0 : Math.Sign(nx) * Math.Min(1.0, (Math.Abs(nx) - dzIn) / (dzOut - dzIn));
                oy = Math.Abs(ny) < dzIn ? 0.0 : Math.Sign(ny) * Math.Min(1.0, (Math.Abs(ny) - dzIn) / (dzOut - dzIn));
                mag = Math.Min(1.0, Math.Sqrt(ox * ox + oy * oy));
            }
            else
            {
                double m = Math.Sqrt(nx * nx + ny * ny);
                if (m < dzIn) { ox = 0; oy = 0; mag = 0; return; }
                double scaled = Math.Min(1.0, (m - dzIn) / (dzOut - dzIn));
                if (cfg.DeadzoneShape == DeadzoneShape.Square)
                {
                    double k = Math.Max(Math.Abs(nx), Math.Abs(ny));
                    if (k > 0.0001) scaled = Math.Min(1.0, scaled * (m / k));
                }
                scaled = ApplyCurve(scaled, cfg.Curve);
                ox = (nx / m) * scaled;
                oy = (ny / m) * scaled;
                mag = scaled;
            }
        }

        private static double ApplyCurve(double v, ResponseCurve curve)
        {
            switch (curve)
            {
                case ResponseCurve.Relaxed: return Math.Pow(v, 1.35);
                case ResponseCurve.Wide: return Math.Pow(v, 1.7);
                case ResponseCurve.Aggressive: return Math.Pow(v, 0.72);
                case ResponseCurve.ExtraWide: return Math.Pow(v, 2.2);
                default: return v;
            }
        }

        private void EvalStick(
            ControllerProfile profile,
            StickConfig cfg,
            string tag,
            short rawX,
            short rawY,
            bool clickDown,
            bool touchDown,
            byte side,
            long nowMs,
            Action<HapticEvent> onHaptic,
            ref ushort outBtns,
            ref byte outLt,
            ref byte outRt,
            ref double outLx,
            ref double outLy,
            ref double outRx,
            ref double outRy)
        {
            EvalBinding(profile, tag + "_click", cfg.ClickAction, clickDown, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
            EvalBinding(profile, tag + "_touch", cfg.TouchAction, touchDown, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
            if (!HasNonEmptyBinding(cfg.TouchAction) && touchDown)
                SetAuxButton(tag == "RS" ? 10 : 9);

            if (cfg.Mode == StickMode.Disabled) return;

            double x, y, mag;
            ShapeStick(rawX, rawY, cfg, out x, out y, out mag);

            if (cfg.OuterRingBinding.Primary.Target.Kind != OutputKind.None)
                EvalBinding(profile, tag + "_OUT", cfg.OuterRingBinding, mag >= cfg.OuterRingRadius, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);

            if (cfg.Mode == StickMode.AuxJoystick || cfg.Mode == StickMode.UdpPlugin)
            {
                SetAuxAxis(cfg.AuxAxisX, (int)Math.Round(x * 32767.0));
                SetAuxAxis(cfg.AuxAxisY, (int)Math.Round(y * 32767.0));
                return;
            }
            if (_auxOnlyNow && cfg.Mode != StickMode.DPad) return;

            switch (cfg.Mode)
            {
                case StickMode.JoystickMove:
                    if (cfg.OutputRightStick) { outRx += x; outRy += y; }
                    else { outLx += x; outLy += y; }
                    break;
                case StickMode.DPad:
                    bool u, d, l, r;
                    EvalDirections(x, y, mag, 0.25, cfg.Overlap8Way, out u, out d, out l, out r);
                    EvalBinding(profile, tag + "_DU", cfg.DirUp, u, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
                    EvalBinding(profile, tag + "_DD", cfg.DirDown, d, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
                    EvalBinding(profile, tag + "_DL", cfg.DirLeft, l, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
                    EvalBinding(profile, tag + "_DR", cfg.DirRight, r, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
                    break;
                case StickMode.AsMouse:
                    if (mag > 0.0)
                    {
                        double dScale = Native.GetDisplayMouseScale();
                        _stickMouseRemX += x * 11.0 * cfg.MouseSensitivity * dScale;
                        _stickMouseRemY += -y * 11.0 * cfg.MouseSensitivity * dScale;
                        int ix = (int)Math.Truncate(_stickMouseRemX);
                        int iy = (int)Math.Truncate(_stickMouseRemY);
                        if (ix != 0 || iy != 0)
                        {
                            _stickMouseRemX -= ix;
                            _stickMouseRemY -= iy;
                            Native.SendMouseMove(ix, iy);
                        }
                    }
                    break;
                case StickMode.ScrollWheel:
                    if (Math.Abs(y) > 0.2)
                    {
                        _stickScrollAccum += y * 0.28;
                        int steps = (int)Math.Truncate(_stickScrollAccum);
                        if (steps != 0)
                        {
                            _stickScrollAccum -= steps;
                            Native.SendMouseWheel(steps * 120);
                        }
                    }
                    break;
            }
        }

        private static void EvalDirections(double x, double y, double mag, double threshold, bool overlap8Way, out bool u, out bool d, out bool l, out bool r)
        {
            u = false; d = false; l = false; r = false;
            if (mag < threshold) return;
            if (overlap8Way)
            {
                u = y > threshold * 0.55;
                d = y < -threshold * 0.55;
                l = x < -threshold * 0.55;
                r = x > threshold * 0.55;
            }
            else
            {
                if (Math.Abs(y) >= Math.Abs(x)) { u = y > 0; d = y < 0; }
                else { r = x > 0; l = x < 0; }
            }
        }

        private void EvalPad(
            ControllerProfile profile,
            PadState ps,
            TrackpadConfig cfg,
            string tag,
            bool touch,
            bool click,
            short rawX,
            short rawY,
            ushort rawPressure,
            byte side,
            double nowSec,
            long nowMs,
            Action<HapticEvent> onHaptic,
            ref ushort outBtns,
            ref byte outLt,
            ref byte outRt,
            ref double outLx,
            ref double outLy,
            ref double outRx,
            ref double outRy)
        {
            if (touch && !ps.PrevTouch)
            {
                if (ps.LastTouchDownMs > 0 && (nowMs - ps.LastTouchDownMs) <= 270)
                    ps.DoubleTapUntilMs = nowMs + 60;
                ps.LastTouchDownMs = nowMs;
            }

            EvalBinding(profile, tag + "_click", cfg.ClickAction, click, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
            EvalBinding(profile, tag + "_touch", cfg.TouchAction, touch, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
            EvalBinding(profile, tag + "_dtap", cfg.DoubleTapAction, ps.DoubleTapUntilMs > 0 && nowMs < ps.DoubleTapUntilMs, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);

            if (cfg.Mode == PadMode.Disabled)
            {
                bool isRight = (tag == "RP");
                if (!HasNonEmptyBinding(cfg.ClickAction) && click) SetAuxButton(isRight ? 6 : 5);
                if (!HasNonEmptyBinding(cfg.TouchAction) && touch) SetAuxButton(isRight ? 8 : 7);

                AuxAxisId axX = isRight ? AuxAxisId.Z : AuxAxisId.X;
                AuxAxisId axY = isRight ? AuxAxisId.Rx : AuxAxisId.Y;
                AuxAxisId axF = isRight ? AuxAxisId.Dial : AuxAxisId.Slider;

                double nx0 = rawX / 32767.0;
                double ny0 = rawY / 32767.0;
                double mag0 = Math.Min(1.0, Math.Sqrt(nx0 * nx0 + ny0 * ny0));
                if (touch && mag0 > 0.10)
                {
                    double scaled0 = Math.Min(1.0, (mag0 - 0.10) / 0.90);
                    SetAuxAxis(axX, (int)Math.Round((nx0 / mag0) * scaled0 * 32767.0));
                    SetAuxAxis(axY, (int)Math.Round((ny0 / mag0) * scaled0 * 32767.0));
                }
                else
                {
                    SetAuxAxis(axX, 0);
                    SetAuxAxis(axY, 0);
                }
                int forceNow = touch ? Math.Max(-32768, Math.Min(32767, ((int)rawPressure * 2) - 32768)) : -32768;
                SetAuxAxis(axF, forceNow);

                ps.PrevTouch = touch;
                ps.PrevClick = click;
                ps.PrevX = rawX;
                ps.PrevY = rawY;
                ps.Ball.Reset();
                return;
            }

            double nx = rawX / 32767.0;
            double ny = rawY / 32767.0;
            if (Math.Abs(cfg.RotationDeg) > 0.1)
            {
                double rad = cfg.RotationDeg * Math.PI / 180.0;
                double c = Math.Cos(rad), s = Math.Sin(rad);
                double rx = nx * c - ny * s;
                double ry = nx * s + ny * c;
                nx = rx; ny = ry;
            }
            double mag = Math.Min(1.0, Math.Sqrt(nx * nx + ny * ny));

            if (cfg.Mode == PadMode.AuxJoystick || cfg.Mode == PadMode.UdpPlugin)
            {
                if (cfg.AuxForceAxis != AuxAxisId.None)
                {
                    int forceVal = touch ? Math.Max(-32768, Math.Min(32767, ((int)rawPressure * 2) - 32768)) : -32768;
                    SetAuxAxis(cfg.AuxForceAxis, forceVal);
                }

                bool activeTouch = touch && (!cfg.RequiresClick || click);
                if (cfg.AuxStyle == AuxPadStyle.SpringCenter)
                {
                    if (activeTouch && mag > cfg.Deadzone)
                    {
                        double span = Math.Max(0.1, 1.0 - cfg.Deadzone);
                        double scaled = Math.Min(1.0, ((mag - cfg.Deadzone) / span) * cfg.Sensitivity);
                        double ux = nx / mag;
                        double uy = ny / mag;
                        SetAuxAxis(cfg.AuxAxisX, (int)Math.Round(ux * scaled * 32767.0));
                        SetAuxAxis(cfg.AuxAxisY, (int)Math.Round(uy * scaled * 32767.0));
                    }
                    else
                    {
                        SetAuxAxis(cfg.AuxAxisX, 0);
                        SetAuxAxis(cfg.AuxAxisY, 0);
                    }
                }
                else if (cfg.AuxStyle == AuxPadStyle.HoldRelative)
                {
                    if (cfg.AuxClickCenters && click && !ps.PrevClick)
                    {
                        ps.HoldAuxX = 0.0;
                        ps.HoldAuxY = 0.0;
                    }
                    else if (activeTouch && ps.PrevTouch)
                    {
                        double dx = ((double)(rawX - ps.PrevX) / 32767.0) * cfg.Sensitivity;
                        double dy = ((double)(rawY - ps.PrevY) / 32767.0) * cfg.Sensitivity;
                        ps.HoldAuxX = Math.Max(-1.0, Math.Min(1.0, ps.HoldAuxX + dx));
                        ps.HoldAuxY = Math.Max(-1.0, Math.Min(1.0, ps.HoldAuxY + dy));
                    }
                    SetAuxAxis(cfg.AuxAxisX, (int)Math.Round(ps.HoldAuxX * 32767.0));
                    SetAuxAxis(cfg.AuxAxisY, (int)Math.Round(ps.HoldAuxY * 32767.0));
                }
                else if (cfg.AuxStyle == AuxPadStyle.HoldAbsolute)
                {
                    if (cfg.AuxClickCenters && click && !ps.PrevClick)
                    {
                        ps.HoldAuxX = 0.0;
                        ps.HoldAuxY = 0.0;
                    }
                    else if (activeTouch)
                    {
                        ps.HoldAuxX = Math.Max(-1.0, Math.Min(1.0, nx * cfg.Sensitivity));
                        ps.HoldAuxY = Math.Max(-1.0, Math.Min(1.0, ny * cfg.Sensitivity));
                    }
                    SetAuxAxis(cfg.AuxAxisX, (int)Math.Round(ps.HoldAuxX * 32767.0));
                    SetAuxAxis(cfg.AuxAxisY, (int)Math.Round(ps.HoldAuxY * 32767.0));
                }
                else if (cfg.AuxStyle == AuxPadStyle.ClickGrid3x3 || cfg.AuxStyle == AuxPadStyle.TouchGrid3x3)
                {
                    bool fire = (cfg.AuxStyle == AuxPadStyle.ClickGrid3x3) ? click : touch;
                    if (fire)
                    {
                        int col = nx < -0.333 ? 0 : (nx > 0.333 ? 2 : 1);
                        int row = ny > 0.333 ? 0 : (ny < -0.333 ? 2 : 1);
                        int baseBtn = cfg.AuxGridStartButton > 0 ? cfg.AuxGridStartButton : (tag == "RP" ? 26 : 17);
                        SetAuxButton(baseBtn + row * 3 + col);
                    }
                }

                ps.PrevTouch = touch;
                ps.PrevClick = click;
                ps.PrevX = rawX;
                ps.PrevY = rawY;
                ps.Ball.Reset();
                return;
            }

            if (_auxOnlyNow && cfg.Mode != PadMode.DPad && cfg.Mode != PadMode.ButtonPad)
            {
                ps.PrevTouch = touch;
                ps.PrevClick = click;
                ps.PrevX = rawX;
                ps.PrevY = rawY;
                ps.Ball.Reset();
                return;
            }

            switch (cfg.Mode)
            {
                case PadMode.AsMouse:
                    double dx = 0, dy = 0;
                    if (touch && ps.PrevTouch)
                    {
                        double dScale = Native.GetDisplayMouseScale();
                        double rdx = ((rawX - ps.PrevX) / 28.0) * dScale;
                        double rdy = (-(rawY - ps.PrevY) / 28.0) * dScale;
                        if (Math.Abs(cfg.RotationDeg) > 0.1)
                        {
                            double rad = cfg.RotationDeg * Math.PI / 180.0;
                            double c = Math.Cos(rad), s = Math.Sin(rad);
                            dx = rdx * c - rdy * s;
                            dy = rdx * s + rdy * c;
                        }
                        else { dx = rdx; dy = rdy; }
                    }
                    double odx, ody;
                    HapticEvent hap;
                    ps.Ball.Update(nowSec, touch, dx, dy, cfg.Trackball, cfg.Friction, cfg.Haptic != HapticStrength.Off, out odx, out ody, out hap);
                    if (hap.Fire && onHaptic != null)
                    {
                        hap.Side = side;
                        hap.GainDb = HapticGainDb(cfg.Haptic);
                        onHaptic(hap);
                    }
                    ps.MouseRemX += odx * cfg.Sensitivity;
                    ps.MouseRemY += ody * cfg.Sensitivity;
                    int ix = (int)Math.Truncate(ps.MouseRemX);
                    int iy = (int)Math.Truncate(ps.MouseRemY);
                    if (ix != 0 || iy != 0)
                    {
                        ps.MouseRemX -= ix;
                        ps.MouseRemY -= iy;
                        Native.SendMouseMove(ix, iy);
                    }
                    break;
                case PadMode.AsJoystick:
                    if (touch && mag >= cfg.Deadzone)
                    {
                        double sc = Math.Min(1.0, (mag - cfg.Deadzone) / Math.Max(0.1, 1.0 - cfg.Deadzone));
                        double ox = (nx / mag) * sc * cfg.Sensitivity;
                        double oy = (ny / mag) * sc * cfg.Sensitivity;
                        if (cfg.OutputRightStick) { outRx += ox; outRy += oy; }
                        else { outLx += ox; outLy += oy; }
                    }
                    break;
                case PadMode.DPad:
                case PadMode.ButtonPad:
                    bool active = touch && (!cfg.RequiresClick || click);
                    bool u = false, d = false, l = false, r = false;
                    if (active)
                        EvalDirections(nx, ny, mag, cfg.Deadzone, cfg.Mode == PadMode.DPad && cfg.Overlap8Way, out u, out d, out l, out r);
                    EvalBinding(profile, tag + "_DU", cfg.DirUp, u, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
                    EvalBinding(profile, tag + "_DD", cfg.DirDown, d, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
                    EvalBinding(profile, tag + "_DL", cfg.DirLeft, l, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
                    EvalBinding(profile, tag + "_DR", cfg.DirRight, r, nowMs, side, onHaptic, ref outBtns, ref outLt, ref outRt);
                    break;
                case PadMode.ScrollWheel:
                    if (touch)
                    {
                        if (cfg.ScrollStyle == ScrollMode.Circular)
                        {
                            if (mag >= 0.30)
                            {
                                double ang = Math.Atan2(ny, nx);
                                if (ps.HasScrollAngle)
                                {
                                    double da = ang - ps.PrevScrollAngle;
                                    while (da > Math.PI) da -= 2.0 * Math.PI;
                                    while (da < -Math.PI) da += 2.0 * Math.PI;
                                    // Clockwise = negative da -> ScrollCw
                                    ps.ScrollAccum += (-da) * (6.0 / Math.PI) * cfg.ScrollSensitivity;
                                }
                                ps.PrevScrollAngle = ang;
                                ps.HasScrollAngle = true;
                            }
                        }
                        else
                        {
                            if (ps.PrevTouch)
                                ps.ScrollAccum += ((rawY - ps.PrevScrollY) / 5500.0) * cfg.ScrollSensitivity;
                            ps.PrevScrollY = rawY;
                        }
                        int steps = (int)Math.Truncate(ps.ScrollAccum);
                        if (steps != 0)
                        {
                            ps.ScrollAccum -= steps;
                            ButtonBinding sb = steps > 0 ? cfg.ScrollCw : cfg.ScrollCcw;
                            for (int k = 0; k < Math.Min(4, Math.Abs(steps)); k++)
                            {
                                if (sb.Primary.Target.Kind == OutputKind.Mouse && sb.Primary.Target.Mouse == MouseAction.WheelDown)
                                    Native.SendMouseWheel(-120);
                                else if (sb.Primary.Target.Kind == OutputKind.Mouse && sb.Primary.Target.Mouse == MouseAction.WheelUp)
                                    Native.SendMouseWheel(120);
                            }
                            EmitHaptic(onHaptic, side, cfg.Haptic);
                        }
                    }
                    else
                    {
                        ps.HasScrollAngle = false;
                        ps.ScrollAccum = 0.0;
                    }
                    break;
            }

            ps.PrevTouch = touch;
            ps.PrevClick = click;
            ps.PrevX = rawX;
            ps.PrevY = rawY;
        }

        private void EvalGyro(
            GyroConfig gc,
            ref TritonState st,
            double ltNorm,
            double rtNorm,
            bool ltClick,
            bool rtClick,
            ref double outLx,
            ref double outLy,
            ref double outRx,
            ref double outRy)
        {
            if (gc.Mode == GyroMode.Off || gc.Mode == GyroMode.Muted) return;
            bool isAuxGyro = (gc.Mode == GyroMode.AuxJoystick || gc.Mode == GyroMode.UdpPlugin);
            if (_auxOnlyNow && !isAuxGyro) return;

            bool btnDown = IsGyroButtonActive(gc.Activation, ref st, ltNorm, rtNorm, ltClick, rtClick);
            bool active;
            if (gc.Activation == GyroActivation.AlwaysOn)
            {
                active = true;
            }
            else if (gc.ActivationStyle == GyroActivationStyle.Toggle)
            {
                if (btnDown && !_prevGyroBtn) _gyroToggleOn = !_gyroToggleOn;
                active = _gyroToggleOn;
            }
            else if (gc.ActivationStyle == GyroActivationStyle.HoldToSuppress)
            {
                active = !btnDown;
            }
            else
            {
                active = btnDown;
            }
            _prevGyroBtn = btnDown;
            if (!active) return;

            // Triton IMU: ~16.4 LSB per deg/s (BMI270 +/-2000 dps)
            double gxDps = st.Gx / 16.4;
            double gyDps = st.Gy / 16.4;
            double gzDps = st.Gz / 16.4;
            double yaw = (gc.SteerAxis == GyroSteerAxis.Roll) ? -gyDps : (gc.SteerAxis == GyroSteerAxis.PlayerSpace ? (-gzDps - 0.35 * gyDps) : -gzDps);
            double pitch = -gxDps;

            double magDps = Math.Sqrt(yaw * yaw + pitch * pitch);
            if (magDps < gc.DeadzoneDps) return;

            if (gc.InvertX) yaw = -yaw;
            if (gc.InvertY) pitch = -pitch;

            double damp = 1.0 - (gc.TriggerDampening * rtNorm);
            double sens = gc.Sensitivity * damp;
            double vScale = gc.VerticalScale;

            if (isAuxGyro)
            {
                int axX = (int)Math.Round(Math.Max(-1.0, Math.Min(1.0, (yaw / 90.0) * sens)) * 32767.0);
                int axY = (int)Math.Round(Math.Max(-1.0, Math.Min(1.0, (-pitch / 90.0) * sens * vScale)) * 32767.0);
                SetAuxAxis(gc.AuxAxisX, axX);
                SetAuxAxis(gc.AuxAxisY, axY);
            }
            else if (gc.Mode == GyroMode.AsMouse)
            {
                _gyroRemX += yaw * 0.14 * sens;
                _gyroRemY += pitch * 0.14 * sens * gc.VerticalScale;
                int ix = (int)Math.Truncate(_gyroRemX);
                int iy = (int)Math.Truncate(_gyroRemY);
                if (ix != 0 || iy != 0)
                {
                    _gyroRemX -= ix;
                    _gyroRemY -= iy;
                    Native.SendMouseMove(ix, iy);
                }
            }
            else if (gc.Mode == GyroMode.AsJoystickRight)
            {
                outRx += (yaw / 90.0) * sens;
                outRy += (-pitch / 90.0) * sens * gc.VerticalScale;
            }
            else if (gc.Mode == GyroMode.AsJoystickLeft)
            {
                outLx += (yaw / 90.0) * sens;
                outLy += (-pitch / 90.0) * sens * gc.VerticalScale;
            }
        }

        private static bool IsGyroButtonActive(GyroActivation act, ref TritonState st, double ltNorm, double rtNorm, bool ltClick, bool rtClick)
        {
            uint b = st.Buttons;
            switch (act)
            {
                case GyroActivation.AlwaysOn: return true;
                case GyroActivation.LeftTriggerSoft: return ltNorm >= 0.25;
                case GyroActivation.LeftTriggerFull: return ltClick;
                case GyroActivation.RightTriggerSoft: return rtNorm >= 0.25;
                case GyroActivation.RightTriggerFull: return rtClick;
                case GyroActivation.RightPadTouch: return (b & Protocol.BtnRightPadTouch) != 0;
                case GyroActivation.LeftPadTouch: return (b & Protocol.BtnLeftPadTouch) != 0;
                case GyroActivation.RightStickTouch: return (b & Protocol.BtnRightStickTouch) != 0;
                case GyroActivation.LeftStickTouch: return (b & Protocol.BtnLeftStickTouch) != 0;
                case GyroActivation.L4: return (b & Protocol.BtnL4) != 0;
                case GyroActivation.L5: return (b & Protocol.BtnL5) != 0;
                case GyroActivation.R4: return (b & Protocol.BtnR4) != 0;
                case GyroActivation.R5: return (b & Protocol.BtnR5) != 0;
                case GyroActivation.L1: return (b & Protocol.BtnL1) != 0;
                case GyroActivation.R1: return (b & Protocol.BtnR1) != 0;
                case GyroActivation.LeftGripTouch: return (b & Protocol.BtnLeftGripTouch) != 0;
                case GyroActivation.RightGripTouch: return (b & Protocol.BtnRightGripTouch) != 0;
                default: return false;
            }
        }
    }
}
