using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SCXInputBridge
{
    // Minimal C# 5.0 JSON parser & serializer (zero external dependencies)
    internal static class MiniJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int idx = 0;
            return ParseValue(json, ref idx);
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') i++;
                else break;
            }
        }

        private static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't' && i + 3 < s.Length && s.Substring(i, 4) == "true") { i += 4; return true; }
            if (c == 'f' && i + 4 < s.Length && s.Substring(i, 5) == "false") { i += 5; return false; }
            if (c == 'n' && i + 3 < s.Length && s.Substring(i, 4) == "null") { i += 4; return null; }
            return ParseNumber(s, ref i);
        }

        private static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            i++; // '{'
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return dict; }
            while (i < s.Length)
            {
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != '"') break;
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') break;
                i++;
                object val = ParseValue(s, ref i);
                dict[key] = val;
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; break; }
                break;
            }
            return dict;
        }

        private static List<object> ParseArray(string s, ref int i)
        {
            List<object> list = new List<object>();
            i++; // '['
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return list; }
            while (i < s.Length)
            {
                list.Add(ParseValue(s, ref i));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; break; }
                break;
            }
            return list;
        }

        private static string ParseString(string s, ref int i)
        {
            StringBuilder sb = new StringBuilder();
            i++; // '"'
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    if (e == '"') sb.Append('"');
                    else if (e == '\\') sb.Append('\\');
                    else if (e == '/') sb.Append('/');
                    else if (e == 'b') sb.Append('\b');
                    else if (e == 'f') sb.Append('\f');
                    else if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'u' && i + 3 < s.Length)
                    {
                        ushort code;
                        if (ushort.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            sb.Append((char)code);
                        i += 4;
                    }
                    else sb.Append(e);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static double ParseNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length)
            {
                char c = s[i];
                if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') i++;
                else break;
            }
            double d = 0.0;
            double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
            return d;
        }

        public static string Esc(string s)
        {
            if (s == null) return "\"\"";
            StringBuilder sb = new StringBuilder(s.Length + 4);
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static string Str(Dictionary<string, object> d, string key, string def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return v.ToString();
            return def;
        }

        public static bool Bool(Dictionary<string, object> d, string key, bool def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                string s = v.ToString();
                return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            return def;
        }

        public static double Num(Dictionary<string, object> d, string key, double def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                if (v is double) return (double)v;
                double r;
                if (double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out r)) return r;
            }
            return def;
        }

        public static int Int(Dictionary<string, object> d, string key, int def)
        {
            return (int)Math.Round(Num(d, key, def));
        }

        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v as Dictionary<string, object>;
            return null;
        }

        public static List<object> Arr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v as List<object>;
            return null;
        }

        public static T ParseEnum<T>(Dictionary<string, object> d, string key, T def) where T : struct
        {
            string s = Str(d, key, null);
            T res;
            if (!string.IsNullOrEmpty(s) && Enum.TryParse(s, true, out res)) return res;
            return def;
        }
    }

    internal static class ProfileJson
    {
        public static string Serialize(ControllerProfile p)
        {
            StringBuilder sb = new StringBuilder();
            WriteProfile(sb, p);
            return sb.ToString();
        }

        public static void WriteProfile(StringBuilder sb, ControllerProfile p)
        {
            sb.Append('{');
            sb.Append("\"id\":").Append(MiniJson.Esc(p.Id));
            sb.Append(",\"name\":").Append(MiniJson.Esc(p.Name));
            sb.Append(",\"description\":").Append(MiniJson.Esc(p.Description));
            sb.Append(",\"appExe\":").Append(MiniJson.Esc(p.AppExe));
            sb.Append(",\"importedSource\":").Append(MiniJson.Esc(p.ImportedSource));
            sb.Append(",\"controllerType\":").Append(MiniJson.Esc(ControllerTypes.Normalize(p.ControllerType)));
            sb.Append(",\"builtIn\":").Append(p.BuiltIn ? "true" : "false");
            sb.Append(",\"actionSets\":[");
            for (int i = 0; i < p.ActionSets.Count; i++)
            {
                if (i > 0) sb.Append(',');
                WriteSet(sb, p.ActionSets[i]);
            }
            sb.Append("]}");
        }

        private static void WriteSet(StringBuilder sb, ActionSetConfig s)
        {
            sb.Append('{');
            sb.Append("\"name\":").Append(MiniJson.Esc(s.Name));
            sb.Append(",\"dpadUdpOverride\":").Append(s.DpadUdpOverride ? "true" : "false");
            sb.Append(",\"dpadOverlap8Way\":").Append(s.DpadOverlap8Way ? "true" : "false");
            sb.Append(",\"buttons\":{");
            bool first = true;
            Array slots = Enum.GetValues(typeof(ControlSlot));
            for (int i = 0; i < slots.Length; i++)
            {
                ControlSlot sl = (ControlSlot)slots.GetValue(i);
                if (!first) sb.Append(',');
                first = false;
                sb.Append(MiniJson.Esc(sl.ToString())).Append(':');
                WriteBinding(sb, s.GetButton(sl));
            }
            sb.Append("},\"leftTrigger\":"); WriteTrigger(sb, s.LeftTrigger);
            sb.Append(",\"rightTrigger\":"); WriteTrigger(sb, s.RightTrigger);
            sb.Append(",\"leftStick\":"); WriteStick(sb, s.LeftStick);
            sb.Append(",\"rightStick\":"); WriteStick(sb, s.RightStick);
            sb.Append(",\"leftPad\":"); WritePad(sb, s.LeftPad);
            sb.Append(",\"rightPad\":"); WritePad(sb, s.RightPad);
            sb.Append(",\"gyro\":"); WriteGyro(sb, s.Gyro);
            sb.Append('}');
        }

        private static void WriteBinding(StringBuilder sb, ButtonBinding b)
        {
            sb.Append("{\"activators\":[");
            for (int i = 0; i < b.Activators.Count; i++)
            {
                if (i > 0) sb.Append(',');
                ActivatorEntry a = b.Activators[i];
                BindingTarget t = a.Target ?? BindingTarget.None();
                sb.Append('{');
                sb.Append("\"kind\":").Append(MiniJson.Esc(a.Kind.ToString()));
                sb.Append(",\"holdOrWindowMs\":").Append(a.HoldOrWindowMs.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"toggle\":").Append(a.Toggle ? "true" : "false");
                sb.Append(",\"turbo\":").Append(a.Turbo ? "true" : "false");
                sb.Append(",\"turboRateMs\":").Append(a.TurboRateMs.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"interruptible\":").Append(a.Interruptible ? "true" : "false");
                sb.Append(",\"haptic\":").Append(MiniJson.Esc(a.Haptic.ToString()));
                sb.Append(",\"target\":{");
                sb.Append("\"kind\":").Append(MiniJson.Esc(t.Kind.ToString()));
                sb.Append(",\"gamepad\":").Append(MiniJson.Esc(t.Gamepad.ToString()));
                sb.Append(",\"keyVk\":").Append(t.KeyVk.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"keyName\":").Append(MiniJson.Esc(KeyCatalog.NameFromVk(t.KeyVk)));
                sb.Append(",\"keyCtrl\":").Append(t.KeyCtrl ? "true" : "false");
                sb.Append(",\"keyShift\":").Append(t.KeyShift ? "true" : "false");
                sb.Append(",\"keyAlt\":").Append(t.KeyAlt ? "true" : "false");
                sb.Append(",\"keyWin\":").Append(t.KeyWin ? "true" : "false");
                sb.Append(",\"mouse\":").Append(MiniJson.Esc(t.Mouse.ToString()));
                sb.Append(",\"actionSetName\":").Append(MiniJson.Esc(t.ActionSetName ?? ""));
                sb.Append(",\"actionSetHold\":").Append(t.ActionSetHold ? "true" : "false");
                sb.Append(",\"auxButton\":").Append(t.AuxButton.ToString(CultureInfo.InvariantCulture));
                sb.Append("}}");
            }
            sb.Append("]}");
        }

        private static void WriteTrigger(StringBuilder sb, TriggerConfig t)
        {
            sb.Append('{');
            sb.Append("\"analogMode\":").Append(MiniJson.Esc(t.AnalogMode.ToString()));
            sb.Append(",\"softThreshold\":").Append(t.SoftThreshold.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"thresholdStyle\":").Append(MiniJson.Esc(t.ThresholdStyle.ToString()));
            sb.Append(",\"fullPullStyle\":").Append(MiniJson.Esc(t.FullPullStyle.ToString()));
            sb.Append(",\"haptic\":").Append(MiniJson.Esc(t.Haptic.ToString()));
            sb.Append(",\"auxAxis\":").Append(MiniJson.Esc(t.AuxAxis.ToString()));
            sb.Append(",\"softPull\":"); WriteBinding(sb, t.SoftPull);
            sb.Append(",\"fullPull\":"); WriteBinding(sb, t.FullPull);
            sb.Append('}');
        }

        private static void WriteStick(StringBuilder sb, StickConfig s)
        {
            sb.Append('{');
            sb.Append("\"mode\":").Append(MiniJson.Esc(s.Mode.ToString()));
            sb.Append(",\"outputRightStick\":").Append(s.OutputRightStick ? "true" : "false");
            sb.Append(",\"deadzoneShape\":").Append(MiniJson.Esc(s.DeadzoneShape.ToString()));
            sb.Append(",\"innerDeadzone\":").Append(s.InnerDeadzone.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"outerDeadzone\":").Append(s.OuterDeadzone.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"curve\":").Append(MiniJson.Esc(s.Curve.ToString()));
            sb.Append(",\"invertX\":").Append(s.InvertX ? "true" : "false");
            sb.Append(",\"invertY\":").Append(s.InvertY ? "true" : "false");
            sb.Append(",\"mouseSensitivity\":").Append(s.MouseSensitivity.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"overlap8Way\":").Append(s.Overlap8Way ? "true" : "false");
            sb.Append(",\"outerRingRadius\":").Append(s.OuterRingRadius.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"haptic\":").Append(MiniJson.Esc(s.Haptic.ToString()));
            sb.Append(",\"auxAxisX\":").Append(MiniJson.Esc(s.AuxAxisX.ToString()));
            sb.Append(",\"auxAxisY\":").Append(MiniJson.Esc(s.AuxAxisY.ToString()));
            sb.Append(",\"dirUp\":"); WriteBinding(sb, s.DirUp);
            sb.Append(",\"dirDown\":"); WriteBinding(sb, s.DirDown);
            sb.Append(",\"dirLeft\":"); WriteBinding(sb, s.DirLeft);
            sb.Append(",\"dirRight\":"); WriteBinding(sb, s.DirRight);
            sb.Append(",\"outerRingBinding\":"); WriteBinding(sb, s.OuterRingBinding);
            sb.Append(",\"clickAction\":"); WriteBinding(sb, s.ClickAction);
            sb.Append(",\"touchAction\":"); WriteBinding(sb, s.TouchAction);
            sb.Append('}');
        }

        private static void WritePad(StringBuilder sb, TrackpadConfig p)
        {
            sb.Append('{');
            sb.Append("\"mode\":").Append(MiniJson.Esc(p.Mode.ToString()));
            sb.Append(",\"outputRightStick\":").Append(p.OutputRightStick ? "true" : "false");
            sb.Append(",\"trackball\":").Append(p.Trackball ? "true" : "false");
            sb.Append(",\"friction\":").Append(MiniJson.Esc(p.Friction.ToString()));
            sb.Append(",\"sensitivity\":").Append(p.Sensitivity.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"rotationDeg\":").Append(p.RotationDeg.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"requiresClick\":").Append(p.RequiresClick ? "true" : "false");
            sb.Append(",\"overlap8Way\":").Append(p.Overlap8Way ? "true" : "false");
            sb.Append(",\"deadzone\":").Append(p.Deadzone.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"scrollStyle\":").Append(MiniJson.Esc(p.ScrollStyle.ToString()));
            sb.Append(",\"scrollSensitivity\":").Append(p.ScrollSensitivity.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"haptic\":").Append(MiniJson.Esc(p.Haptic.ToString()));
            sb.Append(",\"auxStyle\":").Append(MiniJson.Esc(p.AuxStyle.ToString()));
            sb.Append(",\"auxAxisX\":").Append(MiniJson.Esc(p.AuxAxisX.ToString()));
            sb.Append(",\"auxAxisY\":").Append(MiniJson.Esc(p.AuxAxisY.ToString()));
            sb.Append(",\"auxForceAxis\":").Append(MiniJson.Esc(p.AuxForceAxis.ToString()));
            sb.Append(",\"auxClickCenters\":").Append(p.AuxClickCenters ? "true" : "false");
            sb.Append(",\"auxGridStartButton\":").Append(p.AuxGridStartButton.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"clickAction\":"); WriteBinding(sb, p.ClickAction);
            sb.Append(",\"touchAction\":"); WriteBinding(sb, p.TouchAction);
            sb.Append(",\"doubleTapAction\":"); WriteBinding(sb, p.DoubleTapAction);
            sb.Append(",\"dirUp\":"); WriteBinding(sb, p.DirUp);
            sb.Append(",\"dirDown\":"); WriteBinding(sb, p.DirDown);
            sb.Append(",\"dirLeft\":"); WriteBinding(sb, p.DirLeft);
            sb.Append(",\"dirRight\":"); WriteBinding(sb, p.DirRight);
            sb.Append(",\"scrollCw\":"); WriteBinding(sb, p.ScrollCw);
            sb.Append(",\"scrollCcw\":"); WriteBinding(sb, p.ScrollCcw);
            sb.Append('}');
        }

        private static void WriteGyro(StringBuilder sb, GyroConfig g)
        {
            sb.Append('{');
            sb.Append("\"mode\":").Append(MiniJson.Esc(g.Mode.ToString()));
            sb.Append(",\"activation\":").Append(MiniJson.Esc(g.Activation.ToString()));
            sb.Append(",\"activationStyle\":").Append(MiniJson.Esc(g.ActivationStyle.ToString()));
            sb.Append(",\"sensitivity\":").Append(g.Sensitivity.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"verticalScale\":").Append(g.VerticalScale.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"steerAxis\":").Append(MiniJson.Esc(g.SteerAxis.ToString()));
            sb.Append(",\"invertX\":").Append(g.InvertX ? "true" : "false");
            sb.Append(",\"invertY\":").Append(g.InvertY ? "true" : "false");
            sb.Append(",\"triggerDampening\":").Append(g.TriggerDampening.ToString("0.000", CultureInfo.InvariantCulture));
            sb.Append(",\"deadzoneDps\":").Append(g.DeadzoneDps.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"haptic\":").Append(MiniJson.Esc(g.Haptic.ToString()));
            sb.Append(",\"auxAxisX\":").Append(MiniJson.Esc(g.AuxAxisX.ToString()));
            sb.Append(",\"auxAxisY\":").Append(MiniJson.Esc(g.AuxAxisY.ToString()));
            sb.Append('}');
        }

        public static ControllerProfile Deserialize(Dictionary<string, object> d)
        {
            if (d == null) return null;
            ControllerProfile p = new ControllerProfile();
            p.Id = MiniJson.Str(d, "id", "");
            p.Name = MiniJson.Str(d, "name", "Custom Layout");
            p.Description = MiniJson.Str(d, "description", "");
            p.AppExe = MiniJson.Str(d, "appExe", "");
            p.ImportedSource = MiniJson.Str(d, "importedSource", "");
            p.ControllerType = ControllerTypes.Normalize(MiniJson.Str(d, "controllerType", ControllerTypes.TypeSteamController));
            p.BuiltIn = MiniJson.Bool(d, "builtIn", false);

            List<object> sets = MiniJson.Arr(d, "actionSets");
            if (sets != null)
            {
                for (int i = 0; i < sets.Count; i++)
                {
                    Dictionary<string, object> sd = sets[i] as Dictionary<string, object>;
                    if (sd != null) p.ActionSets.Add(ReadSet(sd));
                }
            }
            if (p.ActionSets.Count == 0) p.ActionSets.Add(new ActionSetConfig("Default"));
            return p;
        }

        private static ActionSetConfig ReadSet(Dictionary<string, object> d)
        {
            ActionSetConfig s = new ActionSetConfig(MiniJson.Str(d, "name", "Default"));
            s.DpadUdpOverride = MiniJson.Bool(d, "dpadUdpOverride", false);
            s.DpadOverlap8Way = MiniJson.Bool(d, "dpadOverlap8Way", true);
            Dictionary<string, object> btns = MiniJson.Obj(d, "buttons");
            if (btns != null)
            {
                foreach (KeyValuePair<string, object> kv in btns)
                {
                    ControlSlot slot;
                    if (Enum.TryParse(kv.Key, true, out slot))
                        s.SetButton(slot, ReadBinding(kv.Value as Dictionary<string, object>));
                }
            }
            s.LeftTrigger = ReadTrigger(MiniJson.Obj(d, "leftTrigger"), TriggerAnalogMode.LeftTrigger);
            s.RightTrigger = ReadTrigger(MiniJson.Obj(d, "rightTrigger"), TriggerAnalogMode.RightTrigger);
            s.LeftStick = ReadStick(MiniJson.Obj(d, "leftStick"), false);
            s.RightStick = ReadStick(MiniJson.Obj(d, "rightStick"), true);
            s.LeftPad = ReadPad(MiniJson.Obj(d, "leftPad"), false);
            s.RightPad = ReadPad(MiniJson.Obj(d, "rightPad"), true);
            s.Gyro = ReadGyro(MiniJson.Obj(d, "gyro"));
            return s;
        }

        private static ButtonBinding ReadBinding(Dictionary<string, object> d)
        {
            ButtonBinding b = ButtonBinding.None();
            if (d == null) return b;
            List<object> acts = MiniJson.Arr(d, "activators");
            if (acts == null || acts.Count == 0) return b;
            b.Activators.Clear();
            for (int i = 0; i < acts.Count; i++)
            {
                Dictionary<string, object> ad = acts[i] as Dictionary<string, object>;
                if (ad == null) continue;
                ActivatorEntry ae = new ActivatorEntry();
                ae.Kind = MiniJson.ParseEnum(ad, "kind", ActivatorKind.Regular);
                ae.HoldOrWindowMs = Math.Max(120, Math.Min(2500, MiniJson.Int(ad, "holdOrWindowMs", 325)));
                ae.Toggle = MiniJson.Bool(ad, "toggle", false);
                ae.Turbo = MiniJson.Bool(ad, "turbo", false);
                ae.TurboRateMs = Math.Max(20, Math.Min(500, MiniJson.Int(ad, "turboRateMs", 80)));
                ae.Interruptible = MiniJson.Bool(ad, "interruptible", false);
                ae.Haptic = MiniJson.ParseEnum(ad, "haptic", HapticStrength.Off);
                Dictionary<string, object> td = MiniJson.Obj(ad, "target");
                if (td != null)
                {
                    ae.Target.Kind = MiniJson.ParseEnum(td, "kind", OutputKind.None);
                    ae.Target.Gamepad = MiniJson.ParseEnum(td, "gamepad", GamepadButton.None);
                    ae.Target.KeyVk = (ushort)Math.Max(0, Math.Min(65535, MiniJson.Int(td, "keyVk", 0)));
                    ae.Target.KeyCtrl = MiniJson.Bool(td, "keyCtrl", false);
                    ae.Target.KeyShift = MiniJson.Bool(td, "keyShift", false);
                    ae.Target.KeyAlt = MiniJson.Bool(td, "keyAlt", false);
                    ae.Target.KeyWin = MiniJson.Bool(td, "keyWin", false);
                    ae.Target.Mouse = MiniJson.ParseEnum(td, "mouse", MouseAction.None);
                    ae.Target.ActionSetName = MiniJson.Str(td, "actionSetName", "");
                    ae.Target.ActionSetHold = MiniJson.Bool(td, "actionSetHold", false);
                    ae.Target.AuxButton = Math.Max(0, Math.Min(16, MiniJson.Int(td, "auxButton", 0)));
                }
                b.Activators.Add(ae);
            }
            if (b.Activators.Count == 0) b.Activators.Add(new ActivatorEntry());
            return b;
        }

        private static TriggerConfig ReadTrigger(Dictionary<string, object> d, TriggerAnalogMode defMode)
        {
            TriggerConfig t = new TriggerConfig { AnalogMode = defMode };
            if (d == null) return t;
            t.AnalogMode = MiniJson.ParseEnum(d, "analogMode", defMode);
            t.SoftThreshold = Math.Max(0.05, Math.Min(0.95, MiniJson.Num(d, "softThreshold", 0.45)));
            t.ThresholdStyle = MiniJson.ParseEnum(d, "thresholdStyle", TriggerThresholdStyle.Simple);
            t.FullPullStyle = MiniJson.ParseEnum(d, "fullPullStyle", TriggerFullPullStyle.HipFire);
            t.Haptic = MiniJson.ParseEnum(d, "haptic", HapticStrength.Off);
            t.AuxAxis = MiniJson.ParseEnum(d, "auxAxis", defMode == TriggerAnalogMode.RightTrigger ? AuxAxisId.Dial : AuxAxisId.Slider);
            t.SoftPull = ReadBinding(MiniJson.Obj(d, "softPull"));
            t.FullPull = ReadBinding(MiniJson.Obj(d, "fullPull"));
            return t;
        }

        private static StickConfig ReadStick(Dictionary<string, object> d, bool defRight)
        {
            StickConfig s = new StickConfig { OutputRightStick = defRight };
            if (d == null) return s;
            s.Mode = MiniJson.ParseEnum(d, "mode", StickMode.JoystickMove);
            s.OutputRightStick = MiniJson.Bool(d, "outputRightStick", defRight);
            s.DeadzoneShape = MiniJson.ParseEnum(d, "deadzoneShape", DeadzoneShape.Circle);
            s.InnerDeadzone = Math.Max(0.0, Math.Min(0.45, MiniJson.Num(d, "innerDeadzone", 0.12)));
            s.OuterDeadzone = Math.Max(0.55, Math.Min(1.0, MiniJson.Num(d, "outerDeadzone", 0.95)));
            s.Curve = MiniJson.ParseEnum(d, "curve", ResponseCurve.Linear);
            s.InvertX = MiniJson.Bool(d, "invertX", false);
            s.InvertY = MiniJson.Bool(d, "invertY", false);
            s.MouseSensitivity = Math.Max(0.2, Math.Min(3.0, MiniJson.Num(d, "mouseSensitivity", 1.0)));
            s.Overlap8Way = MiniJson.Bool(d, "overlap8Way", true);
            s.OuterRingRadius = Math.Max(0.4, Math.Min(1.0, MiniJson.Num(d, "outerRingRadius", 0.85)));
            s.Haptic = MiniJson.ParseEnum(d, "haptic", HapticStrength.Off);
            s.AuxAxisX = MiniJson.ParseEnum(d, "auxAxisX", defRight ? AuxAxisId.Z : AuxAxisId.X);
            s.AuxAxisY = MiniJson.ParseEnum(d, "auxAxisY", defRight ? AuxAxisId.Rx : AuxAxisId.Y);
            s.DirUp = ReadBinding(MiniJson.Obj(d, "dirUp"));
            s.DirDown = ReadBinding(MiniJson.Obj(d, "dirDown"));
            s.DirLeft = ReadBinding(MiniJson.Obj(d, "dirLeft"));
            s.DirRight = ReadBinding(MiniJson.Obj(d, "dirRight"));
            s.OuterRingBinding = ReadBinding(MiniJson.Obj(d, "outerRingBinding"));
            s.ClickAction = ReadBinding(MiniJson.Obj(d, "clickAction"));
            s.TouchAction = ReadBinding(MiniJson.Obj(d, "touchAction"));
            return s;
        }

        private static TrackpadConfig ReadPad(Dictionary<string, object> d, bool defRight)
        {
            TrackpadConfig p = new TrackpadConfig { OutputRightStick = defRight };
            if (d == null) return p;
            p.Mode = MiniJson.ParseEnum(d, "mode", PadMode.Disabled);
            p.OutputRightStick = MiniJson.Bool(d, "outputRightStick", defRight);
            p.Trackball = MiniJson.Bool(d, "trackball", true);
            p.Friction = MiniJson.ParseEnum(d, "friction", FrictionPreset.Medium);
            p.Sensitivity = Math.Max(0.2, Math.Min(3.0, MiniJson.Num(d, "sensitivity", 1.0)));
            p.RotationDeg = Math.Max(-45.0, Math.Min(45.0, MiniJson.Num(d, "rotationDeg", 0.0)));
            p.RequiresClick = MiniJson.Bool(d, "requiresClick", false);
            p.Overlap8Way = MiniJson.Bool(d, "overlap8Way", true);
            p.Deadzone = Math.Max(0.0, Math.Min(0.5, MiniJson.Num(d, "deadzone", 0.18)));
            p.ScrollStyle = MiniJson.ParseEnum(d, "scrollStyle", ScrollMode.Circular);
            p.ScrollSensitivity = Math.Max(0.2, Math.Min(3.0, MiniJson.Num(d, "scrollSensitivity", 1.0)));
            p.Haptic = MiniJson.ParseEnum(d, "haptic", HapticStrength.Medium);
            p.AuxStyle = MiniJson.ParseEnum(d, "auxStyle", AuxPadStyle.SpringCenter);
            p.AuxAxisX = MiniJson.ParseEnum(d, "auxAxisX", defRight ? AuxAxisId.Z : AuxAxisId.X);
            p.AuxAxisY = MiniJson.ParseEnum(d, "auxAxisY", defRight ? AuxAxisId.Rx : AuxAxisId.Y);
            p.AuxForceAxis = MiniJson.ParseEnum(d, "auxForceAxis", AuxAxisId.None);
            p.AuxClickCenters = MiniJson.Bool(d, "auxClickCenters", true);
            p.AuxGridStartButton = Math.Max(1, Math.Min(56, MiniJson.Int(d, "auxGridStartButton", defRight ? 26 : 17)));
            p.ClickAction = ReadBinding(MiniJson.Obj(d, "clickAction"));
            p.TouchAction = ReadBinding(MiniJson.Obj(d, "touchAction"));
            p.DoubleTapAction = ReadBinding(MiniJson.Obj(d, "doubleTapAction"));
            p.DirUp = ReadBinding(MiniJson.Obj(d, "dirUp"));
            p.DirDown = ReadBinding(MiniJson.Obj(d, "dirDown"));
            p.DirLeft = ReadBinding(MiniJson.Obj(d, "dirLeft"));
            p.DirRight = ReadBinding(MiniJson.Obj(d, "dirRight"));
            p.ScrollCw = ReadBinding(MiniJson.Obj(d, "scrollCw"));
            p.ScrollCcw = ReadBinding(MiniJson.Obj(d, "scrollCcw"));
            return p;
        }

        private static GyroConfig ReadGyro(Dictionary<string, object> d)
        {
            GyroConfig g = new GyroConfig();
            if (d == null) return g;
            g.Mode = MiniJson.ParseEnum(d, "mode", GyroMode.Off);
            g.Activation = MiniJson.ParseEnum(d, "activation", GyroActivation.RightPadTouch);
            g.ActivationStyle = MiniJson.ParseEnum(d, "activationStyle", GyroActivationStyle.HoldToEnable);
            g.Sensitivity = Math.Max(0.1, Math.Min(5.0, MiniJson.Num(d, "sensitivity", 1.0)));
            g.VerticalScale = Math.Max(0.1, Math.Min(2.0, MiniJson.Num(d, "verticalScale", 0.75)));
            g.SteerAxis = MiniJson.ParseEnum(d, "steerAxis", GyroSteerAxis.Yaw);
            g.InvertX = MiniJson.Bool(d, "invertX", false);
            g.InvertY = MiniJson.Bool(d, "invertY", false);
            g.TriggerDampening = Math.Max(0.0, Math.Min(0.9, MiniJson.Num(d, "triggerDampening", 0.0)));
            g.DeadzoneDps = Math.Max(0.0, Math.Min(15.0, MiniJson.Num(d, "deadzoneDps", 1.5)));
            g.Haptic = MiniJson.ParseEnum(d, "haptic", HapticStrength.Off);
            g.AuxAxisX = MiniJson.ParseEnum(d, "auxAxisX", AuxAxisId.Rz);
            g.AuxAxisY = MiniJson.ParseEnum(d, "auxAxisY", AuxAxisId.Ry);
            return g;
        }
    }

    internal sealed class WebUiServer : IDisposable
    {
        public const int Port = 41956;
        private readonly DriverEngine _engine;
        private readonly Action _onOpenTester;
        private readonly Func<string> _onBrowseVdf;
        private readonly Action _onOpenEnterPin;
        private TcpListener _listener;
        private Thread _thread;
        private volatile bool _running;
        private readonly byte[] _htmlBytes;
        private readonly byte[] _icoBytes;
        private readonly string _bootId = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
        private volatile string _pendingSelectDeviceId = "";
        private volatile string _pendingSelectType = "";

        public void RequestFocusDevice(string deviceId)
        {
            _pendingSelectDeviceId = deviceId ?? "";
            _pendingSelectType = "";
        }

        public void RequestFocusType(string controllerType)
        {
            _pendingSelectType = ControllerTypes.Normalize(controllerType);
            _pendingSelectDeviceId = "";
        }

        public WebUiServer(DriverEngine engine, Action onOpenTester, Func<string> onBrowseVdf, Action onOpenEnterPin = null)
        {
            _engine = engine;
            _onOpenTester = onOpenTester;
            _onBrowseVdf = onBrowseVdf;
            _onOpenEnterPin = onOpenEnterPin;
            _htmlBytes = LoadResource("configurator.html");
            _icoBytes = LoadResource("app.ico");
        }

        private static byte[] LoadResource(string name)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            catch { return null; }
        }

        public void Start()
        {
            if (_running) return;
            try
            {
                _listener = new TcpListener(IPAddress.Loopback, Port);
                _listener.Start();
                _running = true;
                _thread = new Thread(AcceptLoop) { IsBackground = true, Name = "SC_WebUiServer" };
                _thread.Start();
            }
            catch { }
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client = null;
                try
                {
                    client = _listener.AcceptTcpClient();
                    TcpClient captured = client;
                    ThreadPool.QueueUserWorkItem(delegate { HandleClient(captured); });
                }
                catch
                {
                    if (!_running) break;
                    if (client != null) { try { client.Close(); } catch { } }
                }
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;
                using (NetworkStream ns = client.GetStream())
                {
                    string method, rawPath, body;
                    if (!ReadHttpRequest(ns, out method, out rawPath, out body))
                        return;

                    string path = rawPath;
                    int qIdx = path.IndexOf('?');
                    if (qIdx >= 0) path = path.Substring(0, qIdx);

                    if (method == "OPTIONS")
                    {
                        WriteResp(ns, "204 No Content", "text/plain", new byte[0], "no-store");
                        return;
                    }

                    if (method == "GET" && (path == "/" || path == "/index.html"))
                    {
                        byte[] html = _htmlBytes ?? Encoding.UTF8.GetBytes("<h1>Configurator HTML resource missing</h1>");
                        WriteResp(ns, "200 OK", "text/html; charset=utf-8", html, "no-store");
                        return;
                    }

                    if (method == "GET" && path == "/app.ico" && _icoBytes != null)
                    {
                        WriteResp(ns, "200 OK", "image/x-icon", _icoBytes, "max-age=3600");
                        return;
                    }

                    if (method == "GET" && path.StartsWith("/steam-asset/", StringComparison.OrdinalIgnoreCase))
                    {
                        ServeSteamAsset(ns, path.Substring("/steam-asset/".Length));
                        return;
                    }

                    if (path == "/api/state" && method == "GET")
                    {
                        WriteJson(ns, BuildStateJson());
                        return;
                    }
                    if (path == "/api/nav-input" && method == "GET")
                    {
                        WriteJson(ns, _engine.BuildNavInputJson());
                        return;
                    }
                    if (path == "/api/profiles" && method == "GET")
                    {
                        WriteJson(ns, BuildProfilesJson());
                        return;
                    }
                    if (path == "/api/profiles/select" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        string id = MiniJson.Str(d, "id", "builtin_steam_desktop");
                        string devId = MiniJson.Str(d, "deviceId", "");
                        ControllerProfile p = _engine.Profiles.GetById(id);
                        string cType = MiniJson.Str(d, "controllerType", p != null ? p.ControllerType : ControllerTypes.TypeSteamController);
                        _engine.SelectDeviceProfile(string.IsNullOrEmpty(devId) ? null : devId, cType, id);
                        if (d != null && d.ContainsKey("setIndex"))
                        {
                            int si = MiniJson.Int(d, "setIndex", 0);
                            _engine.SelectDeviceActionSet(string.IsNullOrEmpty(devId) ? null : devId, p, si);
                        }
                        WriteJson(ns, BuildStateJson());
                        return;
                    }
                    if (path == "/api/profiles/save" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        ControllerProfile edited = ProfileJson.Deserialize(d);
                        if (edited == null) { WriteResp(ns, "400 Bad Request", "application/json", Encoding.UTF8.GetBytes("{\"error\":\"Invalid profile\"}"), "no-store"); return; }
                        string devId = MiniJson.Str(d, "deviceId", "");
                        if (edited.BuiltIn || string.IsNullOrEmpty(edited.Id) || edited.Id.StartsWith("builtin_", StringComparison.OrdinalIgnoreCase))
                        {
                            string baseName = edited.Name.EndsWith("(Custom)", StringComparison.OrdinalIgnoreCase) ? edited.Name : (edited.Name + " (Custom)");
                            edited.Id = _engine.Profiles.MakeSafeId(baseName);
                            edited.Name = baseName;
                            edited.BuiltIn = false;
                        }
                        _engine.Profiles.SaveProfile(edited);
                        if (!string.IsNullOrEmpty(devId))
                            _engine.SelectDeviceProfile(devId, edited.ControllerType, edited.Id);
                        else if (edited.ControllerType == ControllerTypes.TypeSteamDeck)
                            _engine.Settings.SetDeckActiveProfileId(edited.Id);
                        else
                            _engine.Settings.SetActiveProfileId(edited.Id);
                        WriteJson(ns, ProfileJson.Serialize(edited));
                        return;
                    }
                    if (path == "/api/profiles/create" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        string mode = MiniJson.Str(d, "mode", "new");
                        string devId = MiniJson.Str(d, "deviceId", "");
                        string cType = ControllerTypes.Normalize(MiniJson.Str(d, "controllerType", ControllerTypes.TypeSteamController));
                        string targetType = ControllerTypes.Normalize(MiniJson.Str(d, "targetControllerType", cType));
                        string name = MiniJson.Str(d, "name", (mode == "duplicate" || mode == "duplicate_for_type") ? "Layout Copy" : "Custom Layout");
                        ControllerProfile created;
                        if (mode == "duplicate_for_type")
                        {
                            ControllerProfile src = _engine.Profiles.GetById(MiniJson.Str(d, "sourceId", _engine.Settings.ActiveProfileId));
                            created = src.CloneForType(_engine.Profiles.MakeSafeId(name), name, targetType);
                        }
                        else if (mode == "duplicate")
                        {
                            ControllerProfile src = _engine.Profiles.GetById(MiniJson.Str(d, "sourceId", _engine.Settings.ActiveProfileId));
                            created = src.Clone(_engine.Profiles.MakeSafeId(name), name);
                        }
                        else
                        {
                            ControllerProfile preset = cType == ControllerTypes.TypeSteamDeck ? ProfilePresets.CreateDeckDefaultXbox() : ProfilePresets.CreateDefaultXbox();
                            created = preset.CloneForType(_engine.Profiles.MakeSafeId(name), name, cType);
                        }
                        _engine.Profiles.SaveProfile(created);
                        if (!string.IsNullOrEmpty(devId) && mode != "duplicate_for_type")
                            _engine.SelectDeviceProfile(devId, created.ControllerType, created.Id);
                        else if (created.ControllerType == ControllerTypes.TypeSteamDeck)
                            _engine.Settings.SetDeckActiveProfileId(created.Id);
                        else
                            _engine.Settings.SetActiveProfileId(created.Id);
                        WriteJson(ns, ProfileJson.Serialize(created));
                        return;
                    }
                    if (path == "/api/profiles/delete" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        string id = MiniJson.Str(d, "id", "");
                        bool ok = _engine.Profiles.DeleteProfile(id);
                        if (ok)
                        {
                            if (string.Equals(_engine.Settings.ActiveProfileId, id, StringComparison.OrdinalIgnoreCase))
                                _engine.Settings.SetActiveProfileId("builtin_steam_desktop");
                            if (string.Equals(_engine.Settings.DeckActiveProfileId, id, StringComparison.OrdinalIgnoreCase))
                                _engine.Settings.SetDeckActiveProfileId("builtin_deck_desktop");
                        }
                        WriteJson(ns, "{\"ok\":" + (ok ? "true" : "false") + "}");
                        return;
                    }
                    if (path == "/api/device/mode" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        string devId = MiniJson.Str(d, "deviceId", "");
                        bool desk = MiniJson.Bool(d, "standaloneDesktop", false);
                        _engine.SetDeviceStandaloneMode(string.IsNullOrEmpty(devId) ? null : devId, desk, true);
                        WriteJson(ns, BuildStateJson());
                        return;
                    }
                    if (path == "/api/profiles/reload-steam-desktop" && method == "POST")
                    {
                        bool reloaded = _engine.Profiles.ReloadSteamDesktopIfChanged(true);
                        StringBuilder sb = new StringBuilder();
                        sb.Append("{\"reloaded\":").Append(reloaded ? "true" : "false").Append(",\"profile\":");
                        ProfileJson.WriteProfile(sb, _engine.Profiles.GetDesktopProfile());
                        sb.Append('}');
                        WriteJson(ns, sb.ToString());
                        return;
                    }
                    if (path == "/api/steam/configs" && method == "GET")
                    {
                        WriteJson(ns, BuildSteamConfigsJson());
                        return;
                    }
                    if (path == "/api/steam/preview" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        string fp = MiniJson.Str(d, "filePath", "");
                        SteamImportResult r = SteamVdfImporter.ImportFile(fp);
                        StringBuilder sb = new StringBuilder();
                        sb.Append("{\"importedCount\":").Append(r.ImportedCount);
                        sb.Append(",\"skippedCount\":").Append(r.SkippedSteamNativeCount);
                        sb.Append(",\"notes\":[");
                        for (int i = 0; i < r.Notes.Count; i++) { if (i > 0) sb.Append(','); sb.Append(MiniJson.Esc(r.Notes[i])); }
                        sb.Append("],\"profile\":");
                        ProfileJson.WriteProfile(sb, r.Profile);
                        sb.Append('}');
                        WriteJson(ns, sb.ToString());
                        return;
                    }
                    if (path == "/api/steam/import" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        string fp = MiniJson.Str(d, "filePath", "");
                        string customName = MiniJson.Str(d, "name", "");
                        SteamImportResult r = SteamVdfImporter.ImportFile(fp);
                        ControllerProfile p = r.Profile;
                        if (!string.IsNullOrEmpty(customName)) p.Name = customName;
                        p.Id = _engine.Profiles.MakeSafeId(p.Name);
                        p.BuiltIn = false;
                        _engine.Profiles.SaveProfile(p);
                        _engine.Settings.SetActiveProfileId(p.Id);
                        _engine.EnqueueToast("Imported from Steam", p.Name + " (" + r.ImportedCount + " bindings)", Color.FromArgb(89, 191, 64));
                        StringBuilder sb = new StringBuilder();
                        sb.Append("{\"importedCount\":").Append(r.ImportedCount);
                        sb.Append(",\"skippedCount\":").Append(r.SkippedSteamNativeCount);
                        sb.Append(",\"profile\":");
                        ProfileJson.WriteProfile(sb, p);
                        sb.Append('}');
                        WriteJson(ns, sb.ToString());
                        return;
                    }
                    if (path == "/api/steam/browse-vdf" && method == "POST")
                    {
                        string chosen = _onBrowseVdf != null ? _onBrowseVdf() : "";
                        if (string.IsNullOrEmpty(chosen))
                            WriteJson(ns, "{\"cancelled\":true}");
                        else
                            WriteJson(ns, "{\"cancelled\":false,\"filePath\":" + MiniJson.Esc(chosen) + "}");
                        return;
                    }
                    if (path == "/api/running-apps" && method == "GET")
                    {
                        WriteJson(ns, BuildRunningAppsJson());
                        return;
                    }
                    if (path == "/api/settings" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        if (d != null)
                        {
                            if (d.ContainsKey("desktopSwitch"))
                                _engine.Settings.SetDesktopSwitch(MiniJson.ParseEnum(d, "desktopSwitch", _engine.Settings.DesktopSwitch));
                            if (d.ContainsKey("desktopSwitchHoldMs"))
                                _engine.Settings.SetDesktopSwitchHoldMs(MiniJson.Int(d, "desktopSwitchHoldMs", _engine.Settings.DesktopSwitchHoldMs));
                            if (d.ContainsKey("showModeToasts"))
                                _engine.Settings.SetShowModeToasts(MiniJson.Bool(d, "showModeToasts", _engine.Settings.ShowModeToasts));
                            if (d.ContainsKey("yieldToSteam"))
                                _engine.Settings.SetYieldToSteam(MiniJson.Bool(d, "yieldToSteam", _engine.Settings.YieldToSteam));
                            if (d.ContainsKey("autoSwitchProfiles"))
                                _engine.Settings.SetAutoSwitchProfiles(MiniJson.Bool(d, "autoSwitchProfiles", _engine.Settings.AutoSwitchProfiles));
                            if (d.ContainsKey("standaloneDesktop"))
                                _engine.SetStandaloneMode(MiniJson.Bool(d, "standaloneDesktop", _engine.Settings.StandaloneDesktop), true);
                            if (d.ContainsKey("trackballEnabled"))
                                _engine.Settings.SetTrackballEnabled(MiniJson.Bool(d, "trackballEnabled", _engine.Settings.TrackballEnabled));
                            if (d.ContainsKey("trackballFriction"))
                                _engine.Settings.SetTrackballFriction(MiniJson.ParseEnum(d, "trackballFriction", _engine.Settings.TrackballFriction));
                            if (d.ContainsKey("trackpadHaptics"))
                                _engine.Settings.SetTrackpadHaptics(MiniJson.Bool(d, "trackpadHaptics", _engine.Settings.TrackpadHaptics));
                            if (d.ContainsKey("trackpadSensitivity"))
                                _engine.Settings.SetTrackpadSensitivity(MiniJson.Num(d, "trackpadSensitivity", _engine.Settings.TrackpadSensitivity));
                            if (d.ContainsKey("leftPadScrollMode"))
                                _engine.Settings.SetLeftPadScrollMode(MiniJson.ParseEnum(d, "leftPadScrollMode", _engine.Settings.LeftPadScrollMode));
                            if (d.ContainsKey("remoteDeckEnabled"))
                                _engine.Settings.SetRemoteDeckEnabled(MiniJson.Bool(d, "remoteDeckEnabled", _engine.Settings.RemoteDeckEnabled));
                            if (d.ContainsKey("remoteDeckPin"))
                                _engine.Settings.SetRemoteDeckPin(MiniJson.Str(d, "remoteDeckPin", ""));
                            if (d.ContainsKey("remoteDeckVigemMode"))
                                _engine.Settings.SetRemoteDeckViGEmMode(MiniJson.ParseEnum(d, "remoteDeckVigemMode", _engine.Settings.RemoteDeckViGEmMode));
                        }
                        WriteJson(ns, BuildStateJson());
                        return;
                    }
                    if (path == "/api/open-tester" && method == "POST")
                    {
                        if (_onOpenTester != null) _onOpenTester();
                        WriteJson(ns, "{\"ok\":true}");
                        return;
                    }
                    if (path == "/api/open-enter-pin" && method == "POST")
                    {
                        if (_onOpenEnterPin != null) _onOpenEnterPin();
                        WriteJson(ns, "{\"ok\":true}");
                        return;
                    }
                    if (path == "/api/haptic-test" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        byte side = (byte)Math.Max(0, Math.Min(2, MiniJson.Int(d, "side", 2)));
                        byte cmd = (byte)Math.Max(1, Math.Min(2, MiniJson.Int(d, "cmd", Protocol.HapticCmdClick)));
                        int gainDb = Math.Max(-24, Math.Min(0, MiniJson.Int(d, "gainDb", -3)));
                        string devId = MiniJson.Str(d, "deviceId", "");
                        _engine.TriggerTestHaptic(side, cmd, (sbyte)gainDb, string.IsNullOrEmpty(devId) ? null : devId);
                        WriteJson(ns, "{\"ok\":true}");
                        return;
                    }
                    if (path == "/api/action-set" && method == "POST")
                    {
                        Dictionary<string, object> d = MiniJson.Parse(body) as Dictionary<string, object>;
                        string profileId = MiniJson.Str(d, "profileId", "");
                        int setIndex = MiniJson.Int(d, "setIndex", -1);
                        bool focused = MiniJson.Bool(d, "focused", true);
                        _engine.SetExternalActionSet(profileId, setIndex, focused);
                        WriteJson(ns, "{\"ok\":true,\"profileId\":" + MiniJson.Esc(focused ? profileId : "") + ",\"setIndex\":" + (focused ? setIndex : -1).ToString(CultureInfo.InvariantCulture) + "}");
                        return;
                    }

                    WriteResp(ns, "404 Not Found", "text/plain", Encoding.UTF8.GetBytes("Not found"), "no-store");
                }
            }
            catch (Exception ex)
            {
                try
                {
                    using (NetworkStream ns = client.GetStream())
                    {
                        WriteResp(ns, "500 Internal Server Error", "application/json",
                            Encoding.UTF8.GetBytes("{\"error\":" + MiniJson.Esc(ex.Message) + "}"), "no-store");
                    }
                }
                catch { }
            }
            finally
            {
                try { client.Close(); } catch { }
            }
        }

        private static bool ReadHttpRequest(NetworkStream ns, out string method, out string path, out string body)
        {
            method = ""; path = ""; body = "";
            MemoryStream hdrMs = new MemoryStream();
            byte[] one = new byte[1];
            int match = 0;
            while (hdrMs.Length < 32768)
            {
                int r = ns.Read(one, 0, 1);
                if (r <= 0) return false;
                byte b = one[0];
                hdrMs.WriteByte(b);
                if ((match == 0 || match == 2) && b == '\r') match++;
                else if ((match == 1 || match == 3) && b == '\n') match++;
                else match = (b == '\r') ? 1 : 0;
                if (match == 4) break;
            }
            string hdrText = Encoding.ASCII.GetString(hdrMs.ToArray());
            string[] lines = hdrText.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return false;
            string[] req = lines[0].Split(' ');
            if (req.Length < 2) return false;
            method = req[0].ToUpperInvariant();
            path = req[1];

            int contentLen = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                int col = lines[i].IndexOf(':');
                if (col <= 0) continue;
                string k = lines[i].Substring(0, col).Trim();
                if (k.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(lines[i].Substring(col + 1).Trim(), out contentLen);
            }

            if (contentLen > 0 && contentLen < 4 * 1024 * 1024)
            {
                byte[] buf = new byte[contentLen];
                int got = 0;
                while (got < contentLen)
                {
                    int r = ns.Read(buf, got, contentLen - got);
                    if (r <= 0) break;
                    got += r;
                }
                body = Encoding.UTF8.GetString(buf, 0, got);
            }
            return true;
        }

        private static void ServeSteamAsset(NetworkStream ns, string rest)
        {
            int slash = rest.IndexOf('/');
            if (slash <= 0) { WriteResp(ns, "404 Not Found", "text/plain", new byte[0], "no-store"); return; }
            string kind = rest.Substring(0, slash);
            string file = rest.Substring(slash + 1);
            string full = SteamDiscovery.FindSteamAssetPath(kind, file);
            if (string.IsNullOrEmpty(full) || !File.Exists(full))
            {
                WriteResp(ns, "404 Not Found", "text/plain", new byte[0], "no-store");
                return;
            }
            string ctype = full.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) ? "image/svg+xml" : "image/png";
            byte[] data = File.ReadAllBytes(full);
            WriteResp(ns, "200 OK", ctype, data, "max-age=3600");
        }

        private static void WriteJson(NetworkStream ns, string json)
        {
            WriteResp(ns, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), "no-store");
        }

        private static void WriteResp(NetworkStream ns, string status, string ctype, byte[] body, string cacheControl)
        {
            string hdr =
                "HTTP/1.1 " + status + "\r\n" +
                "Content-Type: " + ctype + "\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Cache-Control: " + cacheControl + "\r\n" +
                "Connection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(hdr);
            ns.Write(hb, 0, hb.Length);
            if (body.Length > 0) ns.Write(body, 0, body.Length);
            ns.Flush();
        }

        private string BuildStateJson()
        {
            StatsSnapshot s = _engine.GetStats();
            TritonState raw;
            bool hasRaw = _engine.TryGetRawState(out raw);
            SettingsStore st = _engine.Settings;
            StringBuilder sb = new StringBuilder();
            sb.Append('{');
            sb.Append("\"bootId\":").Append(MiniJson.Esc(_bootId));
            sb.Append(",\"uiFocused\":").Append(AppWindowLauncher.IsConfiguratorForegroundCached() ? "true" : "false");
            sb.Append(",\"hidConnected\":").Append(s.HidConnected ? "true" : "false");
            sb.Append(",\"hidPidLabel\":").Append(MiniJson.Esc(Protocol.PidLabel(s.HidPid)));
            sb.Append(",\"batteryPct\":").Append(s.BatteryPct);
            sb.Append(",\"vigemPlugged\":").Append(s.VigemPlugged ? "true" : "false");
            sb.Append(",\"vigemSerial\":").Append(s.VigemSerial);
            sb.Append(",\"steamRunning\":").Append(s.SteamRunning ? "true" : "false");
            sb.Append(",\"steamYielded\":").Append(s.SteamYielded ? "true" : "false");
            sb.Append(",\"desktopActiveNow\":").Append(s.DesktopActiveNow ? "true" : "false");
            sb.Append(",\"appFocused\":").Append(s.AppFocused ? "true" : "false");
            sb.Append(",\"activeProfileId\":").Append(MiniJson.Esc(!string.IsNullOrEmpty(s.ActiveProfileId) ? s.ActiveProfileId : st.ActiveProfileId));
            sb.Append(",\"activeProfileName\":").Append(MiniJson.Esc(s.ActiveProfileName ?? ""));
            sb.Append(",\"activeActionSetName\":").Append(MiniJson.Esc(s.ActiveActionSetName ?? ""));
            sb.Append(",\"activeActionSetIndex\":").Append(_engine.ActiveActionSetIndex);
            string extProfId;
            int extSetIdx;
            _engine.GetExternalActionSetDebug(out extProfId, out extSetIdx);
            sb.Append(",\"extActionSetProfileId\":").Append(MiniJson.Esc(extProfId ?? ""));
            sb.Append(",\"extActionSetIndex\":").Append(extSetIdx);
            sb.Append(",\"hidHz\":").Append(s.HidHz);
            sb.Append(",\"udpPps\":").Append(s.UdpPps);
            sb.Append(",\"latAvgUs\":").Append(s.LatAvgUs.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(",\"steamDesktopPath\":").Append(MiniJson.Esc(_engine.Profiles.SteamDesktopPath ?? ""));
            sb.Append(",\"profilesDir\":").Append(MiniJson.Esc(_engine.Profiles.ProfilesDir ?? ""));
            sb.Append(",\"settings\":{");
            sb.Append("\"desktopSwitch\":").Append(MiniJson.Esc(st.DesktopSwitch.ToString()));
            sb.Append(",\"desktopSwitchHoldMs\":").Append(st.DesktopSwitchHoldMs);
            sb.Append(",\"showModeToasts\":").Append(st.ShowModeToasts ? "true" : "false");
            sb.Append(",\"yieldToSteam\":").Append(st.YieldToSteam ? "true" : "false");
            sb.Append(",\"autoSwitchProfiles\":").Append(st.AutoSwitchProfiles ? "true" : "false");
            sb.Append(",\"standaloneDesktop\":").Append(st.StandaloneDesktop ? "true" : "false");
            sb.Append(",\"trackballEnabled\":").Append(st.TrackballEnabled ? "true" : "false");
            sb.Append(",\"trackballFriction\":").Append(MiniJson.Esc(st.TrackballFriction.ToString()));
            sb.Append(",\"trackpadHaptics\":").Append(st.TrackpadHaptics ? "true" : "false");
            sb.Append(",\"trackpadSensitivity\":").Append(st.TrackpadSensitivity.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(",\"leftPadScrollMode\":").Append(MiniJson.Esc(st.LeftPadScrollMode.ToString()));
            sb.Append(",\"remoteDeckEnabled\":").Append(st.RemoteDeckEnabled ? "true" : "false");
            sb.Append(",\"remoteDeckPinSet\":").Append(!string.IsNullOrEmpty(st.RemoteDeckPin) ? "true" : "false");
            sb.Append(",\"remoteDeckVigemMode\":").Append(MiniJson.Esc(st.RemoteDeckViGEmMode.ToString()));
            sb.Append("},\"activeProfileByType\":{");
            sb.Append("\"steam_controller\":").Append(MiniJson.Esc(st.ActiveProfileId ?? "builtin_steam_desktop"));
            sb.Append(",\"steam_deck\":").Append(MiniJson.Esc(st.DeckActiveProfileId ?? "builtin_deck_desktop"));
            sb.Append("},\"remoteDeck\":{");
            sb.Append("\"enabled\":").Append(st.RemoteDeckEnabled ? "true" : "false");
            sb.Append(",\"port\":").Append(Protocol.DeckStreamPort);
            sb.Append(",\"deckGremlinPort\":").Append(Protocol.DeckGremlinPort);
            sb.Append(",\"pinSet\":").Append(!string.IsNullOrEmpty(st.RemoteDeckPin) ? "true" : "false");
            sb.Append(",\"vigemMode\":").Append(MiniJson.Esc(st.RemoteDeckViGEmMode.ToString()));
            string pendingDeckName;
            _engine.DeckPairing.HasPendingRequest(out pendingDeckName);
            sb.Append(",\"externalX360Detected\":").Append(_engine.IsExternalX360Detected ? "true" : "false");
            sb.Append(",\"streamingSessionActive\":").Append(_engine.IsStreamingSessionActive ? "true" : "false");
            sb.Append(",\"touchRx\":").Append(_engine.TouchRxCount);
            sb.Append(",\"touchOk\":").Append(_engine.RemoteTouch.InjectOkCount);
            sb.Append(",\"touchFail\":").Append(_engine.RemoteTouch.InjectFailCount);
            sb.Append(",\"touchLastErr\":").Append(_engine.RemoteTouch.LastWin32Error);
            sb.Append(",\"touchDisplay\":").Append(MiniJson.Esc(_engine.RemoteTouch.TargetDisplaySummary ?? ""));
            sb.Append(",\"deckGremlinConnected\":").Append(_engine.IsDeckGremlinConnected ? "true" : "false");
            sb.Append(",\"pairedCount\":").Append(_engine.DeckPairing.ListPaired().Length);
            sb.Append(",\"pendingDeckName\":").Append(MiniJson.Esc(pendingDeckName ?? ""));
            sb.Append("},\"pendingSelectDeviceId\":").Append(MiniJson.Esc(_pendingSelectDeviceId));
            sb.Append(",\"pendingSelectType\":").Append(MiniJson.Esc(_pendingSelectType));
            _pendingSelectDeviceId = "";
            _pendingSelectType = "";
            sb.Append(",\"devices\":[");
            ControllerSessionSnapshot[] devs = _engine.GetDeviceSnapshots();
            for (int i = 0; i < devs.Length; i++)
            {
                if (i > 0) sb.Append(',');
                ControllerSessionSnapshot dv = devs[i];
                sb.Append('{');
                sb.Append("\"deviceId\":").Append(MiniJson.Esc(dv.DeviceId));
                sb.Append(",\"kind\":").Append(MiniJson.Esc(dv.ControllerType));
                sb.Append(",\"displayName\":").Append(MiniJson.Esc(dv.DisplayName));
                sb.Append(",\"transport\":").Append(MiniJson.Esc(dv.TransportLabel));
                sb.Append(",\"endpoint\":").Append(MiniJson.Esc(dv.EndpointInfo));
                sb.Append(",\"connected\":").Append(dv.Connected ? "true" : "false");
                sb.Append(",\"batteryPct\":").Append(dv.BatteryPct);
                sb.Append(",\"vigemPlugged\":").Append(dv.VigemPlugged ? "true" : "false");
                sb.Append(",\"vigemSerial\":").Append(dv.VigemSerial);
                sb.Append(",\"vigemName\":").Append(MiniJson.Esc(dv.VigemName));
                sb.Append(",\"vigemSuppressedByExternal\":").Append(dv.VigemSuppressedByExternal ? "true" : "false");
                sb.Append(",\"nativeSteamInput\":").Append(dv.NativeSteamInputActive ? "true" : "false");
                sb.Append(",\"auxJoystickActive\":").Append(dv.AuxJoystickActive ? "true" : "false");
                sb.Append(",\"auxJoystickName\":").Append(MiniJson.Esc(dv.AuxJoystickName ?? ""));
                sb.Append(",\"outAuxButtons\":").Append(dv.OutAuxButtons.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"steamFilterSummary\":").Append(MiniJson.Esc(dv.SteamFilterSummary ?? ""));
                sb.Append(",\"externalFlagFromRemote\":").Append(dv.ExternalFlagFromRemote ? "true" : "false");
                sb.Append(",\"standaloneDesktop\":").Append(dv.StandaloneDesktop ? "true" : "false");
                sb.Append(",\"desktopActiveNow\":").Append(dv.DesktopActiveNow ? "true" : "false");
                sb.Append(",\"activeProfileId\":").Append(MiniJson.Esc(dv.ActiveProfileId));
                sb.Append(",\"activeProfileName\":").Append(MiniJson.Esc(dv.ActiveProfileName));
                sb.Append(",\"activeActionSetName\":").Append(MiniJson.Esc(dv.ActiveActionSetName));
                sb.Append(",\"activeActionSetIndex\":").Append(dv.ActiveActionSetIndex);
                sb.Append(",\"hidHz\":").Append(dv.HidHz);
                sb.Append(",\"live\":{\"hasData\":").Append(dv.HasLiveState ? "true" : "false");
                sb.Append(",\"buttons\":").Append(dv.HasLiveState ? dv.LiveState.Buttons.ToString(CultureInfo.InvariantCulture) : "0");
                sb.Append(",\"trigL\":").Append(dv.HasLiveState ? Protocol.MapTriggerToByte(dv.LiveState.TrigL) : 0);
                sb.Append(",\"trigR\":").Append(dv.HasLiveState ? Protocol.MapTriggerToByte(dv.LiveState.TrigR) : 0);
                sb.Append("}}");
            }
            sb.Append("],\"live\":{");
            sb.Append("\"hasData\":").Append(hasRaw ? "true" : "false");
            sb.Append(",\"buttons\":").Append(hasRaw ? raw.Buttons.ToString(CultureInfo.InvariantCulture) : "0");
            sb.Append(",\"trigL\":").Append(hasRaw ? Protocol.MapTriggerToByte(raw.TrigL) : 0);
            sb.Append(",\"trigR\":").Append(hasRaw ? Protocol.MapTriggerToByte(raw.TrigR) : 0);
            sb.Append('}');
            sb.Append('}');
            return sb.ToString();
        }

        private string BuildProfilesJson()
        {
            ControllerProfile[] all = _engine.Profiles.ListAll();
            StringBuilder sb = new StringBuilder();
            sb.Append('[');
            for (int i = 0; i < all.Length; i++)
            {
                if (i > 0) sb.Append(',');
                ProfileJson.WriteProfile(sb, all[i]);
            }
            sb.Append(']');
            return sb.ToString();
        }

        private static string BuildSteamConfigsJson()
        {
            List<SteamConfigEntry> list = SteamDiscovery.DiscoverConfigs();
            StringBuilder sb = new StringBuilder();
            sb.Append('[');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(',');
                SteamConfigEntry e = list[i];
                sb.Append('{');
                sb.Append("\"sourceCategory\":").Append(MiniJson.Esc(e.SourceCategory));
                sb.Append(",\"displayName\":").Append(MiniJson.Esc(e.DisplayName));
                sb.Append(",\"gameOrFolder\":").Append(MiniJson.Esc(e.GameOrFolder));
                sb.Append(",\"controllerType\":").Append(MiniJson.Esc(e.ControllerType));
                sb.Append(",\"filePath\":").Append(MiniJson.Esc(e.FilePath));
                sb.Append(",\"modified\":").Append(MiniJson.Esc(e.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd")));
                sb.Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

        private static string BuildRunningAppsJson()
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            StringBuilder sb = new StringBuilder();
            sb.Append('[');
            bool first = true;
            Process[] procs = Process.GetProcesses();
            for (int i = 0; i < procs.Length; i++)
            {
                try
                {
                    if (procs[i].MainWindowHandle == IntPtr.Zero) continue;
                    string title = procs[i].MainWindowTitle ?? "";
                    if (title.Length == 0) continue;
                    string exe = procs[i].ProcessName + ".exe";
                    if (!seen.Add(exe)) continue;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"exe\":").Append(MiniJson.Esc(exe)).Append(",\"title\":").Append(MiniJson.Esc(title)).Append('}');
                }
                catch { }
            }
            sb.Append(']');
            return sb.ToString();
        }

        public void Dispose()
        {
            _running = false;
            try { if (_listener != null) _listener.Stop(); } catch { }
            if (_thread != null && _thread.IsAlive) _thread.Join(500);
        }
    }

    internal static class AppWindowLauncher
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        private const int SW_RESTORE = 9;
        private const byte VK_MENU = 0x12;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint WM_CLOSE = 0x0010;
        private const string ConfiguratorTitleMatch = "Steam Controller (Xinput) — Configurator";

        private static readonly object _fgLock = new object();
        private static long _fgCacheTicks = 0;
        private static bool _fgCacheVal = false;

        public static bool IsConfiguratorForeground()
        {
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                StringBuilder sb = new StringBuilder(256);
                int len = GetWindowTextW(fg, sb, sb.Capacity);
                if (len <= 0) return false;
                return sb.ToString().IndexOf(ConfiguratorTitleMatch, StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        public static bool IsConfiguratorForegroundCached()
        {
            long nowTicks = DateTime.UtcNow.Ticks;
            lock (_fgLock)
            {
                if (_fgCacheTicks != 0 && (nowTicks - _fgCacheTicks) < (90L * 10000L))
                    return _fgCacheVal;
                _fgCacheVal = IsConfiguratorForeground();
                _fgCacheTicks = nowTicks;
                return _fgCacheVal;
            }
        }

        public static void CloseConfiguratorWindows()
        {
            try
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (!IsWindowVisible(hWnd)) return true;
                    StringBuilder sb = new StringBuilder(256);
                    int len = GetWindowTextW(hWnd, sb, sb.Capacity);
                    if (len <= 0) return true;
                    if (sb.ToString().IndexOf(ConfiguratorTitleMatch, StringComparison.OrdinalIgnoreCase) >= 0)
                        PostMessageW(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        private static bool FocusExistingWindow()
        {
            bool found = false;
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hWnd)) return true;
                StringBuilder sb = new StringBuilder(256);
                int len = GetWindowTextW(hWnd, sb, sb.Capacity);
                if (len <= 0) return true;
                string title = sb.ToString();
                if (title.IndexOf(ConfiguratorTitleMatch, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Native.ShowWindow(hWnd, SW_RESTORE);
                    try { keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, UIntPtr.Zero); } catch { }
                    BringWindowToTop(hWnd);
                    SetForegroundWindow(hWnd);
                    found = true;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static void OpenConfigurator(string hash)
        {
            string h = hash ?? "";
            if ((string.IsNullOrEmpty(h) || h.StartsWith("#device=", StringComparison.OrdinalIgnoreCase) || h.StartsWith("#type=", StringComparison.OrdinalIgnoreCase)) && FocusExistingWindow())
                return;

            string url = "http://127.0.0.1:" + WebUiServer.Port + "/?v=" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + h;
            string uiData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SteamControllerXInput",
                "ui_data");
            try { Directory.CreateDirectory(uiData); } catch { }

            string[] candidates = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i]))
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = candidates[i];
                    psi.Arguments = "--app=\"" + url + "\" --user-data-dir=\"" + uiData + "\" --window-size=1280,820 --window-position=120,70 --disable-features=msEdgeSidebarV2";
                    psi.UseShellExecute = false;
                    try { Process.Start(psi); return; } catch { }
                }
            }
            try { Process.Start(url); } catch { }
        }
    }
}
