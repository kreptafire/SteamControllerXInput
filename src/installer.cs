using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SteamControllerXInputSetup
{
    internal static class Native
    {
        public const uint DIGCF_PRESENT = 0x02;
        public const uint DIGCF_DEVICEINTERFACE = 0x10;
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

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevsW(ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, uint Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, uint MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        [DllImport("shell32.dll")]
        public static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        private const uint WM_CLOSE = 0x0010;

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
                    string title = sb.ToString();
                    if (title.IndexOf("Steam Controller (Xinput) — Configurator", StringComparison.OrdinalIgnoreCase) >= 0)
                        PostMessageW(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        public static bool IsViGEmInstalled()
        {
            try
            {
                Guid g = VIGEM_BUS_GUID;
                IntPtr h = SetupDiGetClassDevsW(ref g, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
                if (h == INVALID_HANDLE_VALUE || h == IntPtr.Zero) return false;
                try
                {
                    SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
                    did.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    return SetupDiEnumDeviceInterfaces(h, IntPtr.Zero, ref g, 0, ref did);
                }
                finally { SetupDiDestroyDeviceInfoList(h); }
            }
            catch { return false; }
        }

        public static string FindUsbipExe()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files\USBip\usbip.exe",
                @"C:\Program Files (x86)\USBip\usbip.exe"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                try { if (File.Exists(candidates[i])) return candidates[i]; }
                catch { }
            }
            try
            {
                string envPath = Environment.GetEnvironmentVariable("PATH") ?? "";
                string[] parts = envPath.Split(';');
                for (int i = 0; i < parts.Length; i++)
                {
                    string d = (parts[i] ?? "").Trim();
                    if (d.Length == 0) continue;
                    string p = Path.Combine(d, "usbip.exe");
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return "";
        }

        public static bool IsUsbipInstalled()
        {
            return !string.IsNullOrEmpty(FindUsbipExe());
        }

        public static bool IsUsbipDriverLoaded()
        {
            string exe = FindUsbipExe();
            if (string.IsNullOrEmpty(exe)) return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.Arguments = "port";
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    if (!p.WaitForExit(2500))
                    {
                        try { p.Kill(); } catch { }
                        return false;
                    }
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }
    }

    internal static class InstallOps
    {
        public const string AppTitle = "Steam Controller (Xinput)";
        public const string DeckTitle = "Steam Deck (Xinput)";
        public const string DefaultX360Title = "Controller (Xbox 360 For Windows)";
        public const string AppVersion = "1.5.16";
        public const string Publisher = "kreptafire";
        public const string UninstallKeyName = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\SteamControllerXInput";
        public const string OemKeyPath = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_045E&PID_02A2";
        public const string OemDeckKeyPath = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_045E&PID_02A1";
        public const string DefaultX360OemKeyPath = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_045E&PID_028E";
        public const string OemAuxDeckKeyPath = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1209&PID_DF01";
        public const string OemAuxScKeyPath = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1209&PID_DF02";
        public const string OemNativeDeckKeyPath = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_28DE&PID_1205";
        public const string ViGEmDownloadUrl = "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe";
        public const string ViGEmExpectedSha256 = "89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A";
        public const string UsbipDownloadUrl = "https://github.com/vadimgrn/usbip-win2/releases/download/v.0.9.8.1/USBip-0.9.8.1-x64.exe";
        public const string UsbipExpectedSha256 = "38CAD6D4432B52D5BB9409D9AD03B72FDFFC4ADA4CD3A48FBECA1A2752A8518A";

        public static string MachineInstallDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam Controller XInput"); } }
        public static string UserInstallDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Steam Controller XInput"); } }

        public static bool IsAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static void StopDaemon()
        {
            try
            {
                Process[] procs = Process.GetProcessesByName("sc_xinput_bridge");
                foreach (Process p in procs)
                {
                    try { p.Kill(); p.WaitForExit(2000); } catch { }
                }
            }
            catch { }
            Native.CloseConfiguratorWindows();
            Thread.Sleep(250);
        }

        public static void ExtractResource(string name, string destPath)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(name))
            {
                if (s == null)
                    throw new InvalidOperationException("Missing embedded resource: " + name);
                using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    s.CopyTo(fs);
            }
        }

        public static void CreateShortcut(string lnkPath, string targetPath, string workDir, string args, string description)
        {
            string dir = Path.GetDirectoryName(lnkPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            Type scType = sc.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetPath });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
            if (!string.IsNullOrEmpty(args))
                scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { args });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { description });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { targetPath + ",0" });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        }

        public static void SetOemName(bool includeMachine)
        {
            string[,] pairs = new string[,]
            {
                { OemKeyPath, AppTitle },
                { OemDeckKeyPath, DeckTitle },
                { DefaultX360OemKeyPath, DefaultX360Title },
                { OemAuxDeckKeyPath, "Steam Deck (Aux)" },
                { OemAuxScKeyPath, "Steam Controller (Aux)" },
                { OemNativeDeckKeyPath, "Steam Deck" }
            };
            for (int i = 0; i < pairs.GetLength(0); i++)
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(pairs[i, 0]))
                        if (k != null) k.SetValue("OEMName", pairs[i, 1], RegistryValueKind.String);
                }
                catch { }
            }
            if (includeMachine)
            {
                for (int i = 0; i < pairs.GetLength(0); i++)
                {
                    try
                    {
                        using (RegistryKey k = Registry.LocalMachine.CreateSubKey(pairs[i, 0]))
                            if (k != null) k.SetValue("OEMName", pairs[i, 1], RegistryValueKind.String);
                    }
                    catch { }
                }
            }
        }

        public static void DownloadAndInstallViGEm(Action<string> onStatus, bool silent)
        {
            if (Native.IsViGEmInstalled()) return;
            string tmpPath = Path.Combine(Path.GetTempPath(), "ViGEmBus_1.22.0_Setup.exe");
            try
            {
                if (onStatus != null) onStatus("Downloading ViGEmBus v1.22.0...");
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2 on .NET 4.0
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "SteamControllerXInput-Setup/" + AppVersion);
                    wc.DownloadFile(ViGEmDownloadUrl, tmpPath);
                }

                if (onStatus != null) onStatus("Verifying ViGEmBus SHA-256 checksum...");
                string actualHash;
                using (FileStream fs = File.OpenRead(tmpPath))
                using (SHA256 sha = SHA256.Create())
                {
                    actualHash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToUpperInvariant();
                }
                if (!string.Equals(actualHash, ViGEmExpectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ViGEmBus download SHA-256 checksum mismatch.");

                if (onStatus != null) onStatus("Installing ViGEmBus driver...");
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = tmpPath;
                psi.Arguments = "/exenoui /qn /norestart";
                psi.UseShellExecute = true;
                if (!IsAdmin()) psi.Verb = "runas";
                int exitCode = -1;
                using (Process p = Process.Start(psi))
                {
                    if (p != null) { p.WaitForExit(); exitCode = p.ExitCode; }
                }

                for (int i = 0; i < 12; i++)
                {
                    if (Native.IsViGEmInstalled()) return;
                    Thread.Sleep(250);
                }

                if (exitCode != 0 && !silent && !Native.IsViGEmInstalled())
                {
                    if (onStatus != null) onStatus("Running ViGEmBus setup wizard...");
                    ProcessStartInfo psiUi = new ProcessStartInfo();
                    psiUi.FileName = tmpPath;
                    psiUi.UseShellExecute = true;
                    if (!IsAdmin()) psiUi.Verb = "runas";
                    using (Process p2 = Process.Start(psiUi))
                    {
                        if (p2 != null) p2.WaitForExit();
                    }
                }
            }
            finally
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            }
        }

        public static bool DownloadAndInstallUsbip(Action<string> onStatus, bool silent)
        {
            if (Native.IsUsbipInstalled()) return !Native.IsUsbipDriverLoaded();
            string tmpPath = Path.Combine(Path.GetTempPath(), "USBip-0.9.8.1-x64.exe");
            try
            {
                if (onStatus != null) onStatus("Downloading USBip driver v0.9.8.1...");
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2 on .NET 4.0
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "SteamControllerXInput-Setup/" + AppVersion);
                    wc.DownloadFile(UsbipDownloadUrl, tmpPath);
                }

                if (onStatus != null) onStatus("Verifying USBip SHA-256 checksum...");
                string actualHash;
                using (FileStream fs = File.OpenRead(tmpPath))
                using (SHA256 sha = SHA256.Create())
                {
                    actualHash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToUpperInvariant();
                }
                if (!string.Equals(actualHash, UsbipExpectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("USBip download SHA-256 checksum mismatch.");

                if (onStatus != null) onStatus("Installing USBip driver (Aux & Native Steam Input)...");
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = tmpPath;
                psi.Arguments = "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES";
                psi.UseShellExecute = true;
                if (!IsAdmin()) psi.Verb = "runas";
                int exitCode = -1;
                using (Process p = Process.Start(psi))
                {
                    if (p != null) { p.WaitForExit(); exitCode = p.ExitCode; }
                }

                for (int i = 0; i < 12; i++)
                {
                    if (Native.IsUsbipInstalled())
                        return !Native.IsUsbipDriverLoaded();
                    Thread.Sleep(250);
                }

                if (exitCode != 0 && !silent && !Native.IsUsbipInstalled())
                {
                    MessageBox.Show(
                        "USBip driver (usbip-win2) did not complete automatic installation.\n\n" +
                        "Please install USBip-0.9.8.1-x64.exe manually from:\n" +
                        "https://github.com/vadimgrn/usbip-win2/releases/latest\n\n" +
                        "Without it, (Aux) flight joystick and native Steam Input mode will be unavailable.",
                        AppTitle,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
                return false;
            }
            finally
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            }
        }

        public static void ShowFinishAndMaybeRestart(IWin32Window owner, string installDir, bool launchAfter, bool rebootNeeded)
        {
            if (!rebootNeeded)
            {
                if (owner != null)
                    MessageBox.Show(owner, "Installed successfully to:\n" + installDir, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                else
                    MessageBox.Show("Installed successfully to:\n" + installDir, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string msg =
                "Installed successfully to:\n" + installDir + "\n\n" +
                "The USBip driver (usbip-win2) requires a Windows restart before Steam Controller/Deck (Aux) and native Steam Input mode will activate.\n\n" +
                "Restart Windows now?";
            DialogResult dr = owner != null
                ? MessageBox.Show(owner, msg, AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Information)
                : MessageBox.Show(msg, AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Information);

            if (dr == DialogResult.Yes)
            {
                try
                {
                    Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                catch { }
            }
            else if (launchAfter)
            {
                try
                {
                    string exePath = Path.Combine(installDir, "sc_xinput_bridge.exe");
                    if (File.Exists(exePath))
                        Process.Start("explorer.exe", "\"" + exePath + "\"");
                }
                catch { }
            }
        }

        public static void RunInstall(bool machineInstall, bool autostart, bool launchAfter, string gremlinPluginDir, bool installViGEm, bool installUsbip, bool silent, Action<string> onStatus, out bool rebootNeeded)
        {
            bool usbipInstalledNow = false;
            if (installViGEm && !Native.IsViGEmInstalled())
                DownloadAndInstallViGEm(onStatus, silent);
            if (installUsbip && !Native.IsUsbipInstalled())
                usbipInstalledNow = DownloadAndInstallUsbip(onStatus, silent);
            rebootNeeded = usbipInstalledNow || (Native.IsUsbipInstalled() && !Native.IsUsbipDriverLoaded());

            if (onStatus != null) onStatus("Installing Steam Controller (Xinput)...");
            string dir = machineInstall ? MachineInstallDir : UserInstallDir;
            string exePath = Path.Combine(dir, "sc_xinput_bridge.exe");
            string dsuPyPath = Path.Combine(dir, "dsu_gyro.py");
            string uninstPath = Path.Combine(dir, "Uninstall.exe");

            StopDaemon();
            Directory.CreateDirectory(dir);

            ExtractResource("sc_xinput_bridge.exe", exePath);
            ExtractResource("dsu_gyro.py", dsuPyPath);

            string selfPath = Application.ExecutablePath;
            if (!string.Equals(Path.GetFullPath(selfPath), Path.GetFullPath(uninstPath), StringComparison.OrdinalIgnoreCase))
                File.Copy(selfPath, uninstPath, true);

            if (!string.IsNullOrEmpty(gremlinPluginDir) && Directory.Exists(gremlinPluginDir))
            {
                File.Copy(dsuPyPath, Path.Combine(gremlinPluginDir, "dsu_gyro.py"), true);
            }

            SetOemName(machineInstall);

            string progRoot = machineInstall
                ? Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
                : Environment.GetFolderPath(Environment.SpecialFolder.Programs);

            string menuFolder = Path.Combine(progRoot, "Steam Controller XInput");
            Directory.CreateDirectory(menuFolder);
            CreateShortcut(Path.Combine(menuFolder, AppTitle + ".lnk"), exePath, dir, "", "Steam Controller (Xinput) Driver Emulator");
            CreateShortcut(Path.Combine(menuFolder, "Uninstall.lnk"), uninstPath, dir, "/uninstall", "Uninstall Steam Controller (Xinput)");

            // Migrate autostart from legacy Startup/CommonStartup shortcuts to per-user HKCU\Run
            // so normal-integrity tray toggles work instantaneously without UAC.
            foreach (Environment.SpecialFolder sf in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup })
            {
                string sd;
                try { sd = Environment.GetFolderPath(sf); } catch { continue; }
                if (string.IsNullOrEmpty(sd)) continue;
                foreach (string oldName in new[] { "SC XInput Bridge.lnk", "Steam Controller XInput.lnk" })
                {
                    string oldLnk = Path.Combine(sd, oldName);
                    if (File.Exists(oldLnk)) { try { File.Delete(oldLnk); } catch { } }
                }
            }
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (autostart)
                        rk.SetValue("SteamControllerXInput", "\"" + exePath + "\"", RegistryValueKind.String);
                    else
                        rk.DeleteValue("SteamControllerXInput", false);
                }
            }
            catch { }

            RegistryKey root = machineInstall ? Registry.LocalMachine : Registry.CurrentUser;
            using (RegistryKey u = root.CreateSubKey(UninstallKeyName))
            {
                u.SetValue("DisplayName", AppTitle);
                u.SetValue("DisplayVersion", AppVersion);
                u.SetValue("Publisher", Publisher);
                u.SetValue("InstallLocation", dir);
                u.SetValue("DisplayIcon", exePath + ",0");
                u.SetValue("UninstallString", "\"" + uninstPath + "\" /uninstall");
                u.SetValue("QuietUninstallString", "\"" + uninstPath + "\" /uninstall /silent");
                u.SetValue("URLInfoAbout", "https://github.com/kreptafire/SteamControllerXInput");
                int estKb = (int)Math.Max(1, (new FileInfo(exePath).Length + new FileInfo(uninstPath).Length + new FileInfo(dsuPyPath).Length) / 1024);
                u.SetValue("EstimatedSize", estKb, RegistryValueKind.DWord);
                u.SetValue("NoModify", 1, RegistryValueKind.DWord);
                u.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }

            try { Native.SHChangeNotify(0x08000000u, 0x0000u, IntPtr.Zero, IntPtr.Zero); } catch { }

            if (launchAfter && !(rebootNeeded && !silent))
            {
                // Launch through explorer.exe so elevated installs still run the tray daemon at normal user integrity
                Process.Start("explorer.exe", "\"" + exePath + "\"");
            }
        }

        public static bool IsMachineInstalledAt(string dir)
        {
            return dir.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase);
        }

        public static void RunUninstall()
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(Application.ExecutablePath));
            bool machine = IsMachineInstalledAt(dir);
            StopDaemon();

            string progRoot = machine
                ? Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
                : Environment.GetFolderPath(Environment.SpecialFolder.Programs);

            string menuFolder = Path.Combine(progRoot, "Steam Controller XInput");
            if (Directory.Exists(menuFolder)) { try { Directory.Delete(menuFolder, true); } catch { } }
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (rk != null) rk.DeleteValue("SteamControllerXInput", false);
                }
            }
            catch { }
            foreach (Environment.SpecialFolder sf in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup })
            {
                string sd;
                try { sd = Environment.GetFolderPath(sf); } catch { continue; }
                if (string.IsNullOrEmpty(sd)) continue;
                foreach (string oldName in new[] { "SC XInput Bridge.lnk", "Steam Controller XInput.lnk" })
                {
                    string oldLnk = Path.Combine(sd, oldName);
                    if (File.Exists(oldLnk)) { try { File.Delete(oldLnk); } catch { } }
                }
            }

            try
            {
                RegistryKey root = machine ? Registry.LocalMachine : Registry.CurrentUser;
                root.DeleteSubKeyTree(UninstallKeyName, false);
            }
            catch { }

            string cmd = string.Format("/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"{0}\"", dir);
            Process.Start(new ProcessStartInfo("cmd.exe", cmd) { CreateNoWindow = true, UseShellExecute = false });
        }

        public static bool RelaunchElevated(string args)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = args,
                    Verb = "runas",
                    UseShellExecute = true
                });
                return true;
            }
            catch { return false; }
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly RadioButton _rbMachine;
        private readonly RadioButton _rbUser;
        private readonly CheckBox _chkViGEm;
        private readonly CheckBox _chkUsbip;
        private readonly CheckBox _chkAutoStart;
        private readonly CheckBox _chkLaunch;
        private readonly CheckBox _chkGremlin;
        private readonly TextBox _txtGremlin;
        private readonly Button _btnInstall;
        private readonly Label _lblStatus;

        public SetupForm()
        {
            Text = "Steam Controller (Xinput) Setup v" + InstallOps.AppVersion;
            ClientSize = new Size(500, 390);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(18, 22, 28);
            ForeColor = Color.FromArgb(226, 234, 244);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Controls.Add(new Label
            {
                Text = "Steam Controller (Xinput) Driver Emulator Setup",
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(88, 212, 255),
                Location = new Point(18, 14),
                Size = new Size(464, 24)
            });

            int y = 44;
            bool vigemOk = Native.IsViGEmInstalled();
            Controls.Add(new Label
            {
                Text = vigemOk ? "ViGEmBus Driver: Installed (Ready)" : "ViGEmBus Driver: NOT FOUND (required)",
                ForeColor = vigemOk ? Color.FromArgb(52, 211, 118) : Color.FromArgb(245, 166, 35),
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                Location = new Point(18, y),
                Size = new Size(vigemOk ? 464 : 290, 20)
            });

            _chkViGEm = new CheckBox
            {
                Text = "Automatically download and install ViGEmBus driver (v1.22.0, signed)",
                Checked = !vigemOk,
                Visible = !vigemOk,
                ForeColor = ForeColor,
                Location = new Point(20, y + 22),
                Size = new Size(460, 22)
            };
            Controls.Add(_chkViGEm);

            if (!vigemOk)
            {
                LinkLabel lnk = new LinkLabel
                {
                    Text = "Download manually",
                    LinkColor = Color.FromArgb(96, 188, 255),
                    Location = new Point(312, y),
                    Size = new Size(168, 18),
                    TextAlign = ContentAlignment.MiddleRight
                };
                lnk.Click += (s, e) => Process.Start("https://github.com/nefarius/ViGEmBus/releases/latest");
                Controls.Add(lnk);
                y += 46;
            }
            else
            {
                y += 22;
            }

            bool usbipOk = Native.IsUsbipInstalled();
            bool usbipReady = usbipOk && Native.IsUsbipDriverLoaded();
            Controls.Add(new Label
            {
                Text = usbipReady
                    ? "USBip Driver (Aux & Native Steam Input): Installed (Ready)"
                    : (usbipOk
                        ? "USBip Driver: Installed - Windows restart required"
                        : "USBip Driver (Aux & Native Steam Input): NOT FOUND (Aux & Steam Input)"),
                ForeColor = usbipReady ? Color.FromArgb(52, 211, 118) : Color.FromArgb(245, 166, 35),
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                Location = new Point(18, y),
                Size = new Size(usbipOk ? 464 : 352, 20)
            });

            _chkUsbip = new CheckBox
            {
                Text = "Automatically download and install USBip driver (v0.9.8.1, signed)",
                Checked = !usbipOk,
                Visible = !usbipOk,
                ForeColor = ForeColor,
                Location = new Point(20, y + 22),
                Size = new Size(460, 22)
            };
            Controls.Add(_chkUsbip);

            if (!usbipOk)
            {
                LinkLabel lnkUsbip = new LinkLabel
                {
                    Text = "Download manually",
                    LinkColor = Color.FromArgb(96, 188, 255),
                    Location = new Point(370, y),
                    Size = new Size(110, 18),
                    TextAlign = ContentAlignment.MiddleRight
                };
                lnkUsbip.Click += (s, e) => Process.Start("https://github.com/vadimgrn/usbip-win2/releases/latest");
                Controls.Add(lnkUsbip);
                y += 48;
            }
            else
            {
                y += 26;
            }

            _rbMachine = new RadioButton
            {
                Text = "All Users - Machine Install (C:\\Program Files\\Steam Controller XInput\\)",
                Checked = true,
                ForeColor = ForeColor,
                Location = new Point(20, y),
                Size = new Size(460, 22)
            };
            y += 26;
            _rbUser = new RadioButton
            {
                Text = "Current User Only - Local Install (%LOCALAPPDATA%\\Programs\\Steam Controller XInput\\)",
                ForeColor = ForeColor,
                Location = new Point(20, y),
                Size = new Size(460, 22)
            };
            y += 34;
            Controls.Add(_rbMachine);
            Controls.Add(_rbUser);

            _chkAutoStart = new CheckBox { Text = "Start automatically at Windows login", Checked = true, ForeColor = ForeColor, Location = new Point(20, y), Size = new Size(400, 22) };
            y += 24;
            _chkLaunch = new CheckBox { Text = "Launch Steam Controller (Xinput) after install", Checked = true, ForeColor = ForeColor, Location = new Point(20, y), Size = new Size(400, 22) };
            y += 28;
            string defaultJg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Joystick Gremlin");
            _chkGremlin = new CheckBox { Text = "Also copy Joystick Gremlin DSU gyro plugin (dsu_gyro.py):", Checked = Directory.Exists(defaultJg), ForeColor = ForeColor, Location = new Point(20, y), Size = new Size(455, 22) };
            y += 26;
            _txtGremlin = new TextBox { Text = defaultJg, Location = new Point(40, y), Size = new Size(364, 23) };
            Button btnBrowse = new Button { Text = "Browse...", Location = new Point(410, y - 1), Size = new Size(72, 25), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(40, 48, 60), ForeColor = ForeColor };
            btnBrowse.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK) _txtGremlin.Text = fbd.SelectedPath;
                }
            };
            Controls.AddRange(new Control[] { _chkAutoStart, _chkLaunch, _chkGremlin, _txtGremlin, btnBrowse });
            y += 46;

            _lblStatus = new Label
            {
                Text = "",
                Location = new Point(18, y + 8),
                Size = new Size(268, 20),
                ForeColor = Color.FromArgb(96, 188, 255),
                Font = new Font("Segoe UI", 8.5f)
            };
            Controls.Add(_lblStatus);

            _btnInstall = new Button
            {
                Text = "Install",
                Location = new Point(292, y),
                Size = new Size(94, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(32, 130, 74),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.0f, FontStyle.Bold)
            };
            Button btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(394, y),
                Size = new Size(88, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(48, 56, 68),
                ForeColor = ForeColor
            };
            btnCancel.Click += (s, e) => Close();
            _btnInstall.Click += OnInstallClick;
            Controls.Add(_btnInstall);
            Controls.Add(btnCancel);
            ClientSize = new Size(500, y + 50);
        }

        private void SetStatus(string msg)
        {
            _lblStatus.Text = msg;
            Application.DoEvents();
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            bool machine = _rbMachine.Checked;
            bool installVigem = _chkViGEm.Checked;
            bool installUsbip = _chkUsbip.Checked;
            string gDir = _chkGremlin.Checked ? _txtGremlin.Text.Trim() : "";
            if (machine && !InstallOps.IsAdmin())
            {
                string args = "/install-machine"
                    + (_chkAutoStart.Checked ? "" : " /no-autostart")
                    + (_chkLaunch.Checked ? "" : " /no-launch")
                    + (installVigem ? " /install-vigem" : "")
                    + (installUsbip ? " /install-usbip" : "");
                if (!string.IsNullOrEmpty(gDir)) args += " \"/gremlin-dir=" + gDir + "\"";
                if (InstallOps.RelaunchElevated(args))
                    Close();
                return;
            }
            _btnInstall.Enabled = false;
            try
            {
                bool rebootNeeded;
                InstallOps.RunInstall(machine, _chkAutoStart.Checked, _chkLaunch.Checked, gDir, installVigem, installUsbip, false, SetStatus, out rebootNeeded);
                SetStatus(rebootNeeded ? "Restart required" : "Installed!");
                InstallOps.ShowFinishAndMaybeRestart(this, machine ? InstallOps.MachineInstallDir : InstallOps.UserInstallDir, _chkLaunch.Checked, rebootNeeded);
                Close();
            }
            catch (Exception ex)
            {
                _btnInstall.Enabled = true;
                SetStatus("");
                MessageBox.Show(this, "Install failed: " + ex.Message, InstallOps.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool machineFlag = false, userFlag = false, uninstFlag = false, silent = false, autostart = true, launch = true, installViGEm = false, installUsbip = false;
            string gremlinDir = "";

            foreach (string a in args)
            {
                string low = a.ToLowerInvariant();
                if (low == "/install-machine") machineFlag = true;
                else if (low == "/install-user") userFlag = true;
                else if (low == "/uninstall") uninstFlag = true;
                else if (low == "/silent") silent = true;
                else if (low == "/no-autostart") autostart = false;
                else if (low == "/no-launch") launch = false;
                else if (low == "/install-vigem") installViGEm = true;
                else if (low == "/no-vigem") installViGEm = false;
                else if (low == "/install-usbip") installUsbip = true;
                else if (low == "/no-usbip") installUsbip = false;
                else if (low.StartsWith("/gremlin-dir=")) gremlinDir = a.Substring("/gremlin-dir=".Length).Trim('"');
            }

            if (uninstFlag)
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(Application.ExecutablePath));
                if (InstallOps.IsMachineInstalledAt(dir) && !InstallOps.IsAdmin())
                {
                    return InstallOps.RelaunchElevated("/uninstall" + (silent ? " /silent" : "")) ? 0 : 1;
                }
                if (!silent)
                {
                    DialogResult r = MessageBox.Show("Uninstall " + InstallOps.AppTitle + "?", InstallOps.AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r != DialogResult.Yes) return 0;
                }
                InstallOps.RunUninstall();
                return 0;
            }

            if (machineFlag || userFlag)
            {
                bool machine = machineFlag;
                if (machine && !InstallOps.IsAdmin())
                {
                    string passArgs = "/install-machine"
                        + (silent ? " /silent" : "")
                        + (autostart ? "" : " /no-autostart")
                        + (launch ? "" : " /no-launch")
                        + (installViGEm ? " /install-vigem" : "")
                        + (installUsbip ? " /install-usbip" : "");
                    if (!string.IsNullOrEmpty(gremlinDir)) passArgs += " \"/gremlin-dir=" + gremlinDir + "\"";
                    return InstallOps.RelaunchElevated(passArgs) ? 0 : 1;
                }
                try
                {
                    bool rebootNeeded;
                    InstallOps.RunInstall(machine, autostart, launch, gremlinDir, installViGEm, installUsbip, silent, null, out rebootNeeded);
                    if (!silent)
                        InstallOps.ShowFinishAndMaybeRestart(null, machine ? InstallOps.MachineInstallDir : InstallOps.UserInstallDir, launch, rebootNeeded);
                    return 0;
                }
                catch (Exception ex)
                {
                    if (!silent)
                        MessageBox.Show("Install failed: " + ex.Message, InstallOps.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 2;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
            return 0;
        }
    }
}
