using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

// Shared by the app (uninstall) and the setup program (install). Everything is per-user: no administrator rights needed.
namespace PomodoroBar
{
    static class Installer
    {
        public const string Version = "2.0.0";
        public const string AppName = "Pomodoro Bar";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PomodoroBar";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static string InstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\PomodoroBar"); }
        }
        public static string InstalledExe { get { return Path.Combine(InstallDir, "PomodoroBar.exe"); } }
        public static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"); } }
        public static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"); } }
        static string SettingsDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PomodoroBar"); } }
        static string PinDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"); } }

        public static bool IsInstalledCopy(string exePath)
        {
            return string.Equals(Path.GetFullPath(exePath), InstalledExe, StringComparison.OrdinalIgnoreCase);
        }

        // ---------- shortcuts (WScript.Shell through late binding: no extra references needed) ----------
        static object Com(object o, string name, BindingFlags f, params object[] a) { return o.GetType().InvokeMember(name, f, null, o, a); }

        public static void CreateShortcut(string lnkPath, string target, string description)
        {
            object sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            object l = Com(sh, "CreateShortcut", BindingFlags.InvokeMethod, lnkPath);
            Com(l, "TargetPath", BindingFlags.SetProperty, target);
            Com(l, "WorkingDirectory", BindingFlags.SetProperty, Path.GetDirectoryName(target));
            Com(l, "Description", BindingFlags.SetProperty, description);
            Com(l, "IconLocation", BindingFlags.SetProperty, target + ",0");
            Com(l, "Save", BindingFlags.InvokeMethod);
        }

        static string ShortcutTarget(string lnkPath)
        {
            try
            {
                object sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                object l = Com(sh, "CreateShortcut", BindingFlags.InvokeMethod, lnkPath);
                return (string)Com(l, "TargetPath", BindingFlags.GetProperty);
            }
            catch { return ""; }
        }

        // "Ours" = the installed copy, or the copy that is running right now (a portable one). Other copies are left alone.
        static bool IsOurPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                string p = Path.GetFullPath(path.Trim('"'));
                return string.Equals(p, InstalledExe, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p, Process.GetCurrentProcess().MainModule.FileName, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        static bool PointsToUs(string lnk) { return IsOurPath(ShortcutTarget(lnk)); }

        // ---------- Windows "Installed apps" entry ----------
        public static void RegisterUninstall(string exe)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", AppName);
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "Pomodoro Bar");
                k.SetValue("DisplayIcon", exe);
                k.SetValue("InstallLocation", Path.GetDirectoryName(exe));
                k.SetValue("UninstallString", "\"" + exe + "\" --uninstall");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", 100, RegistryValueKind.DWord);   // KB
            }
        }

        public static void SetAutostart(string exe, bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (k == null) return;
                if (on) k.SetValue("PomodoroBar", "\"" + exe + "\" --minimized");
                else
                {
                    string cur = k.GetValue("PomodoroBar") as string;
                    if (cur != null && IsOurPath(cur.Replace(" --minimized", ""))) k.DeleteValue("PomodoroBar", false);
                }
            }
        }

        // Closes running copies of the app that live in the install folder (never this process, never copies elsewhere).
        public static void StopApp()
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcessesByName("PomodoroBar"))
            {
                try
                {
                    if (p.Id != me && string.Equals(p.MainModule.FileName, InstalledExe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); }
                }
                catch { }
                p.Dispose();
            }
        }

        // Removes everything the app ever created. Returns true if the program file itself is scheduled for deletion.
        public static bool Uninstall()
        {
            StopApp();
            try { SetAutostart(null, false); } catch { }
            try
            {
                if (Directory.Exists(PinDir))
                    foreach (string f in Directory.GetFiles(PinDir, "*.lnk")) if (PointsToUs(f)) try { File.Delete(f); } catch { }
            }
            catch { }
            foreach (string l in new string[] { StartMenuLink, DesktopLink })
                try { if (File.Exists(l) && PointsToUs(l)) File.Delete(l); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
            try { if (Directory.Exists(SettingsDir)) Directory.Delete(SettingsDir, true); } catch { }

            // A running program can't delete itself: a hidden helper removes the install folder a moment after we exit.
            string me = Process.GetCurrentProcess().MainModule.FileName;
            if (!IsInstalledCopy(me)) return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"" + InstallDir + "\"");
                psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }
    }
}
