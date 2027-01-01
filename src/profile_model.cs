using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SCXInputBridge
{
    internal enum OutputKind
    {
        None = 0,
        Gamepad = 1,
        Keyboard = 2,
        Mouse = 3,
        ActionSet = 4,
        UdpPlugin = 5,
        AuxButton = 6
    }

    internal enum AuxAxisId
    {
        None = 0,
        X = 1,
        Y = 2,
        Z = 3,
        Rx = 4,
        Ry = 5,
        Rz = 6,
        Slider = 7,
        Dial = 8
    }

    internal enum AuxPadStyle
    {
        SpringCenter = 0,
        HoldRelative = 1,
        HoldAbsolute = 2,
        ClickGrid3x3 = 3,
        TouchGrid3x3 = 4
    }

    internal static class AuxChannelMeta
    {
        public static string AxisLabel(AuxAxisId ax)
        {
            switch (ax)
            {
                case AuxAxisId.X: return "Left Pad X (Aux X)";
                case AuxAxisId.Y: return "Left Pad Y (Aux Y)";
                case AuxAxisId.Z: return "Right Pad X (Aux Z)";
                case AuxAxisId.Rx: return "Right Pad Y (Aux Rx)";
                case AuxAxisId.Ry: return "Gyro Axis 1 - Pitch (Aux Ry)";
                case AuxAxisId.Rz: return "Gyro Axis 2 - Yaw/Roll (Aux Rz)";
                case AuxAxisId.Slider: return "Left Force / Trigger (Aux Slider)";
                case AuxAxisId.Dial: return "Right Force / Trigger (Aux Dial)";
                default: return "None";
            }
        }

        public static string ButtonLabel(int btn)
        {
            switch (btn)
            {
                case 1: return "L4 (Aux 1)";
                case 2: return "R4 (Aux 2)";
                case 3: return "L5 (Aux 3)";
                case 4: return "R5 (Aux 4)";
                case 5: return "Left Pad Click (Aux 5)";
                case 6: return "Right Pad Click (Aux 6)";
                case 7: return "Left Pad Touch (Aux 7)";
                case 8: return "Right Pad Touch (Aux 8)";
                case 9: return "Left Stick Touch (Aux 9)";
                case 10: return "Right Stick Touch (Aux 10)";
                case 11: return "Left Grip Touch (Aux 11)";
                case 12: return "Right Grip Touch (Aux 12)";
                case 13: return "STEAM (Aux 13)";
                case 14: return "QAM (Aux 14)";
                case 15: return "L2 Full Pull (Aux 15)";
                case 16: return "R2 Full Pull (Aux 16)";
                case 35: return "Left Pad Up (Aux 35)";
                case 36: return "Left Pad Down (Aux 36)";
                case 37: return "Left Pad Left (Aux 37)";
                case 38: return "Left Pad Right (Aux 38)";
                case 39: return "Right Pad Up (Aux 39)";
                case 40: return "Right Pad Down (Aux 40)";
                case 41: return "Right Pad Left (Aux 41)";
                case 42: return "Right Pad Right (Aux 42)";
                case 43: return "A (Aux 43)";
                case 44: return "B (Aux 44)";
                case 45: return "X (Aux 45)";
                case 46: return "Y (Aux 46)";
                case 47: return "L1 (Aux 47)";
                case 48: return "R1 (Aux 48)";
                case 49: return "View (Aux 49)";
                case 50: return "Menu (Aux 50)";
                case 51: return "L3 (Aux 51)";
                case 52: return "R3 (Aux 52)";
                case 53: return "D-Pad Up (Aux 53)";
                case 54: return "D-Pad Down (Aux 54)";
                case 55: return "D-Pad Left (Aux 55)";
                case 56: return "D-Pad Right (Aux 56)";
            }
            if (btn >= 17 && btn <= 25) return "Left Pad Grid " + (btn - 16) + " (Aux " + btn + ")";
            if (btn >= 26 && btn <= 34) return "Right Pad Grid " + (btn - 25) + " (Aux " + btn + ")";
            if (btn >= 57 && btn <= 64) return "Aux Custom " + (btn - 56) + " (Aux " + btn + ")";
            return btn > 0 ? ("Aux Button " + btn) : "Aux (Auto)";
        }

        public static int DefaultButtonForControl(string slotOrId)
        {
            if (string.IsNullOrEmpty(slotOrId)) return 57;
            string k = slotOrId;
            if (k.StartsWith("B_", StringComparison.Ordinal)) k = k.Substring(2);
            switch (k)
            {
                case "L4": return 1;
                case "R4": return 2;
                case "L5": return 3;
                case "R5": return 4;
                case "LP_click": return 5;
                case "RP_click": return 6;
                case "LP_touch": return 7;
                case "RP_touch": return 8;
                case "LS_touch": return 9;
                case "RS_touch": return 10;
                case "LeftGripTouch": return 11;
                case "RightGripTouch": return 12;
                case "Steam": return 13;
                case "Qam": return 14;
                case "LT_full": case "LT_F": return 15;
                case "RT_full": case "RT_F": return 16;
                case "LT_S": return 15;
                case "RT_S": return 16;
                case "LP_u": case "LP_DU": return 35;
                case "LP_d": case "LP_DD": return 36;
                case "LP_l": case "LP_DL": return 37;
                case "LP_r": case "LP_DR": return 38;
                case "RP_u": case "RP_DU": return 39;
                case "RP_d": case "RP_DD": return 40;
                case "RP_l": case "RP_DL": return 41;
                case "RP_r": case "RP_DR": return 42;
                case "A": return 43;
                case "B": return 44;
                case "X": return 45;
                case "Y": return 46;
                case "L1": return 47;
                case "R1": return 48;
                case "View": return 49;
                case "Menu": return 50;
                case "L3": case "LS_click": return 51;
                case "R3": case "RS_click": return 52;
                case "DpadUp": return 53;
                case "DpadDown": return 54;
                case "DpadLeft": return 55;
                case "DpadRight": return 56;
                default: return 57;
            }
        }
    }

    internal enum GamepadButton
    {
        None = 0,
        A = 1,
        B = 2,
        X = 3,
        Y = 4,
        LB = 5,
        RB = 6,
        Back = 7,
        Start = 8,
        L3 = 9,
        R3 = 10,
        DpadUp = 11,
        DpadDown = 12,
        DpadLeft = 13,
        DpadRight = 14,
        LeftTriggerFull = 15,
        RightTriggerFull = 16
    }

    internal enum MouseAction
    {
        None = 0,
        LeftClick = 1,
        RightClick = 2,
        MiddleClick = 3,
        XButton1 = 4,
        XButton2 = 5,
        WheelUp = 6,
        WheelDown = 7
    }

    internal enum ActivatorKind
    {
        Regular = 0,
        LongPress = 1,
        DoublePress = 2,
        StartPress = 3,
        ReleasePress = 4
    }

    internal enum HapticStrength
    {
        Off = 0,
        Low = 1,
        Medium = 2,
        High = 3
    }

    internal enum StickMode
    {
        JoystickMove = 0,
        DPad = 1,
        AsMouse = 2,
        ScrollWheel = 3,
        Disabled = 4,
        UdpPlugin = 5,
        AuxJoystick = 6
    }

    internal enum DeadzoneShape
    {
        Circle = 0,
        Cross = 1,
        Square = 2
    }

    internal enum ResponseCurve
    {
        Linear = 0,
        Relaxed = 1,
        Wide = 2,
        Aggressive = 3,
        ExtraWide = 4
    }

    internal enum PadMode
    {
        AsMouse = 0,
        AsJoystick = 1,
        DPad = 2,
        ScrollWheel = 3,
        ButtonPad = 4,
        Disabled = 5,
        UdpPlugin = 6,
        AuxJoystick = 7
    }

    internal enum TriggerAnalogMode
    {
        LeftTrigger = 0,
        RightTrigger = 1,
        Off = 2,
        UdpPlugin = 3,
        AuxAxis = 4
    }

    internal enum TriggerThresholdStyle
    {
        Simple = 0,
        HairTrigger = 1
    }

    internal enum TriggerFullPullStyle
    {
        HipFire = 0,
        Exclusive = 1
    }

    internal enum GyroMode
    {
        Off = 0,
        AsMouse = 1,
        AsJoystickRight = 2,
        AsJoystickLeft = 3,
        UdpPlugin = 4,
        AuxJoystick = 5
    }

    internal enum GyroActivation
    {
        AlwaysOn = 0,
        LeftTriggerSoft = 1,
        LeftTriggerFull = 2,
        RightTriggerSoft = 3,
        RightTriggerFull = 4,
        RightPadTouch = 5,
        LeftPadTouch = 6,
        RightStickTouch = 7,
        LeftStickTouch = 8,
        L4 = 9,
        L5 = 10,
        R4 = 11,
        R5 = 12,
        L1 = 13,
        R1 = 14,
        LeftGripTouch = 15,
        RightGripTouch = 16
    }

    internal enum GyroActivationStyle
    {
        HoldToEnable = 0,
        HoldToSuppress = 1,
        Toggle = 2
    }

    internal enum GyroSteerAxis
    {
        Yaw = 0,
        Roll = 1,
        PlayerSpace = 2
    }

    internal enum ControlSlot
    {
        A = 0,
        B = 1,
        X = 2,
        Y = 3,
        L1 = 4,
        R1 = 5,
        View = 6,
        Menu = 7,
        Steam = 8,
        Qam = 9,
        L3 = 10,
        R3 = 11,
        L4 = 12,
        L5 = 13,
        R4 = 14,
        R5 = 15,
        DpadUp = 16,
        DpadDown = 17,
        DpadLeft = 18,
        DpadRight = 19,
        LeftGripTouch = 20,
        RightGripTouch = 21
    }

    internal static class KeyCatalog
    {
        internal sealed class KeyEntry
        {
            public readonly string Name;
            public readonly ushort Vk;
            public readonly bool Extended;
            public KeyEntry(string name, ushort vk, bool extended)
            {
                Name = name;
                Vk = vk;
                Extended = extended;
            }
            public override string ToString() { return Name; }
        }

        public static readonly KeyEntry[] All;
        private static readonly Dictionary<ushort, KeyEntry> _byVk = new Dictionary<ushort, KeyEntry>();
        private static readonly Dictionary<string, KeyEntry> _byName = new Dictionary<string, KeyEntry>(StringComparer.OrdinalIgnoreCase);

        static KeyCatalog()
        {
            List<KeyEntry> list = new List<KeyEntry>();
            list.Add(new KeyEntry("None", 0, false));
            for (char c = 'A'; c <= 'Z'; c++)
                list.Add(new KeyEntry(c.ToString(), (ushort)c, false));
            for (char c = '0'; c <= '9'; c++)
                list.Add(new KeyEntry(c.ToString(), (ushort)c, false));
            for (int f = 1; f <= 12; f++)
                list.Add(new KeyEntry("F" + f, (ushort)(0x6F + f), false));
            list.Add(new KeyEntry("Space", 0x20, false));
            list.Add(new KeyEntry("Enter", 0x0D, false));
            list.Add(new KeyEntry("Escape", 0x1B, false));
            list.Add(new KeyEntry("Tab", 0x09, false));
            list.Add(new KeyEntry("Backspace", 0x08, false));
            list.Add(new KeyEntry("Delete", 0x2E, true));
            list.Add(new KeyEntry("Insert", 0x2D, true));
            list.Add(new KeyEntry("Home", 0x24, true));
            list.Add(new KeyEntry("End", 0x23, true));
            list.Add(new KeyEntry("PageUp", 0x21, true));
            list.Add(new KeyEntry("PageDown", 0x22, true));
            list.Add(new KeyEntry("Up", 0x26, true));
            list.Add(new KeyEntry("Down", 0x28, true));
            list.Add(new KeyEntry("Left", 0x25, true));
            list.Add(new KeyEntry("Right", 0x27, true));
            list.Add(new KeyEntry("LeftShift", 0xA0, false));
            list.Add(new KeyEntry("RightShift", 0xA1, false));
            list.Add(new KeyEntry("LeftCtrl", 0xA2, false));
            list.Add(new KeyEntry("RightCtrl", 0xA3, true));
            list.Add(new KeyEntry("LeftAlt", 0xA4, false));
            list.Add(new KeyEntry("RightAlt", 0xA5, true));
            list.Add(new KeyEntry("LeftWin", 0x5B, true));
            list.Add(new KeyEntry("CapsLock", 0x14, false));
            list.Add(new KeyEntry("Minus", 0xBD, false));
            list.Add(new KeyEntry("Equal", 0xBB, false));
            list.Add(new KeyEntry("LeftBracket", 0xDB, false));
            list.Add(new KeyEntry("RightBracket", 0xDD, false));
            list.Add(new KeyEntry("Backslash", 0xDC, false));
            list.Add(new KeyEntry("Semicolon", 0xBA, false));
            list.Add(new KeyEntry("Quote", 0xDE, false));
            list.Add(new KeyEntry("Comma", 0xBC, false));
            list.Add(new KeyEntry("Period", 0xBE, false));
            list.Add(new KeyEntry("Slash", 0xBF, false));
            list.Add(new KeyEntry("Grave", 0xC0, false));
            for (int n = 0; n <= 9; n++)
                list.Add(new KeyEntry("Num" + n, (ushort)(0x60 + n), false));
            list.Add(new KeyEntry("NumAdd", 0x6B, false));
            list.Add(new KeyEntry("NumSub", 0x6D, false));
            list.Add(new KeyEntry("NumMul", 0x6A, false));
            list.Add(new KeyEntry("NumDiv", 0x6F, true));
            list.Add(new KeyEntry("NumDot", 0x6E, false));
            list.Add(new KeyEntry("PrintScreen", 0x2C, true));
            list.Add(new KeyEntry("Pause", 0x13, false));
            list.Add(new KeyEntry("MediaPlayPause", 0xB3, true));
            list.Add(new KeyEntry("MediaNext", 0xB0, true));
            list.Add(new KeyEntry("MediaPrev", 0xB1, true));
            list.Add(new KeyEntry("VolumeUp", 0xAF, true));
            list.Add(new KeyEntry("VolumeDown", 0xAE, true));
            list.Add(new KeyEntry("VolumeMute", 0xAD, true));

            All = list.ToArray();
            for (int i = 0; i < All.Length; i++)
            {
                KeyEntry ke = All[i];
                if (!_byVk.ContainsKey(ke.Vk)) _byVk[ke.Vk] = ke;
                if (!_byName.ContainsKey(ke.Name)) _byName[ke.Name] = ke;
            }
        }

        public static string NameFromVk(ushort vk)
        {
            KeyEntry ke;
            if (_byVk.TryGetValue(vk, out ke)) return ke.Name;
            return vk == 0 ? "None" : ("VK_0x" + vk.ToString("X2"));
        }

        public static bool IsExtended(ushort vk)
        {
            KeyEntry ke;
            if (_byVk.TryGetValue(vk, out ke)) return ke.Extended;
            return false;
        }

        public static ushort VkFromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            KeyEntry ke;
            if (_byName.TryGetValue(name.Trim(), out ke)) return ke.Vk;
            return 0;
        }
    }

    internal sealed class BindingTarget
    {
        public OutputKind Kind;
        public GamepadButton Gamepad;
        public ushort KeyVk;
        public bool KeyCtrl;
        public bool KeyShift;
        public bool KeyAlt;
        public bool KeyWin;
        public MouseAction Mouse;
        public string ActionSetName;
        public bool ActionSetHold;
        public int AuxButton; // 1..64 (0 = auto-match canonical control button)

        public BindingTarget()
        {
            Kind = OutputKind.None;
            ActionSetName = "";
        }

        public static BindingTarget None() { return new BindingTarget(); }

        public static BindingTarget MakeGamepad(GamepadButton btn)
        {
            BindingTarget t = new BindingTarget();
            t.Kind = OutputKind.Gamepad;
            t.Gamepad = btn;
            return t;
        }

        public static BindingTarget MakeKey(ushort vk, bool ctrl, bool shift, bool alt, bool win)
        {
            BindingTarget t = new BindingTarget();
            t.Kind = OutputKind.Keyboard;
            t.KeyVk = vk;
            t.KeyCtrl = ctrl;
            t.KeyShift = shift;
            t.KeyAlt = alt;
            t.KeyWin = win;
            return t;
        }

        public static BindingTarget MakeKey(ushort vk)
        {
            return MakeKey(vk, false, false, false, false);
        }

        public static BindingTarget MakeMouse(MouseAction act)
        {
            BindingTarget t = new BindingTarget();
            t.Kind = OutputKind.Mouse;
            t.Mouse = act;
            return t;
        }

        public static BindingTarget MakeActionSet(string setName, bool hold)
        {
            BindingTarget t = new BindingTarget();
            t.Kind = OutputKind.ActionSet;
            t.ActionSetName = setName ?? "";
            t.ActionSetHold = hold;
            return t;
        }

        public static BindingTarget MakeUdp()
        {
            BindingTarget t = new BindingTarget();
            t.Kind = OutputKind.UdpPlugin;
            return t;
        }

        public static BindingTarget Aux(int button)
        {
            BindingTarget t = new BindingTarget();
            t.Kind = OutputKind.AuxButton;
            t.AuxButton = Math.Max(0, Math.Min(64, button));
            return t;
        }

        public BindingTarget Clone()
        {
            BindingTarget c = new BindingTarget();
            c.Kind = Kind;
            c.Gamepad = Gamepad;
            c.KeyVk = KeyVk;
            c.KeyCtrl = KeyCtrl;
            c.KeyShift = KeyShift;
            c.KeyAlt = KeyAlt;
            c.KeyWin = KeyWin;
            c.Mouse = Mouse;
            c.ActionSetName = ActionSetName;
            c.ActionSetHold = ActionSetHold;
            c.AuxButton = AuxButton;
            return c;
        }

        public string Summary()
        {
            switch (Kind)
            {
                case OutputKind.Gamepad: return Gamepad == GamepadButton.None ? "None" : ("GP: " + Gamepad.ToString());
                case OutputKind.Keyboard:
                    if (KeyVk == 0) return "None";
                    StringBuilder sb = new StringBuilder();
                    if (KeyCtrl) sb.Append("Ctrl+");
                    if (KeyShift) sb.Append("Shift+");
                    if (KeyAlt) sb.Append("Alt+");
                    if (KeyWin) sb.Append("Win+");
                    sb.Append(KeyCatalog.NameFromVk(KeyVk));
                    return sb.ToString();
                case OutputKind.Mouse: return Mouse == MouseAction.None ? "None" : ("M: " + Mouse.ToString());
                case OutputKind.ActionSet: return string.IsNullOrEmpty(ActionSetName) ? "Set: ?" : ("Set: " + ActionSetName + (ActionSetHold ? " (Hold)" : ""));
                case OutputKind.UdpPlugin: return "Aux (Auto)";
                case OutputKind.AuxButton: return AuxButton > 0 ? AuxChannelMeta.ButtonLabel(AuxButton) : "Aux (Auto)";
                default: return "None";
            }
        }
    }

    internal sealed class ActivatorEntry
    {
        public ActivatorKind Kind;
        public BindingTarget Target;
        public int HoldOrWindowMs;
        public bool Toggle;
        public bool Turbo;
        public int TurboRateMs;
        public bool Interruptible;
        public HapticStrength Haptic;

        public ActivatorEntry()
        {
            Kind = ActivatorKind.Regular;
            Target = BindingTarget.None();
            HoldOrWindowMs = 325;
            TurboRateMs = 80;
            Haptic = HapticStrength.Off;
        }

        public ActivatorEntry Clone()
        {
            ActivatorEntry c = new ActivatorEntry();
            c.Kind = Kind;
            c.Target = Target != null ? Target.Clone() : BindingTarget.None();
            c.HoldOrWindowMs = HoldOrWindowMs;
            c.Toggle = Toggle;
            c.Turbo = Turbo;
            c.TurboRateMs = TurboRateMs;
            c.Interruptible = Interruptible;
            c.Haptic = Haptic;
            return c;
        }
    }

    internal sealed class ButtonBinding
    {
        public List<ActivatorEntry> Activators;

        public ButtonBinding()
        {
            Activators = new List<ActivatorEntry>();
            Activators.Add(new ActivatorEntry());
        }

        public ActivatorEntry Primary
        {
            get
            {
                if (Activators == null) Activators = new List<ActivatorEntry>();
                if (Activators.Count == 0) Activators.Add(new ActivatorEntry());
                return Activators[0];
            }
        }

        public static ButtonBinding FromTarget(BindingTarget t)
        {
            ButtonBinding b = new ButtonBinding();
            b.Primary.Target = t != null ? t : BindingTarget.None();
            return b;
        }

        public static ButtonBinding Gamepad(GamepadButton btn) { return FromTarget(BindingTarget.MakeGamepad(btn)); }
        public static ButtonBinding Key(ushort vk) { return FromTarget(BindingTarget.MakeKey(vk)); }
        public static ButtonBinding Mouse(MouseAction act) { return FromTarget(BindingTarget.MakeMouse(act)); }
        public static ButtonBinding Udp() { return FromTarget(BindingTarget.MakeUdp()); }
        public static ButtonBinding Aux(int button) { return FromTarget(BindingTarget.Aux(button)); }
        public static ButtonBinding None() { return FromTarget(BindingTarget.None()); }

        public ButtonBinding Clone()
        {
            ButtonBinding c = new ButtonBinding();
            c.Activators.Clear();
            for (int i = 0; i < Activators.Count; i++)
                c.Activators.Add(Activators[i].Clone());
            if (c.Activators.Count == 0) c.Activators.Add(new ActivatorEntry());
            return c;
        }

        public string Summary()
        {
            string s = Primary.Target.Summary();
            if (Activators.Count > 1) s += " (+" + (Activators.Count - 1) + ")";
            return s;
        }
    }

    internal sealed class TriggerConfig
    {
        public TriggerAnalogMode AnalogMode;
        public double SoftThreshold;
        public TriggerThresholdStyle ThresholdStyle;
        public ButtonBinding SoftPull;
        public ButtonBinding FullPull;
        public TriggerFullPullStyle FullPullStyle;
        public HapticStrength Haptic;
        public AuxAxisId AuxAxis;

        public TriggerConfig()
        {
            AnalogMode = TriggerAnalogMode.LeftTrigger;
            SoftThreshold = 0.45;
            ThresholdStyle = TriggerThresholdStyle.Simple;
            SoftPull = ButtonBinding.None();
            FullPull = ButtonBinding.None();
            FullPullStyle = TriggerFullPullStyle.HipFire;
            Haptic = HapticStrength.Off;
            AuxAxis = AuxAxisId.Slider;
        }

        public TriggerConfig Clone()
        {
            TriggerConfig c = new TriggerConfig();
            c.AnalogMode = AnalogMode;
            c.SoftThreshold = SoftThreshold;
            c.ThresholdStyle = ThresholdStyle;
            c.SoftPull = SoftPull.Clone();
            c.FullPull = FullPull.Clone();
            c.FullPullStyle = FullPullStyle;
            c.Haptic = Haptic;
            c.AuxAxis = AuxAxis;
            return c;
        }
    }

    internal sealed class StickConfig
    {
        public StickMode Mode;
        public bool OutputRightStick;
        public DeadzoneShape DeadzoneShape;
        public double InnerDeadzone;
        public double OuterDeadzone;
        public ResponseCurve Curve;
        public bool InvertX;
        public bool InvertY;
        public double MouseSensitivity;
        public bool Overlap8Way;
        public ButtonBinding DirUp;
        public ButtonBinding DirDown;
        public ButtonBinding DirLeft;
        public ButtonBinding DirRight;
        public ButtonBinding OuterRingBinding;
        public double OuterRingRadius;
        public ButtonBinding ClickAction;
        public ButtonBinding TouchAction;
        public HapticStrength Haptic;
        public AuxAxisId AuxAxisX;
        public AuxAxisId AuxAxisY;

        public StickConfig()
        {
            Mode = StickMode.JoystickMove;
            DeadzoneShape = DeadzoneShape.Circle;
            InnerDeadzone = 0.12;
            OuterDeadzone = 0.95;
            Curve = ResponseCurve.Linear;
            MouseSensitivity = 1.0;
            Overlap8Way = true;
            DirUp = ButtonBinding.None();
            DirDown = ButtonBinding.None();
            DirLeft = ButtonBinding.None();
            DirRight = ButtonBinding.None();
            OuterRingBinding = ButtonBinding.None();
            OuterRingRadius = 0.85;
            ClickAction = ButtonBinding.None();
            TouchAction = ButtonBinding.None();
            Haptic = HapticStrength.Off;
            AuxAxisX = AuxAxisId.X;
            AuxAxisY = AuxAxisId.Y;
        }

        public StickConfig Clone()
        {
            StickConfig c = new StickConfig();
            c.Mode = Mode;
            c.OutputRightStick = OutputRightStick;
            c.DeadzoneShape = DeadzoneShape;
            c.InnerDeadzone = InnerDeadzone;
            c.OuterDeadzone = OuterDeadzone;
            c.Curve = Curve;
            c.InvertX = InvertX;
            c.InvertY = InvertY;
            c.MouseSensitivity = MouseSensitivity;
            c.Overlap8Way = Overlap8Way;
            c.DirUp = DirUp.Clone();
            c.DirDown = DirDown.Clone();
            c.DirLeft = DirLeft.Clone();
            c.DirRight = DirRight.Clone();
            c.OuterRingBinding = OuterRingBinding.Clone();
            c.OuterRingRadius = OuterRingRadius;
            c.ClickAction = ClickAction.Clone();
            c.TouchAction = TouchAction.Clone();
            c.Haptic = Haptic;
            c.AuxAxisX = AuxAxisX;
            c.AuxAxisY = AuxAxisY;
            return c;
        }
    }

    internal sealed class TrackpadConfig
    {
        public PadMode Mode;
        public bool OutputRightStick;
        public bool Trackball;
        public FrictionPreset Friction;
        public double Sensitivity;
        public double RotationDeg;
        public bool RequiresClick;
        public bool Overlap8Way;
        public double Deadzone;
        public ScrollMode ScrollStyle;
        public double ScrollSensitivity;
        public HapticStrength Haptic;
        public ButtonBinding ClickAction;
        public ButtonBinding TouchAction;
        public ButtonBinding DoubleTapAction;
        public ButtonBinding DirUp;
        public ButtonBinding DirDown;
        public ButtonBinding DirLeft;
        public ButtonBinding DirRight;
        public ButtonBinding ScrollCw;
        public ButtonBinding ScrollCcw;
        public AuxPadStyle AuxStyle;
        public AuxAxisId AuxAxisX;
        public AuxAxisId AuxAxisY;
        public AuxAxisId AuxForceAxis;
        public bool AuxClickCenters;
        public int AuxGridStartButton;

        public TrackpadConfig()
        {
            Mode = PadMode.Disabled;
            Trackball = true;
            Friction = FrictionPreset.Medium;
            Sensitivity = 1.0;
            RotationDeg = 0.0;
            RequiresClick = false;
            Overlap8Way = true;
            Deadzone = 0.18;
            ScrollStyle = ScrollMode.Circular;
            ScrollSensitivity = 1.0;
            Haptic = HapticStrength.Medium;
            ClickAction = ButtonBinding.None();
            TouchAction = ButtonBinding.None();
            DoubleTapAction = ButtonBinding.None();
            DirUp = ButtonBinding.None();
            DirDown = ButtonBinding.None();
            DirLeft = ButtonBinding.None();
            DirRight = ButtonBinding.None();
            ScrollCw = ButtonBinding.Mouse(MouseAction.WheelDown);
            ScrollCcw = ButtonBinding.Mouse(MouseAction.WheelUp);
            AuxStyle = AuxPadStyle.SpringCenter;
            AuxAxisX = AuxAxisId.X;
            AuxAxisY = AuxAxisId.Y;
            AuxForceAxis = AuxAxisId.None;
            AuxClickCenters = true;
            AuxGridStartButton = 17;
        }

        public TrackpadConfig Clone()
        {
            TrackpadConfig c = new TrackpadConfig();
            c.Mode = Mode;
            c.OutputRightStick = OutputRightStick;
            c.Trackball = Trackball;
            c.Friction = Friction;
            c.Sensitivity = Sensitivity;
            c.RotationDeg = RotationDeg;
            c.RequiresClick = RequiresClick;
            c.Overlap8Way = Overlap8Way;
            c.Deadzone = Deadzone;
            c.ScrollStyle = ScrollStyle;
            c.ScrollSensitivity = ScrollSensitivity;
            c.Haptic = Haptic;
            c.ClickAction = ClickAction.Clone();
            c.TouchAction = TouchAction.Clone();
            c.DoubleTapAction = DoubleTapAction.Clone();
            c.DirUp = DirUp.Clone();
            c.DirDown = DirDown.Clone();
            c.DirLeft = DirLeft.Clone();
            c.DirRight = DirRight.Clone();
            c.ScrollCw = ScrollCw.Clone();
            c.ScrollCcw = ScrollCcw.Clone();
            c.AuxStyle = AuxStyle;
            c.AuxAxisX = AuxAxisX;
            c.AuxAxisY = AuxAxisY;
            c.AuxForceAxis = AuxForceAxis;
            c.AuxClickCenters = AuxClickCenters;
            c.AuxGridStartButton = AuxGridStartButton;
            return c;
        }
    }

    internal sealed class GyroConfig
    {
        public GyroMode Mode;
        public GyroActivation Activation;
        public GyroActivationStyle ActivationStyle;
        public double Sensitivity;
        public double VerticalScale;
        public GyroSteerAxis SteerAxis;
        public bool InvertX;
        public bool InvertY;
        public double TriggerDampening;
        public double DeadzoneDps;
        public HapticStrength Haptic;
        public AuxAxisId AuxAxisX;
        public AuxAxisId AuxAxisY;

        public GyroConfig()
        {
            Mode = GyroMode.Off;
            Activation = GyroActivation.RightPadTouch;
            ActivationStyle = GyroActivationStyle.HoldToEnable;
            Sensitivity = 1.0;
            VerticalScale = 0.75;
            SteerAxis = GyroSteerAxis.Yaw;
            DeadzoneDps = 1.5;
            Haptic = HapticStrength.Off;
            AuxAxisX = AuxAxisId.Rz;
            AuxAxisY = AuxAxisId.Ry;
        }

        public GyroConfig Clone()
        {
            GyroConfig c = new GyroConfig();
            c.Mode = Mode;
            c.Activation = Activation;
            c.ActivationStyle = ActivationStyle;
            c.Sensitivity = Sensitivity;
            c.VerticalScale = VerticalScale;
            c.SteerAxis = SteerAxis;
            c.InvertX = InvertX;
            c.InvertY = InvertY;
            c.TriggerDampening = TriggerDampening;
            c.DeadzoneDps = DeadzoneDps;
            c.Haptic = Haptic;
            c.AuxAxisX = AuxAxisX;
            c.AuxAxisY = AuxAxisY;
            return c;
        }
    }

    internal sealed class ActionSetConfig
    {
        public string Name;
        public Dictionary<ControlSlot, ButtonBinding> Buttons;
        public bool DpadUdpOverride;
        public bool DpadOverlap8Way;
        public TriggerConfig LeftTrigger;
        public TriggerConfig RightTrigger;
        public StickConfig LeftStick;
        public StickConfig RightStick;
        public TrackpadConfig LeftPad;
        public TrackpadConfig RightPad;
        public GyroConfig Gyro;

        public ActionSetConfig(string name)
        {
            Name = string.IsNullOrEmpty(name) ? "Default" : name;
            Buttons = new Dictionary<ControlSlot, ButtonBinding>();
            Array vals = Enum.GetValues(typeof(ControlSlot));
            for (int i = 0; i < vals.Length; i++)
                Buttons[(ControlSlot)vals.GetValue(i)] = ButtonBinding.None();
            DpadOverlap8Way = true;
            LeftTrigger = new TriggerConfig { AnalogMode = TriggerAnalogMode.LeftTrigger, AuxAxis = AuxAxisId.Slider };
            RightTrigger = new TriggerConfig { AnalogMode = TriggerAnalogMode.RightTrigger, AuxAxis = AuxAxisId.Dial };
            LeftStick = new StickConfig { Mode = StickMode.JoystickMove, OutputRightStick = false, AuxAxisX = AuxAxisId.X, AuxAxisY = AuxAxisId.Y };
            RightStick = new StickConfig { Mode = StickMode.JoystickMove, OutputRightStick = true, AuxAxisX = AuxAxisId.Z, AuxAxisY = AuxAxisId.Rx };
            LeftPad = new TrackpadConfig { Mode = PadMode.Disabled, OutputRightStick = false, AuxAxisX = AuxAxisId.X, AuxAxisY = AuxAxisId.Y, AuxGridStartButton = 17 };
            RightPad = new TrackpadConfig { Mode = PadMode.Disabled, OutputRightStick = true, AuxAxisX = AuxAxisId.Z, AuxAxisY = AuxAxisId.Rx, AuxGridStartButton = 26 };
            Gyro = new GyroConfig();
        }

        public ButtonBinding GetButton(ControlSlot slot)
        {
            ButtonBinding b;
            if (!Buttons.TryGetValue(slot, out b) || b == null)
            {
                b = ButtonBinding.None();
                Buttons[slot] = b;
            }
            return b;
        }

        public void SetButton(ControlSlot slot, ButtonBinding b)
        {
            Buttons[slot] = b != null ? b : ButtonBinding.None();
        }

        public ActionSetConfig Clone()
        {
            ActionSetConfig c = new ActionSetConfig(Name);
            c.Buttons.Clear();
            foreach (KeyValuePair<ControlSlot, ButtonBinding> kv in Buttons)
                c.Buttons[kv.Key] = kv.Value.Clone();
            c.DpadUdpOverride = DpadUdpOverride;
            c.DpadOverlap8Way = DpadOverlap8Way;
            c.LeftTrigger = LeftTrigger.Clone();
            c.RightTrigger = RightTrigger.Clone();
            c.LeftStick = LeftStick.Clone();
            c.RightStick = RightStick.Clone();
            c.LeftPad = LeftPad.Clone();
            c.RightPad = RightPad.Clone();
            c.Gyro = Gyro.Clone();
            return c;
        }
    }

    internal static class ControllerTypes
    {
        public const string TypeSteamController = "steam_controller";
        public const string TypeSteamDeck = "steam_deck";
        public const string TypeAny = "any";

        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return TypeSteamController;
            string t = s.Trim().ToLowerInvariant();
            if (t == "steam_deck" || t == "deck" || t == "neptune" || t == "controller_neptune" || t == "steamdeck")
                return TypeSteamDeck;
            if (t == "any" || t == "all")
                return TypeAny;
            return TypeSteamController;
        }

        public static string Label(string s)
        {
            string n = Normalize(s);
            if (n == TypeSteamDeck) return "Steam Deck";
            if (n == TypeAny) return "Any Controller";
            return "Steam Controller";
        }
    }

    internal sealed class ControllerProfile
    {
        public string Id;
        public string Name;
        public string Description;
        public string AppExe;
        public string ImportedSource;
        public string ControllerType;
        public bool BuiltIn;
        public List<ActionSetConfig> ActionSets;

        public ControllerProfile()
        {
            Id = "";
            Name = "New Profile";
            Description = "";
            AppExe = "";
            ImportedSource = "";
            ControllerType = ControllerTypes.TypeSteamController;
            ActionSets = new List<ActionSetConfig>();
        }

        public ActionSetConfig PrimarySet
        {
            get
            {
                if (ActionSets == null) ActionSets = new List<ActionSetConfig>();
                if (ActionSets.Count == 0) ActionSets.Add(new ActionSetConfig("Default"));
                return ActionSets[0];
            }
        }

        private static bool BindingUsesAux(ButtonBinding b)
        {
            if (b == null || b.Activators == null) return false;
            for (int i = 0; i < b.Activators.Count; i++)
            {
                OutputKind k = b.Activators[i].Target.Kind;
                if (k == OutputKind.AuxButton || k == OutputKind.UdpPlugin) return true;
            }
            return false;
        }

        public bool UsesAuxJoystick()
        {
            if (ActionSets == null) return false;
            for (int i = 0; i < ActionSets.Count; i++)
            {
                ActionSetConfig s = ActionSets[i];
                if (s == null) continue;
                if (s.DpadUdpOverride) return true;
                if (s.LeftTrigger.AnalogMode == TriggerAnalogMode.AuxAxis || s.LeftTrigger.AnalogMode == TriggerAnalogMode.UdpPlugin) return true;
                if (s.RightTrigger.AnalogMode == TriggerAnalogMode.AuxAxis || s.RightTrigger.AnalogMode == TriggerAnalogMode.UdpPlugin) return true;
                if (s.LeftStick.Mode == StickMode.AuxJoystick || s.LeftStick.Mode == StickMode.UdpPlugin) return true;
                if (s.RightStick.Mode == StickMode.AuxJoystick || s.RightStick.Mode == StickMode.UdpPlugin) return true;
                if (s.LeftPad.Mode == PadMode.AuxJoystick || s.LeftPad.Mode == PadMode.UdpPlugin) return true;
                if (s.RightPad.Mode == PadMode.AuxJoystick || s.RightPad.Mode == PadMode.UdpPlugin) return true;
                if (s.Gyro.Mode == GyroMode.AuxJoystick || s.Gyro.Mode == GyroMode.UdpPlugin) return true;
                if (BindingUsesAux(s.LeftTrigger.SoftPull) || BindingUsesAux(s.LeftTrigger.FullPull)) return true;
                if (BindingUsesAux(s.RightTrigger.SoftPull) || BindingUsesAux(s.RightTrigger.FullPull)) return true;
                if (BindingUsesAux(s.LeftStick.ClickAction) || BindingUsesAux(s.LeftStick.TouchAction) || BindingUsesAux(s.LeftStick.OuterRingBinding)) return true;
                if (BindingUsesAux(s.RightStick.ClickAction) || BindingUsesAux(s.RightStick.TouchAction) || BindingUsesAux(s.RightStick.OuterRingBinding)) return true;
                if (BindingUsesAux(s.LeftPad.ClickAction) || BindingUsesAux(s.LeftPad.TouchAction) || BindingUsesAux(s.LeftPad.DoubleTapAction)) return true;
                if (BindingUsesAux(s.RightPad.ClickAction) || BindingUsesAux(s.RightPad.TouchAction) || BindingUsesAux(s.RightPad.DoubleTapAction)) return true;
                if (BindingUsesAux(s.LeftPad.DirUp) || BindingUsesAux(s.LeftPad.DirDown) || BindingUsesAux(s.LeftPad.DirLeft) || BindingUsesAux(s.LeftPad.DirRight)) return true;
                if (BindingUsesAux(s.RightPad.DirUp) || BindingUsesAux(s.RightPad.DirDown) || BindingUsesAux(s.RightPad.DirLeft) || BindingUsesAux(s.RightPad.DirRight)) return true;
                foreach (KeyValuePair<ControlSlot, ButtonBinding> kv in s.Buttons)
                {
                    if (BindingUsesAux(kv.Value)) return true;
                }
            }
            return false;
        }

        public ControllerProfile Clone(string newId, string newName)
        {
            ControllerProfile c = new ControllerProfile();
            c.Id = newId;
            c.Name = newName;
            c.Description = Description;
            c.AppExe = AppExe;
            c.ImportedSource = ImportedSource;
            c.ControllerType = ControllerTypes.Normalize(ControllerType);
            c.BuiltIn = false;
            for (int i = 0; i < ActionSets.Count; i++)
                c.ActionSets.Add(ActionSets[i].Clone());
            if (c.ActionSets.Count == 0) c.ActionSets.Add(new ActionSetConfig("Default"));
            return c;
        }

        public ControllerProfile CloneForType(string newId, string newName, string targetType)
        {
            string norm = ControllerTypes.Normalize(targetType);
            ControllerProfile c = Clone(newId, newName);
            c.ControllerType = norm;
            if (norm == ControllerTypes.TypeSteamDeck)
            {
                for (int i = 0; i < c.ActionSets.Count; i++)
                {
                    c.ActionSets[i].Buttons.Remove(ControlSlot.LeftGripTouch);
                    c.ActionSets[i].Buttons.Remove(ControlSlot.RightGripTouch);
                }
            }
            return c;
        }

        public override string ToString()
        {
            return Name + (BuiltIn ? " (Built-in)" : "");
        }
    }

    internal static class ProfilePresets
    {
        private static void PopulateStandardXbox(ActionSetConfig s)
        {
            s.SetButton(ControlSlot.A, ButtonBinding.Gamepad(GamepadButton.A));
            s.SetButton(ControlSlot.B, ButtonBinding.Gamepad(GamepadButton.B));
            s.SetButton(ControlSlot.X, ButtonBinding.Gamepad(GamepadButton.X));
            s.SetButton(ControlSlot.Y, ButtonBinding.Gamepad(GamepadButton.Y));
            s.SetButton(ControlSlot.L1, ButtonBinding.Gamepad(GamepadButton.LB));
            s.SetButton(ControlSlot.R1, ButtonBinding.Gamepad(GamepadButton.RB));
            s.SetButton(ControlSlot.View, ButtonBinding.Gamepad(GamepadButton.Start));
            s.SetButton(ControlSlot.Menu, ButtonBinding.Gamepad(GamepadButton.Back));
            s.SetButton(ControlSlot.L3, ButtonBinding.Gamepad(GamepadButton.L3));
            s.SetButton(ControlSlot.R3, ButtonBinding.Gamepad(GamepadButton.R3));
            s.SetButton(ControlSlot.DpadUp, ButtonBinding.Gamepad(GamepadButton.DpadUp));
            s.SetButton(ControlSlot.DpadDown, ButtonBinding.Gamepad(GamepadButton.DpadDown));
            s.SetButton(ControlSlot.DpadLeft, ButtonBinding.Gamepad(GamepadButton.DpadLeft));
            s.SetButton(ControlSlot.DpadRight, ButtonBinding.Gamepad(GamepadButton.DpadRight));
            s.LeftTrigger.AnalogMode = TriggerAnalogMode.LeftTrigger;
            s.RightTrigger.AnalogMode = TriggerAnalogMode.RightTrigger;
            s.LeftStick.Mode = StickMode.JoystickMove;
            s.LeftStick.OutputRightStick = false;
            s.LeftStick.ClickAction = ButtonBinding.Gamepad(GamepadButton.L3);
            s.RightStick.Mode = StickMode.JoystickMove;
            s.RightStick.OutputRightStick = true;
            s.RightStick.ClickAction = ButtonBinding.Gamepad(GamepadButton.R3);
        }

        public static ControllerProfile CreateDefaultXbox()
        {
            ControllerProfile p = new ControllerProfile();
            p.Id = "builtin_default";
            p.Name = "Default Controller (Xbox 360)";
            p.Description = "Clean Xbox 360 layout. Back grips, trackpads, and gyro unbound.";
            p.BuiltIn = true;
            ActionSetConfig s = new ActionSetConfig("Default");
            PopulateStandardXbox(s);
            p.ActionSets.Add(s);
            return p;
        }

        public static ControllerProfile CreateFpsGyro()
        {
            ControllerProfile p = new ControllerProfile();
            p.Id = "builtin_fps_gyro";
            p.Name = "FPS (Paddles + Gyro Mouse)";
            p.Description = "Xbox 360 base with L4/R4/L5/R5 paddles, Right Pad trackball mouse, and Gyro aim on Right Pad touch.";
            p.BuiltIn = true;
            ActionSetConfig s = new ActionSetConfig("Default");
            PopulateStandardXbox(s);
            s.SetButton(ControlSlot.L4, ButtonBinding.Gamepad(GamepadButton.A));
            s.SetButton(ControlSlot.R4, ButtonBinding.Gamepad(GamepadButton.B));
            s.SetButton(ControlSlot.L5, ButtonBinding.Gamepad(GamepadButton.L3));
            s.SetButton(ControlSlot.R5, ButtonBinding.Gamepad(GamepadButton.X));
            s.RightPad.Mode = PadMode.AsMouse;
            s.RightPad.Trackball = true;
            s.RightPad.Sensitivity = 1.1;
            s.RightPad.Haptic = HapticStrength.Medium;
            s.Gyro.Mode = GyroMode.AsMouse;
            s.Gyro.Activation = GyroActivation.RightPadTouch;
            s.Gyro.ActivationStyle = GyroActivationStyle.HoldToEnable;
            s.Gyro.Sensitivity = 1.0;
            s.Gyro.VerticalScale = 0.75;
            p.ActionSets.Add(s);
            return p;
        }

        public static ControllerProfile CreateDesktop()
        {
            ControllerProfile p = new ControllerProfile();
            p.Id = "builtin_desktop";
            p.Name = "Desktop (Steam Default)";
            p.Description = "Valve desktop_neptune.vdf layout with trackball right pad, circular scroll left pad, and keyboard/mouse shortcuts.";
            p.BuiltIn = true;
            ActionSetConfig s = new ActionSetConfig("Desktop");
            s.SetButton(ControlSlot.A, ButtonBinding.Key(0x0D));     // Enter
            s.SetButton(ControlSlot.B, ButtonBinding.Key(0x1B));     // Escape
            s.SetButton(ControlSlot.Y, ButtonBinding.Key(0x20));     // Space
            s.SetButton(ControlSlot.L1, ButtonBinding.Key(0xA2));    // Left Ctrl
            s.SetButton(ControlSlot.R1, ButtonBinding.Key(0xA4));    // Left Alt
            s.SetButton(ControlSlot.Menu, ButtonBinding.Key(0x09));  // Tab
            s.SetButton(ControlSlot.L4, ButtonBinding.Key(0xA0));    // Left Shift
            s.SetButton(ControlSlot.L5, ButtonBinding.Key(0x5B));    // Left Win
            s.SetButton(ControlSlot.R4, ButtonBinding.Key(0x21));    // Page Up
            s.SetButton(ControlSlot.R5, ButtonBinding.Key(0x22));    // Page Down
            s.SetButton(ControlSlot.DpadUp, ButtonBinding.Key(0x26));
            s.SetButton(ControlSlot.DpadDown, ButtonBinding.Key(0x28));
            s.SetButton(ControlSlot.DpadLeft, ButtonBinding.Key(0x25));
            s.SetButton(ControlSlot.DpadRight, ButtonBinding.Key(0x27));
            s.LeftTrigger.AnalogMode = TriggerAnalogMode.Off;
            s.LeftTrigger.SoftThreshold = 0.45;
            s.LeftTrigger.SoftPull = ButtonBinding.Mouse(MouseAction.RightClick);
            s.RightTrigger.AnalogMode = TriggerAnalogMode.Off;
            s.RightTrigger.SoftThreshold = 0.45;
            s.RightTrigger.SoftPull = ButtonBinding.Mouse(MouseAction.LeftClick);
            s.LeftStick.Mode = StickMode.DPad;
            s.LeftStick.DirUp = ButtonBinding.Key(0x26);
            s.LeftStick.DirDown = ButtonBinding.Key(0x28);
            s.LeftStick.DirLeft = ButtonBinding.Key(0x25);
            s.LeftStick.DirRight = ButtonBinding.Key(0x27);
            s.RightStick.Mode = StickMode.AsMouse;
            s.RightStick.MouseSensitivity = 1.0;
            s.LeftPad.Mode = PadMode.ScrollWheel;
            s.LeftPad.ScrollStyle = ScrollMode.Circular;
            s.LeftPad.ScrollCw = ButtonBinding.Mouse(MouseAction.WheelDown);
            s.LeftPad.ScrollCcw = ButtonBinding.Mouse(MouseAction.WheelUp);
            s.LeftPad.ClickAction = ButtonBinding.Mouse(MouseAction.MiddleClick);
            s.LeftPad.Haptic = HapticStrength.Medium;
            s.RightPad.Mode = PadMode.AsMouse;
            s.RightPad.Trackball = true;
            s.RightPad.Friction = FrictionPreset.Medium;
            s.RightPad.Sensitivity = 1.0;
            s.RightPad.ClickAction = ButtonBinding.Mouse(MouseAction.LeftClick);
            s.RightPad.Haptic = HapticStrength.Medium;
            p.ActionSets.Add(s);
            return p;
        }

        public static ControllerProfile CreateUdpGremlin()
        {
            ControllerProfile p = new ControllerProfile();
            p.Id = "builtin_udp_gremlin";
            p.Name = "Xbox 360 + Aux Flight Controller";
            p.Description = "Standard Xbox 360 output plus built-in 8-axis / 64-button Aux Flight Joystick for paddles, trackpads, cap-touch, gyro, STEAM, and QAM (no vJoy required).";
            p.BuiltIn = true;
            ActionSetConfig s = new ActionSetConfig("Default");
            PopulateStandardXbox(s);
            s.SetButton(ControlSlot.L4, ButtonBinding.Aux(1));
            s.SetButton(ControlSlot.R4, ButtonBinding.Aux(2));
            s.SetButton(ControlSlot.L5, ButtonBinding.Aux(3));
            s.SetButton(ControlSlot.R5, ButtonBinding.Aux(4));
            s.SetButton(ControlSlot.LeftGripTouch, ButtonBinding.Aux(11));
            s.SetButton(ControlSlot.RightGripTouch, ButtonBinding.Aux(12));
            s.SetButton(ControlSlot.Steam, ButtonBinding.Aux(13));
            s.SetButton(ControlSlot.Qam, ButtonBinding.Aux(14));
            s.LeftStick.TouchAction = ButtonBinding.Aux(9);
            s.RightStick.TouchAction = ButtonBinding.Aux(10);
            s.LeftPad.Mode = PadMode.AuxJoystick;
            s.LeftPad.AuxStyle = AuxPadStyle.SpringCenter;
            s.LeftPad.AuxAxisX = AuxAxisId.X;
            s.LeftPad.AuxAxisY = AuxAxisId.Y;
            s.LeftPad.ClickAction = ButtonBinding.Aux(5);
            s.RightPad.Mode = PadMode.AuxJoystick;
            s.RightPad.AuxStyle = AuxPadStyle.SpringCenter;
            s.RightPad.AuxAxisX = AuxAxisId.Z;
            s.RightPad.AuxAxisY = AuxAxisId.Rx;
            s.RightPad.ClickAction = ButtonBinding.Aux(6);
            s.Gyro.Mode = GyroMode.AuxJoystick;
            s.Gyro.Activation = GyroActivation.RightPadTouch;
            s.Gyro.AuxAxisX = AuxAxisId.Rz;
            s.Gyro.AuxAxisY = AuxAxisId.Ry;
            p.ActionSets.Add(s);
            return p;
        }

        private static ControllerProfile _defaultSteamOpenAuxSc;
        private static ControllerProfile _defaultSteamOpenAuxDeck;

        public static ControllerProfile GetDefaultSteamOpenAuxProfile(bool isDeck)
        {
            if (isDeck && _defaultSteamOpenAuxDeck != null) return _defaultSteamOpenAuxDeck;
            if (!isDeck && _defaultSteamOpenAuxSc != null) return _defaultSteamOpenAuxSc;

            ControllerProfile p = new ControllerProfile();
            p.Id = isDeck ? "internal_steam_aux_deck" : "internal_steam_aux_sc";
            p.Name = "Steam Open Aux Passthrough";
            p.ControllerType = isDeck ? ControllerTypes.TypeSteamDeck : ControllerTypes.TypeSteamController;
            p.BuiltIn = true;
            ActionSetConfig s = new ActionSetConfig("Default");
            s.SetButton(ControlSlot.L4, ButtonBinding.Aux(1));
            s.SetButton(ControlSlot.R4, ButtonBinding.Aux(2));
            s.SetButton(ControlSlot.L5, ButtonBinding.Aux(3));
            s.SetButton(ControlSlot.R5, ButtonBinding.Aux(4));
            if (!isDeck)
            {
                s.SetButton(ControlSlot.LeftGripTouch, ButtonBinding.Aux(11));
                s.SetButton(ControlSlot.RightGripTouch, ButtonBinding.Aux(12));
            }
            s.LeftStick.TouchAction = ButtonBinding.Aux(9);
            s.RightStick.TouchAction = ButtonBinding.Aux(10);
            s.LeftPad.Mode = PadMode.AuxJoystick;
            s.LeftPad.AuxStyle = AuxPadStyle.SpringCenter;
            s.LeftPad.AuxAxisX = AuxAxisId.X;
            s.LeftPad.AuxAxisY = AuxAxisId.Y;
            s.LeftPad.ClickAction = ButtonBinding.Aux(5);
            s.RightPad.Mode = PadMode.AuxJoystick;
            s.RightPad.AuxStyle = AuxPadStyle.SpringCenter;
            s.RightPad.AuxAxisX = AuxAxisId.Z;
            s.RightPad.AuxAxisY = AuxAxisId.Rx;
            s.RightPad.ClickAction = ButtonBinding.Aux(6);
            s.Gyro.Mode = GyroMode.Off;
            p.ActionSets.Add(s);

            if (isDeck) _defaultSteamOpenAuxDeck = p;
            else _defaultSteamOpenAuxSc = p;
            return p;
        }

        public static ControllerProfile CreateDeckDefaultXbox()
        {
            ControllerProfile p = CreateDefaultXbox().CloneForType("builtin_deck_default", "Default Xbox 360 (Steam Deck)", ControllerTypes.TypeSteamDeck);
            p.Description = "Clean Xbox 360 layout for Steam Deck. Back grips, trackpads, and gyro unbound.";
            p.BuiltIn = true;
            return p;
        }

        public static ControllerProfile CreateDeckFpsGyro()
        {
            ControllerProfile p = CreateFpsGyro().CloneForType("builtin_deck_fps_gyro", "FPS (Paddles + Gyro Mouse — Deck)", ControllerTypes.TypeSteamDeck);
            p.Description = "Xbox 360 base for Steam Deck with L4/R4/L5/R5 paddles, Right Pad trackball mouse, and Gyro aim.";
            p.BuiltIn = true;
            return p;
        }

        public static ControllerProfile CreateDeckDesktop()
        {
            ControllerProfile p = CreateDesktop().CloneForType("builtin_deck_desktop", "Desktop (Steam Deck Default)", ControllerTypes.TypeSteamDeck);
            p.Description = "Valve Steam Deck desktop layout with trackball right pad, circular scroll left pad, and keyboard/mouse shortcuts.";
            p.BuiltIn = true;
            return p;
        }

        public static ControllerProfile CreateDeckUdpGremlin()
        {
            ControllerProfile p = CreateUdpGremlin().CloneForType("builtin_deck_udp_gremlin", "Xbox 360 + Aux Flight Controller (Steam Deck)", ControllerTypes.TypeSteamDeck);
            p.Description = "Standard Xbox 360 output on Steam Deck plus built-in 8-axis / 64-button Aux Flight Joystick (no vJoy required).";
            p.BuiltIn = true;
            return p;
        }
    }

    internal static class ProfileCodec
    {
        public static VdfNode ToVdf(ControllerProfile p)
        {
            VdfNode root = VdfNode.MakeBlock("sc_xinput_profile");
            root.Add("version", "1");
            root.Add("id", p.Id ?? "");
            root.Add("name", p.Name ?? "");
            root.Add("description", p.Description ?? "");
            root.Add("app_exe", p.AppExe ?? "");
            root.Add("imported_source", p.ImportedSource ?? "");
            root.Add("controller_type", ControllerTypes.Normalize(p.ControllerType));
            VdfNode sets = VdfNode.MakeBlock("action_sets");
            for (int i = 0; i < p.ActionSets.Count; i++)
                sets.Children.Add(ActionSetToVdf(p.ActionSets[i]));
            root.Children.Add(sets);
            return root;
        }

        private static VdfNode ActionSetToVdf(ActionSetConfig s)
        {
            VdfNode n = VdfNode.MakeBlock("set");
            n.Add("name", s.Name ?? "Default");
            n.Add("dpad_udp", s.DpadUdpOverride ? "1" : "0");
            n.Add("dpad_overlap", s.DpadOverlap8Way ? "1" : "0");

            VdfNode btns = VdfNode.MakeBlock("buttons");
            foreach (KeyValuePair<ControlSlot, ButtonBinding> kv in s.Buttons)
            {
                if (kv.Value.Activators.Count == 1 && kv.Value.Primary.Target.Kind == OutputKind.None)
                    continue;
                btns.Children.Add(BindingToVdf(kv.Key.ToString(), kv.Value));
            }
            n.Children.Add(btns);
            n.Children.Add(TriggerToVdf("left_trigger", s.LeftTrigger));
            n.Children.Add(TriggerToVdf("right_trigger", s.RightTrigger));
            n.Children.Add(StickToVdf("left_stick", s.LeftStick));
            n.Children.Add(StickToVdf("right_stick", s.RightStick));
            n.Children.Add(PadToVdf("left_pad", s.LeftPad));
            n.Children.Add(PadToVdf("right_pad", s.RightPad));
            n.Children.Add(GyroToVdf("gyro", s.Gyro));
            return n;
        }

        private static VdfNode BindingToVdf(string key, ButtonBinding b)
        {
            VdfNode n = VdfNode.MakeBlock(key);
            for (int i = 0; i < b.Activators.Count; i++)
            {
                ActivatorEntry a = b.Activators[i];
                VdfNode an = VdfNode.MakeBlock("act");
                an.Add("kind", a.Kind.ToString());
                an.Add("ms", a.HoldOrWindowMs.ToString(CultureInfo.InvariantCulture));
                an.Add("toggle", a.Toggle ? "1" : "0");
                an.Add("turbo", a.Turbo ? "1" : "0");
                an.Add("turbo_ms", a.TurboRateMs.ToString(CultureInfo.InvariantCulture));
                an.Add("interrupt", a.Interruptible ? "1" : "0");
                an.Add("haptic", a.Haptic.ToString());
                an.Add("out_kind", a.Target.Kind.ToString());
                an.Add("gp", a.Target.Gamepad.ToString());
                an.Add("vk", a.Target.KeyVk.ToString(CultureInfo.InvariantCulture));
                an.Add("ctrl", a.Target.KeyCtrl ? "1" : "0");
                an.Add("shift", a.Target.KeyShift ? "1" : "0");
                an.Add("alt", a.Target.KeyAlt ? "1" : "0");
                an.Add("win", a.Target.KeyWin ? "1" : "0");
                an.Add("mouse", a.Target.Mouse.ToString());
                an.Add("set_name", a.Target.ActionSetName ?? "");
                an.Add("set_hold", a.Target.ActionSetHold ? "1" : "0");
                an.Add("aux_btn", a.Target.AuxButton.ToString(CultureInfo.InvariantCulture));
                n.Children.Add(an);
            }
            return n;
        }

        private static VdfNode TriggerToVdf(string key, TriggerConfig t)
        {
            VdfNode n = VdfNode.MakeBlock(key);
            n.Add("analog", t.AnalogMode.ToString());
            n.Add("soft_thr", t.SoftThreshold.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("thr_style", t.ThresholdStyle.ToString());
            n.Add("full_style", t.FullPullStyle.ToString());
            n.Add("haptic", t.Haptic.ToString());
            n.Add("aux_ax", t.AuxAxis.ToString());
            n.Children.Add(BindingToVdf("soft_pull", t.SoftPull));
            n.Children.Add(BindingToVdf("full_pull", t.FullPull));
            return n;
        }

        private static VdfNode StickToVdf(string key, StickConfig s)
        {
            VdfNode n = VdfNode.MakeBlock(key);
            n.Add("mode", s.Mode.ToString());
            n.Add("out_rs", s.OutputRightStick ? "1" : "0");
            n.Add("dz_shape", s.DeadzoneShape.ToString());
            n.Add("inner_dz", s.InnerDeadzone.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("outer_dz", s.OuterDeadzone.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("curve", s.Curve.ToString());
            n.Add("inv_x", s.InvertX ? "1" : "0");
            n.Add("inv_y", s.InvertY ? "1" : "0");
            n.Add("mouse_sens", s.MouseSensitivity.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("overlap", s.Overlap8Way ? "1" : "0");
            n.Add("outer_r", s.OuterRingRadius.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("haptic", s.Haptic.ToString());
            n.Add("aux_ax_x", s.AuxAxisX.ToString());
            n.Add("aux_ax_y", s.AuxAxisY.ToString());
            n.Children.Add(BindingToVdf("dir_u", s.DirUp));
            n.Children.Add(BindingToVdf("dir_d", s.DirDown));
            n.Children.Add(BindingToVdf("dir_l", s.DirLeft));
            n.Children.Add(BindingToVdf("dir_r", s.DirRight));
            n.Children.Add(BindingToVdf("outer", s.OuterRingBinding));
            n.Children.Add(BindingToVdf("click", s.ClickAction));
            n.Children.Add(BindingToVdf("touch", s.TouchAction));
            return n;
        }

        private static VdfNode PadToVdf(string key, TrackpadConfig p)
        {
            VdfNode n = VdfNode.MakeBlock(key);
            n.Add("mode", p.Mode.ToString());
            n.Add("out_rs", p.OutputRightStick ? "1" : "0");
            n.Add("trackball", p.Trackball ? "1" : "0");
            n.Add("friction", p.Friction.ToString());
            n.Add("sens", p.Sensitivity.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("rot", p.RotationDeg.ToString("0.0", CultureInfo.InvariantCulture));
            n.Add("req_click", p.RequiresClick ? "1" : "0");
            n.Add("overlap", p.Overlap8Way ? "1" : "0");
            n.Add("dz", p.Deadzone.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("scroll_style", p.ScrollStyle.ToString());
            n.Add("scroll_sens", p.ScrollSensitivity.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("haptic", p.Haptic.ToString());
            n.Add("aux_style", p.AuxStyle.ToString());
            n.Add("aux_ax_x", p.AuxAxisX.ToString());
            n.Add("aux_ax_y", p.AuxAxisY.ToString());
            n.Add("aux_force_ax", p.AuxForceAxis.ToString());
            n.Add("aux_center", p.AuxClickCenters ? "1" : "0");
            n.Add("aux_grid_btn", p.AuxGridStartButton.ToString(CultureInfo.InvariantCulture));
            n.Children.Add(BindingToVdf("click", p.ClickAction));
            n.Children.Add(BindingToVdf("touch", p.TouchAction));
            n.Children.Add(BindingToVdf("dtap", p.DoubleTapAction));
            n.Children.Add(BindingToVdf("dir_u", p.DirUp));
            n.Children.Add(BindingToVdf("dir_d", p.DirDown));
            n.Children.Add(BindingToVdf("dir_l", p.DirLeft));
            n.Children.Add(BindingToVdf("dir_r", p.DirRight));
            n.Children.Add(BindingToVdf("scr_cw", p.ScrollCw));
            n.Children.Add(BindingToVdf("scr_ccw", p.ScrollCcw));
            return n;
        }

        private static VdfNode GyroToVdf(string key, GyroConfig g)
        {
            VdfNode n = VdfNode.MakeBlock(key);
            n.Add("mode", g.Mode.ToString());
            n.Add("act", g.Activation.ToString());
            n.Add("act_style", g.ActivationStyle.ToString());
            n.Add("sens", g.Sensitivity.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("vscale", g.VerticalScale.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("steer", g.SteerAxis.ToString());
            n.Add("inv_x", g.InvertX ? "1" : "0");
            n.Add("inv_y", g.InvertY ? "1" : "0");
            n.Add("damp", g.TriggerDampening.ToString("0.000", CultureInfo.InvariantCulture));
            n.Add("dz", g.DeadzoneDps.ToString("0.00", CultureInfo.InvariantCulture));
            n.Add("haptic", g.Haptic.ToString());
            n.Add("aux_ax_x", g.AuxAxisX.ToString());
            n.Add("aux_ax_y", g.AuxAxisY.ToString());
            return n;
        }

        public static ControllerProfile FromVdf(VdfNode root)
        {
            if (root == null) return null;
            VdfNode pNode = root.IsBlock && root.Key.Equals("sc_xinput_profile", StringComparison.OrdinalIgnoreCase)
                ? root
                : root.Get("sc_xinput_profile");
            if (pNode == null) return null;

            ControllerProfile p = new ControllerProfile();
            p.Id = pNode.GetString("id", Guid.NewGuid().ToString("N").Substring(0, 12));
            p.Name = pNode.GetString("name", "Imported Profile");
            p.Description = pNode.GetString("description", "");
            p.AppExe = pNode.GetString("app_exe", "");
            p.ImportedSource = pNode.GetString("imported_source", "");
            p.ControllerType = ControllerTypes.Normalize(pNode.GetString("controller_type", ControllerTypes.TypeSteamController));
            p.BuiltIn = false;

            VdfNode sets = pNode.Get("action_sets");
            if (sets != null)
            {
                List<VdfNode> list = sets.GetAll("set");
                for (int i = 0; i < list.Count; i++)
                    p.ActionSets.Add(ActionSetFromVdf(list[i]));
            }
            if (p.ActionSets.Count == 0) p.ActionSets.Add(new ActionSetConfig("Default"));
            return p;
        }

        private static T ParseEnum<T>(string s, T def) where T : struct
        {
            T res;
            if (!string.IsNullOrEmpty(s) && Enum.TryParse(s, true, out res)) return res;
            return def;
        }

        private static ActionSetConfig ActionSetFromVdf(VdfNode n)
        {
            ActionSetConfig s = new ActionSetConfig(n.GetString("name", "Default"));
            s.DpadUdpOverride = n.GetInt("dpad_udp", 0) != 0;
            s.DpadOverlap8Way = n.GetInt("dpad_overlap", 1) != 0;
            VdfNode btns = n.Get("buttons");
            if (btns != null)
            {
                for (int i = 0; i < btns.Children.Count; i++)
                {
                    VdfNode cn = btns.Children[i];
                    ControlSlot slot;
                    if (Enum.TryParse(cn.Key, true, out slot))
                        s.SetButton(slot, BindingFromVdf(cn));
                }
            }
            s.LeftTrigger = TriggerFromVdf(n.Get("left_trigger"), TriggerAnalogMode.LeftTrigger);
            s.RightTrigger = TriggerFromVdf(n.Get("right_trigger"), TriggerAnalogMode.RightTrigger);
            s.LeftStick = StickFromVdf(n.Get("left_stick"), false);
            s.RightStick = StickFromVdf(n.Get("right_stick"), true);
            s.LeftPad = PadFromVdf(n.Get("left_pad"), false);
            s.RightPad = PadFromVdf(n.Get("right_pad"), true);
            s.Gyro = GyroFromVdf(n.Get("gyro"));
            return s;
        }

        private static ButtonBinding BindingFromVdf(VdfNode n)
        {
            ButtonBinding b = new ButtonBinding();
            if (n == null) return b;
            List<VdfNode> acts = n.GetAll("act");
            if (acts.Count > 0) b.Activators.Clear();
            for (int i = 0; i < acts.Count; i++)
            {
                VdfNode an = acts[i];
                ActivatorEntry a = new ActivatorEntry();
                a.Kind = ParseEnum(an.GetString("kind", ""), ActivatorKind.Regular);
                a.HoldOrWindowMs = an.GetInt("ms", 325);
                a.Toggle = an.GetInt("toggle", 0) != 0;
                a.Turbo = an.GetInt("turbo", 0) != 0;
                a.TurboRateMs = Math.Max(20, an.GetInt("turbo_ms", 80));
                a.Interruptible = an.GetInt("interrupt", 0) != 0;
                a.Haptic = ParseEnum(an.GetString("haptic", ""), HapticStrength.Off);
                a.Target.Kind = ParseEnum(an.GetString("out_kind", ""), OutputKind.None);
                a.Target.Gamepad = ParseEnum(an.GetString("gp", ""), GamepadButton.None);
                a.Target.KeyVk = (ushort)Math.Max(0, Math.Min(65535, an.GetInt("vk", 0)));
                a.Target.KeyCtrl = an.GetInt("ctrl", 0) != 0;
                a.Target.KeyShift = an.GetInt("shift", 0) != 0;
                a.Target.KeyAlt = an.GetInt("alt", 0) != 0;
                a.Target.KeyWin = an.GetInt("win", 0) != 0;
                a.Target.Mouse = ParseEnum(an.GetString("mouse", ""), MouseAction.None);
                a.Target.ActionSetName = an.GetString("set_name", "");
                a.Target.ActionSetHold = an.GetInt("set_hold", 0) != 0;
                a.Target.AuxButton = Math.Max(0, Math.Min(64, an.GetInt("aux_btn", 0)));
                b.Activators.Add(a);
            }
            if (b.Activators.Count == 0) b.Activators.Add(new ActivatorEntry());
            return b;
        }

        private static TriggerConfig TriggerFromVdf(VdfNode n, TriggerAnalogMode defMode)
        {
            TriggerConfig t = new TriggerConfig { AnalogMode = defMode };
            if (n == null) return t;
            t.AnalogMode = ParseEnum(n.GetString("analog", ""), defMode);
            t.SoftThreshold = Math.Max(0.05, Math.Min(0.95, n.GetDouble("soft_thr", 0.45)));
            t.ThresholdStyle = ParseEnum(n.GetString("thr_style", ""), TriggerThresholdStyle.Simple);
            t.FullPullStyle = ParseEnum(n.GetString("full_style", ""), TriggerFullPullStyle.HipFire);
            t.Haptic = ParseEnum(n.GetString("haptic", ""), HapticStrength.Off);
            t.AuxAxis = ParseEnum(n.GetString("aux_ax", ""), defMode == TriggerAnalogMode.RightTrigger ? AuxAxisId.Dial : AuxAxisId.Slider);
            t.SoftPull = BindingFromVdf(n.Get("soft_pull"));
            t.FullPull = BindingFromVdf(n.Get("full_pull"));
            return t;
        }

        private static StickConfig StickFromVdf(VdfNode n, bool defRight)
        {
            StickConfig s = new StickConfig { OutputRightStick = defRight };
            if (n == null) return s;
            s.Mode = ParseEnum(n.GetString("mode", ""), StickMode.JoystickMove);
            s.OutputRightStick = n.GetInt("out_rs", defRight ? 1 : 0) != 0;
            s.DeadzoneShape = ParseEnum(n.GetString("dz_shape", ""), DeadzoneShape.Circle);
            s.InnerDeadzone = Math.Max(0.0, Math.Min(0.45, n.GetDouble("inner_dz", 0.12)));
            s.OuterDeadzone = Math.Max(0.55, Math.Min(1.0, n.GetDouble("outer_dz", 0.95)));
            s.Curve = ParseEnum(n.GetString("curve", ""), ResponseCurve.Linear);
            s.InvertX = n.GetInt("inv_x", 0) != 0;
            s.InvertY = n.GetInt("inv_y", 0) != 0;
            s.MouseSensitivity = Math.Max(0.2, Math.Min(3.0, n.GetDouble("mouse_sens", 1.0)));
            s.Overlap8Way = n.GetInt("overlap", 1) != 0;
            s.OuterRingRadius = Math.Max(0.4, Math.Min(1.0, n.GetDouble("outer_r", 0.85)));
            s.Haptic = ParseEnum(n.GetString("haptic", ""), HapticStrength.Off);
            s.AuxAxisX = ParseEnum(n.GetString("aux_ax_x", ""), defRight ? AuxAxisId.Z : AuxAxisId.X);
            s.AuxAxisY = ParseEnum(n.GetString("aux_ax_y", ""), defRight ? AuxAxisId.Rx : AuxAxisId.Y);
            s.DirUp = BindingFromVdf(n.Get("dir_u"));
            s.DirDown = BindingFromVdf(n.Get("dir_d"));
            s.DirLeft = BindingFromVdf(n.Get("dir_l"));
            s.DirRight = BindingFromVdf(n.Get("dir_r"));
            s.OuterRingBinding = BindingFromVdf(n.Get("outer"));
            s.ClickAction = BindingFromVdf(n.Get("click"));
            s.TouchAction = BindingFromVdf(n.Get("touch"));
            return s;
        }

        private static TrackpadConfig PadFromVdf(VdfNode n, bool defRight)
        {
            TrackpadConfig p = new TrackpadConfig { OutputRightStick = defRight };
            if (n == null) return p;
            p.Mode = ParseEnum(n.GetString("mode", ""), PadMode.Disabled);
            p.OutputRightStick = n.GetInt("out_rs", defRight ? 1 : 0) != 0;
            p.Trackball = n.GetInt("trackball", 1) != 0;
            p.Friction = ParseEnum(n.GetString("friction", ""), FrictionPreset.Medium);
            p.Sensitivity = Math.Max(0.2, Math.Min(3.0, n.GetDouble("sens", 1.0)));
            p.RotationDeg = Math.Max(-45.0, Math.Min(45.0, n.GetDouble("rot", 0.0)));
            p.RequiresClick = n.GetInt("req_click", 0) != 0;
            p.Overlap8Way = n.GetInt("overlap", 1) != 0;
            p.Deadzone = Math.Max(0.0, Math.Min(0.5, n.GetDouble("dz", 0.18)));
            p.ScrollStyle = ParseEnum(n.GetString("scroll_style", ""), ScrollMode.Circular);
            p.ScrollSensitivity = Math.Max(0.2, Math.Min(3.0, n.GetDouble("scroll_sens", 1.0)));
            p.Haptic = ParseEnum(n.GetString("haptic", ""), HapticStrength.Medium);
            p.AuxStyle = ParseEnum(n.GetString("aux_style", ""), AuxPadStyle.SpringCenter);
            p.AuxAxisX = ParseEnum(n.GetString("aux_ax_x", ""), defRight ? AuxAxisId.Z : AuxAxisId.X);
            p.AuxAxisY = ParseEnum(n.GetString("aux_ax_y", ""), defRight ? AuxAxisId.Rx : AuxAxisId.Y);
            p.AuxForceAxis = ParseEnum(n.GetString("aux_force_ax", ""), AuxAxisId.None);
            p.AuxClickCenters = n.GetInt("aux_center", 1) != 0;
            p.AuxGridStartButton = Math.Max(1, Math.Min(56, n.GetInt("aux_grid_btn", defRight ? 26 : 17)));
            p.ClickAction = BindingFromVdf(n.Get("click"));
            p.TouchAction = BindingFromVdf(n.Get("touch"));
            p.DoubleTapAction = BindingFromVdf(n.Get("dtap"));
            p.DirUp = BindingFromVdf(n.Get("dir_u"));
            p.DirDown = BindingFromVdf(n.Get("dir_d"));
            p.DirLeft = BindingFromVdf(n.Get("dir_l"));
            p.DirRight = BindingFromVdf(n.Get("dir_r"));
            p.ScrollCw = BindingFromVdf(n.Get("scr_cw"));
            p.ScrollCcw = BindingFromVdf(n.Get("scr_ccw"));
            return p;
        }

        private static GyroConfig GyroFromVdf(VdfNode n)
        {
            GyroConfig g = new GyroConfig();
            if (n == null) return g;
            g.Mode = ParseEnum(n.GetString("mode", ""), GyroMode.Off);
            g.Activation = ParseEnum(n.GetString("act", ""), GyroActivation.RightPadTouch);
            g.ActivationStyle = ParseEnum(n.GetString("act_style", ""), GyroActivationStyle.HoldToEnable);
            g.Sensitivity = Math.Max(0.1, Math.Min(5.0, n.GetDouble("sens", 1.0)));
            g.VerticalScale = Math.Max(0.1, Math.Min(2.0, n.GetDouble("vscale", 0.75)));
            g.SteerAxis = ParseEnum(n.GetString("steer", ""), GyroSteerAxis.Yaw);
            g.InvertX = n.GetInt("inv_x", 0) != 0;
            g.InvertY = n.GetInt("inv_y", 0) != 0;
            g.TriggerDampening = Math.Max(0.0, Math.Min(0.9, n.GetDouble("damp", 0.0)));
            g.DeadzoneDps = Math.Max(0.0, Math.Min(15.0, n.GetDouble("dz", 1.5)));
            g.Haptic = ParseEnum(n.GetString("haptic", ""), HapticStrength.Off);
            g.AuxAxisX = ParseEnum(n.GetString("aux_ax_x", ""), AuxAxisId.Rz);
            g.AuxAxisY = ParseEnum(n.GetString("aux_ax_y", ""), AuxAxisId.Ry);
            return g;
        }
    }

    internal sealed class ProfileStore
    {
        private readonly string _dir;
        private readonly object _lock = new object();
        private readonly List<ControllerProfile> _profiles = new List<ControllerProfile>();

        public string ProfilesDir { get { return _dir; } }
        public string SteamDesktopPath { get; private set; }
        public DateTime SteamDesktopWriteUtc { get; private set; }
        public string SteamDeckDesktopPath { get; private set; }
        public DateTime SteamDeckDesktopWriteUtc { get; private set; }

        public ProfileStore()
        {
            SteamDesktopPath = "";
            SteamDesktopWriteUtc = DateTime.MinValue;
            SteamDeckDesktopPath = "";
            SteamDeckDesktopWriteUtc = DateTime.MinValue;
            _dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SteamControllerXInput",
                "profiles");
            try { Directory.CreateDirectory(_dir); } catch { }
            Reload();
        }

        private ControllerProfile LoadSteamDesktopProfile(string controllerType)
        {
            string normType = ControllerTypes.Normalize(controllerType);
            bool isDeck = normType == ControllerTypes.TypeSteamDeck;
            string id = isDeck ? "builtin_deck_desktop" : "builtin_steam_desktop";
            string name = isDeck ? "Steam Desktop (Steam Deck)" : "Steam Desktop Configuration";
            try
            {
                string path = SteamDiscovery.FindSteamDesktopConfigPath(normType);
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    SteamImportResult res = SteamVdfImporter.ImportFile(path);
                    ControllerProfile p = res.Profile;
                    p.Id = id;
                    p.Name = name;
                    p.ControllerType = normType;
                    if (isDeck)
                    {
                        for (int i = 0; i < p.ActionSets.Count; i++)
                        {
                            p.ActionSets[i].Buttons.Remove(ControlSlot.LeftGripTouch);
                            p.ActionSets[i].Buttons.Remove(ControlSlot.RightGripTouch);
                        }
                    }
                    p.Description = "Synced live from Steam (" + Path.GetFileName(path) + ") — Desktop & Gamepad Action Sets.";
                    p.ImportedSource = path;
                    p.BuiltIn = true;
                    if (isDeck)
                    {
                        SteamDeckDesktopPath = path;
                        SteamDeckDesktopWriteUtc = File.GetLastWriteTimeUtc(path);
                    }
                    else
                    {
                        SteamDesktopPath = path;
                        SteamDesktopWriteUtc = File.GetLastWriteTimeUtc(path);
                    }
                    return p;
                }
            }
            catch { }
            ControllerProfile fb = isDeck ? ProfilePresets.CreateDeckDesktop() : ProfilePresets.CreateDesktop();
            fb.Id = id;
            fb.Name = name;
            fb.ControllerType = normType;
            if (isDeck) { SteamDeckDesktopPath = ""; SteamDeckDesktopWriteUtc = DateTime.MinValue; }
            else { SteamDesktopPath = ""; SteamDesktopWriteUtc = DateTime.MinValue; }
            return fb;
        }

        public bool ReloadSteamDesktopIfChanged(bool force)
        {
            bool changed = false;
            changed |= ReloadSingleDesktop(ControllerTypes.TypeSteamController, force);
            changed |= ReloadSingleDesktop(ControllerTypes.TypeSteamDeck, force);
            return changed;
        }

        private bool ReloadSingleDesktop(string controllerType, bool force)
        {
            bool isDeck = controllerType == ControllerTypes.TypeSteamDeck;
            string id = isDeck ? "builtin_deck_desktop" : "builtin_steam_desktop";
            string prevPath = isDeck ? SteamDeckDesktopPath : SteamDesktopPath;
            DateTime prevWt = isDeck ? SteamDeckDesktopWriteUtc : SteamDesktopWriteUtc;
            try
            {
                string path = SteamDiscovery.FindSteamDesktopConfigPath(controllerType);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                DateTime wt = File.GetLastWriteTimeUtc(path);
                if (!force && string.Equals(path, prevPath, StringComparison.OrdinalIgnoreCase) && wt == prevWt)
                    return false;
                ControllerProfile updated = LoadSteamDesktopProfile(controllerType);
                lock (_lock)
                {
                    for (int i = 0; i < _profiles.Count; i++)
                    {
                        if (string.Equals(_profiles[i].Id, id, StringComparison.OrdinalIgnoreCase))
                        {
                            _profiles[i] = updated;
                            return true;
                        }
                    }
                    _profiles.Insert(0, updated);
                }
                return true;
            }
            catch { return false; }
        }

        public void Reload()
        {
            ControllerProfile steamDesk = LoadSteamDesktopProfile(ControllerTypes.TypeSteamController);
            ControllerProfile deckDesk = LoadSteamDesktopProfile(ControllerTypes.TypeSteamDeck);
            lock (_lock)
            {
                _profiles.Clear();
                _profiles.Add(steamDesk);
                _profiles.Add(ProfilePresets.CreateDefaultXbox());
                _profiles.Add(ProfilePresets.CreateFpsGyro());
                _profiles.Add(ProfilePresets.CreateUdpGremlin());
                _profiles.Add(deckDesk);
                _profiles.Add(ProfilePresets.CreateDeckDefaultXbox());
                _profiles.Add(ProfilePresets.CreateDeckFpsGyro());
                _profiles.Add(ProfilePresets.CreateDeckUdpGremlin());

                try
                {
                    if (Directory.Exists(_dir))
                    {
                        string[] files = Directory.GetFiles(_dir, "*.vdf");
                        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < files.Length; i++)
                        {
                            try
                            {
                                VdfNode node = VdfCodec.Parse(File.ReadAllText(files[i], Encoding.UTF8));
                                ControllerProfile p = ProfileCodec.FromVdf(node);
                                if (p != null && !string.IsNullOrEmpty(p.Id))
                                {
                                    // Avoid colliding with built-in IDs
                                    if (p.Id.StartsWith("builtin_", StringComparison.OrdinalIgnoreCase))
                                        p.Id = "user_" + p.Id;
                                    _profiles.Add(p);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
        }

        public ControllerProfile[] ListAll()
        {
            lock (_lock) { return _profiles.ToArray(); }
        }

        public ControllerProfile[] ListForType(string controllerType)
        {
            string norm = ControllerTypes.Normalize(controllerType);
            lock (_lock)
            {
                List<ControllerProfile> res = new List<ControllerProfile>();
                for (int i = 0; i < _profiles.Count; i++)
                {
                    string pt = ControllerTypes.Normalize(_profiles[i].ControllerType);
                    if (pt == norm || pt == ControllerTypes.TypeAny)
                        res.Add(_profiles[i]);
                }
                return res.ToArray();
            }
        }

        public ControllerProfile GetById(string id)
        {
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(id))
                {
                    for (int i = 0; i < _profiles.Count; i++)
                        if (string.Equals(_profiles[i].Id, id, StringComparison.OrdinalIgnoreCase))
                            return _profiles[i];
                }
                return _profiles[0];
            }
        }

        public ControllerProfile GetDesktopProfile()
        {
            return GetDesktopProfile(ControllerTypes.TypeSteamController);
        }

        public ControllerProfile GetDesktopProfile(string controllerType)
        {
            string norm = ControllerTypes.Normalize(controllerType);
            return GetById(norm == ControllerTypes.TypeSteamDeck ? "builtin_deck_desktop" : "builtin_steam_desktop");
        }

        public ControllerProfile GetDefaultProfileForType(string controllerType)
        {
            return GetDesktopProfile(controllerType);
        }

        public ControllerProfile FindByAppExe(string exeName)
        {
            return FindByAppExe(exeName, ControllerTypes.TypeSteamController);
        }

        public ControllerProfile FindByAppExe(string exeName, string controllerType)
        {
            if (string.IsNullOrEmpty(exeName)) return null;
            string norm = ControllerTypes.Normalize(controllerType);
            lock (_lock)
            {
                ControllerProfile anyMatch = null;
                for (int i = 0; i < _profiles.Count; i++)
                {
                    ControllerProfile p = _profiles[i];
                    if (string.IsNullOrEmpty(p.AppExe)) continue;
                    string pt = ControllerTypes.Normalize(p.ControllerType);
                    if (pt != norm && pt != ControllerTypes.TypeAny) continue;
                    string[] parts = p.AppExe.Split(new char[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int j = 0; j < parts.Length; j++)
                    {
                        string pat = Path.GetFileName(parts[j].Trim());
                        if (string.Equals(pat, exeName, StringComparison.OrdinalIgnoreCase))
                        {
                            if (pt == norm) return p;
                            if (anyMatch == null) anyMatch = p;
                        }
                    }
                }
                return anyMatch;
            }
        }

        public string MakeSafeId(string baseName)
        {
            StringBuilder sb = new StringBuilder();
            string src = string.IsNullOrEmpty(baseName) ? "profile" : baseName.ToLowerInvariant();
            for (int i = 0; i < src.Length; i++)
            {
                char ch = src[i];
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) sb.Append(ch);
                else if (ch == ' ' || ch == '-' || ch == '_') sb.Append('_');
            }
            string stem = sb.ToString().Trim('_');
            if (stem.Length == 0) stem = "profile";
            if (stem.Length > 28) stem = stem.Substring(0, 28);
            string id = stem;
            int n = 2;
            while (IdExists(id)) { id = stem + "_" + n; n++; }
            return id;
        }

        private bool IdExists(string id)
        {
            lock (_lock)
            {
                for (int i = 0; i < _profiles.Count; i++)
                    if (string.Equals(_profiles[i].Id, id, StringComparison.OrdinalIgnoreCase))
                        return true;
                return false;
            }
        }

        public void SaveProfile(ControllerProfile p)
        {
            if (p == null || p.BuiltIn) return;
            lock (_lock)
            {
                if (string.IsNullOrEmpty(p.Id)) p.Id = MakeSafeId(p.Name);
                try { Directory.CreateDirectory(_dir); } catch { }
                string path = Path.Combine(_dir, p.Id + ".vdf");
                File.WriteAllText(path, VdfCodec.Write(ProfileCodec.ToVdf(p)), Encoding.UTF8);

                bool found = false;
                for (int i = 0; i < _profiles.Count; i++)
                {
                    if (string.Equals(_profiles[i].Id, p.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        _profiles[i] = p;
                        found = true;
                        break;
                    }
                }
                if (!found) _profiles.Add(p);
            }
        }

        public bool DeleteProfile(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            lock (_lock)
            {
                for (int i = 0; i < _profiles.Count; i++)
                {
                    if (string.Equals(_profiles[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_profiles[i].BuiltIn) return false;
                        string path = Path.Combine(_dir, _profiles[i].Id + ".vdf");
                        try { if (File.Exists(path)) File.Delete(path); } catch { }
                        _profiles.RemoveAt(i);
                        return true;
                    }
                }
                return false;
            }
        }
    }
}
