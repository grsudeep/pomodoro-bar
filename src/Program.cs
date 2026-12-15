using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using WinTimer = System.Windows.Forms.Timer;

[assembly: System.Reflection.AssemblyTitle("Pomodoro Bar")]
[assembly: System.Reflection.AssemblyProduct("Pomodoro Bar")]
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]

namespace PomodoroBar
{
    // ------------------------------------------------------------------ model
    enum Phase { Focus, Short, Long }
    enum RunState { Idle, Running, Paused, Ringing }

    class Preset
    {
        public string Name { get; set; }
        public int Focus { get; set; }
        public int Short { get; set; }
        public int Long { get; set; }
        public int Every { get; set; }

        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

        public static Preset Make(int focus, int sh, int lo, int every)
        {
            Preset p = new Preset { Focus = Clamp(focus, 1, 240), Short = Clamp(sh, 1, 120), Long = Clamp(lo, 1, 180), Every = Clamp(every, 1, 12) };
            p.Name = p.Focus + " min";   // timers are named by their length
            return p;
        }
        public static Preset Parse(string s)
        {
            string[] a = s.Split('|');
            int f, sh, lo, ev;
            if (a.Length < 5) return null;
            if (!int.TryParse(a[1], out f) || !int.TryParse(a[2], out sh) ||
                !int.TryParse(a[3], out lo) || !int.TryParse(a[4], out ev)) return null;
            return Make(f, sh, lo, ev);
        }
        public string Serialize() { return Name + "|" + Focus + "|" + Short + "|" + Long + "|" + Every; }
        public override string ToString()
        {
            return Name + "     focus " + Focus + "  ·  break " + Short + "  ·  long break " + Long + "  ·  every " + Every + " sessions";
        }
    }

    // --------------------------------------------------------------- settings
    static class Cfg
    {
        public static List<Preset> Presets = new List<Preset>();
        public static string CurrentName = "30 min";
        public static bool AutoStart = false;
        public static bool MiniVisible = true;
        public static string StatDate = "";
        public static int StatDone = 0;
        public static int Scale = 60; // seconds per "minute" (1 with --fast, for testing)
        public static string Task = "";
        public static int MiniAlign = 0;      // mini-bar position along the taskbar: 0 start (left/top), 1 center, 2 end (right/bottom)
        public static string State = "";      // running/paused timer, so it survives a restart
        public static List<string> Recent = new List<string>(); // "name|minutes", newest first

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PomodoroBar"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.txt"); } }
        static string Today() { return DateTime.Now.ToString("yyyy-MM-dd"); }

        public static void AddRecent(string name, int min)
        {
            name = name.Replace('|', '/').Trim();
            if (name.Length == 0) return;
            for (int i = Recent.Count - 1; i >= 0; i--)
                if (Recent[i].Substring(0, Recent[i].LastIndexOf('|')).Equals(name, StringComparison.OrdinalIgnoreCase)) Recent.RemoveAt(i);
            Recent.Insert(0, name + "|" + min);
            while (Recent.Count > 12) Recent.RemoveAt(Recent.Count - 1);
            Save();
        }
        // min < 0 removes every entry with that name
        public static void RemoveRecent(string name, int min)
        {
            for (int i = Recent.Count - 1; i >= 0; i--)
            {
                string r = Recent[i]; int k = r.LastIndexOf('|');
                if (r.Substring(0, k) != name) continue;
                int m; int.TryParse(r.Substring(k + 1), out m);
                if (min < 0 || m == min) Recent.RemoveAt(i);
            }
            Save();
        }
        public static void ClearRecent() { Recent.Clear(); Save(); }

        public static void Load()
        {
            Presets.Clear();
            int ver = 0;
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string raw in File.ReadAllLines(FilePath))
                    {
                        int i = raw.IndexOf('=');
                        if (i <= 0) continue;
                        string k = raw.Substring(0, i).Trim();
                        string v = raw.Substring(i + 1).Trim();
                        if (k == "ver") int.TryParse(v, out ver);
                        else if (k == "preset") { Preset p = Preset.Parse(v); if (p != null) Presets.Add(p); }
                        else if (k == "current") CurrentName = v;
                        else if (k == "task") Task = v;
                        else if (k == "state") State = v;
                        else if (k == "minialign") { int a; if (int.TryParse(v, out a) && a >= 0 && a <= 2) MiniAlign = a; }
                        else if (k == "recent") { if (v.LastIndexOf('|') > 0) Recent.Add(v); }
                        else if (k == "autostart") AutoStart = v == "1";
                        else if (k == "statdate") StatDate = v;
                        else if (k == "statdone") { int n; if (int.TryParse(v, out n)) StatDone = n; }
                    }
                }
            }
            catch { }
            if (ver < 2) Presets.Clear();   // v1 had named presets (Classic...); replace with length-named tiles
            if (Presets.Count == 0)
            {
                Presets.Add(Preset.Make(10, 2, 8, 4));
                Presets.Add(Preset.Make(30, 5, 15, 4));
                Presets.Add(Preset.Make(60, 10, 30, 4));
                CurrentName = "30 min";
            }
            if (StatDate != Today()) { StatDate = Today(); StatDone = 0; }
        }

        public static bool NoSave;        // set while uninstalling so the settings folder is not re-created

        public static void Save()
        {
            if (NoSave) return;
            try
            {
                Directory.CreateDirectory(Dir);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("ver=2");
                foreach (Preset p in Presets) sb.AppendLine("preset=" + p.Serialize());
                sb.AppendLine("current=" + CurrentName);
                sb.AppendLine("task=" + Task.Replace('\r', ' ').Replace('\n', ' '));
                sb.AppendLine("state=" + State);
                sb.AppendLine("minialign=" + MiniAlign);
                foreach (string r in Recent) sb.AppendLine("recent=" + r);
                sb.AppendLine("autostart=" + (AutoStart ? "1" : "0"));
                sb.AppendLine("statdate=" + StatDate);
                sb.AppendLine("statdone=" + StatDone);
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch { }
        }

        public static Preset Find(string name)
        {
            foreach (Preset p in Presets) if (p.Name == name) return p;
            return Presets[Math.Min(1, Presets.Count - 1)];
        }

        public static int DoneToday()
        {
            if (StatDate != Today()) { StatDate = Today(); StatDone = 0; }
            return StatDone;
        }
        public static void AddDone() { DoneToday(); StatDone++; }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool GetRunAtLogin()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) { return k != null && k.GetValue("PomodoroBar") != null; } }
            catch { return false; }
        }
        public static void SetRunAtLogin(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue("PomodoroBar", "\"" + Application.ExecutablePath + "\" --minimized");
                    else k.DeleteValue("PomodoroBar", false);
                }
            }
            catch { }
        }
    }

    // ----------------------------------------------------------------- engine
    class Engine
    {
        public Preset P;
        public Phase Ph = Phase.Focus;
        public RunState St = RunState.Idle;
        public int Session = 1;
        public string Task = "";
        public bool Quick;            // a one-off custom timer (single countdown, no break cycle)
        Preset prev;
        DateTime end;
        double pausedRem;

        public event Action Changed;
        public event Action<Phase> Finished;

        public Engine(Preset p) { P = p; pausedRem = Dur(Ph); }

        double Dur(Phase ph)
        {
            int m = ph == Phase.Focus ? P.Focus : (ph == Phase.Short ? P.Short : P.Long);
            return m * (double)Cfg.Scale;
        }
        public double Total { get { return Dur(Ph); } }
        public double Remaining
        {
            get
            {
                if (St == RunState.Running) return Math.Max(0, (end - DateTime.UtcNow).TotalSeconds);
                if (St == RunState.Ringing) return 0;
                return pausedRem;
            }
        }
        void Fire() { if (Changed != null) Changed(); }

        public void SetPreset(Preset p)
        {
            Quick = false; P = p; Ph = Phase.Focus; Session = 1; St = RunState.Idle; pausedRem = Dur(Ph); Fire();
        }
        // change "focus sessions before the long break" on the fly
        public void SetEvery(int v)
        {
            if (Quick) return;
            P.Every = Math.Max(1, Math.Min(12, v));
            if (Session > P.Every) Session = P.Every;
            Fire();
        }
        public void StartQuick(string name, int minutes)
        {
            if (!Quick) prev = P;
            P = Preset.Make(minutes, 5, 15, 1); P.Name = "Custom";
            Quick = true; Task = name; Ph = Phase.Focus; Session = 1;
            St = RunState.Idle; pausedRem = Dur(Ph);
            Start();
        }
        void EndQuick()
        {
            Quick = false;
            P = (prev != null && Cfg.Presets.Contains(prev)) ? prev : Cfg.Find(Cfg.CurrentName);
            Task = ""; Ph = Phase.Focus; Session = 1; St = RunState.Idle; pausedRem = Dur(Ph);
        }
        // ---- survive a restart: only running / paused timers are saved
        public string SaveState()
        {
            string common = (int)Ph + "|" + Session + "|";
            string tail = "|" + (Quick ? 1 : 0) + "|" + P.Focus;
            if (St == RunState.Running) return "R|" + common + end.Ticks + tail;
            if (St == RunState.Paused) return "P|" + common + pausedRem.ToString("R", CultureInfo.InvariantCulture) + tail;
            return "";
        }
        public void Restore(string s)
        {
            try
            {
                if (string.IsNullOrEmpty(s)) return;
                string[] a = s.Split('|');
                if (a.Length < 6) return;
                int ph = int.Parse(a[1]), session = int.Parse(a[2]), minutes = int.Parse(a[5]);
                bool quick = a[4] == "1";
                Preset before = P;
                if (quick) { P = Preset.Make(minutes, 5, 15, 1); P.Name = "Custom"; }
                else if (P.Focus != minutes) return;           // the saved timer no longer exists
                Phase phase = (Phase)ph;
                if (a[0] == "R")
                {
                    DateTime e = new DateTime(long.Parse(a[3]), DateTimeKind.Utc);
                    if (e <= DateTime.UtcNow) { P = before; return; }   // it ran out while the app was closed
                    end = e; St = RunState.Running;
                }
                else if (a[0] == "P") { pausedRem = double.Parse(a[3], CultureInfo.InvariantCulture); St = RunState.Paused; }
                else { P = before; return; }
                Quick = quick; if (quick) prev = before;
                Ph = phase; Session = Math.Max(1, Math.Min(P.Every, session));
            }
            catch { }
        }

        public void Start()
        {
            if (St == RunState.Idle || St == RunState.Paused)
            {
                end = DateTime.UtcNow.AddSeconds(pausedRem); St = RunState.Running; Fire();
            }
        }
        public void Pause()
        {
            if (St == RunState.Running) { pausedRem = Remaining; St = RunState.Paused; Fire(); }
        }
        public void Toggle()
        {
            if (St == RunState.Running) Pause();
            else if (St == RunState.Ringing) Dismiss();
            else Start();
        }
        public void Reset() { St = RunState.Idle; pausedRem = Dur(Ph); Fire(); }
        public void Skip() { Advance(St == RunState.Running); }
        public void Dismiss() { if (St == RunState.Ringing) Advance(Cfg.AutoStart); }

        void Advance(bool autoStart)
        {
            if (Quick) { EndQuick(); Fire(); return; }
            if (Ph == Phase.Focus) Ph = Session >= P.Every ? Phase.Long : Phase.Short;
            else if (Ph == Phase.Short) { Ph = Phase.Focus; Session++; }
            else { Ph = Phase.Focus; Session = 1; }
            pausedRem = Dur(Ph);
            St = RunState.Idle;
            if (autoStart) { end = DateTime.UtcNow.AddSeconds(pausedRem); St = RunState.Running; }
            Fire();
        }
        public void Tick()
        {
            if (St == RunState.Running && Remaining <= 0)
            {
                St = RunState.Ringing;
                if (Ph == Phase.Focus) { Cfg.AddDone(); }
                if (Finished != null) Finished(Ph);
                Fire();
            }
        }
    }

    // ------------------------------------------------------------------ chime
    class Chime
    {
        SoundPlayer sp;
        public void Play()
        {
            try
            {
                if (sp == null) { sp = new SoundPlayer(new MemoryStream(Make())); sp.Load(); }
                sp.Play();
            }
            catch { SystemSounds.Asterisk.Play(); }
        }
        public void Stop() { if (sp != null) { try { sp.Stop(); } catch { } } }

        // Soft bell arpeggio (E major), synthesised once in memory (~100 KB).
        static byte[] Make()
        {
            const int sr = 22050;
            int n = (int)(sr * 2.7);
            float[] buf = new float[n];
            double[] freqs = { 659.25, 830.61, 987.77, 1318.51 };
            for (int k = 0; k < freqs.Length; k++)
            {
                int s0 = (int)(k * 0.28 * sr);
                double f = freqs[k];
                for (int i = s0; i < n; i++)
                {
                    double t = (i - s0) / (double)sr;
                    double env = (1 - Math.Exp(-t * 400)) * Math.Exp(-t * 2.6);
                    if (t > 0.1 && env < 0.0002) break;
                    double v = Math.Sin(2 * Math.PI * f * t)
                             + 0.30 * Math.Sin(2 * Math.PI * f * 2 * t) * Math.Exp(-t * 4)
                             + 0.10 * Math.Sin(2 * Math.PI * f * 3.01 * t) * Math.Exp(-t * 6);
                    buf[i] += (float)(v * env * 0.16);
                }
            }
            MemoryStream ms = new MemoryStream();
            BinaryWriter w = new BinaryWriter(ms);
            int dataLen = n * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataLen);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
            w.Write((short)1); w.Write((short)1); w.Write(sr); w.Write(sr * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataLen);
            for (int i = 0; i < n; i++)
            {
                float x = buf[i]; if (x > 1f) x = 1f; if (x < -1f) x = -1f;
                w.Write((short)(x * 32000));
            }
            w.Flush();
            return ms.ToArray();
        }
    }

    // ---------------------------------------------------------- native / COM
    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
    class TaskbarList { }

    [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList3
    {
        [PreserveSig] int HrInit();
        [PreserveSig] int AddTab(IntPtr h);
        [PreserveSig] int DeleteTab(IntPtr h);
        [PreserveSig] int ActivateTab(IntPtr h);
        [PreserveSig] int SetActiveAlt(IntPtr h);
        [PreserveSig] int MarkFullscreenWindow(IntPtr h, [MarshalAs(UnmanagedType.Bool)] bool f);
        [PreserveSig] int SetProgressValue(IntPtr h, ulong done, ulong total);
        [PreserveSig] int SetProgressState(IntPtr h, int flags);
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public uint cbSize; public IntPtr hWnd; public uint uCallbackMessage; public uint uEdge; public RECT rc; public IntPtr lParam; }
        [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        public static bool TaskbarAutoHide()
        {
            try
            {
                APPBARDATA d = new APPBARDATA(); d.cbSize = (uint)Marshal.SizeOf(typeof(APPBARDATA));
                return (SHAppBarMessage(4, ref d).ToUInt64() & 1) != 0;   // ABM_GETSTATE, ABS_AUTOHIDE
            }
            catch { return false; }
        }

        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool FlashWindowEx(ref FLASHWINFO f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SetCurrentProcessExplicitAppUserModelID(string id);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr64(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong32(IntPtr h, int i, int v);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr64(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong32(IntPtr h, int i);
        // An owned window is always kept above its owner by Windows, with no delay and no flicker.
        public static IntPtr GetOwner(IntPtr h) { return IntPtr.Size == 8 ? GetWindowLongPtr64(h, -8) : new IntPtr(GetWindowLong32(h, -8)); }
        public static void SetOwner(IntPtr h, IntPtr owner)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(h, -8, owner); else SetWindowLong32(h, -8, owner.ToInt32());
        }

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public static void Flash(IntPtr h, bool on)
        {
            FLASHWINFO f = new FLASHWINFO();
            f.cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO));
            f.hwnd = h;
            f.dwFlags = on ? 15u : 0u;   // ALL | TIMERNOFG  /  STOP
            f.uCount = uint.MaxValue;
            FlashWindowEx(ref f);
        }
        public static void Trim()
        {
            try
            {
                GC.Collect();
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
        }
    }

    // ------------------------------------------------------------ theme / ui
    class Theme
    {
        public bool AppLight, TaskLight;
        public Color Bg, Card, CardHover, Border, Fg, Sub, Track, MiniBg, MiniBorder;
        public static Theme Cur;

        static bool Read(string name)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k != null) { object v = k.GetValue(name); if (v is int) return ((int)v) != 0; }
                }
            }
            catch { }
            return true;
        }
        public static void Refresh()
        {
            Theme t = new Theme();
            t.AppLight = Read("AppsUseLightTheme");
            t.TaskLight = Read("SystemUsesLightTheme");
            if (t.AppLight)
            {
                t.Bg = Color.FromArgb(245, 245, 248); t.Card = Color.FromArgb(255, 255, 255); t.CardHover = Color.FromArgb(235, 235, 241);
                t.Border = Color.FromArgb(224, 224, 230); t.Fg = Color.FromArgb(24, 24, 28); t.Sub = Color.FromArgb(112, 112, 124);
                t.Track = Color.FromArgb(226, 226, 232);
            }
            else
            {
                t.Bg = Color.FromArgb(24, 24, 28); t.Card = Color.FromArgb(40, 40, 46); t.CardHover = Color.FromArgb(54, 54, 62);
                t.Border = Color.FromArgb(56, 56, 64); t.Fg = Color.FromArgb(242, 242, 245); t.Sub = Color.FromArgb(152, 152, 164);
                t.Track = Color.FromArgb(46, 46, 54);
            }
            if (t.TaskLight) { t.MiniBg = Color.FromArgb(250, 250, 250); t.MiniBorder = Color.FromArgb(205, 205, 205); }
            else { t.MiniBg = Color.FromArgb(46, 46, 46); t.MiniBorder = Color.FromArgb(88, 88, 88); }
            Cur = t;
        }
    }

    static class UI
    {
        public static float S = 1f;
        public static string Face = "Segoe UI", FaceD = "Segoe UI";
        static Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        static string Pick(string want, string fallback)
        {
            try { using (new FontFamily(want)) { return want; } } catch { return fallback; }
        }
        public static void Init()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) S = g.DpiX / 96f;
            Face = Pick("Segoe UI Variable Text", "Segoe UI");
            FaceD = Pick("Segoe UI Variable Display", "Segoe UI");
        }
        public static int Px(int v) { return (int)Math.Round(v * S); }
        static Font Get(string face, float pt, bool bold)
        {
            string k = face + "|" + pt + "|" + bold;
            Font f;
            if (!fonts.TryGetValue(k, out f)) { f = new Font(face, pt, bold ? FontStyle.Bold : FontStyle.Regular); fonts[k] = f; }
            return f;
        }
        public static Font F(float pt, bool bold) { return Get(Face, pt, bold); }
        public static Font FD(float pt, bool bold) { return Get(FaceD, pt, bold); }

        public static Color PhaseColor(Phase p)
        {
            if (p == Phase.Focus) return Color.FromArgb(240, 84, 70);
            if (p == Phase.Short) return Color.FromArgb(36, 178, 112);
            return Color.FromArgb(82, 138, 240);
        }
        public static Color Amber { get { return Color.FromArgb(245, 166, 35); } }
        public static string PhaseName(Phase p)
        {
            if (p == Phase.Focus) return "Focus";
            if (p == Phase.Short) return "Short break";
            return "Long break";
        }
        public static string Fmt(double sec)
        {
            int s = (int)Math.Ceiling(sec - 0.0001);
            if (s < 0) s = 0;
            return string.Format("{0:00}:{1:00}", s / 60, s % 60);
        }
        public static void Dwm(IntPtr h, int attr, int val) { Native.DwmSetWindowAttribute(h, attr, ref val, 4); }
        public static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }
        public static void StyleWindow(IntPtr h)
        {
            Theme t = Theme.Cur;
            Dwm(h, 20, t.AppLight ? 0 : 1);           // dark title bar
            Dwm(h, 35, ColorRef(t.Bg));               // caption colour = window colour (Windows 11)
            Dwm(h, 36, ColorRef(t.Fg));               // caption text
            Dwm(h, 34, ColorRef(t.Bg));               // border
        }
    }

    static class Gfx
    {
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
    }

    // ------------------------------------------------- lightweight controls
    enum BtnKind { Primary, Soft, Ghost }

    // Flat rounded button, drawn by hand. Repaints only on hover / press / text change.
    class Btn : Control, IButtonControl
    {
        public BtnKind Kind = BtnKind.Soft;
        public Color Accent = Color.FromArgb(240, 84, 70);
        public Color TextColor = Color.Empty;
        public bool Selected;
        public float Radius = 12;
        bool hover, down;
        DialogResult dr = DialogResult.None;

        public Btn()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; TabStop = true; Font = UI.F(10.5f, true);
        }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Space || base.IsInputKey(keyData); }
        protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); if (e.KeyCode == Keys.Space) PerformClick(); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        public DialogResult DialogResult { get { return dr; } set { dr = value; } }
        // Expose as a real push button to screen readers / UI Automation.
        class Access : Control.ControlAccessibleObject
        {
            Btn b;
            public Access(Btn owner) : base(owner) { b = owner; }
            public override AccessibleRole Role { get { return AccessibleRole.PushButton; } }
            public override string Name { get { return b.Text; } set { } }
            public override string DefaultAction { get { return "Press"; } }
            public override void DoDefaultAction() { b.PerformClick(); }
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new Access(this); }
        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled) OnClick(EventArgs.Empty); }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Form f = FindForm();
            if (dr != DialogResult.None && f != null) f.DialogResult = dr;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Theme t = Theme.Cur;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill = Color.Empty, txt = TextColor;
            bool border = false;
            if (Kind == BtnKind.Primary)
            {
                fill = Accent;
                if (!Enabled) fill = Gfx.Mix(Accent, t.Bg, 0.6f);
                else if (down) fill = Gfx.Mix(Accent, Color.Black, 0.18f);
                else if (hover) fill = Gfx.Mix(Accent, Color.White, 0.14f);
                if (txt.IsEmpty) txt = Color.White;
            }
            else if (Kind == BtnKind.Soft)
            {
                fill = down ? Gfx.Mix(t.CardHover, t.Bg, 0.3f) : (hover ? t.CardHover : t.Card);
                border = true;
                if (txt.IsEmpty) txt = Enabled ? t.Fg : t.Sub;
            }
            else
            {
                if (hover || down) fill = t.Card;
                if (txt.IsEmpty) txt = hover ? t.Fg : t.Sub;
            }
            using (GraphicsPath p = Gfx.Round(r, UI.Px((int)Radius)))
            {
                if (!fill.IsEmpty) using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (border && !Selected) using (Pen pen = new Pen(t.Border, 1f)) g.DrawPath(pen, p);
            }
            if (Selected)
            {
                RectangleF ri = new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f);
                using (GraphicsPath p = Gfx.Round(ri, UI.Px((int)Radius) - 1))
                using (Pen pen = new Pen(Accent, 2f)) g.DrawPath(pen, p);
            }
            if (Focused && ShowFocusCues)   // keyboard focus outline (only after Tab, never after a mouse click)
            {
                RectangleF rf = new RectangleF(2.5f, 2.5f, Width - 5.5f, Height - 5.5f);
                using (GraphicsPath p = Gfx.Round(rf, Math.Max(2, UI.Px((int)Radius) - 2)))
                using (Pen pen = new Pen(t.Fg, 1.5f)) { pen.DashStyle = DashStyle.Dot; g.DrawPath(pen, p); }
            }
            StringFormat sf = new StringFormat(); sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
            using (SolidBrush b = new SolidBrush(txt)) g.DrawString(Text, Font, b, new RectangleF(0, 0, Width, Height), sf);
        }
    }

    // "- 4 +" control used for "focus sessions before the long break".
    class Stepper : Control, IMessageFilter
    {
        public int Min = 1, Max = 12;
        public string Caption = "";
        int val = 4;
        public event Action<int> Changed;

        public Stepper()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = true;
        }
        // keyboard: arrow keys change the value
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!Enabled) return;
            if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Set(val + 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Set(val - 1); e.Handled = true; }
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        // mouse wheel works while hovering, without having to click the control first
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Application.AddMessageFilter(this); }
        protected override void OnHandleDestroyed(EventArgs e) { Application.RemoveMessageFilter(this); base.OnHandleDestroyed(e); }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A || !Enabled || !Visible || !IsHandleCreated) return false;
            Form f = FindForm();
            if (f == null || f != Form.ActiveForm) return false;
            if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) return false;
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            Set(val + (delta > 0 ? 1 : -1));
            return true;
        }
        public int Value { get { return val; } set { int v = Math.Max(Min, Math.Min(Max, value)); if (v != val) { val = v; Invalidate(); } } }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        Rectangle PlusR() { int s = UI.Px(30); return new Rectangle(Width - s, (Height - s) / 2, s, s); }
        Rectangle MinusR() { int s = UI.Px(30); return new Rectangle(Width - s - UI.Px(46) - s, (Height - s) / 2, s, s); }

        void Set(int v)
        {
            v = Math.Max(Min, Math.Min(Max, v));
            if (v == val) return;
            val = v; Invalidate();
            if (Changed != null) Changed(val);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            if (MinusR().Contains(e.Location)) Set(val - 1);
            else if (PlusR().Contains(e.Location)) Set(val + 1);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = (Enabled && (MinusR().Contains(e.Location) || PlusR().Contains(e.Location))) ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Theme t = Theme.Cur;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (GraphicsPath p = Gfx.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), UI.Px(12)))
            {
                using (SolidBrush b = new SolidBrush(t.Card)) g.FillPath(b, p);
                bool cue = Focused && ShowFocusCues;
                using (Pen pen = new Pen(cue ? t.Fg : t.Border, cue ? 1.6f : 1f)) g.DrawPath(pen, p);
            }
            Color fg = Enabled ? t.Fg : t.Sub;
            StringFormat sfL = new StringFormat(); sfL.LineAlignment = StringAlignment.Center; sfL.FormatFlags = StringFormatFlags.NoWrap;
            using (SolidBrush b = new SolidBrush(fg))
                g.DrawString(Caption, UI.F(10f, false), b, new RectangleF(UI.Px(14), 0, Width - UI.Px(130), Height), sfL);
            foreach (int pass in new int[] { 0, 1 })
            {
                Rectangle r = pass == 0 ? MinusR() : PlusR();
                using (SolidBrush b = new SolidBrush(t.CardHover)) g.FillEllipse(b, r);
                using (Pen pen = new Pen(Enabled ? t.Fg : t.Sub, 1.8f))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, a = UI.Px(5);
                    g.DrawLine(pen, cx - a, cy, cx + a, cy);
                    if (pass == 1) g.DrawLine(pen, cx, cy - a, cx, cy + a);
                }
            }
            StringFormat sfC = new StringFormat(); sfC.Alignment = StringAlignment.Center; sfC.LineAlignment = StringAlignment.Center;
            using (SolidBrush b = new SolidBrush(fg))
                g.DrawString(Enabled ? val.ToString() : "—", UI.FD(13f, true), b, new RectangleF(MinusR().Right, 0, UI.Px(46), Height), sfC);
        }
    }

    // Rounded text field (hosts a borderless TextBox). Optional digits-only mode with Up/Down arrows.
    class RoundText : Control
    {
        public TextBox Tb;
        public bool Numeric;
        public bool Spin;            // show up/down arrows inside the field (numeric fields)
        public int Step = 1;         // arrows / Up / Down move in steps of this size, snapping to multiples of it
        public int Min = 1, Max = 240;
        string cue = "";

        // +1 / -1: move to the next / previous multiple of Step (12 -> 15 -> 20; 12 -> 10 -> 5), clamped to Min..Max
        public void Bump(int dir)
        {
            int v = IntValue, nv;
            if (Step <= 1) nv = v + dir;
            else if (dir > 0) nv = (v / Step + 1) * Step;
            else nv = (v % Step == 0) ? v - Step : (v / Step) * Step;
            Tb.Text = Math.Max(Min, Math.Min(Max, nv)).ToString();
            Tb.SelectAll();
        }
        int SpinW { get { return Spin ? UI.Px(30) : 0; } }
        Rectangle UpR() { return new Rectangle(Width - SpinW - UI.Px(2), UI.Px(3), SpinW, Height / 2 - UI.Px(3)); }
        Rectangle DownR() { return new Rectangle(Width - SpinW - UI.Px(2), Height / 2, SpinW, Height / 2 - UI.Px(3)); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Spin || e.Button != MouseButtons.Left) return;
            if (UpR().Contains(e.Location)) Bump(1);
            else if (DownR().Contains(e.Location)) Bump(-1);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = (Spin && (UpR().Contains(e.Location) || DownR().Contains(e.Location))) ? Cursors.Hand : Cursors.IBeam;
        }

        public RoundText()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Tb = new TextBox(); Tb.BorderStyle = BorderStyle.None; Tb.Font = UI.F(11f, false);
            Controls.Add(Tb);
            Tb.GotFocus += delegate { Invalidate(); };
            Tb.LostFocus += delegate { if (Numeric) Tb.Text = IntValue.ToString(); Invalidate(); };
            Tb.KeyPress += delegate (object s, KeyPressEventArgs e) { if (Numeric && !char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
            Tb.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (!Numeric) return;
                if (e.KeyCode == Keys.Up) { Bump(1); e.Handled = true; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down) { Bump(-1); e.Handled = true; e.SuppressKeyPress = true; }
            };
            Tb.HandleCreated += delegate { if (cue.Length > 0) Native.SendMessage(Tb.Handle, 0x1501, new IntPtr(1), cue); };
            RefreshTheme();
        }
        public string Cue { set { cue = value; if (Tb.IsHandleCreated) Native.SendMessage(Tb.Handle, 0x1501, new IntPtr(1), cue); } }
        public int IntValue
        {
            get { int v; if (!int.TryParse(Tb.Text.Trim(), out v)) v = Min; return Math.Max(Min, Math.Min(Max, v)); }
            set { Tb.Text = Math.Max(Min, Math.Min(Max, value)).ToString(); }
        }
        public void RefreshTheme() { Theme t = Theme.Cur; Tb.BackColor = t.Card; Tb.ForeColor = t.Fg; Invalidate(); }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int pad = UI.Px(12);
            Tb.Width = Math.Max(10, Width - pad * 2 - SpinW);
            Tb.Location = new Point(pad, (Height - Tb.Height) / 2);
        }
        protected override void OnCreateControl() { base.OnCreateControl(); OnResize(EventArgs.Empty); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; Theme t = Theme.Cur;
            g.Clear(Parent != null ? Parent.BackColor : t.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Gfx.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), UI.Px(10)))
            {
                using (SolidBrush b = new SolidBrush(t.Card)) g.FillPath(b, p);
                using (Pen pen = new Pen(Tb.Focused ? UI.PhaseColor(Phase.Focus) : t.Border, Tb.Focused ? 1.6f : 1f)) g.DrawPath(pen, p);
            }
            if (Spin)
            {
                // two little chevrons on the right edge: click to step up / down
                using (Pen pen = new Pen(t.Sub, 1.8f))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    Rectangle u = UpR(), d = DownR();
                    float cx = u.X + u.Width / 2f, a = UI.Px(4), cyU = u.Y + u.Height / 2f + UI.Px(1), cyD = d.Y + d.Height / 2f - UI.Px(1);
                    g.DrawLines(pen, new PointF[] { new PointF(cx - a, cyU + a / 2), new PointF(cx, cyU - a / 2), new PointF(cx + a, cyU + a / 2) });
                    g.DrawLines(pen, new PointF[] { new PointF(cx - a, cyD - a / 2), new PointF(cx, cyD + a / 2), new PointF(cx + a, cyD - a / 2) });
                }
            }
        }
        protected override void OnClick(EventArgs e) { Tb.Focus(); base.OnClick(e); }
    }

    // Base for all windows: theme colours + dark/Windows-11 caption styling.
    class ThemedForm : Form
    {
        public ThemedForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Cur.Bg; ForeColor = Theme.Cur.Fg; Font = UI.F(10f, false);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UI.StyleWindow(Handle); }
        public virtual void ApplyTheme()
        {
            BackColor = Theme.Cur.Bg; ForeColor = Theme.Cur.Fg;
            if (IsHandleCreated) UI.StyleWindow(Handle);
            Invalidate(true);
        }
        protected Label MakeLabel(string text, float pt, bool bold, bool sub, int x, int y)
        {
            Label l = new Label(); l.Text = text; l.AutoSize = true; l.Font = UI.F(pt, bold);
            l.ForeColor = sub ? Theme.Cur.Sub : Theme.Cur.Fg; l.BackColor = Theme.Cur.Bg;
            l.Location = new Point(UI.Px(x), UI.Px(y)); Controls.Add(l); return l;
        }
        protected void SetupDialog()
        {
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
        }
    }

    // ------------------------------------------------------------- mini-bar
    // What the taskbar looks like right now (edge, thickness, where the tray area starts).
    class TaskbarInfo
    {
        public Rectangle Rect;          // taskbar rectangle (primary screen)
        public Rectangle Notify;        // system tray / clock area (may be empty)
        public Rectangle Screen;        // primary screen bounds
        public bool Horizontal;         // taskbar on top/bottom
        public bool AtStartEdge;        // top (horizontal) or left (vertical)
        public bool AutoHide;
        public int Thickness;           // height (horizontal) or width (vertical)

        public static TaskbarInfo Query()
        {
            TaskbarInfo t = new TaskbarInfo();
            t.Screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            Rectangle b = t.Screen;
            if (Program.FakeEdge != null)     // developer switch (--fake-taskbar=top|left|right): pretend the taskbar is elsewhere
            {
                string e = Program.FakeEdge;
                t.Horizontal = e == "top" || e == "bottom"; t.AtStartEdge = e == "top" || e == "left";
                if (t.Horizontal)
                {
                    t.Thickness = UI.Px(e == "top" ? 40 : 48);
                    t.Rect = new Rectangle(b.Left, t.AtStartEdge ? b.Top : b.Bottom - t.Thickness, b.Width, t.Thickness);
                    t.Notify = new Rectangle(b.Right - UI.Px(260), t.Rect.Top, UI.Px(260), t.Thickness);
                }
                else
                {
                    t.Thickness = UI.Px(62);
                    t.Rect = new Rectangle(t.AtStartEdge ? b.Left : b.Right - t.Thickness, b.Top, t.Thickness, b.Height);
                    t.Notify = new Rectangle(t.Rect.Left, b.Bottom - UI.Px(200), t.Thickness, UI.Px(200));
                }
                return t;
            }
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            Native.RECT r;
            if (tray == IntPtr.Zero || !Native.GetWindowRect(tray, out r))
            {
                // Explorer not ready: assume a normal bottom taskbar
                t.Horizontal = true; t.AtStartEdge = false; t.Thickness = UI.Px(48);
                t.Rect = new Rectangle(b.Left, b.Bottom - t.Thickness, b.Width, t.Thickness);
                return t;
            }
            t.Rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            t.AutoHide = Native.TaskbarAutoHide();
            t.Horizontal = t.Rect.Width >= t.Rect.Height;
            if (t.Horizontal)
            {
                t.AtStartEdge = (t.Rect.Top + t.Rect.Height / 2) < (b.Top + b.Height / 2);
                t.Thickness = t.Rect.Height;
                if (t.AutoHide || t.Thickness < UI.Px(24)) t.Thickness = Math.Max(t.Thickness, UI.Px(48));
                t.Rect = new Rectangle(b.Left, t.AtStartEdge ? b.Top : b.Bottom - t.Thickness, b.Width, t.Thickness);
            }
            else
            {
                t.AtStartEdge = (t.Rect.Left + t.Rect.Width / 2) < (b.Left + b.Width / 2);
                t.Thickness = t.Rect.Width;
                if (t.AutoHide || t.Thickness < UI.Px(24)) t.Thickness = Math.Max(t.Thickness, UI.Px(62));
                t.Rect = new Rectangle(t.AtStartEdge ? b.Left : b.Right - t.Thickness, b.Top, t.Thickness, b.Height);
            }
            IntPtr n = Native.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
            Native.RECT nr;
            if (n != IntPtr.Zero && Native.GetWindowRect(n, out nr)) t.Notify = Rectangle.FromLTRB(nr.Left, nr.Top, nr.Right, nr.Bottom);
            return t;
        }

        // Names for the three positions, depending on the taskbar orientation.
        public string[] AlignNames { get { return Horizontal ? new string[] { "Left", "Center", "Right" } : new string[] { "Top", "Center", "Bottom" }; } }
    }

    class MiniBar : Form
    {
        readonly ContextMenuStrip menu;
        readonly ToolTip tip = new ToolTip();
        bool vertical, compact;
        string lastTip = "";
        int repoTick;

        public MiniBar()
        {
            Text = "PomodoroBarMini";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            menu = App.I.MakeMenu();
            Reposition();
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080;   // WS_EX_TOOLWINDOW (no taskbar button, hidden from alt-tab)
                cp.ExStyle |= 0x08000000;   // WS_EX_NOACTIVATE
                return cp;
            }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UI.Dwm(Handle, 33, 2);          // DWMWCP_ROUND: smooth rounded corners (Windows 11)
            ApplyBorder();
            EnsureOwner();
        }

        // Make the taskbar the owner of the mini-bar, so Windows itself keeps the bar above the taskbar
        // (clicking the taskbar no longer hides it for a moment). Re-checked on every tick in case Explorer restarted.
        public void EnsureOwner()
        {
            if (!IsHandleCreated) return;
            try
            {
                IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero && Native.GetOwner(Handle) != tray)
                {
                    Native.SetOwner(Handle, tray);
                    Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                }
            }
            catch { }
        }
        public void ApplyBorder() { if (IsHandleCreated) UI.Dwm(Handle, 34, UI.ColorRef(Theme.Cur.MiniBorder)); }

        // Size and place the bar on the taskbar: any edge (bottom/top/left/right), any alignment.
        TaskbarInfo ti;
        public void Reposition() { Reposition(true); }
        public void Fit() { if (Visible) Reposition(false); }     // cheap: re-fit the width to the text, reuse the last taskbar reading

        // Width that fits the current text (no wasted space when there is no session name).
        int WantedWidth()
        {
            Engine en = App.I.Eng;
            string task = (en.Task ?? "").Trim();
            bool focus = en.Ph == Phase.Focus;
            string label = en.St == RunState.Paused ? "Paused" : (focus ? "Focus " + en.Session + "/" + en.P.Every : UI.PhaseName(en.Ph));
            string l1 = (focus && task.Length > 0) ? task : label;
            string l2 = (focus && task.Length > 0) ? label : (task.Length > 0 ? "then: " + task : "");
            Font fName = UI.F(9.5f, true), fLabel = UI.F(8.5f, false);
            int text = TextRenderer.MeasureText(l1, fName).Width;
            if (l2.Length > 0 && !compact) text = Math.Max(text, TextRenderer.MeasureText(l2, fLabel).Width);
            int w = UI.Px(88) + text + UI.Px(8);
            if (en.St == RunState.Ringing) w = Math.Max(w, TextRenderer.MeasureText("Time's up — click to stop", fName).Width + UI.Px(28));
            return Math.Max(UI.Px(150), Math.Min(UI.Px(compact ? 270 : 320), w));
        }

        void Reposition(bool requery)
        {
            TaskbarInfo t = (requery || ti == null) ? (ti = TaskbarInfo.Query()) : ti;
            int w, h, x, y;
            int margin = UI.Px(10);
            vertical = !t.Horizontal;
            if (t.Horizontal)
            {
                h = Math.Max(UI.Px(26), Math.Min(UI.Px(36), t.Thickness - UI.Px(14)));
                compact = h < UI.Px(32);
                w = Math.Min(WantedWidth(), t.Rect.Width - margin * 2);
                y = t.Rect.Top + (t.Thickness - h) / 2;
                int notifyLeft = (!t.Notify.IsEmpty && t.Notify.Left > t.Rect.Left + w) ? t.Notify.Left : t.Rect.Right - UI.Px(300);
                if (Cfg.MiniAlign == 0) x = t.Rect.Left + margin;
                else if (Cfg.MiniAlign == 1) x = t.Rect.Left + (t.Rect.Width - w) / 2;
                else x = notifyLeft - w - margin;
                x = Math.Max(t.Rect.Left, Math.Min(t.Rect.Right - w, x));
            }
            else
            {
                compact = false;
                w = Math.Max(UI.Px(48), Math.Min(UI.Px(200), t.Thickness - UI.Px(8)));
                h = UI.Px(66);
                x = t.Rect.Left + (t.Thickness - w) / 2;
                int notifyTop = (!t.Notify.IsEmpty && t.Notify.Top > t.Rect.Top + h) ? t.Notify.Top : t.Rect.Bottom - UI.Px(260);
                if (Cfg.MiniAlign == 0) y = t.Rect.Top + margin;
                else if (Cfg.MiniAlign == 1) y = t.Rect.Top + (t.Rect.Height - h) / 2;
                else y = notifyTop - h - margin;
                y = Math.Max(t.Rect.Top, Math.Min(t.Rect.Bottom - h, y));
            }
            if (Left != x || Top != y || Width != w || Height != h) SetBounds(x, y, w, h);
        }
        public void Reassert()
        {
            if (!Visible || !IsHandleCreated) return;
            EnsureOwner();
            if (repoTick++ % 5 == 0) Reposition(); else Fit();     // the taskbar rarely moves: no need to ask Explorer every second
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) App.I.Eng.Toggle();
            else if (e.Button == MouseButtons.Middle) App.I.ShowMain();
            else if (e.Button == MouseButtons.Right) menu.Show(Cursor.Position);
        }

        // hover text: full task name + phase (handy on the narrow vertical card)
        void UpdateTip(Engine en, string task, string label)
        {
            string s = (task.Length > 0 ? task + "\n" : "") + UI.PhaseName(en.Ph) + (en.Ph == Phase.Focus ? " " + en.Session + "/" + en.P.Every : "")
                     + (en.St == RunState.Paused ? " (paused)" : "");
            if (s != lastTip) { lastTip = s; tip.SetToolTip(this, s); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Engine en = App.I.Eng;
            Theme t = Theme.Cur;
            Color acc = UI.PhaseColor(en.Ph);
            bool ring = en.St == RunState.Ringing;
            Color bg = t.MiniBg;
            if (ring) bg = App.I.Blink ? UI.Amber : Color.FromArgb(214, 140, 20);
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, 0, 0, Width, Height);

            Font fTime = UI.FD(11.5f, true), fLabel = UI.F(8.5f, false), fName = UI.F(9.5f, true);
            string task = (en.Task ?? "").Trim();
            StringFormat sfL = new StringFormat(); sfL.LineAlignment = StringAlignment.Center; sfL.FormatFlags = StringFormatFlags.NoWrap;
            StringFormat sfE = new StringFormat(); sfE.Trimming = StringTrimming.EllipsisCharacter; sfE.FormatFlags = StringFormatFlags.NoWrap; sfE.LineAlignment = StringAlignment.Center;
            StringFormat sfC = new StringFormat(); sfC.Alignment = StringAlignment.Center; sfC.LineAlignment = StringAlignment.Center; sfC.Trimming = StringTrimming.EllipsisCharacter; sfC.FormatFlags = StringFormatFlags.NoWrap;

            string label;
            if (en.St == RunState.Paused) label = "Paused";
            else if (en.Ph == Phase.Focus) label = "Focus " + en.Session + "/" + en.P.Every;
            else label = UI.PhaseName(en.Ph);
            UpdateTip(en, task, label);

            if (ring)
            {
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(30, 30, 30)))
                {
                    if (vertical)
                    {
                        g.DrawString("Time's up!", fName, tb, new RectangleF(2, 0, Width - 4, Height * 0.55f), sfC);
                        g.DrawString("click to stop", fLabel, tb, new RectangleF(2, Height * 0.45f, Width - 4, Height * 0.5f), sfC);
                    }
                    else if (task.Length == 0 || compact)
                        g.DrawString("Time's up — click to stop", fName, tb, new RectangleF(0, 0, Width, Height), sfC);
                    else
                    {
                        g.DrawString(task, fName, tb, new RectangleF(UI.Px(8), UI.Px(2), Width - UI.Px(16), UI.Px(18)), sfC);
                        g.DrawString("Time's up — click to stop", fLabel, tb, new RectangleF(UI.Px(8), UI.Px(18), Width - UI.Px(16), UI.Px(14)), sfC);
                    }
                }
                return;
            }

            // progress line along the bottom
            double frac = en.Total > 0 ? 1 - en.Remaining / en.Total : 0;
            if (en.St != RunState.Idle && frac > 0)
                using (SolidBrush pb = new SolidBrush(acc)) g.FillRectangle(pb, 0, Height - UI.Px(3), (float)(Width * frac), UI.Px(3));

            Color dotColor = en.St == RunState.Paused ? Color.FromArgb(150, 150, 150) : acc;
            Color fg = t.TaskLight ? Color.FromArgb(25, 25, 25) : Color.FromArgb(245, 245, 245);
            Color sub = t.TaskLight ? Color.FromArgb(95, 95, 95) : Color.FromArgb(170, 170, 170);
            int d = UI.Px(9);

            if (vertical)
            {
                // compact card for a taskbar on the left or right
                using (SolidBrush db = new SolidBrush(dotColor)) g.FillEllipse(db, (Width - d) / 2f, UI.Px(8), d, d);
                using (SolidBrush tb = new SolidBrush(fg))
                    g.DrawString(UI.Fmt(en.Remaining), fTime, tb, new RectangleF(0, UI.Px(18), Width, UI.Px(24)), sfC);
                // narrow card: keep the label short ("2/4", "Break", "Long", "Paused")
                string shortLabel = en.St == RunState.Paused ? "Paused"
                                  : en.Ph == Phase.Focus ? en.Session + " / " + en.P.Every
                                  : en.Ph == Phase.Short ? "Break" : "Long";
                using (SolidBrush sb = new SolidBrush(sub))
                    g.DrawString(shortLabel, fLabel, sb, new RectangleF(0, UI.Px(42), Width, UI.Px(16)), sfC);
                return;
            }

            using (SolidBrush db = new SolidBrush(dotColor))
                g.FillEllipse(db, UI.Px(12), (Height - d) / 2f - UI.Px(1), d, d);
            using (SolidBrush tb = new SolidBrush(fg))
                g.DrawString(UI.Fmt(en.Remaining), fTime, tb, new RectangleF(UI.Px(28), -UI.Px(1), Width, Height), sfL);

            // right block: task name on top (only while focusing), phase info underneath
            float rx = UI.Px(88), rw = Width - rx - UI.Px(10);
            bool focus = en.Ph == Phase.Focus;
            string l1 = (focus && task.Length > 0) ? task : label;
            string l2 = (focus && task.Length > 0) ? label : (task.Length > 0 ? "then: " + task : "");
            if (compact)
            {
                // short taskbar: one line only
                using (SolidBrush sb = new SolidBrush(focus ? fg : sub))
                    g.DrawString(l1, fName, sb, new RectangleF(rx, -UI.Px(1), rw, Height), sfE);
            }
            else if (l2.Length == 0)
                using (SolidBrush sb = new SolidBrush(focus ? fg : sub))
                    g.DrawString(l1, fName, sb, new RectangleF(rx, -UI.Px(1), rw, Height), sfE);
            else
            {
                using (SolidBrush sb = new SolidBrush(focus ? fg : sub))
                    g.DrawString(l1, fName, sb, new RectangleF(rx, UI.Px(2), rw, UI.Px(17)), sfE);
                using (SolidBrush sb = new SolidBrush(sub))
                    g.DrawString(l2, fLabel, sb, new RectangleF(rx, UI.Px(17), rw, UI.Px(14)), sfE);
            }
        }
    }

    // ------------------------------------------------------------ main window
    class RingPanel : Control
    {
        public RingPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme t = Theme.Cur;
            g.Clear(t.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Engine en = App.I.Eng;
            float th = UI.Px(12);
            float d = Math.Min(Width, Height) - th - UI.Px(6);
            RectangleF rc = new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d);
            Color acc = en.St == RunState.Ringing ? UI.Amber : UI.PhaseColor(en.Ph);
            using (Pen p = new Pen(t.Track, th)) g.DrawEllipse(p, rc);
            double frac = en.Total > 0 ? 1 - en.Remaining / en.Total : 0;
            if (frac > 0.0005)
                using (Pen p = new Pen(acc, th))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawArc(p, rc, -90f, (float)(360 * Math.Min(frac, 0.9999)));
                }
            StringFormat sf = new StringFormat(); sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
            using (SolidBrush b = new SolidBrush(t.Fg)) g.DrawString(UI.Fmt(en.Remaining), UI.FD(36f, true), b, rc, sf);
            using (SolidBrush b = new SolidBrush(acc))
                g.DrawString(UI.PhaseName(en.Ph).ToUpper(), UI.F(9.5f, true), b, new RectangleF(rc.X, rc.Y + d * 0.20f, d, d * 0.14f), sf);
            string sub;
            if (en.St == RunState.Ringing) sub = "Time's up!";
            else if (en.St == RunState.Paused) sub = "Paused";
            else if (en.Ph == Phase.Focus) sub = en.Quick ? "Custom timer" : "Session " + en.Session + " of " + en.P.Every;
            else sub = "Take a breather";
            using (SolidBrush b = new SolidBrush(t.Sub))
                g.DrawString(sub, UI.F(9.5f, false), b, new RectangleF(rc.X, rc.Y + d * 0.66f, d, d * 0.14f), sf);
        }
    }

    class MainForm : ThemedForm
    {
        RingPanel ring;
        RoundText txtTask;
        Btn btnMain, btnReset, btnSkip, btnOpt, btnCustom;
        List<Btn> tiles = new List<Btn>();
        Stepper stepper;
        Label lblTiles, lblToday;
        bool filling;

        public MainForm()
        {
            Text = "Pomodoro Bar";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            ring = new RingPanel();
            ring.Bounds = new Rectangle(UI.Px(20), UI.Px(6), UI.Px(320), UI.Px(250));
            Controls.Add(ring);

            txtTask = new RoundText();
            txtTask.Cue = "Session name (optional)";
            txtTask.Tb.MaxLength = 60;
            txtTask.Bounds = new Rectangle(UI.Px(20), UI.Px(266), UI.Px(320), UI.Px(40));
            txtTask.Tb.TextChanged += delegate { if (!filling) App.I.SetTask(txtTask.Tb.Text); };
            txtTask.Tb.Leave += delegate { Cfg.Save(); };
            Controls.Add(txtTask);

            btnMain = NewBtn("Start", BtnKind.Primary, 20, 318, 200, 48);
            btnMain.Font = UI.F(12f, true);
            btnMain.Click += delegate { App.I.Eng.Toggle(); };
            btnReset = NewBtn("Reset", BtnKind.Soft, 228, 318, 54, 48);
            btnReset.Font = UI.F(10f, true);
            btnReset.Click += delegate { App.I.Eng.Reset(); };
            btnSkip = NewBtn("Skip", BtnKind.Soft, 286, 318, 54, 48);
            btnSkip.Font = UI.F(10f, true);
            btnSkip.Click += delegate { App.I.Eng.Skip(); };

            lblTiles = new Label(); lblTiles.Text = "START A TIMER"; lblTiles.AutoSize = true; lblTiles.Font = UI.F(8.5f, true);
            Controls.Add(lblTiles);

            btnCustom = NewBtn("Custom", BtnKind.Soft, 0, 0, 74, 44);
            btnCustom.Click += delegate { App.I.ShowCustom(); };

            stepper = new Stepper();
            stepper.Caption = "Sessions before long break";
            stepper.Changed += delegate (int v) { App.I.SetEvery(v); };
            Controls.Add(stepper);

            lblToday = new Label(); lblToday.AutoSize = false; lblToday.Font = UI.F(9f, false);
            lblToday.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(lblToday);

            btnOpt = NewBtn("Options", BtnKind.Ghost, 0, 0, 80, 30);
            btnOpt.Font = UI.F(9.5f, true);
            btnOpt.Click += delegate { App.I.ShowOptions(); };

            FillPresets();
            ApplyTheme();
        }

        Btn NewBtn(string text, BtnKind kind, int x, int y, int w, int h)
        {
            Btn b = new Btn();
            b.Text = text; b.Kind = kind;
            b.Bounds = new Rectangle(UI.Px(x), UI.Px(y), UI.Px(w), UI.Px(h));
            Controls.Add(b);
            return b;
        }

        public void SyncTask()
        {
            string t = App.I.Eng.Task ?? "";
            if (txtTask.Tb.Text != t) { filling = true; txtTask.Tb.Text = t; filling = false; }
        }

        // (Re)build the timer tiles from the saved presets and lay the window out.
        public void FillPresets()
        {
            foreach (Btn b in tiles) { Controls.Remove(b); b.Dispose(); }
            tiles.Clear();
            foreach (Preset p in Cfg.Presets)
            {
                Btn b = new Btn(); b.Text = p.Name; b.Kind = BtnKind.Soft; b.Tag = p; b.Font = UI.F(10.5f, true);
                Preset q = p;
                b.Click += delegate { App.I.StartTile(q); };
                Controls.Add(b); tiles.Add(b);
            }
            LayoutAll();
            SyncPresetSelection();
        }

        void LayoutAll()
        {
            int cols = 4, gap = 8, tw = (320 - gap * (cols - 1)) / cols, th = 44;
            int n = tiles.Count + 1;
            int rows = (n + cols - 1) / cols;
            lblTiles.Location = new Point(UI.Px(22), UI.Px(382));
            int y0 = 404;
            for (int i = 0; i < n; i++)
            {
                Btn b = i < tiles.Count ? tiles[i] : btnCustom;
                b.Bounds = new Rectangle(UI.Px(20 + (i % cols) * (tw + gap)), UI.Px(y0 + (i / cols) * (th + gap)), UI.Px(tw), UI.Px(th));
            }
            int y = y0 + rows * (th + gap) + 6;
            stepper.Bounds = new Rectangle(UI.Px(20), UI.Px(y), UI.Px(320), UI.Px(46));
            y += 46 + 12;
            lblToday.Bounds = new Rectangle(UI.Px(22), UI.Px(y), UI.Px(220), UI.Px(30));
            btnOpt.Bounds = new Rectangle(UI.Px(260), UI.Px(y), UI.Px(80), UI.Px(30));
            // Tab order: name box, Start, Reset, Skip, timer tiles, Custom, stepper, Options
            int ti = 0;
            txtTask.TabIndex = ti++; btnMain.TabIndex = ti++; btnReset.TabIndex = ti++; btnSkip.TabIndex = ti++;
            foreach (Btn b in tiles) b.TabIndex = ti++;
            btnCustom.TabIndex = ti++; stepper.TabIndex = ti++; btnOpt.TabIndex = ti++;
            ClientSize = new Size(UI.Px(360), UI.Px(y + 30 + 14));
        }

        public void SyncPresetSelection()
        {
            Engine en = App.I.Eng;
            foreach (Btn b in tiles)
            {
                bool sel = !en.Quick && b.Tag == en.P;
                if (b.Selected != sel) { b.Selected = sel; b.Invalidate(); }
            }
            if (btnCustom.Selected != en.Quick) { btnCustom.Selected = en.Quick; btnCustom.Invalidate(); }
            stepper.Enabled = !en.Quick;
            stepper.Value = en.Quick ? 1 : en.P.Every;
            stepper.Invalidate();
        }

        public override void ApplyTheme()
        {
            Theme t = Theme.Cur;
            base.ApplyTheme();
            lblTiles.ForeColor = t.Sub; lblTiles.BackColor = t.Bg;
            lblToday.ForeColor = t.Sub; lblToday.BackColor = t.Bg;
            txtTask.RefreshTheme();
            RefreshUi();
        }

        public void RefreshUi()
        {
            Engine en = App.I.Eng;
            string txt = en.St == RunState.Running ? "Pause" : (en.St == RunState.Paused ? "Resume" : (en.St == RunState.Ringing ? "Stop alarm" : "Start"));
            if (btnMain.Text != txt) btnMain.Text = txt;
            bool ringing = en.St == RunState.Ringing;
            Color c = ringing ? UI.Amber : UI.PhaseColor(en.Ph);
            if (btnMain.Accent != c) { btnMain.Accent = c; btnMain.Invalidate(); }
            btnMain.TextColor = ringing ? Color.FromArgb(30, 30, 30) : Color.Empty;
            foreach (Btn b in tiles) if (b.Accent != c) { b.Accent = c; if (b.Selected) b.Invalidate(); }
            if (btnCustom.Accent != c) { btnCustom.Accent = c; if (btnCustom.Selected) btnCustom.Invalidate(); }
            int n = Cfg.DoneToday();
            string today = "Today: " + n + (n == 1 ? " focus session" : " focus sessions");
            if (lblToday.Text != today) lblToday.Text = today;
            ring.Invalidate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!App.I.Exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                WindowState = FormWindowState.Minimized;   // keep the taskbar button (and its progress bar)
                return;
            }
            base.OnFormClosing(e);
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized) Native.Trim();
        }
    }

    // ---------------------------------------------------------------- dialogs
    // Asks for an optional session name when a tile is clicked (preset != null),
    // or for name + minutes for a Custom timer (preset == null).
    class SessionDialog : ThemedForm
    {
        RoundText name, mins;
        ListBox list;
        Label lblRecent;
        Btn ok, cancel, clear;
        bool custom;
        Preset p;
        List<string> vN = new List<string>();
        List<int> vM = new List<int>();
        int hover = -1;

        public string TaskName { get { return name.Tb.Text.Trim(); } }
        public int Minutes { get { return custom ? mins.IntValue : p.Focus; } }

        public SessionDialog(Preset preset)
        {
            p = preset; custom = preset == null;
            SetupDialog();
            Text = custom ? "Custom timer" : "Start " + p.Name;
            TopMost = true;
            ClientSize = new Size(UI.Px(400), UI.Px(300));

            MakeLabel(custom ? "Custom timer" : p.Name + " focus session", 15f, true, false, 20, 16).Font = UI.FD(15f, true);
            MakeLabel("Session name (optional)", 9.5f, false, true, 20, 58);
            name = new RoundText(); name.Cue = "e.g. Looking for design inspiration"; name.Tb.MaxLength = 60;
            name.Bounds = new Rectangle(UI.Px(20), UI.Px(82), UI.Px(360), UI.Px(42)); Controls.Add(name);

            int y = 138;
            if (custom)
            {
                MakeLabel("Minutes", 10f, false, false, 20, y + 11);
                mins = new RoundText(); mins.Numeric = true; mins.Spin = true; mins.Step = 5; mins.Min = 1; mins.Max = 240; mins.IntValue = 25;
                mins.Bounds = new Rectangle(UI.Px(100), UI.Px(y), UI.Px(110), UI.Px(40)); Controls.Add(mins);
                if (Cfg.Recent.Count > 0)
                {
                    string r0 = Cfg.Recent[0]; int m0;
                    if (int.TryParse(r0.Substring(r0.LastIndexOf('|') + 1), out m0)) mins.IntValue = m0;
                }
            }

            lblRecent = MakeLabel("RECENT NAMES", 8.5f, true, true, 22, 0);
            clear = new Btn(); clear.Text = "Clear all"; clear.Kind = BtnKind.Ghost; clear.Font = UI.F(9f, true);
            clear.Click += delegate { Cfg.ClearRecent(); Rebuild(); };
            Controls.Add(clear);

            list = new ListBox();
            list.DrawMode = DrawMode.OwnerDrawFixed; list.BorderStyle = BorderStyle.None; list.IntegralHeight = false;
            list.ItemHeight = UI.Px(34); list.BackColor = Theme.Cur.Card; list.TabStop = false;
            list.DrawItem += DrawRow;
            list.MouseDown += RowDown;
            list.MouseMove += delegate (object s, MouseEventArgs e)
            {
                int i = list.IndexFromPoint(e.Location);
                if (i >= list.Items.Count) i = -1;
                if (i != hover) { hover = i; list.Invalidate(); }
            };
            list.MouseLeave += delegate { if (hover != -1) { hover = -1; list.Invalidate(); } };
            Controls.Add(list);

            cancel = new Btn(); cancel.Text = "Cancel"; cancel.Kind = BtnKind.Soft; cancel.DialogResult = DialogResult.Cancel;
            ok = new Btn(); ok.Text = "Start"; ok.Kind = BtnKind.Primary; ok.DialogResult = DialogResult.OK; ok.Accent = UI.PhaseColor(Phase.Focus);
            Controls.Add(cancel); Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;

            Rebuild();
            Shown += delegate { Activate(); name.Tb.Focus(); };
        }

        void Rebuild()
        {
            vN.Clear(); vM.Clear();
            foreach (string r in Cfg.Recent)
            {
                int k = r.LastIndexOf('|'); string n = r.Substring(0, k); int m; int.TryParse(r.Substring(k + 1), out m);
                if (!custom && vN.Contains(n)) continue;
                vN.Add(n); vM.Add(m);
            }
            list.Items.Clear();
            for (int i = 0; i < vN.Count; i++) list.Items.Add(vN[i]);
            hover = -1;
            LayoutBottom();
        }

        void LayoutBottom()
        {
            int y = custom ? 196 : 144;
            bool any = vN.Count > 0;
            lblRecent.Visible = any; clear.Visible = any; list.Visible = any;
            if (any)
            {
                lblRecent.Location = new Point(UI.Px(22), UI.Px(y + 6));
                clear.Bounds = new Rectangle(UI.Px(300), UI.Px(y), UI.Px(80), UI.Px(28));
                int rows = Math.Min(5, vN.Count);
                list.Bounds = new Rectangle(UI.Px(20), UI.Px(y + 34), UI.Px(360), rows * list.ItemHeight);
                y = y + 34 + rows * list.ItemHeight + 18;
            }
            cancel.Bounds = new Rectangle(UI.Px(190), UI.Px(y), UI.Px(90), UI.Px(42));
            ok.Bounds = new Rectangle(UI.Px(288), UI.Px(y), UI.Px(92), UI.Px(42));
            ClientSize = new Size(UI.Px(400), UI.Px(y + 42 + 20));
        }

        void DrawRow(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= vN.Count) return;
            Theme t = Theme.Cur; Graphics g = e.Graphics;
            bool hv = e.Index == hover;
            using (SolidBrush b = new SolidBrush(hv ? t.CardHover : t.Card)) g.FillRectangle(b, e.Bounds);
            Rectangle r = e.Bounds;
            int right = r.Right - UI.Px(34);
            if (custom)
            {
                TextRenderer.DrawText(g, vM[e.Index] + " min", UI.F(9f, false), new Rectangle(right - UI.Px(70), r.Y, UI.Px(66), r.Height), t.Sub, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                right -= UI.Px(76);
            }
            TextRenderer.DrawText(g, vN[e.Index], UI.F(10f, false), new Rectangle(r.X + UI.Px(12), r.Y, right - r.X - UI.Px(12), r.Height), t.Fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "✕", UI.F(9f, true), new Rectangle(r.Right - UI.Px(32), r.Y, UI.Px(28), r.Height), hv ? Color.FromArgb(240, 84, 70) : t.Sub, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        void RowDown(object s, MouseEventArgs e)
        {
            int i = list.IndexFromPoint(e.Location);
            if (i < 0 || i >= vN.Count || e.Button != MouseButtons.Left) return;
            if (e.X > list.Width - UI.Px(36))
            {
                Cfg.RemoveRecent(vN[i], custom ? vM[i] : -1);   // forget just this one
                Rebuild();
            }
            else
            {
                name.Tb.Text = vN[i];
                if (custom && vM[i] > 0) mins.IntValue = vM[i];
                name.Tb.Focus(); name.Tb.SelectionStart = name.Tb.Text.Length;
            }
        }
    }

    // Tiny "type a name" prompt used by the mini-bar menu.
    class PromptForm : ThemedForm
    {
        RoundText box;
        public string Value { get { return box.Tb.Text.Trim(); } }
        public PromptForm(string title, string current)
        {
            SetupDialog();
            Text = title; TopMost = true;
            ClientSize = new Size(UI.Px(400), UI.Px(140));
            box = new RoundText(); box.Tb.MaxLength = 60; box.Tb.Text = current; box.Cue = "Session name (optional)";
            box.Bounds = new Rectangle(UI.Px(20), UI.Px(22), UI.Px(360), UI.Px(42)); Controls.Add(box);
            Btn cancel = new Btn(); cancel.Text = "Cancel"; cancel.DialogResult = DialogResult.Cancel; cancel.Bounds = new Rectangle(UI.Px(190), UI.Px(80), UI.Px(90), UI.Px(42)); Controls.Add(cancel);
            Btn ok = new Btn(); ok.Text = "OK"; ok.Kind = BtnKind.Primary; ok.DialogResult = DialogResult.OK; ok.Bounds = new Rectangle(UI.Px(288), UI.Px(80), UI.Px(92), UI.Px(42)); Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;
            Shown += delegate { Activate(); box.Tb.Focus(); box.Tb.SelectAll(); };
        }
    }

    class PresetForm : ThemedForm
    {
        RoundText nf, ns, nl, ne;
        public PresetForm(Preset p)
        {
            SetupDialog();
            Text = p == null ? "New timer" : "Edit timer";
            ClientSize = new Size(UI.Px(400), UI.Px(350));
            MakeLabel(p == null ? "New timer" : "Edit " + p.Name + " timer", 15f, true, false, 20, 16).Font = UI.FD(15f, true);
            nf = Row("Focus (minutes)", 66, 1, 240, p == null ? 30 : p.Focus, 5);
            ns = Row("Short break (minutes)", 122, 1, 120, p == null ? 5 : p.Short, 1);
            nl = Row("Long break (minutes)", 178, 1, 180, p == null ? 15 : p.Long, 5);
            ne = Row("Focus sessions before long break", 234, 1, 12, p == null ? 4 : p.Every, 1);
            Btn cancel = new Btn(); cancel.Text = "Cancel"; cancel.DialogResult = DialogResult.Cancel; cancel.Bounds = new Rectangle(UI.Px(190), UI.Px(292), UI.Px(90), UI.Px(42)); Controls.Add(cancel);
            Btn ok = new Btn(); ok.Text = "Save"; ok.Kind = BtnKind.Primary; ok.DialogResult = DialogResult.OK; ok.Bounds = new Rectangle(UI.Px(288), UI.Px(292), UI.Px(92), UI.Px(42)); Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;
        }
        RoundText Row(string label, int y, int min, int max, int val, int step)
        {
            MakeLabel(label, 10f, false, false, 20, y + 11);
            RoundText r = new RoundText(); r.Numeric = true; r.Spin = true; r.Step = step; r.Min = min; r.Max = max; r.IntValue = val;
            r.Bounds = new Rectangle(UI.Px(270), UI.Px(y), UI.Px(110), UI.Px(40)); Controls.Add(r);
            return r;
        }
        public void Apply(Preset p)
        {
            p.Focus = nf.IntValue; p.Short = ns.IntValue; p.Long = nl.IntValue; p.Every = ne.IntValue;
            p.Name = p.Focus + " min";
        }
    }

    // "Replace the running timer?" - shown before starting a new timer while one is running or paused.
    class ConfirmDialog : ThemedForm
    {
        public ConfirmDialog(string title, string message, string yes, string no)
        {
            SetupDialog();
            Text = "Replace the timer?"; TopMost = true;
            ClientSize = new Size(UI.Px(420), UI.Px(190));
            MakeLabel(title, 14f, true, false, 22, 18).Font = UI.FD(14f, true);
            Label m = new Label(); m.Text = message; m.AutoSize = false; m.Font = UI.F(10f, false);
            m.ForeColor = Theme.Cur.Sub; m.BackColor = Theme.Cur.Bg; m.Bounds = new Rectangle(UI.Px(22), UI.Px(56), UI.Px(376), UI.Px(66));
            Controls.Add(m);
            Btn keep = new Btn(); keep.Text = no; keep.Kind = BtnKind.Primary; keep.Accent = UI.PhaseColor(Phase.Short); keep.DialogResult = DialogResult.Cancel;
            keep.Bounds = new Rectangle(UI.Px(22), UI.Px(132), UI.Px(176), UI.Px(42)); Controls.Add(keep);
            Btn replace = new Btn(); replace.Text = yes; replace.Kind = BtnKind.Soft; replace.DialogResult = DialogResult.OK;
            replace.Bounds = new Rectangle(UI.Px(210), UI.Px(132), UI.Px(188), UI.Px(42)); Controls.Add(replace);
            AcceptButton = keep; CancelButton = keep;        // Enter / Esc keep the current timer (the safe choice)
            Shown += delegate { Activate(); keep.Focus(); };
        }
    }

    // Short "how to use" page (opened from Options).
    class HowToForm : ThemedForm
    {
        public static readonly string[][] Content = new string[][]
        {
            new string[] { "Start a timer", "Click 10 min, 30 min or 60 min, type a name for the session (optional) and press Enter. Use Custom for any length: type minutes or use the arrows (5-minute steps)." },
            new string[] { "The mini-bar", "The small bar on your taskbar shows the time left, the session name and the phase. Click it to pause or resume, right-click for the menu, middle-click to open this window. Choose where it sits (left, center or right) in Options." },
            new string[] { "When time is up", "A soft chime repeats until you stop it: click the mini-bar, press Stop alarm, or use the tray icon menu." },
            new string[] { "Focus cycle", "Focus sessions are separated by short breaks. After a set number of sessions you get a long break. Change that number with the − / + stepper in the main window." },
            new string[] { "Names and recent names", "Names you type are remembered in the Custom and name prompts. Click ✕ to forget one, or Clear all." },
            new string[] { "Starting another timer", "If a timer is running or paused, you are asked whether to replace it or keep it." },
            new string[] { "Good to know", "Closing the window keeps the timer running (Exit is in the mini-bar or tray right-click menu). A running timer survives a restart. Pin the app to your taskbar from its icon. Settings are stored in %APPDATA%\\PomodoroBar." }
        };

        public HowToForm()
        {
            SetupDialog();
            Text = "How to use"; TopMost = true;
            AutoScroll = true;
            MakeLabel("How to use Pomodoro Bar", 15f, true, false, 22, 16).Font = UI.FD(15f, true);
            int y = 62, w = 456;
            foreach (string[] item in Content)
            {
                Label h = MakeLabel(item[0], 10.5f, true, false, 22, y);
                y += UI.Px(0) + 24;
                Label b = new Label(); b.Text = item[1]; b.AutoSize = false; b.Font = UI.F(9.5f, false);
                b.ForeColor = Theme.Cur.Sub; b.BackColor = Theme.Cur.Bg;
                Size sz = TextRenderer.MeasureText(item[1], b.Font, new Size(UI.Px(w), 2000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                b.Bounds = new Rectangle(UI.Px(22), UI.Px(y), UI.Px(w), sz.Height + UI.Px(4)); Controls.Add(b);
                y += (int)Math.Ceiling((sz.Height + UI.Px(4)) / UI.S) + 16;
            }
            Btn ok = new Btn(); ok.Text = "Got it"; ok.Kind = BtnKind.Primary; ok.DialogResult = DialogResult.OK;
            ok.Bounds = new Rectangle(UI.Px(w + 22 - 110), UI.Px(y + 6), UI.Px(110), UI.Px(42)); Controls.Add(ok);
            AcceptButton = ok; CancelButton = ok;
            int total = y + 6 + 42 + 22;
            ClientSize = new Size(UI.Px(500), UI.Px(Math.Min(total, 620)));   // scrolls if the screen is small
        }
    }

    class OptionsForm : ThemedForm
    {
        ListBox lb; CheckBox cAuto, cLogin, cMini;
        Btn[] align = new Btn[3];
        public OptionsForm()
        {
            SetupDialog();
            Text = "Options";
            ClientSize = new Size(UI.Px(560), UI.Px(520));
            MakeLabel("Options", 15f, true, false, 20, 16).Font = UI.FD(15f, true);
            Btn how = new Btn(); how.Text = "How to use"; how.Kind = BtnKind.Soft; how.Font = UI.F(9.5f, true);
            how.Bounds = new Rectangle(UI.Px(430), UI.Px(14), UI.Px(110), UI.Px(34));
            how.Click += delegate { using (HowToForm f = new HowToForm()) f.ShowDialog(this); };
            Controls.Add(how);

            MakeLabel("TIMER TILES", 8.5f, true, true, 22, 62);
            lb = new ListBox(); lb.Bounds = new Rectangle(UI.Px(20), UI.Px(86), UI.Px(410), UI.Px(150));
            lb.BorderStyle = BorderStyle.None; lb.BackColor = Theme.Cur.Card; lb.ForeColor = Theme.Cur.Fg; lb.Font = UI.F(10f, false);
            lb.ItemHeight = UI.Px(26); Controls.Add(lb);
            Btn add = Side("Add…", 86); add.Click += delegate { AddPreset(); };
            Btn edit = Side("Edit…", 132); edit.Click += delegate { EditPreset(); };
            Btn del = Side("Delete", 178); del.Click += delegate { DeletePreset(); };
            lb.DoubleClick += delegate { EditPreset(); };

            // mini-bar position: Left / Center / Right (Top / Center / Bottom on a vertical taskbar)
            MakeLabel("MINI-BAR POSITION ON THE TASKBAR", 8.5f, true, true, 22, 256);
            string[] names = TaskbarInfo.Query().AlignNames;
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                Btn b = new Btn(); b.Text = names[i]; b.Kind = BtnKind.Soft; b.Accent = UI.PhaseColor(Phase.Focus);
                b.Bounds = new Rectangle(UI.Px(20 + i * 108), UI.Px(280), UI.Px(100), UI.Px(38));
                b.Selected = Cfg.MiniAlign == i;
                b.Click += delegate { App.I.SetMiniAlign(idx); for (int k = 0; k < 3; k++) { align[k].Selected = (k == idx); align[k].Invalidate(); } };
                align[i] = b; Controls.Add(b);
            }

            cAuto = Chk("Start the next phase automatically (no waiting after the chime)", 336); cAuto.Checked = Cfg.AutoStart;
            cAuto.CheckedChanged += delegate { Cfg.AutoStart = cAuto.Checked; Cfg.Save(); };
            cMini = Chk("Show the mini-bar over the taskbar", 366); cMini.Checked = Cfg.MiniVisible;
            cMini.CheckedChanged += delegate { App.I.SetMiniVisible(cMini.Checked); };
            cLogin = Chk("Start with Windows (minimised)", 396); cLogin.Checked = Cfg.GetRunAtLogin();
            cLogin.CheckedChanged += delegate { Cfg.SetRunAtLogin(cLogin.Checked); };

            Btn close = new Btn(); close.Text = "Done"; close.Kind = BtnKind.Primary; close.DialogResult = DialogResult.OK;
            close.Bounds = new Rectangle(UI.Px(450), UI.Px(456), UI.Px(90), UI.Px(42)); Controls.Add(close);
            AcceptButton = close;

            Btn un = new Btn(); un.Text = "Uninstall…"; un.Kind = BtnKind.Ghost; un.Font = UI.F(9.5f, false);
            un.Bounds = new Rectangle(UI.Px(20), UI.Px(460), UI.Px(110), UI.Px(34)); Controls.Add(un);
            un.Click += delegate { App.I.UninstallFromOptions(this); };
            Reload();
        }
        Btn Side(string t, int y) { Btn b = new Btn(); b.Text = t; b.Bounds = new Rectangle(UI.Px(442), UI.Px(y), UI.Px(98), UI.Px(38)); Controls.Add(b); return b; }
        CheckBox Chk(string t, int y)
        {
            CheckBox c = new CheckBox(); c.Text = t; c.AutoSize = false; c.Bounds = new Rectangle(UI.Px(20), UI.Px(y), UI.Px(420), UI.Px(26));
            c.ForeColor = Theme.Cur.Fg; c.BackColor = Theme.Cur.Bg; c.Font = UI.F(10f, false); Controls.Add(c); return c;
        }
        void Reload() { int i = lb.SelectedIndex; lb.Items.Clear(); foreach (Preset p in Cfg.Presets) lb.Items.Add(p); if (i >= 0 && i < lb.Items.Count) lb.SelectedIndex = i; }

        void AddPreset()
        {
            using (PresetForm f = new PresetForm(null))
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    Preset p = Preset.Make(30, 5, 15, 4); f.Apply(p);
                    Cfg.Presets.Add(p); Cfg.Presets.Sort(delegate (Preset a, Preset b) { return a.Focus.CompareTo(b.Focus); });
                    Cfg.Save(); Reload(); App.I.PresetsChanged();
                }
        }
        void EditPreset()
        {
            Preset p = lb.SelectedItem as Preset; if (p == null) return;
            using (PresetForm f = new PresetForm(p))
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    bool cur = (p == App.I.Eng.P);
                    f.Apply(p); Cfg.Presets.Sort(delegate (Preset a, Preset b) { return a.Focus.CompareTo(b.Focus); });
                    Cfg.Save(); Reload();
                    if (cur) { Cfg.CurrentName = p.Name; App.I.Eng.SetPreset(p); }
                    App.I.PresetsChanged();
                }
        }
        void DeletePreset()
        {
            Preset p = lb.SelectedItem as Preset; if (p == null) return;
            if (Cfg.Presets.Count <= 1) { MessageBox.Show(this, "Keep at least one timer.", "Pomodoro Bar"); return; }
            bool cur = (p == App.I.Eng.P);
            Cfg.Presets.Remove(p); Cfg.Save(); Reload();
            if (cur) { Cfg.CurrentName = Cfg.Presets[0].Name; App.I.Eng.SetPreset(Cfg.Presets[0]); }
            App.I.PresetsChanged();
        }
    }

    // -------------------------------------------------------------------- app
    class App : ApplicationContext
    {
        public static App I;
        public Engine Eng;
        public MainForm Main;
        public MiniBar Mini;
        public bool Blink;
        public bool Exiting;

        NotifyIcon tray;
        WinTimer tmr;
        Chime chime = new Chime();
        ITaskbarList3 tb;
        DateTime lastChime;
        string lastTrayText = "";
        RunState lastState = RunState.Idle;

        public App(bool minimized)
        {
            I = this;
            Cfg.Load();
            Theme.Refresh();
            Eng = new Engine(Cfg.Find(Cfg.CurrentName));
            Eng.Task = Cfg.Task;
            Eng.Restore(Cfg.State);                                   // pick up a timer that was running when the app closed
            if (Cfg.GetRunAtLogin()) Cfg.SetRunAtLogin(true);          // keep the autostart path current if the .exe was moved
            Main = new MainForm();
            Main.SyncTask();
            Mini = new MiniBar();

            tray = new NotifyIcon();
            tray.Icon = Main.Icon ?? SystemIcons.Application;
            tray.Text = "Pomodoro Bar";
            tray.ContextMenuStrip = MakeMenu();
            tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowMain(); };
            tray.Visible = true;

            try { tb = (ITaskbarList3)new TaskbarList(); tb.HrInit(); } catch { tb = null; }

            Eng.Changed += OnChanged;
            Eng.Finished += OnFinished;
            SystemEvents.UserPreferenceChanged += delegate { Theme.Refresh(); Main.ApplyTheme(); Mini.ApplyBorder(); Mini.Invalidate(); };
            SystemEvents.DisplaySettingsChanged += delegate { Mini.Reposition(); };

            tmr = new WinTimer(); tmr.Interval = 2000; tmr.Tick += OnTick; tmr.Start();

            Main.Show();
            if (minimized) Main.WindowState = FormWindowState.Minimized;
            if (Cfg.MiniVisible) Mini.Show();
            lastState = RunState.Idle;
            OnChanged();

            WinTimer once = new WinTimer(); once.Interval = 4000;
            once.Tick += delegate { once.Stop(); once.Dispose(); Native.Trim(); };
            once.Start();
        }

        public ContextMenuStrip MakeMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            ToolStripMenuItem miToggle = new ToolStripMenuItem();
            ToolStripMenuItem miReset = new ToolStripMenuItem("Reset");
            ToolStripMenuItem miSkip = new ToolStripMenuItem("Skip to next phase");
            ToolStripMenuItem miPresets = new ToolStripMenuItem("Start a timer");
            ToolStripMenuItem miCustom = new ToolStripMenuItem("Custom timer…");
            ToolStripMenuItem miName = new ToolStripMenuItem("Name this session…");
            ToolStripMenuItem miPos = new ToolStripMenuItem("Mini-bar position");
            ToolStripMenuItem miShow = new ToolStripMenuItem("Open window");
            ToolStripMenuItem miMini = new ToolStripMenuItem();
            ToolStripMenuItem miOpt = new ToolStripMenuItem("Options…");
            ToolStripMenuItem miExit = new ToolStripMenuItem("Exit");
            miToggle.Click += delegate { Eng.Toggle(); };
            miReset.Click += delegate { Eng.Reset(); };
            miSkip.Click += delegate { Eng.Skip(); };
            miCustom.Click += delegate { ShowCustom(); };
            miName.Click += delegate { PromptTask(); };
            miShow.Click += delegate { ShowMain(); };
            miMini.Click += delegate { SetMiniVisible(!Cfg.MiniVisible); };
            miOpt.Click += delegate { ShowOptions(); };
            miExit.Click += delegate { ExitApp(); };
            m.Items.AddRange(new ToolStripItem[] { miToggle, miReset, miSkip, new ToolStripSeparator(), miPresets, miCustom, miName, new ToolStripSeparator(), miShow, miMini, miPos, miOpt, new ToolStripSeparator(), miExit });
            m.Opening += delegate
            {
                miToggle.Text = Eng.St == RunState.Running ? "Pause" : (Eng.St == RunState.Ringing ? "Stop alarm" : (Eng.St == RunState.Paused ? "Resume" : "Start"));
                miMini.Text = Cfg.MiniVisible ? "Hide taskbar mini-bar" : "Show taskbar mini-bar";
                miPos.DropDownItems.Clear();
                string[] an = TaskbarInfo.Query().AlignNames;
                for (int i = 0; i < 3; i++)
                {
                    int idx = i;
                    ToolStripMenuItem it = new ToolStripMenuItem(an[i]);
                    it.Checked = Cfg.MiniAlign == i;
                    it.Click += delegate { SetMiniAlign(idx); };
                    miPos.DropDownItems.Add(it);
                }
                miPresets.DropDownItems.Clear();
                foreach (Preset p in Cfg.Presets)
                {
                    Preset q = p;
                    ToolStripMenuItem it = new ToolStripMenuItem(q.Name);
                    it.Checked = (q == Eng.P && !Eng.Quick);
                    it.Click += delegate { StartTile(q); };
                    miPresets.DropDownItems.Add(it);
                }
            };
            return m;
        }

        // Tile clicked: ask for an (optional) session name, then start that timer.
        // A timer is running or paused: make sure the user really wants to throw it away.
        bool ConfirmReplace(string next)
        {
            if (Eng.St != RunState.Running && Eng.St != RunState.Paused) return true;
            string cur = Eng.Quick ? "Your custom timer" : "Your " + Eng.P.Name + " timer";
            if ((Eng.Task ?? "").Trim().Length > 0) cur += " (" + Eng.Task.Trim() + ")";
            string msg = cur + " is " + (Eng.St == RunState.Paused ? "paused" : "running") + " — " + UI.PhaseName(Eng.Ph).ToLower() + ", "
                       + UI.Fmt(Eng.Remaining) + " left.\n\nStart " + next + " instead and discard it?";
            using (ConfirmDialog d = new ConfirmDialog("Replace the current timer?", msg, "Replace it", "Keep current"))
                return d.ShowDialog() == DialogResult.OK;
        }

        public void SetMiniAlign(int a)
        {
            Cfg.MiniAlign = a; Cfg.Save();
            Mini.Reposition(); Mini.Invalidate();
        }

        public void StartTile(Preset p)
        {
            if (!ConfirmReplace("a " + p.Name + " timer")) return;
            using (SessionDialog d = new SessionDialog(p))
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                string name = d.TaskName;
                Cfg.AddRecent(name, p.Focus);
                Cfg.CurrentName = p.Name;
                Eng.SetPreset(p);
                Eng.Task = name; Cfg.Task = name;
                Main.SyncTask();
                Eng.Start();
                Cfg.Save();
            }
        }
        public void ShowCustom()
        {
            if (!ConfirmReplace("a custom timer")) return;
            using (SessionDialog d = new SessionDialog(null))
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                Cfg.AddRecent(d.TaskName, d.Minutes);
                Cfg.Task = d.TaskName;
                Eng.StartQuick(d.TaskName, d.Minutes);
            }
        }
        public void SetEvery(int v) { Eng.SetEvery(v); Cfg.Save(); }
        public void PresetsChanged() { Main.FillPresets(); }

        public void SetTask(string t)
        {
            Eng.Task = t; Cfg.Task = t;
            if (Cfg.MiniVisible) { Mini.Fit(); Mini.Invalidate(); }
        }
        public void PromptTask()
        {
            using (PromptForm f = new PromptForm("Name this session", Eng.Task ?? ""))
                if (f.ShowDialog() == DialogResult.OK)
                {
                    SetTask(f.Value); Main.SyncTask(); Cfg.Save();
                }
        }
        public void SetMiniVisible(bool v)
        {
            Cfg.MiniVisible = v;
            if (v) { Mini.Reposition(); Mini.Show(); } else Mini.Hide();
        }
        public void ShowMain()
        {
            Main.Show();
            if (Main.WindowState == FormWindowState.Minimized) Main.WindowState = FormWindowState.Normal;
            Main.Activate(); Main.BringToFront();
        }
        public void ShowOptions()
        {
            using (OptionsForm f = new OptionsForm()) f.ShowDialog(Main.Visible && Main.WindowState != FormWindowState.Minimized ? (IWin32Window)Main : null);
            Main.SyncPresetSelection();
        }

        void OnChanged()
        {
            if (Main == null) return;
            bool active = Eng.St == RunState.Running || Eng.St == RunState.Ringing;
            tmr.Interval = active ? 1000 : 2000;
            if (Eng.St == RunState.Running && lastState != RunState.Running) { tmr.Stop(); tmr.Start(); }   // align ticks with the start moment
            if (Eng.St != RunState.Ringing) { chime.Stop(); if (Main.IsHandleCreated) Native.Flash(Main.Handle, false); }
            lastState = Eng.St;
            Main.SyncPresetSelection();
            Main.SyncTask();
            Cfg.Task = Eng.Task ?? "";
            string st = Eng.SaveState();
            if (st != Cfg.State) { Cfg.State = st; Cfg.Save(); }       // remember a running / paused timer across restarts
            RefreshAll();
            if (Eng.St == RunState.Idle) Native.Trim();
        }

        void OnFinished(Phase ph)
        {
            Cfg.Save();
            lastChime = DateTime.UtcNow;
            chime.Play();
            if (Main.IsHandleCreated) Native.Flash(Main.Handle, true);
            string title, body;
            if (ph == Phase.Focus)
            {
                title = "Focus session complete";
                body = (Eng.Quick ? "Nice work" : (Eng.Session >= Eng.P.Every ? "Time for a long break" : "Time for a short break")) + " — click the timer to stop the chime.";
            }
            else { title = UI.PhaseName(ph) + " is over"; body = "Ready for the next focus session — click the timer to stop the chime."; }
            if (ph == Phase.Focus && (Eng.Task ?? "").Length > 0) title += ": " + Eng.Task;
            try { tray.ShowBalloonTip(5000, title, body, ToolTipIcon.Info); } catch { }
        }

        void OnTick(object sender, EventArgs e)
        {
            Blink = !Blink;
            Eng.Tick();
            if (Eng.St == RunState.Ringing && (DateTime.UtcNow - lastChime).TotalSeconds >= 5)
            {
                lastChime = DateTime.UtcNow; chime.Play();
            }
            // If Explorer was restarted, the taskbar (and the bar it owned) were destroyed: bring the bar back.
            if (Cfg.MiniVisible && !Mini.IsDisposed && !Mini.IsHandleCreated) { try { Mini.Reposition(); Mini.Show(); } catch { } }
            RefreshAll();
            if (Cfg.MiniVisible) Mini.Reassert();
        }

        void RefreshAll()
        {
            if (Main == null) return;
            if (Cfg.MiniVisible) { Mini.Fit(); Mini.Invalidate(); }
            if (Main.Visible && Main.WindowState != FormWindowState.Minimized) Main.RefreshUi();
            UpdateTaskbar();
            UpdateTray();
        }

        void UpdateTaskbar()
        {
            if (tb == null || !Main.IsHandleCreated) return;
            try
            {
                IntPtr h = Main.Handle;
                if (Eng.St == RunState.Idle) { tb.SetProgressState(h, 0); return; }
                double frac = Eng.Total > 0 ? 1 - Eng.Remaining / Eng.Total : 0;
                tb.SetProgressValue(h, (ulong)Math.Max(0, Math.Min(1000, frac * 1000)), 1000);
                tb.SetProgressState(h, Eng.St == RunState.Running ? 2 : (Eng.St == RunState.Paused ? 8 : 4));
            }
            catch { }
        }

        void UpdateTray()
        {
            string t;
            if (Eng.St == RunState.Idle) t = "Pomodoro Bar — " + UI.PhaseName(Eng.Ph) + " " + UI.Fmt(Eng.Remaining);
            else if (Eng.St == RunState.Ringing) t = "Time's up!";
            else t = UI.PhaseName(Eng.Ph) + " " + UI.Fmt(Eng.Remaining) + (Eng.St == RunState.Paused ? " (paused)" : "");
            if (t != lastTrayText) { lastTrayText = t; tray.Text = t.Length > 63 ? t.Substring(0, 63) : t; }
        }

        public static bool ConfirmUninstall(IWin32Window owner)
        {
            return MessageBox.Show(owner, "Remove Pomodoro Bar from this computer?\n\nThis also deletes your saved timers, names and settings.",
                "Uninstall Pomodoro Bar", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        public static void ShowUninstalled(IWin32Window owner, bool exeGone)
        {
            MessageBox.Show(owner, exeGone ? "Pomodoro Bar has been removed."
                : "Pomodoro Bar's settings, shortcuts and Windows entries have been removed.\n\nThis copy was not installed by Setup, so you can delete the PomodoroBar.exe file yourself.",
                "Uninstall Pomodoro Bar", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public void UninstallFromOptions(IWin32Window owner)
        {
            if (!ConfirmUninstall(owner)) return;
            Cfg.NoSave = true;
            bool gone = Installer.Uninstall();
            ShowUninstalled(owner, gone);
            ExitApp();
        }

        public void ExitApp()
        {
            Exiting = true;
            chime.Stop();
            Cfg.State = Eng.SaveState();
            Cfg.Save();
            tray.Visible = false; tray.Dispose();
            Mini.Close(); Main.Close();
            ExitThread();
        }
    }

    static class Program
    {
        public static string FakeEdge;
        [STAThread]
        static void Main(string[] args)
        {
            if (Array.IndexOf(args, "--uninstall") >= 0)        // started from Windows Settings > Installed apps
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (App.ConfirmUninstall(null)) { Cfg.NoSave = true; App.ShowUninstalled(null, Installer.Uninstall()); }
                return;
            }
            bool created;
            using (System.Threading.Mutex mtx = new System.Threading.Mutex(true, "PomodoroBar.SingleInstance.v1", out created))
            {
                if (!created)
                {
                    IntPtr h = Native.FindWindow(null, "Pomodoro Bar");
                    if (h != IntPtr.Zero) { Native.ShowWindow(h, 9); Native.SetForegroundWindow(h); }
                    return;
                }
                bool minimized = false;
                foreach (string a in args)
                {
                    if (a == "--minimized") minimized = true;
                    if (a == "--fast") Cfg.Scale = 1;
                    if (a.StartsWith("--fake-taskbar=")) FakeEdge = a.Substring(15);
                }
                Native.SetCurrentProcessExplicitAppUserModelID("PomodoroBar.App");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                UI.Init();
                Theme.Refresh();
                Application.Run(new App(minimized));
            }
        }
    }
}
