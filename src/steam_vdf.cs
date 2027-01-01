using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SCXInputBridge
{
    internal sealed class VdfNode
    {
        public string Key;
        public string Value;
        public bool IsBlock;
        public List<VdfNode> Children;

        public VdfNode(string key, string value)
        {
            Key = key;
            Value = value;
            IsBlock = false;
            Children = null;
        }

        private VdfNode(string key)
        {
            Key = key;
            Value = null;
            IsBlock = true;
            Children = new List<VdfNode>();
        }

        public static VdfNode MakeBlock(string key) { return new VdfNode(key); }

        public void Add(string key, string val)
        {
            if (Children == null) Children = new List<VdfNode>();
            Children.Add(new VdfNode(key, val ?? ""));
        }

        public VdfNode Get(string key)
        {
            if (!IsBlock || Children == null) return null;
            for (int i = 0; i < Children.Count; i++)
                if (string.Equals(Children[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    return Children[i];
            return null;
        }

        public List<VdfNode> GetAll(string key)
        {
            List<VdfNode> res = new List<VdfNode>();
            if (!IsBlock || Children == null) return res;
            for (int i = 0; i < Children.Count; i++)
                if (string.Equals(Children[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    res.Add(Children[i]);
            return res;
        }

        public string GetString(string key, string def)
        {
            VdfNode n = Get(key);
            return (n != null && !n.IsBlock && n.Value != null) ? n.Value : def;
        }

        public int GetInt(string key, int def)
        {
            string s = GetString(key, null);
            int v;
            if (s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                return v;
            return def;
        }

        public double GetDouble(string key, double def)
        {
            string s = GetString(key, null);
            double v;
            if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return def;
        }
    }

    internal static class VdfCodec
    {
        public static VdfNode Parse(string text)
        {
            VdfNode root = VdfNode.MakeBlock("root");
            if (string.IsNullOrEmpty(text)) return root;
            int pos = 0;
            ParseChildren(text, ref pos, root);
            return root;
        }

        private static void SkipWs(string s, ref int pos)
        {
            int len = s.Length;
            while (pos < len)
            {
                char c = s[pos];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\uFEFF') { pos++; continue; }
                if (c == '/' && pos + 1 < len && s[pos + 1] == '/')
                {
                    pos += 2;
                    while (pos < len && s[pos] != '\n') pos++;
                    continue;
                }
                break;
            }
        }

        private static string ReadToken(string s, ref int pos)
        {
            SkipWs(s, ref pos);
            if (pos >= s.Length) return null;
            char c = s[pos];
            if (c == '{' || c == '}')
            {
                pos++;
                return c.ToString();
            }
            if (c == '"')
            {
                pos++;
                StringBuilder sb = new StringBuilder();
                while (pos < s.Length)
                {
                    char ch = s[pos++];
                    if (ch == '\\' && pos < s.Length)
                    {
                        char esc = s[pos++];
                        if (esc == 'n') sb.Append('\n');
                        else if (esc == 't') sb.Append('\t');
                        else if (esc == 'r') sb.Append('\r');
                        else sb.Append(esc);
                    }
                    else if (ch == '"')
                    {
                        break;
                    }
                    else
                    {
                        sb.Append(ch);
                    }
                }
                return sb.ToString();
            }
            int start = pos;
            while (pos < s.Length)
            {
                char ch = s[pos];
                if (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n' || ch == '{' || ch == '}' || ch == '"')
                    break;
                pos++;
            }
            return s.Substring(start, pos - start);
        }

        private static void ParseChildren(string s, ref int pos, VdfNode parent)
        {
            while (true)
            {
                string key = ReadToken(s, ref pos);
                if (key == null || key == "}") return;
                if (key == "{") continue;
                string next = ReadToken(s, ref pos);
                if (next == null) return;
                if (next == "{")
                {
                    VdfNode blk = VdfNode.MakeBlock(key);
                    ParseChildren(s, ref pos, blk);
                    parent.Children.Add(blk);
                }
                else if (next == "}")
                {
                    return;
                }
                else
                {
                    parent.Children.Add(new VdfNode(key, next));
                }
            }
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        public static string Write(VdfNode node)
        {
            StringBuilder sb = new StringBuilder();
            WriteNode(node, sb, 0);
            return sb.ToString();
        }

        private static void WriteNode(VdfNode n, StringBuilder sb, int indent)
        {
            for (int i = 0; i < indent; i++) sb.Append('\t');
            sb.Append('"').Append(Escape(n.Key)).Append('"');
            if (!n.IsBlock)
            {
                sb.Append("\t\t\"").Append(Escape(n.Value)).Append("\"\r\n");
                return;
            }
            sb.Append("\r\n");
            for (int i = 0; i < indent; i++) sb.Append('\t');
            sb.Append("{\r\n");
            if (n.Children != null)
            {
                for (int i = 0; i < n.Children.Count; i++)
                    WriteNode(n.Children[i], sb, indent + 1);
            }
            for (int i = 0; i < indent; i++) sb.Append('\t');
            sb.Append("}\r\n");
        }
    }

    internal sealed class SteamConfigEntry
    {
        public string SourceCategory;
        public string DisplayName;
        public string GameOrFolder;
        public string ControllerType;
        public string FilePath;
        public DateTime ModifiedUtc;
    }

    internal sealed class SteamImportResult
    {
        public ControllerProfile Profile;
        public int ImportedCount;
        public int SkippedSteamNativeCount;
        public List<string> Notes = new List<string>();
    }

    internal static class SteamDiscovery
    {
        public static string FindSteamRoot()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (k != null)
                    {
                        string p = k.GetValue("SteamPath") as string;
                        if (!string.IsNullOrEmpty(p))
                        {
                            p = p.Replace('/', '\\');
                            if (Directory.Exists(p)) return p;
                        }
                    }
                }
            }
            catch { }
            string[] fallbacks = new string[] { @"C:\Program Files (x86)\Steam", @"C:\Program Files\Steam", @"D:\Steam" };
            for (int i = 0; i < fallbacks.Length; i++)
                if (Directory.Exists(fallbacks[i])) return fallbacks[i];
            return "";
        }

        private static Dictionary<string, string> BuildAppNameMap(string steamRoot)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(steamRoot)) return map;
            List<string> libs = new List<string>();
            libs.Add(steamRoot);
            string lfPath = Path.Combine(steamRoot, @"steamapps\libraryfolders.vdf");
            if (File.Exists(lfPath))
            {
                try
                {
                    VdfNode lf = VdfCodec.Parse(File.ReadAllText(lfPath, Encoding.UTF8));
                    VdfNode root = lf.Get("libraryfolders");
                    if (root != null && root.Children != null)
                    {
                        for (int i = 0; i < root.Children.Count; i++)
                        {
                            string lp = root.Children[i].GetString("path", null);
                            if (!string.IsNullOrEmpty(lp) && Directory.Exists(lp))
                                libs.Add(lp);
                        }
                    }
                }
                catch { }
            }
            for (int i = 0; i < libs.Count; i++)
            {
                string sa = Path.Combine(libs[i], "steamapps");
                if (!Directory.Exists(sa)) continue;
                try
                {
                    string[] acfs = Directory.GetFiles(sa, "appmanifest_*.acf");
                    for (int j = 0; j < acfs.Length; j++)
                    {
                        try
                        {
                            VdfNode an = VdfCodec.Parse(File.ReadAllText(acfs[j], Encoding.UTF8));
                            VdfNode st = an.Get("AppState");
                            if (st != null)
                            {
                                string id = st.GetString("appid", "");
                                string name = st.GetString("name", "");
                                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(name))
                                    map[id] = name;
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return map;
        }

        public static string FindSteamDesktopConfigPath()
        {
            return FindSteamDesktopConfigPath(ControllerTypes.TypeSteamController);
        }

        public static string FindSteamDesktopConfigPath(string controllerType)
        {
            string norm = ControllerTypes.Normalize(controllerType);
            bool isDeck = norm == ControllerTypes.TypeSteamDeck;
            string steamRoot = FindSteamRoot();
            if (string.IsNullOrEmpty(steamRoot)) return "";
            string cfgRoot = Path.Combine(steamRoot, @"steamapps\common\Steam Controller Configs");
            if (Directory.Exists(cfgRoot))
            {
                try
                {
                    string[] userDirs = Directory.GetDirectories(cfgRoot);
                    if (!isDeck)
                    {
                        for (int i = 0; i < userDirs.Length; i++)
                        {
                            string triton = Path.Combine(userDirs[i], @"config\413080\controller_triton.vdf");
                            if (File.Exists(triton)) return triton;
                        }
                    }
                    for (int i = 0; i < userDirs.Length; i++)
                    {
                        string neptune = Path.Combine(userDirs[i], @"config\413080\controller_neptune.vdf");
                        if (File.Exists(neptune)) return neptune;
                    }
                }
                catch { }
            }
            string fallback = Path.Combine(steamRoot, @"controller_base\desktop_neptune.vdf");
            return File.Exists(fallback) ? fallback : "";
        }

        public static string FindSteamAssetPath(string kind, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return "";
            if (fileName.Contains("..") || fileName.Contains("/") || fileName.Contains("\\") || fileName.Contains(":"))
                return "";
            string ext = Path.GetExtension(fileName).ToLowerInvariant();
            if (ext != ".svg" && ext != ".png") return "";
            for (int i = 0; i < fileName.Length; i++)
            {
                char c = fileName[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.';
                if (!ok) return "";
            }
            string steamRoot = FindSteamRoot();
            if (string.IsNullOrEmpty(steamRoot)) return "";
            string rel;
            if (string.Equals(kind, "controller", StringComparison.OrdinalIgnoreCase))
                rel = @"steamui\images\controller";
            else if (string.Equals(kind, "glyph", StringComparison.OrdinalIgnoreCase))
                rel = @"controller_base\images\api\dark";
            else
                return "";
            string full = Path.Combine(Path.Combine(steamRoot, rel), fileName);
            return File.Exists(full) ? full : "";
        }

        private static string SpecialAppName(string appId)
        {
            if (appId == "413080") return "Steam Desktop Configuration";
            if (appId == "413090") return "Steam Guide Chord";
            if (appId == "769") return "Steam Big Picture";
            return null;
        }

        private static void AddConfigEntry(List<SteamConfigEntry> list, string filePath, string category, string gameOrFolder, Dictionary<string, string> appNames)
        {
            if (!File.Exists(filePath)) return;
            try
            {
                FileInfo fi = new FileInfo(filePath);
                string text = File.ReadAllText(filePath, Encoding.UTF8);
                VdfNode root = VdfCodec.Parse(text);
                VdfNode cm = root.Get("controller_mappings");
                if (cm == null) return;

                string title = cm.GetString("title", "");
                if (string.IsNullOrEmpty(title) || title.StartsWith("#"))
                {
                    VdfNode loc = cm.Get("localization");
                    if (loc != null)
                    {
                        VdfNode en = loc.Get("english");
                        if (en != null)
                        {
                            string lt = en.GetString("title", "");
                            if (!string.IsNullOrEmpty(lt)) title = lt;
                        }
                    }
                }
                if (string.IsNullOrEmpty(title) || title.StartsWith("#"))
                    title = Path.GetFileNameWithoutExtension(filePath).Replace("controller_neptune_", "").Replace("_controller_config", "").Replace("_", " ");

                string game = SpecialAppName(gameOrFolder) ?? gameOrFolder;
                if (game == gameOrFolder && !string.IsNullOrEmpty(gameOrFolder) && appNames != null && appNames.ContainsKey(gameOrFolder))
                    game = appNames[gameOrFolder];

                SteamConfigEntry e = new SteamConfigEntry();
                e.SourceCategory = category;
                e.DisplayName = title.Trim();
                e.GameOrFolder = game;
                e.ControllerType = cm.GetString("controller_type", "unknown");
                e.FilePath = filePath;
                e.ModifiedUtc = fi.LastWriteTimeUtc;
                list.Add(e);
            }
            catch { }
        }

        public static List<SteamConfigEntry> DiscoverConfigs()
        {
            List<SteamConfigEntry> list = new List<SteamConfigEntry>();
            string steamRoot = FindSteamRoot();
            if (string.IsNullOrEmpty(steamRoot)) return list;
            Dictionary<string, string> appNames = BuildAppNameMap(steamRoot);

            // 1. User saved configs
            string ud = Path.Combine(steamRoot, "userdata");
            if (Directory.Exists(ud))
            {
                try
                {
                    string[] userDirs = Directory.GetDirectories(ud);
                    for (int i = 0; i < userDirs.Length; i++)
                    {
                        string remote = Path.Combine(userDirs[i], @"241100\remote");
                        if (Directory.Exists(remote))
                        {
                            string[] vdfs = Directory.GetFiles(remote, "*_controller_config.vdf");
                            for (int j = 0; j < vdfs.Length; j++)
                            {
                                string baseName = Path.GetFileNameWithoutExtension(vdfs[j]).Replace("_controller_config", "");
                                AddConfigEntry(list, vdfs[j], "My Steam Configs", baseName, appNames);
                            }
                        }
                        string cfgRoot = Path.Combine(userDirs[i], @"config\controller_configs\apps");
                        if (Directory.Exists(cfgRoot))
                        {
                            string[] vdfs = Directory.GetFiles(cfgRoot, "*.vdf", SearchOption.AllDirectories);
                            for (int j = 0; j < vdfs.Length; j++)
                            {
                                Match m = Regex.Match(vdfs[j], @"\\apps\\(\d+)\\", RegexOptions.IgnoreCase);
                                string appId = m.Success ? m.Groups[1].Value : "Custom App";
                                AddConfigEntry(list, vdfs[j], "My Steam Configs", appId, appNames);
                            }
                        }
                    }
                }
                catch { }
            }

            // 1b. Steam Controller Configs (413080 Desktop + all per-game autosaves/layouts)
            string scCfgRoot = Path.Combine(steamRoot, @"steamapps\common\Steam Controller Configs");
            if (Directory.Exists(scCfgRoot))
            {
                try
                {
                    string[] userDirs = Directory.GetDirectories(scCfgRoot);
                    for (int i = 0; i < userDirs.Length; i++)
                    {
                        string cfgDir = Path.Combine(userDirs[i], "config");
                        if (!Directory.Exists(cfgDir)) continue;
                        string[] appDirs = Directory.GetDirectories(cfgDir);
                        for (int j = 0; j < appDirs.Length; j++)
                        {
                            string appId = Path.GetFileName(appDirs[j]);
                            string[] vdfs = Directory.GetFiles(appDirs[j], "*.vdf");
                            for (int k = 0; k < vdfs.Length; k++)
                            {
                                AddConfigEntry(list, vdfs[k], "Steam Game Configs", appId, appNames);
                            }
                        }
                    }
                }
                catch { }
            }

            // 2. Steam built-in templates (prioritize Neptune/Triton/Steam Controller)
            string baseDir = Path.Combine(steamRoot, "controller_base");
            AddConfigEntry(list, Path.Combine(baseDir, "desktop_neptune.vdf"), "Steam Templates", "Steam Deck / Desktop", appNames);
            string tplDir = Path.Combine(baseDir, "templates");
            if (Directory.Exists(tplDir))
            {
                try
                {
                    string[] vdfs = Directory.GetFiles(tplDir, "*.vdf");
                    Array.Sort(vdfs, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < vdfs.Length; i++)
                    {
                        string fn = Path.GetFileName(vdfs[i]).ToLowerInvariant();
                        if (fn.Contains("neptune") || fn.Contains("triton") || fn.Contains("steamcontroller"))
                            AddConfigEntry(list, vdfs[i], "Steam Templates", "Valve Template", appNames);
                    }
                }
                catch { }
            }

            // 3. Workshop layouts (.vdf and legacy *_legacy.bin VDF text files)
            string wsDir = Path.Combine(steamRoot, @"steamapps\workshop\content\241100");
            if (Directory.Exists(wsDir))
            {
                try
                {
                    string[] allFiles = Directory.GetFiles(wsDir, "*.*", SearchOption.AllDirectories);
                    for (int i = 0; i < allFiles.Length; i++)
                    {
                        string fn = Path.GetFileName(allFiles[i]).ToLowerInvariant();
                        if (!fn.EndsWith(".vdf") && !fn.EndsWith("_legacy.bin")) continue;
                        string folder = Path.GetFileName(Path.GetDirectoryName(allFiles[i]));
                        AddConfigEntry(list, allFiles[i], "Workshop Layouts", "Workshop #" + folder, appNames);
                    }
                }
                catch { }
            }

            return list;
        }
    }

    internal static class SteamVdfImporter
    {
        private static readonly Dictionary<string, ushort> ValveKeyMap = BuildValveKeyMap();

        private static Dictionary<string, ushort> BuildValveKeyMap()
        {
            Dictionary<string, ushort> m = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);
            for (char c = 'A'; c <= 'Z'; c++) m[c.ToString()] = (ushort)c;
            for (char c = '0'; c <= '9'; c++) { m[c.ToString()] = (ushort)c; m["KEY_" + c] = (ushort)c; }
            for (int f = 1; f <= 12; f++) m["F" + f] = (ushort)(0x6F + f);
            m["ESCAPE"] = 0x1B; m["ESC"] = 0x1B;
            m["TAB"] = 0x09;
            m["SPACE"] = 0x20;
            m["RETURN"] = 0x0D; m["ENTER"] = 0x0D;
            m["BACKSPACE"] = 0x08;
            m["DELETE"] = 0x2E; m["DEL"] = 0x2E;
            m["INSERT"] = 0x2D;
            m["HOME"] = 0x24;
            m["END"] = 0x23;
            m["PAGE_UP"] = 0x21; m["PAGEUP"] = 0x21;
            m["PAGE_DOWN"] = 0x22; m["PAGEDOWN"] = 0x22;
            m["UP_ARROW"] = 0x26; m["UP"] = 0x26;
            m["DOWN_ARROW"] = 0x28; m["DOWN"] = 0x28;
            m["LEFT_ARROW"] = 0x25; m["LEFT"] = 0x25;
            m["RIGHT_ARROW"] = 0x27; m["RIGHT"] = 0x27;
            m["LEFT_SHIFT"] = 0xA0; m["LSHIFT"] = 0xA0;
            m["RIGHT_SHIFT"] = 0xA1; m["RSHIFT"] = 0xA1;
            m["LEFT_CONTROL"] = 0xA2; m["LCTRL"] = 0xA2; m["CONTROL"] = 0xA2;
            m["RIGHT_CONTROL"] = 0xA3; m["RCTRL"] = 0xA3;
            m["LEFT_ALT"] = 0xA4; m["LALT"] = 0xA4; m["ALT"] = 0xA4;
            m["RIGHT_ALT"] = 0xA5; m["RALT"] = 0xA5;
            m["LEFT_WIN"] = 0x5B; m["LWIN"] = 0x5B; m["WINDOWS"] = 0x5B; m["LEFT_WINDOWS"] = 0x5B;
            m["RIGHT_WIN"] = 0x5C; m["RWIN"] = 0x5C; m["RIGHT_WINDOWS"] = 0x5C;
            m["CAPS_LOCK"] = 0x14;
            m["MINUS"] = 0xBD; m["DASH"] = 0xBD;
            m["EQUAL"] = 0xBB; m["EQUALS"] = 0xBB;
            m["LEFT_BRACKET"] = 0xDB; m["RIGHT_BRACKET"] = 0xDD;
            m["BACKSLASH"] = 0xDC;
            m["SEMICOLON"] = 0xBA;
            m["SINGLE_QUOTE"] = 0xDE; m["APOSTROPHE"] = 0xDE;
            m["COMMA"] = 0xBC;
            m["PERIOD"] = 0xBE;
            m["FORWARD_SLASH"] = 0xBF; m["SLASH"] = 0xBF;
            m["BACKTICK"] = 0xC0; m["TILDE"] = 0xC0;
            for (int n = 0; n <= 9; n++) m["NUMPAD_" + n] = (ushort)(0x60 + n);
            m["NUMPAD_PLUS"] = 0x6B; m["NUMPAD_MINUS"] = 0x6D;
            m["NUMPAD_MULTIPLY"] = 0x6A; m["NUMPAD_DIVIDE"] = 0x6F;
            m["NUMPAD_PERIOD"] = 0x6E;
            m["VOLUME_UP"] = 0xAF; m["VOLUME_DOWN"] = 0xAE; m["VOLUME_MUTE"] = 0xAD;
            m["MEDIA_PLAY_PAUSE"] = 0xB3; m["MEDIA_NEXT_TRACK"] = 0xB0; m["MEDIA_PREV_TRACK"] = 0xB1;
            return m;
        }

        private static bool TryParseValveBinding(string raw, Dictionary<string, string> presetNames, out BindingTarget target, out bool isSteamNative)
        {
            target = BindingTarget.None();
            isSteamNative = false;
            if (string.IsNullOrEmpty(raw)) return false;

            string primary = raw.Split(',')[0].Trim();
            if (primary.Length == 0) return false;
            string[] parts = primary.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return false;

            string kind = parts[0].ToLowerInvariant();
            string arg = parts[1].ToUpperInvariant();

            if (kind == "xinput_button")
            {
                GamepadButton btn = GamepadButton.None;
                switch (arg)
                {
                    case "A": btn = GamepadButton.A; break;
                    case "B": btn = GamepadButton.B; break;
                    case "X": btn = GamepadButton.X; break;
                    case "Y": btn = GamepadButton.Y; break;
                    case "SHOULDER_LEFT": case "LEFT_BUMPER": btn = GamepadButton.LB; break;
                    case "SHOULDER_RIGHT": case "RIGHT_BUMPER": btn = GamepadButton.RB; break;
                    case "START": btn = GamepadButton.Start; break;
                    case "SELECT": case "BACK": btn = GamepadButton.Back; break;
                    case "JOYSTICK_LEFT": btn = GamepadButton.L3; break;
                    case "JOYSTICK_RIGHT": btn = GamepadButton.R3; break;
                    case "DPAD_UP": btn = GamepadButton.DpadUp; break;
                    case "DPAD_DOWN": btn = GamepadButton.DpadDown; break;
                    case "DPAD_LEFT": btn = GamepadButton.DpadLeft; break;
                    case "DPAD_RIGHT": btn = GamepadButton.DpadRight; break;
                    case "TRIGGER_LEFT": btn = GamepadButton.LeftTriggerFull; break;
                    case "TRIGGER_RIGHT": btn = GamepadButton.RightTriggerFull; break;
                }
                if (btn != GamepadButton.None)
                {
                    target = BindingTarget.MakeGamepad(btn);
                    return true;
                }
                return false;
            }
            if (kind == "key_press")
            {
                ushort vk;
                if (ValveKeyMap.TryGetValue(arg, out vk))
                {
                    target = BindingTarget.MakeKey(vk);
                    return true;
                }
                return false;
            }
            if (kind == "mouse_button")
            {
                MouseAction ma = MouseAction.None;
                switch (arg)
                {
                    case "LEFT": ma = MouseAction.LeftClick; break;
                    case "RIGHT": ma = MouseAction.RightClick; break;
                    case "MIDDLE": ma = MouseAction.MiddleClick; break;
                    case "BACKWARD": case "MOUSE4": ma = MouseAction.XButton1; break;
                    case "FORWARD": case "MOUSE5": ma = MouseAction.XButton2; break;
                }
                if (ma != MouseAction.None)
                {
                    target = BindingTarget.MakeMouse(ma);
                    return true;
                }
                return false;
            }
            if (kind == "mouse_wheel")
            {
                if (arg == "SCROLL_UP") { target = BindingTarget.MakeMouse(MouseAction.WheelUp); return true; }
                if (arg == "SCROLL_DOWN") { target = BindingTarget.MakeMouse(MouseAction.WheelDown); return true; }
                return false;
            }
            if (kind == "controller_action")
            {
                if (arg == "CHANGE_PRESET" && parts.Length >= 3)
                {
                    string pid = parts[2];
                    int oneBased;
                    string pname = null;
                    if (int.TryParse(pid, NumberStyles.Integer, CultureInfo.InvariantCulture, out oneBased))
                    {
                        string zeroBasedKey = (oneBased - 1).ToString(CultureInfo.InvariantCulture);
                        if (presetNames.ContainsKey("idx_" + zeroBasedKey))
                            pname = presetNames["idx_" + zeroBasedKey];
                    }
                    if (string.IsNullOrEmpty(pname))
                        pname = presetNames.ContainsKey(pid) ? presetNames[pid] : ("Set " + pid);
                    target = BindingTarget.MakeActionSet(pname, false);
                    return true;
                }
                isSteamNative = true;
                return false;
            }
            if (kind == "game_action")
            {
                isSteamNative = true;
                return false;
            }
            return false;
        }

        private static HapticStrength ParseHaptic(int val)
        {
            if (val <= 0) return HapticStrength.Off;
            if (val == 1) return HapticStrength.Low;
            if (val == 2) return HapticStrength.Medium;
            return HapticStrength.High;
        }

        private static ButtonBinding ParseInputBinding(VdfNode inputNode, Dictionary<string, string> presetNames, SteamImportResult result)
        {
            ButtonBinding bb = ButtonBinding.None();
            if (inputNode == null) return bb;
            VdfNode actsNode = inputNode.Get("activators");
            if (actsNode == null || actsNode.Children == null || actsNode.Children.Count == 0)
                return bb;

            List<ActivatorEntry> list = new List<ActivatorEntry>();
            for (int i = 0; i < actsNode.Children.Count; i++)
            {
                VdfNode actGroup = actsNode.Children[i];
                if (!actGroup.IsBlock) continue;
                ActivatorKind ak = ActivatorKind.Regular;
                string gKey = actGroup.Key.ToLowerInvariant();
                if (gKey.Contains("long")) ak = ActivatorKind.LongPress;
                else if (gKey.Contains("double")) ak = ActivatorKind.DoublePress;
                else if (gKey.Contains("start")) ak = ActivatorKind.StartPress;
                else if (gKey.Contains("release")) ak = ActivatorKind.ReleasePress;

                List<VdfNode> bindings = actGroup.GetAll("bindings");
                for (int b = 0; b < bindings.Count; b++)
                {
                    VdfNode bn = bindings[b];
                    if (bn.Children == null) continue;
                    string raw = bn.GetString("binding", null);
                    if (string.IsNullOrEmpty(raw)) continue;
                    BindingTarget target;
                    bool nativeSkip;
                    if (TryParseValveBinding(raw, presetNames, out target, out nativeSkip))
                    {
                        ActivatorEntry ae = new ActivatorEntry();
                        ae.Kind = ak;
                        ae.Target = target;
                        VdfNode st = actGroup.Get("settings");
                        if (st != null)
                        {
                            if (ak == ActivatorKind.LongPress)
                                ae.HoldOrWindowMs = Math.Max(150, st.GetInt("long_press_time", 325));
                            else if (ak == ActivatorKind.DoublePress)
                                ae.HoldOrWindowMs = Math.Max(150, st.GetInt("double_tap_time", 250));
                            ae.Toggle = st.GetInt("toggle", 0) != 0;
                            ae.Turbo = st.GetInt("hold_repeats", 0) != 0;
                            ae.TurboRateMs = Math.Max(20, st.GetInt("repeat_rate", 80));
                            ae.Haptic = ParseHaptic(st.GetInt("haptic_intensity", 0));
                        }
                        list.Add(ae);
                        result.ImportedCount++;
                    }
                    else if (nativeSkip)
                    {
                        result.SkippedSteamNativeCount++;
                    }
                }
            }
            if (list.Count > 0) bb.Activators = list;
            return bb;
        }

        private static bool HasAnyBinding(ButtonBinding b)
        {
            return b != null && b.Primary.Target.Kind != OutputKind.None;
        }

        public static SteamImportResult ImportFile(string vdfPath)
        {
            SteamImportResult res = new SteamImportResult();
            string text = File.ReadAllText(vdfPath, Encoding.UTF8);
            VdfNode root = VdfCodec.Parse(text);
            VdfNode cm = root.Get("controller_mappings");
            if (cm == null)
                throw new InvalidDataException("Not a valid Steam controller_mappings VDF file.");

            string title = cm.GetString("title", "");
            if (string.IsNullOrEmpty(title) || title.StartsWith("#"))
            {
                VdfNode loc = cm.Get("localization");
                VdfNode en = loc != null ? loc.Get("english") : null;
                if (en != null) title = en.GetString("title", "");
            }
            if (string.IsNullOrEmpty(title) || title.StartsWith("#"))
                title = Path.GetFileNameWithoutExtension(vdfPath).Replace("_controller_config", "").Replace("controller_neptune_", "").Replace("_", " ");

            ControllerProfile p = new ControllerProfile();
            p.Name = title.Trim() + " (Steam Import)";
            string rawCtype = cm.GetString("controller_type", "unknown");
            p.ControllerType = ControllerTypes.Normalize(rawCtype);
            p.Description = "Imported from " + Path.GetFileName(vdfPath) + " (" + rawCtype + ")";
            p.ImportedSource = vdfPath;
            res.Profile = p;

            // Index groups by id
            Dictionary<string, VdfNode> groups = new Dictionary<string, VdfNode>(StringComparer.OrdinalIgnoreCase);
            List<VdfNode> gList = cm.GetAll("group");
            for (int i = 0; i < gList.Count; i++)
            {
                string id = gList[i].GetString("id", "");
                if (!string.IsNullOrEmpty(id)) groups[id] = gList[i];
            }

            // Parse top-level "actions" block to map internal preset keys (e.g., "Preset_1000001") to human titles ("Gamepad")
            Dictionary<string, string> actionTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            VdfNode actionsNode = cm.Get("actions");
            if (actionsNode != null && actionsNode.Children != null)
            {
                for (int i = 0; i < actionsNode.Children.Count; i++)
                {
                    VdfNode an = actionsNode.Children[i];
                    if (!an.IsBlock) continue;
                    string t = an.GetString("title", "");
                    if (!string.IsNullOrEmpty(t) && !t.StartsWith("#"))
                        actionTitles[an.Key] = t;
                }
            }

            // Index preset names for change_preset bindings (Valve uses 1-based preset index in CHANGE_PRESET)
            List<VdfNode> pList = cm.GetAll("preset");
            Dictionary<string, string> presetNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < pList.Count; i++)
            {
                string pid = pList[i].GetString("id", i.ToString(CultureInfo.InvariantCulture));
                string rawName = pList[i].GetString("name", "Set " + pid);
                string friendly = actionTitles.ContainsKey(rawName) ? actionTitles[rawName] : rawName;
                presetNames[pid] = friendly;
                presetNames["idx_" + i.ToString(CultureInfo.InvariantCulture)] = friendly;
            }

            if (pList.Count == 0)
            {
                ActionSetConfig fallback = new ActionSetConfig("Default");
                p.ActionSets.Add(fallback);
                return res;
            }

            for (int pi = 0; pi < pList.Count; pi++)
            {
                VdfNode pn = pList[pi];
                string rawName = pn.GetString("name", "Default");
                string friendlyName = actionTitles.ContainsKey(rawName) ? actionTitles[rawName] : rawName;
                ActionSetConfig set = new ActionSetConfig(friendlyName);
                VdfNode gsb = pn.Get("group_source_bindings");
                if (gsb != null && gsb.Children != null)
                {
                    for (int ci = 0; ci < gsb.Children.Count; ci++)
                    {
                        VdfNode bind = gsb.Children[ci];
                        if (bind.IsBlock || string.IsNullOrEmpty(bind.Value)) continue;
                        string[] toks = bind.Value.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (toks.Length < 2 || !string.Equals(toks[1], "active", StringComparison.OrdinalIgnoreCase))
                            continue;
                        VdfNode gn;
                        if (!groups.TryGetValue(bind.Key, out gn)) continue;
                        ApplyGroup(set, toks[0].ToLowerInvariant(), gn, presetNames, res);
                    }
                }
                p.ActionSets.Add(set);
            }

            if (res.SkippedSteamNativeCount > 0)
                res.Notes.Add(res.SkippedSteamNativeCount + " Steam-native game_action/controller_action binding(s) skipped (not supported outside Steam Input).");
            return res;
        }

        private static void ApplyGroup(ActionSetConfig set, string src, VdfNode gn, Dictionary<string, string> presetNames, SteamImportResult res)
        {
            string mode = gn.GetString("mode", "").ToLowerInvariant();
            VdfNode inputs = gn.Get("inputs");
            VdfNode settings = gn.Get("settings");

            if (src == "button_diamond")
            {
                if (inputs == null) return;
                ButtonBinding a = ParseInputBinding(inputs.Get("button_a"), presetNames, res);
                ButtonBinding b = ParseInputBinding(inputs.Get("button_b"), presetNames, res);
                ButtonBinding x = ParseInputBinding(inputs.Get("button_x"), presetNames, res);
                ButtonBinding y = ParseInputBinding(inputs.Get("button_y"), presetNames, res);
                if (HasAnyBinding(a)) set.SetButton(ControlSlot.A, a);
                if (HasAnyBinding(b)) set.SetButton(ControlSlot.B, b);
                if (HasAnyBinding(x)) set.SetButton(ControlSlot.X, x);
                if (HasAnyBinding(y)) set.SetButton(ControlSlot.Y, y);
                return;
            }

            if (src == "dpad")
            {
                if (inputs == null) return;
                ButtonBinding u = ParseInputBinding(inputs.Get("dpad_north"), presetNames, res);
                ButtonBinding d = ParseInputBinding(inputs.Get("dpad_south"), presetNames, res);
                ButtonBinding l = ParseInputBinding(inputs.Get("dpad_west"), presetNames, res);
                ButtonBinding r = ParseInputBinding(inputs.Get("dpad_east"), presetNames, res);
                if (HasAnyBinding(u)) set.SetButton(ControlSlot.DpadUp, u);
                if (HasAnyBinding(d)) set.SetButton(ControlSlot.DpadDown, d);
                if (HasAnyBinding(l)) set.SetButton(ControlSlot.DpadLeft, l);
                if (HasAnyBinding(r)) set.SetButton(ControlSlot.DpadRight, r);
                return;
            }

            if (src == "switch" || src == "switches")
            {
                if (inputs == null) return;
                MapSwitch(set, inputs, "left_bumper", ControlSlot.L1, presetNames, res);
                MapSwitch(set, inputs, "right_bumper", ControlSlot.R1, presetNames, res);
                MapSwitch(set, inputs, "button_escape", ControlSlot.View, presetNames, res);
                MapSwitch(set, inputs, "start", ControlSlot.View, presetNames, res);
                MapSwitch(set, inputs, "button_menu", ControlSlot.Menu, presetNames, res);
                MapSwitch(set, inputs, "select", ControlSlot.Menu, presetNames, res);
                MapSwitch(set, inputs, "button_back_left_upper", ControlSlot.L4, presetNames, res);
                MapSwitch(set, inputs, "left_grip_upper", ControlSlot.L4, presetNames, res);
                MapSwitch(set, inputs, "button_back_right_upper", ControlSlot.R4, presetNames, res);
                MapSwitch(set, inputs, "right_grip_upper", ControlSlot.R4, presetNames, res);
                MapSwitch(set, inputs, "left_grip", ControlSlot.L5, presetNames, res);
                MapSwitch(set, inputs, "button_back_left", ControlSlot.L5, presetNames, res);
                MapSwitch(set, inputs, "button_back_left_lower", ControlSlot.L5, presetNames, res);
                MapSwitch(set, inputs, "left_grip_lower", ControlSlot.L5, presetNames, res);
                MapSwitch(set, inputs, "right_grip", ControlSlot.R5, presetNames, res);
                MapSwitch(set, inputs, "button_back_right", ControlSlot.R5, presetNames, res);
                MapSwitch(set, inputs, "button_back_right_lower", ControlSlot.R5, presetNames, res);
                MapSwitch(set, inputs, "right_grip_lower", ControlSlot.R5, presetNames, res);
                MapSwitch(set, inputs, "button_steam", ControlSlot.Steam, presetNames, res);
                MapSwitch(set, inputs, "button_qam", ControlSlot.Qam, presetNames, res);
                return;
            }

            if (src == "left_trigger" || src == "right_trigger")
            {
                TriggerConfig tc = (src == "left_trigger") ? set.LeftTrigger : set.RightTrigger;
                if (settings != null)
                {
                    int outTr = settings.GetInt("output_trigger", src == "left_trigger" ? 1 : 2);
                    tc.AnalogMode = outTr == 0 ? TriggerAnalogMode.Off : (outTr == 2 ? TriggerAnalogMode.RightTrigger : TriggerAnalogMode.LeftTrigger);
                    int hap = settings.GetInt("haptic_intensity", 0);
                    tc.Haptic = ParseHaptic(hap);
                    int edge = settings.GetInt("edge_binding_radius", -1);
                    if (edge >= 0) tc.SoftThreshold = Math.Max(0.05, Math.Min(0.95, edge / 32767.0));
                    int thr = settings.GetInt("activation_threshold", -1);
                    if (thr >= 0) tc.SoftThreshold = Math.Max(0.05, Math.Min(0.95, thr / 32767.0));
                    // Handle Valve's spelling "soft_press_sytle" as well as "soft_press_style"
                    int sps = settings.GetInt("soft_press_sytle", settings.GetInt("soft_press_style", 0));
                    tc.ThresholdStyle = sps == 1 ? TriggerThresholdStyle.HairTrigger : TriggerThresholdStyle.Simple;
                }
                if (inputs != null)
                {
                    ButtonBinding soft = ParseInputBinding(inputs.Get("edge"), presetNames, res);
                    ButtonBinding full = ParseInputBinding(inputs.Get("click"), presetNames, res);
                    if (HasAnyBinding(soft)) tc.SoftPull = soft;
                    if (HasAnyBinding(full)) tc.FullPull = full;
                }
                return;
            }

            if (src == "joystick" || src == "right_joystick")
            {
                bool isRight = (src == "right_joystick");
                StickConfig sc = isRight ? set.RightStick : set.LeftStick;
                sc.OutputRightStick = isRight;
                if (mode == "dpad") sc.Mode = StickMode.DPad;
                else if (mode == "absolute_mouse" || mode == "joystick_mouse") sc.Mode = StickMode.AsMouse;
                else if (mode == "scrollwheel") sc.Mode = StickMode.ScrollWheel;
                else if (mode == "disabled") sc.Mode = StickMode.Disabled;
                else sc.Mode = StickMode.JoystickMove;

                if (settings != null)
                {
                    int dzIn = settings.GetInt("deadzone_inner_radius", -1);
                    if (dzIn >= 0) sc.InnerDeadzone = Math.Max(0.0, Math.Min(0.45, dzIn / 32767.0));
                    int dzOut = settings.GetInt("deadzone_outer_radius", -1);
                    if (dzOut > 0) sc.OuterDeadzone = Math.Max(0.55, Math.Min(1.0, dzOut / 32767.0));
                    int shape = settings.GetInt("deadzone_shape", 0);
                    sc.DeadzoneShape = shape == 1 ? DeadzoneShape.Cross : (shape == 2 ? DeadzoneShape.Square : DeadzoneShape.Circle);
                    int sens = settings.GetInt("sensitivity", -1);
                    if (sens > 0) sc.MouseSensitivity = Math.Max(0.4, Math.Min(2.5, sens / 100.0));
                    sc.InvertY = settings.GetInt("invert_y", 0) != 0;
                    sc.Haptic = ParseHaptic(settings.GetInt("haptic_intensity", 0));
                }
                if (inputs != null)
                {
                    ButtonBinding u = ParseInputBinding(inputs.Get("dpad_north"), presetNames, res);
                    ButtonBinding d = ParseInputBinding(inputs.Get("dpad_south"), presetNames, res);
                    ButtonBinding l = ParseInputBinding(inputs.Get("dpad_west"), presetNames, res);
                    ButtonBinding r = ParseInputBinding(inputs.Get("dpad_east"), presetNames, res);
                    ButtonBinding clk = ParseInputBinding(inputs.Get("click"), presetNames, res);
                    ButtonBinding tch = ParseInputBinding(inputs.Get("touch"), presetNames, res);
                    ButtonBinding outer = ParseInputBinding(inputs.Get("edge"), presetNames, res);
                    if (HasAnyBinding(u)) sc.DirUp = u;
                    if (HasAnyBinding(d)) sc.DirDown = d;
                    if (HasAnyBinding(l)) sc.DirLeft = l;
                    if (HasAnyBinding(r)) sc.DirRight = r;
                    if (HasAnyBinding(clk))
                    {
                        sc.ClickAction = clk;
                        set.SetButton(isRight ? ControlSlot.R3 : ControlSlot.L3, clk.Clone());
                    }
                    if (HasAnyBinding(tch)) sc.TouchAction = tch;
                    if (HasAnyBinding(outer)) sc.OuterRingBinding = outer;
                }
                return;
            }

            if (src == "left_trackpad" || src == "right_trackpad")
            {
                bool isRight = (src == "right_trackpad");
                TrackpadConfig pc = isRight ? set.RightPad : set.LeftPad;
                pc.OutputRightStick = isRight;
                if (mode == "absolute_mouse" || mode == "joystick_mouse" || mode == "mouse_joystick") pc.Mode = PadMode.AsMouse;
                else if (mode == "joystick_move" || mode == "joystick_camera") pc.Mode = PadMode.AsJoystick;
                else if (mode == "dpad") pc.Mode = PadMode.DPad;
                else if (mode == "scrollwheel") pc.Mode = PadMode.ScrollWheel;
                else if (mode == "four_buttons") pc.Mode = PadMode.ButtonPad;
                else if (mode == "single_button") pc.Mode = PadMode.ButtonPad;
                else pc.Mode = PadMode.Disabled;

                if (settings != null)
                {
                    pc.Trackball = settings.GetInt("trackball", 1) != 0;
                    int fric = settings.GetInt("friction", 1);
                    pc.Friction = fric <= 0 ? FrictionPreset.Low : (fric >= 2 ? FrictionPreset.High : FrictionPreset.Medium);
                    int sens = settings.GetInt("sensitivity", -1);
                    if (sens > 0) pc.Sensitivity = Math.Max(0.4, Math.Min(2.5, sens / 100.0));
                    pc.RotationDeg = Math.Max(-45.0, Math.Min(45.0, settings.GetDouble("rotation", 0.0)));
                    pc.RequiresClick = settings.GetInt("requires_click", 0) != 0;
                    pc.Haptic = ParseHaptic(settings.GetInt("haptic_intensity", 2));
                    int scType = settings.GetInt("scroll_type", 0);
                    pc.ScrollStyle = scType == 1 ? ScrollMode.Vertical : ScrollMode.Circular;
                }
                if (inputs != null)
                {
                    ButtonBinding clk = ParseInputBinding(inputs.Get("click"), presetNames, res);
                    ButtonBinding tch = ParseInputBinding(inputs.Get("touch"), presetNames, res);
                    ButtonBinding dtap = ParseInputBinding(inputs.Get("doubletap"), presetNames, res);
                    ButtonBinding u = ParseInputBinding(inputs.Get("dpad_north"), presetNames, res);
                    ButtonBinding d = ParseInputBinding(inputs.Get("dpad_south"), presetNames, res);
                    ButtonBinding l = ParseInputBinding(inputs.Get("dpad_west"), presetNames, res);
                    ButtonBinding r = ParseInputBinding(inputs.Get("dpad_east"), presetNames, res);
                    ButtonBinding cw = ParseInputBinding(inputs.Get("scroll_clockwise"), presetNames, res);
                    ButtonBinding ccw = ParseInputBinding(inputs.Get("scroll_counterclockwise"), presetNames, res);
                    if (HasAnyBinding(clk)) pc.ClickAction = clk;
                    if (HasAnyBinding(tch)) pc.TouchAction = tch;
                    if (HasAnyBinding(dtap)) pc.DoubleTapAction = dtap;
                    if (HasAnyBinding(u)) pc.DirUp = u;
                    if (HasAnyBinding(d)) pc.DirDown = d;
                    if (HasAnyBinding(l)) pc.DirLeft = l;
                    if (HasAnyBinding(r)) pc.DirRight = r;
                    if (HasAnyBinding(cw)) pc.ScrollCw = cw;
                    if (HasAnyBinding(ccw)) pc.ScrollCcw = ccw;
                }
                return;
            }

            if (src == "gyro")
            {
                GyroConfig gc = set.Gyro;
                if (mode == "gyro_to_mouse" || mode == "absolute_mouse") gc.Mode = GyroMode.AsMouse;
                else if (mode == "joystick_camera" || mode == "joystick_move") gc.Mode = GyroMode.AsJoystickRight;
                else gc.Mode = GyroMode.Off;
                if (settings != null)
                {
                    int sens = settings.GetInt("sensitivity", -1);
                    if (sens > 0) gc.Sensitivity = Math.Max(0.2, Math.Min(4.0, sens / 100.0));
                    int gb = settings.GetInt("gyro_button", -1);
                    if (gb >= 0) gc.Activation = MapGyroButton(gb);
                    int ax = settings.GetInt("gyro_axis", 0);
                    gc.SteerAxis = ax == 1 ? GyroSteerAxis.Roll : GyroSteerAxis.Yaw;
                    gc.Haptic = ParseHaptic(settings.GetInt("haptic_intensity", 0));
                }
            }
        }

        private static GyroActivation MapGyroButton(int valveId)
        {
            switch (valveId)
            {
                case 0: return GyroActivation.AlwaysOn;
                case 1: return GyroActivation.LeftTriggerSoft;
                case 2: return GyroActivation.RightTriggerSoft;
                case 3: return GyroActivation.LeftTriggerFull;
                case 4: return GyroActivation.RightTriggerFull;
                case 5: return GyroActivation.LeftPadTouch;
                case 6: return GyroActivation.RightPadTouch;
                case 7: return GyroActivation.L1;
                case 8: return GyroActivation.R1;
                case 9: return GyroActivation.L4;
                case 10: return GyroActivation.R4;
                case 15: return GyroActivation.RightStickTouch;
                case 16: return GyroActivation.LeftStickTouch;
                default: return GyroActivation.RightPadTouch;
            }
        }

        private static void MapSwitch(ActionSetConfig set, VdfNode inputs, string key, ControlSlot slot, Dictionary<string, string> presetNames, SteamImportResult res)
        {
            VdfNode node = inputs.Get(key);
            if (node == null) return;
            ButtonBinding b = ParseInputBinding(node, presetNames, res);
            if (HasAnyBinding(b)) set.SetButton(slot, b);
        }
    }

    internal sealed class SteamInputUsageMask
    {
        public bool Valid;
        public uint ClaimedButtons;
        public bool LeftTriggerAnalog;
        public bool RightTriggerAnalog;
        public bool LeftStickAxes;
        public bool RightStickAxes;
        public bool LeftPadSurface;
        public bool RightPadSurface;
        public bool LeftPadForce = false;
        public bool RightPadForce = false;
        public bool GyroActive;
        public string ActiveProfileSummary;

        public SteamInputUsageMask()
        {
            ClaimedButtons = Protocol.BtnSteam | Protocol.BtnQam;
            ActiveProfileSummary = "";
        }

        public void FilterTritonState(ref TritonState st)
        {
            st.Buttons &= ~ClaimedButtons;
            if (LeftTriggerAnalog) st.TrigL = 0;
            if (RightTriggerAnalog) st.TrigR = 0;
            if (LeftStickAxes) { st.Lsx = 0; st.Lsy = 0; }
            if (RightStickAxes) { st.Rsx = 0; st.Rsy = 0; }
            if (LeftPadSurface)
            {
                st.Lpx = 0;
                st.Lpy = 0;
                st.Lpp = 0;
                st.Buttons &= ~(Protocol.BtnLeftPadTouch | Protocol.BtnLeftPadClick);
            }
            else if (LeftPadForce)
            {
                st.Lpp = 0;
            }
            if (RightPadSurface)
            {
                st.Rpx = 0;
                st.Rpy = 0;
                st.Rpp = 0;
                st.Buttons &= ~(Protocol.BtnRightPadTouch | Protocol.BtnRightPadClick);
            }
            else if (RightPadForce)
            {
                st.Rpp = 0;
            }
            if (GyroActive) { st.Gx = 0; st.Gy = 0; st.Gz = 0; }
        }
    }

    internal sealed class SteamActiveProfileMonitor
    {
        private readonly object _lock = new object();
        private long _lastRefreshMs;
        private string _tritonPath = "";
        private DateTime _tritonWriteUtc = DateTime.MinValue;
        private SteamInputUsageMask _tritonMask;
        private string _neptunePath = "";
        private DateTime _neptuneWriteUtc = DateTime.MinValue;
        private SteamInputUsageMask _neptuneMask;

        // Cached controller_ui.txt state (authoritative active VDF path per controller slot)
        private static readonly object _uiLogLock = new object();
        private static string _uiLogPathCache = "";
        private static long _uiLogLenCache = -1;
        private static long _uiLogWriteTicksCache = -1;
        private static readonly bool[] _uiConnected = new bool[16];
        private static readonly bool[] _uiHasType = new bool[16];
        private static readonly bool[] _uiIsNeptune = new bool[16];
        private static readonly long[] _uiLastOrder = new long[16];
        private static readonly Dictionary<string, string> _uiPathBySlotApp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public SteamInputUsageMask GetMask(bool isSteamDeck)
        {
            lock (_lock)
            {
                return isSteamDeck ? _neptuneMask : _tritonMask;
            }
        }

        public void Refresh(string fgExe, int fgPid)
        {
            Refresh(fgExe, fgPid, false);
        }

        public void Refresh(string fgExe, int fgPid, bool force)
        {
            long nowMs = Environment.TickCount & 0x7FFFFFFF;
            if (!force && _lastRefreshMs != 0 && (nowMs - _lastRefreshMs) >= 0 && (nowMs - _lastRefreshMs) < 1000)
                return;
            _lastRefreshMs = nowMs;

            string steamRoot = SteamDiscovery.FindSteamRoot();
            if (string.IsNullOrEmpty(steamRoot)) return;

            string appKey = ResolveActiveAppKey(steamRoot, fgExe, fgPid);
            if (string.IsNullOrEmpty(appKey)) appKey = "413080";

            RefreshController(steamRoot, appKey, false);
            RefreshController(steamRoot, appKey, true);
        }

        public SteamInputUsageMask ParseFileForTest(string path, string appLabel)
        {
            return ParseProfileMask(path, appLabel);
        }

        private void RefreshController(string steamRoot, string appKey, bool isNeptune)
        {
            string resolved = ResolveProfilePath(steamRoot, appKey, isNeptune);
            DateTime wt = DateTime.MinValue;
            if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved))
            {
                try { wt = File.GetLastWriteTimeUtc(resolved); } catch { }
            }

            lock (_lock)
            {
                if (isNeptune)
                {
                    if (string.Equals(resolved, _neptunePath, StringComparison.OrdinalIgnoreCase) && wt == _neptuneWriteUtc && _neptuneMask != null)
                        return;
                }
                else
                {
                    if (string.Equals(resolved, _tritonPath, StringComparison.OrdinalIgnoreCase) && wt == _tritonWriteUtc && _tritonMask != null)
                        return;
                }
            }

            SteamInputUsageMask mask = (!string.IsNullOrEmpty(resolved) && File.Exists(resolved))
                ? ParseProfileMask(resolved, appKey)
                : new SteamInputUsageMask();

            lock (_lock)
            {
                if (isNeptune)
                {
                    _neptunePath = resolved ?? "";
                    _neptuneWriteUtc = wt;
                    _neptuneMask = mask;
                }
                else
                {
                    _tritonPath = resolved ?? "";
                    _tritonWriteUtc = wt;
                    _tritonMask = mask;
                }
            }
        }

        private static string ResolveActiveAppKey(string steamRoot, string fgExe, int fgPid)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("RunningAppID");
                        int appId = 0;
                        if (v is int) appId = (int)v;
                        else if (v != null) int.TryParse(v.ToString(), out appId);
                        if (appId > 0) return appId.ToString(CultureInfo.InvariantCulture);
                    }
                }
            }
            catch { }

            if (fgPid > 0 && !string.IsNullOrEmpty(fgExe) && ProcessHasSteamOverlay(fgPid))
            {
                string normExe = NormalizeAlnum(Path.GetFileNameWithoutExtension(fgExe));
                if (normExe.Length >= 3)
                {
                    string cfgRoot = Path.Combine(steamRoot, @"steamapps\common\Steam Controller Configs");
                    if (Directory.Exists(cfgRoot))
                    {
                        try
                        {
                            string[] userDirs = Directory.GetDirectories(cfgRoot);
                            for (int u = 0; u < userDirs.Length; u++)
                            {
                                string cdir = Path.Combine(userDirs[u], "config");
                                if (!Directory.Exists(cdir)) continue;
                                string[] appDirs = Directory.GetDirectories(cdir);
                                for (int i = 0; i < appDirs.Length; i++)
                                {
                                    string name = Path.GetFileName(appDirs[i]);
                                    int dummy;
                                    if (int.TryParse(name, out dummy)) continue;
                                    string normFolder = NormalizeAlnum(name);
                                    if (normFolder.Length >= 3 &&
                                        (normFolder == normExe || normFolder.Contains(normExe) || normExe.Contains(normFolder)))
                                    {
                                        return name;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }

            return "413080";
        }

        private static bool ProcessHasSteamOverlay(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    ProcessModuleCollection mods = p.Modules;
                    for (int i = 0; i < mods.Count; i++)
                    {
                        string mn = mods[i].ModuleName ?? "";
                        if (mn.IndexOf("GameOverlayRenderer", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static string NormalizeAlnum(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = char.ToLowerInvariant(s[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
            }
            return sb.ToString();
        }

        private static string TryResolveFromControllerUiLog(string steamRoot, string appKey, bool isNeptune)
        {
            if (string.IsNullOrEmpty(steamRoot)) return "";
            string logPath = Path.Combine(steamRoot, @"logs\controller_ui.txt");
            if (!File.Exists(logPath)) return "";

            lock (_uiLogLock)
            {
                try
                {
                    FileInfo fi = new FileInfo(logPath);
                    long len = fi.Length;
                    long ticks = fi.LastWriteTimeUtc.Ticks;
                    if (!string.Equals(logPath, _uiLogPathCache, StringComparison.OrdinalIgnoreCase) ||
                        len != _uiLogLenCache || ticks != _uiLogWriteTicksCache)
                    {
                        _uiLogPathCache = logPath;
                        _uiLogLenCache = len;
                        _uiLogWriteTicksCache = ticks;
                        Array.Clear(_uiConnected, 0, _uiConnected.Length);
                        Array.Clear(_uiHasType, 0, _uiHasType.Length);
                        Array.Clear(_uiIsNeptune, 0, _uiIsNeptune.Length);
                        Array.Clear(_uiLastOrder, 0, _uiLastOrder.Length);
                        _uiPathBySlotApp.Clear();

                        byte[] raw;
                        using (FileStream fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            long start = Math.Max(0L, fs.Length - 32768L);
                            fs.Seek(start, SeekOrigin.Begin);
                            int toRead = (int)(fs.Length - start);
                            raw = new byte[toRead];
                            int off = 0;
                            while (off < toRead)
                            {
                                int n = fs.Read(raw, off, toRead - off);
                                if (n <= 0) break;
                                off += n;
                            }
                            if (off < toRead)
                            {
                                byte[] shrunk = new byte[off];
                                Buffer.BlockCopy(raw, 0, shrunk, 0, off);
                                raw = shrunk;
                            }
                        }

                        string text = Encoding.UTF8.GetString(raw);
                        string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        int pendingAttrIdx = -1;
                        long seq = 0;

                        for (int i = 0; i < lines.Length; i++)
                        {
                            string line = lines[i];
                            string trimmed = line.Trim();

                            if (pendingAttrIdx >= 0 && trimmed.StartsWith("ProductID:", StringComparison.OrdinalIgnoreCase))
                            {
                                string pidStr = trimmed.Substring("ProductID:".Length).Trim();
                                int pid;
                                if (int.TryParse(pidStr, out pid) && pendingAttrIdx < _uiHasType.Length)
                                {
                                    _uiHasType[pendingAttrIdx] = true;
                                    _uiIsNeptune[pendingAttrIdx] = (pid == 4613);
                                }
                                pendingAttrIdx = -1;
                                continue;
                            }

                            int attrPos = line.IndexOf("!! Controller ", StringComparison.OrdinalIgnoreCase);
                            if (attrPos >= 0)
                            {
                                int after = attrPos + "!! Controller ".Length;
                                int sp = line.IndexOf(" attributes", after, StringComparison.OrdinalIgnoreCase);
                                if (sp > after)
                                {
                                    int idx;
                                    if (int.TryParse(line.Substring(after, sp - after).Trim(), out idx) && idx >= 0 && idx < 16)
                                        pendingAttrIdx = idx;
                                }
                                continue;
                            }

                            int lcPos = line.IndexOf("Loaded Config for ", StringComparison.OrdinalIgnoreCase);
                            if (lcPos >= 0)
                            {
                                int appPos = line.IndexOf(" for App ID ", lcPos, StringComparison.OrdinalIgnoreCase);
                                int ctrlPos = (appPos >= 0) ? line.IndexOf(", Controller ", appPos, StringComparison.OrdinalIgnoreCase) : -1;
                                int colonPos = (ctrlPos >= 0) ? line.IndexOf(": ", ctrlPos, StringComparison.Ordinal) : -1;
                                if (appPos >= 0 && ctrlPos > appPos && colonPos > ctrlPos)
                                {
                                    string appId = line.Substring(appPos + " for App ID ".Length, ctrlPos - (appPos + " for App ID ".Length)).Trim();
                                    string idxStr = line.Substring(ctrlPos + ", Controller ".Length, colonPos - (ctrlPos + ", Controller ".Length)).Trim();
                                    int idx;
                                    if (int.TryParse(idxStr, out idx) && idx >= 0 && idx < 16)
                                    {
                                        string normPath = line.Substring(colonPos + 2).Trim().Replace('/', '\\');
                                        if (!normPath.EndsWith("\\empty.vdf", StringComparison.OrdinalIgnoreCase) &&
                                            !string.Equals(normPath, "empty.vdf", StringComparison.OrdinalIgnoreCase))
                                        {
                                            _uiConnected[idx] = true;
                                            _uiPathBySlotApp[idx.ToString() + "|" + appId.ToLowerInvariant()] = normPath;
                                            _uiLastOrder[idx] = ++seq;
                                        }
                                    }
                                }
                                continue;
                            }

                            int connPos = line.IndexOf("] Controller ", StringComparison.OrdinalIgnoreCase);
                            if (connPos >= 0)
                            {
                                int after = connPos + "] Controller ".Length;
                                int discPos = line.IndexOf(" disconnected", after, StringComparison.OrdinalIgnoreCase);
                                if (discPos > after)
                                {
                                    int idx;
                                    if (int.TryParse(line.Substring(after, discPos - after).Trim(), out idx) && idx >= 0 && idx < 16)
                                    {
                                        _uiConnected[idx] = false;
                                        _uiLastOrder[idx] = 0;
                                        string prefix = idx.ToString() + "|";
                                        List<string> rm = new List<string>();
                                        foreach (KeyValuePair<string, string> kv in _uiPathBySlotApp)
                                            if (kv.Key.StartsWith(prefix, StringComparison.Ordinal)) rm.Add(kv.Key);
                                        for (int r = 0; r < rm.Count; r++) _uiPathBySlotApp.Remove(rm[r]);
                                    }
                                    continue;
                                }
                                int cPos = line.IndexOf(" connected", after, StringComparison.OrdinalIgnoreCase);
                                if (cPos > after)
                                {
                                    int idx;
                                    if (int.TryParse(line.Substring(after, cPos - after).Trim(), out idx) && idx >= 0 && idx < 16)
                                        _uiConnected[idx] = true;
                                }
                            }
                        }
                    }

                    // Select highest-order connected slot matching controller family
                    string appLower = (appKey ?? "413080").ToLowerInvariant();
                    string bestPath = "";
                    long bestOrder = -1;
                    for (int idx = 0; idx < 16; idx++)
                    {
                        if (!_uiConnected[idx]) continue;
                        if (_uiHasType[idx] && _uiIsNeptune[idx] != isNeptune) continue;
                        if (_uiLastOrder[idx] <= bestOrder) continue;

                        string cand;
                        if (_uiPathBySlotApp.TryGetValue(idx.ToString() + "|" + appLower, out cand) && File.Exists(cand))
                        {
                            bestPath = cand;
                            bestOrder = _uiLastOrder[idx];
                        }
                        else if (appLower == "413080" && _uiPathBySlotApp.TryGetValue(idx.ToString() + "|413080", out cand) && File.Exists(cand))
                        {
                            bestPath = cand;
                            bestOrder = _uiLastOrder[idx];
                        }
                    }
                    return bestPath;
                }
                catch { }
            }
            return "";
        }

        private static string ResolveProfilePath(string steamRoot, string appKey, bool isNeptune)
        {
            // 1. Authoritative: exact path Steam reported loading in logs\controller_ui.txt
            string fromLog = TryResolveFromControllerUiLog(steamRoot, appKey, isNeptune);
            if (!string.IsNullOrEmpty(fromLog) && File.Exists(fromLog))
                return fromLog;

            // 2. Same-family Steam Controller Configs (never cross-fall back Triton <-> Neptune!)
            string ctrlFile = isNeptune ? "controller_neptune.vdf" : "controller_triton.vdf";
            string cfgSetFile = isNeptune ? "configset_controller_neptune.vdf" : "configset_controller_triton.vdf";

            string cfgRoot = Path.Combine(steamRoot, @"steamapps\common\Steam Controller Configs");
            if (Directory.Exists(cfgRoot))
            {
                try
                {
                    string[] userDirs = Directory.GetDirectories(cfgRoot);
                    for (int i = 0; i < userDirs.Length; i++)
                    {
                        string cdir = Path.Combine(userDirs[i], "config");
                        if (!Directory.Exists(cdir)) continue;

                        // Per-serial configset_*.vdf (excluding configset_controller_*.vdf)
                        string[] serialSets = Directory.GetFiles(cdir, "configset_*.vdf");
                        for (int s = 0; s < serialSets.Length; s++)
                        {
                            string fn = Path.GetFileName(serialSets[s]);
                            if (fn.StartsWith("configset_controller_", StringComparison.OrdinalIgnoreCase)) continue;
                            string fromSerial = ResolveFromConfigSet(steamRoot, cdir, serialSets[s], appKey, ctrlFile);
                            if (!string.IsNullOrEmpty(fromSerial) && File.Exists(fromSerial)) return fromSerial;
                        }

                        string direct = Path.Combine(Path.Combine(cdir, appKey), ctrlFile);
                        if (File.Exists(direct)) return direct;

                        string fromSet = ResolveFromConfigSet(steamRoot, cdir, Path.Combine(cdir, cfgSetFile), appKey, ctrlFile);
                        if (!string.IsNullOrEmpty(fromSet) && File.Exists(fromSet)) return fromSet;
                    }
                }
                catch { }
            }

            // 3. Same-family controller_base fallback
            if (isNeptune)
            {
                string n1 = Path.Combine(steamRoot, @"controller_base\desktop_neptune.vdf");
                if (File.Exists(n1)) return n1;
                string n2 = Path.Combine(steamRoot, @"controller_base\steamdesktop.vdf");
                if (File.Exists(n2)) return n2;
            }
            else
            {
                string t1 = Path.Combine(steamRoot, @"controller_base\desktop_triton.vdf");
                if (File.Exists(t1)) return t1;
                string t2 = Path.Combine(steamRoot, @"controller_base\steamdesktop.vdf");
                if (File.Exists(t2)) return t2;
                string t3 = Path.Combine(steamRoot, @"controller_base\desktop_steamcontroller_gordon.vdf");
                if (File.Exists(t3)) return t3;
            }

            return "";
        }

        private static string ResolveFromConfigSet(string steamRoot, string configDir, string cfgSetPath, string appKey, string ctrlFile)
        {
            if (!File.Exists(cfgSetPath)) return "";
            try
            {
                VdfNode root = VdfCodec.Parse(File.ReadAllText(cfgSetPath, Encoding.UTF8));
                VdfNode cc = root.Get("controller_config");
                if (cc == null) return "";
                VdfNode entry = cc.Get(appKey);
                if (entry == null) return "";

                string autosave = entry.GetString("autosave", "");
                if (autosave == "1")
                {
                    string p = Path.Combine(Path.Combine(configDir, appKey), ctrlFile);
                    if (File.Exists(p)) return p;
                }

                string workshopId = entry.GetString("workshop", "");
                if (!string.IsNullOrEmpty(workshopId))
                {
                    string wsFolder = Path.Combine(steamRoot, @"steamapps\workshop\content\241100\" + workshopId);
                    if (Directory.Exists(wsFolder))
                    {
                        string[] files = Directory.GetFiles(wsFolder, "*.*", SearchOption.AllDirectories);
                        for (int i = 0; i < files.Length; i++)
                        {
                            string fn = files[i].ToLowerInvariant();
                            if (fn.EndsWith(".vdf") || fn.EndsWith("_legacy.bin")) return files[i];
                        }
                    }
                }

                string template = entry.GetString("template", "");
                if (!string.IsNullOrEmpty(template))
                {
                    string tp = Path.Combine(steamRoot, @"controller_base\templates\" + template);
                    if (File.Exists(tp)) return tp;
                }
            }
            catch { }
            return "";
        }

        private static SteamInputUsageMask ParseProfileMask(string path, string appKey)
        {
            SteamInputUsageMask mask = new SteamInputUsageMask();
            try
            {
                string text = File.ReadAllText(path, Encoding.UTF8);
                VdfNode root = VdfCodec.Parse(text);
                VdfNode cm = root.Get("controller_mappings");
                if (cm == null) return mask;

                string title = cm.GetString("title", Path.GetFileNameWithoutExtension(path));
                if (!string.IsNullOrEmpty(title) && title.StartsWith("#", StringComparison.Ordinal))
                {
                    if (string.Equals(title, "#SettingsControllerCfg_ConfigDesktop", StringComparison.OrdinalIgnoreCase))
                        title = "Steam Desktop Default";
                    else
                        title = Path.GetFileName(path);
                }
                mask.ActiveProfileSummary = "Steam: " + title + " (App " + appKey + ")";
                mask.Valid = true;

                Dictionary<string, VdfNode> groups = new Dictionary<string, VdfNode>(StringComparer.OrdinalIgnoreCase);
                List<VdfNode> gList = cm.GetAll("group");
                for (int i = 0; i < gList.Count; i++)
                {
                    string gid = gList[i].GetString("id", "");
                    if (!string.IsNullOrEmpty(gid)) groups[gid] = gList[i];
                }

                List<VdfNode> presets = cm.GetAll("preset");
                VdfNode activePreset = null;
                for (int i = 0; i < presets.Count; i++)
                {
                    if (presets[i].GetString("id", "") == "0")
                    {
                        activePreset = presets[i];
                        break;
                    }
                }
                if (activePreset == null && presets.Count > 0) activePreset = presets[0];

                bool sawSwitch = false;
                if (activePreset != null)
                {
                    VdfNode gsb = activePreset.Get("group_source_bindings");
                    if (gsb != null && gsb.Children != null)
                    {
                        for (int i = 0; i < gsb.Children.Count; i++)
                        {
                            VdfNode ch = gsb.Children[i];
                            if (ch.IsBlock || string.IsNullOrEmpty(ch.Value)) continue;
                            string[] parts = ch.Value.Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length < 1) continue;
                            string source = parts[0].ToLowerInvariant();
                            string state = (parts.Length >= 2) ? parts[1].ToLowerInvariant() : "active";
                            if (state != "active") continue;

                            VdfNode grp;
                            if (!groups.TryGetValue(ch.Key, out grp)) continue;
                            if (source == "switch") sawSwitch = true;
                            ApplyGroupToMask(mask, source, grp);
                        }
                    }

                    // VDF v2 (e.g. controller_base\steamdesktop.vdf) stores switch bindings directly on preset
                    VdfNode swBlock = activePreset.Get("switch_bindings");
                    if (swBlock != null)
                    {
                        VdfNode swBinds = swBlock.Get("bindings");
                        if (swBinds != null)
                        {
                            sawSwitch = true;
                            ApplySwitchBindingsNode(mask, swBinds);
                        }
                    }
                }

                if (!sawSwitch)
                {
                    for (int i = 0; i < gList.Count; i++)
                    {
                        if (gList[i].GetString("mode", "").Equals("switches", StringComparison.OrdinalIgnoreCase))
                            ApplyGroupToMask(mask, "switch", gList[i]);
                    }
                }
            }
            catch { }
            return mask;
        }

        private static bool HasActiveBindings(VdfNode inputNode)
        {
            if (inputNode == null) return false;
            if (!inputNode.IsBlock)
                return !string.IsNullOrEmpty(inputNode.Value) && inputNode.Value.Trim().Length > 0;
            VdfNode acts = inputNode.Get("activators");
            if (acts == null || acts.Children == null) return false;
            for (int i = 0; i < acts.Children.Count; i++)
            {
                VdfNode act = acts.Children[i];
                if (!act.IsBlock) continue;
                VdfNode binds = act.Get("bindings");
                if (binds == null || binds.Children == null) continue;
                for (int j = 0; j < binds.Children.Count; j++)
                {
                    VdfNode b = binds.Children[j];
                    if (!b.IsBlock && !string.IsNullOrEmpty(b.Value) && b.Value.Trim().Length > 0)
                        return true;
                }
            }
            return false;
        }

        private static bool HasAnyInputBinding(VdfNode inputs)
        {
            if (inputs == null || inputs.Children == null) return false;
            for (int i = 0; i < inputs.Children.Count; i++)
            {
                if (HasActiveBindings(inputs.Children[i])) return true;
            }
            return false;
        }

        private static void CheckBtn(SteamInputUsageMask mask, VdfNode inputs, string key, uint flag)
        {
            if (inputs == null) return;
            if (HasActiveBindings(inputs.Get(key))) mask.ClaimedButtons |= flag;
        }

        private static void ApplySwitchBindingsNode(SteamInputUsageMask mask, VdfNode inputs)
        {
            if (inputs == null) return;
            CheckBtn(mask, inputs, "button_escape", Protocol.BtnView);
            CheckBtn(mask, inputs, "button_menu", Protocol.BtnMenu);
            CheckBtn(mask, inputs, "left_bumper", Protocol.BtnL1);
            CheckBtn(mask, inputs, "right_bumper", Protocol.BtnR1);
            CheckBtn(mask, inputs, "button_back_left_upper", Protocol.BtnL4);
            CheckBtn(mask, inputs, "left_grip_upper", Protocol.BtnL4);
            CheckBtn(mask, inputs, "button_back_right_upper", Protocol.BtnR4);
            CheckBtn(mask, inputs, "right_grip_upper", Protocol.BtnR4);
            CheckBtn(mask, inputs, "button_back_left", Protocol.BtnL5);
            CheckBtn(mask, inputs, "left_grip", Protocol.BtnL5);
            CheckBtn(mask, inputs, "button_back_left_lower", Protocol.BtnL5);
            CheckBtn(mask, inputs, "left_grip_lower", Protocol.BtnL5);
            CheckBtn(mask, inputs, "button_back_right", Protocol.BtnR5);
            CheckBtn(mask, inputs, "right_grip", Protocol.BtnR5);
            CheckBtn(mask, inputs, "button_back_right_lower", Protocol.BtnR5);
            CheckBtn(mask, inputs, "right_grip_lower", Protocol.BtnR5);
            CheckBtn(mask, inputs, "button_capture", Protocol.BtnQam);
            CheckBtn(mask, inputs, "left_stick_click", Protocol.BtnL3);
            CheckBtn(mask, inputs, "right_stick_click", Protocol.BtnR3);
        }

        private static void ApplyGroupToMask(SteamInputUsageMask mask, string source, VdfNode grp)
        {
            string mode = grp.GetString("mode", "").ToLowerInvariant();
            if (mode == "disabled" || mode == "none") return;

            VdfNode inputs = grp.Get("inputs") ?? grp.Get("bindings");
            VdfNode settings = grp.Get("settings");

            if (source == "switch")
            {
                ApplySwitchBindingsNode(mask, inputs);
            }
            else if (source == "button_diamond")
            {
                CheckBtn(mask, inputs, "button_a", Protocol.BtnA);
                CheckBtn(mask, inputs, "button_b", Protocol.BtnB);
                CheckBtn(mask, inputs, "button_x", Protocol.BtnX);
                CheckBtn(mask, inputs, "button_y", Protocol.BtnY);
                if (mode == "dpad")
                {
                    CheckBtn(mask, inputs, "dpad_north", Protocol.BtnY);
                    CheckBtn(mask, inputs, "dpad_south", Protocol.BtnA);
                    CheckBtn(mask, inputs, "dpad_west", Protocol.BtnX);
                    CheckBtn(mask, inputs, "dpad_east", Protocol.BtnB);
                }
            }
            else if (source == "dpad")
            {
                CheckBtn(mask, inputs, "dpad_north", Protocol.BtnDpadUp);
                CheckBtn(mask, inputs, "dpad_south", Protocol.BtnDpadDown);
                CheckBtn(mask, inputs, "dpad_west", Protocol.BtnDpadLeft);
                CheckBtn(mask, inputs, "dpad_east", Protocol.BtnDpadRight);
            }
            else if (source == "left_trigger")
            {
                bool hasEdge = inputs != null && HasActiveBindings(inputs.Get("edge"));
                bool hasClick = inputs != null && HasActiveBindings(inputs.Get("click"));
                int outTrig = settings != null ? settings.GetInt("output_trigger", 1) : 1;
                if (hasEdge || (mode == "trigger" && outTrig != 0)) mask.LeftTriggerAnalog = true;
                if (hasClick) mask.ClaimedButtons |= Protocol.BtnLeftTrigClick;
            }
            else if (source == "right_trigger")
            {
                bool hasEdge = inputs != null && HasActiveBindings(inputs.Get("edge"));
                bool hasClick = inputs != null && HasActiveBindings(inputs.Get("click"));
                int outTrig = settings != null ? settings.GetInt("output_trigger", 2) : 2;
                if (hasEdge || (mode == "trigger" && outTrig != 0)) mask.RightTriggerAnalog = true;
                if (hasClick) mask.ClaimedButtons |= Protocol.BtnRightTrigClick;
            }
            else if (source == "joystick" || source == "left_joystick")
            {
                bool activeMode = IsAnalogOrMenuMode(mode);
                if (activeMode || HasDirectionalBinding(inputs)) mask.LeftStickAxes = true;
                CheckBtn(mask, inputs, "click", Protocol.BtnL3);
                CheckBtn(mask, inputs, "touch", Protocol.BtnLeftStickTouch);
            }
            else if (source == "right_joystick")
            {
                bool activeMode = IsAnalogOrMenuMode(mode);
                if (activeMode || HasDirectionalBinding(inputs)) mask.RightStickAxes = true;
                CheckBtn(mask, inputs, "click", Protocol.BtnR3);
                CheckBtn(mask, inputs, "touch", Protocol.BtnRightStickTouch);
            }
            else if (source == "left_trackpad")
            {
                if (IsAnalogOrMenuMode(mode) || mode == "single_button" || HasAnyInputBinding(inputs))
                    mask.LeftPadSurface = true;
                CheckBtn(mask, inputs, "click", Protocol.BtnLeftPadClick);
                CheckBtn(mask, inputs, "touch", Protocol.BtnLeftPadTouch);
            }
            else if (source == "right_trackpad")
            {
                if (IsAnalogOrMenuMode(mode) || mode == "single_button" || HasAnyInputBinding(inputs))
                    mask.RightPadSurface = true;
                CheckBtn(mask, inputs, "click", Protocol.BtnRightPadClick);
                CheckBtn(mask, inputs, "touch", Protocol.BtnRightPadTouch);
            }
            else if (source == "gyro")
            {
                mask.GyroActive = true;
                int gb = settings != null ? settings.GetInt("gyro_button", -1) : -1;
                switch (gb)
                {
                    case 1: case 3: mask.LeftTriggerAnalog = true; break;
                    case 2: case 4: mask.RightTriggerAnalog = true; break;
                    case 5: mask.ClaimedButtons |= Protocol.BtnLeftPadTouch; break;
                    case 6: mask.ClaimedButtons |= Protocol.BtnRightPadTouch; break;
                    case 7: mask.ClaimedButtons |= Protocol.BtnL1; break;
                    case 8: mask.ClaimedButtons |= Protocol.BtnR1; break;
                    case 9: mask.ClaimedButtons |= Protocol.BtnL4; break;
                    case 10: mask.ClaimedButtons |= Protocol.BtnR4; break;
                    case 15: mask.ClaimedButtons |= Protocol.BtnRightStickTouch; break;
                    case 16: mask.ClaimedButtons |= Protocol.BtnLeftStickTouch; break;
                }
            }
        }

        private static bool IsAnalogOrMenuMode(string mode)
        {
            return mode == "absolute_mouse" ||
                   mode == "relative_mouse" ||
                   mode == "mouse_joystick" ||
                   mode == "joystick_move" ||
                   mode == "joystick_mouse" ||
                   mode == "joystick_camera" ||
                   mode == "mouse_region" ||
                   mode == "flickstick" ||
                   mode == "scrollwheel" ||
                   mode == "touch_menu" ||
                   mode == "radial_menu" ||
                   mode == "hotbar" ||
                   mode == "dpad";
        }

        private static bool HasDirectionalBinding(VdfNode inputs)
        {
            if (inputs == null) return false;
            return HasActiveBindings(inputs.Get("dpad_north")) ||
                   HasActiveBindings(inputs.Get("dpad_south")) ||
                   HasActiveBindings(inputs.Get("dpad_east")) ||
                   HasActiveBindings(inputs.Get("dpad_west")) ||
                   HasActiveBindings(inputs.Get("edge"));
        }
    }
}
