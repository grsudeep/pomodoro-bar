using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// One-file installer: carries PomodoroBar.exe inside itself, copies it to
// %LocalAppData%\Programs\PomodoroBar, adds a Start-menu entry and an entry in Windows Settings > Installed apps.
namespace PomodoroBar
{
    class SetupForm : Form
    {
        CheckBox cDesk, cLogin;
        Button go, cancel;
        Label head, body;
        bool done;

        public SetupForm()
        {
            bool update = File.Exists(Installer.InstalledExe);
            Text = "Pomodoro Bar Setup";
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Dpi(440), Dpi(270));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            head = new Label(); head.Text = update ? "Update Pomodoro Bar" : "Install Pomodoro Bar";
            head.Font = new Font("Segoe UI", 15f, FontStyle.Bold); head.Bounds = new Rectangle(Dpi(20), Dpi(16), Dpi(400), Dpi(36)); Controls.Add(head);
            body = new Label(); body.Text = "A tiny Pomodoro timer that sits on your taskbar. It installs just for you; no administrator rights needed.";
            body.Bounds = new Rectangle(Dpi(22), Dpi(58), Dpi(400), Dpi(44)); Controls.Add(body);

            cDesk = new CheckBox(); cDesk.Text = "Add a shortcut to my desktop"; cDesk.Checked = true;
            cDesk.Bounds = new Rectangle(Dpi(24), Dpi(112), Dpi(390), Dpi(26)); Controls.Add(cDesk);
            cLogin = new CheckBox(); cLogin.Text = "Start Pomodoro Bar when Windows starts";
            cLogin.Bounds = new Rectangle(Dpi(24), Dpi(142), Dpi(390), Dpi(26)); Controls.Add(cLogin);

            go = new Button(); go.Text = update ? "Update" : "Install"; go.Bounds = new Rectangle(Dpi(230), Dpi(212), Dpi(90), Dpi(34));
            go.Click += delegate { if (done) Close(); else Install(); }; Controls.Add(go);
            cancel = new Button(); cancel.Text = "Cancel"; cancel.Bounds = new Rectangle(Dpi(330), Dpi(212), Dpi(90), Dpi(34));
            cancel.Click += delegate { Close(); }; Controls.Add(cancel);
            AcceptButton = go; CancelButton = cancel;
        }

        int Dpi(int v) { using (Graphics g = CreateGraphics()) return (int)Math.Round(v * g.DpiX / 96.0); }

        void Install()
        {
            try
            {
                go.Enabled = false; cancel.Enabled = false; Cursor = Cursors.WaitCursor;
                Installer.StopApp();                                  // an older copy may be running
                System.Threading.Thread.Sleep(300);
                Directory.CreateDirectory(Installer.InstallDir);
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("PomodoroBar.exe"))
                using (FileStream f = new FileStream(Installer.InstalledExe, FileMode.Create, FileAccess.Write))
                {
                    byte[] buf = new byte[65536]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) f.Write(buf, 0, n);
                }
                Installer.CreateShortcut(Installer.StartMenuLink, Installer.InstalledExe, "Pomodoro timer on your taskbar");
                if (cDesk.Checked) Installer.CreateShortcut(Installer.DesktopLink, Installer.InstalledExe, "Pomodoro timer on your taskbar");
                if (cLogin.Checked) Installer.SetAutostart(Installer.InstalledExe, true);
                Installer.RegisterUninstall(Installer.InstalledExe);

                Process.Start(Installer.InstalledExe);
                head.Text = "All done!";
                body.Text = "Pomodoro Bar is running; look for the small timer bar on your taskbar.\r\n\r\nTo keep it there, right-click its taskbar icon and choose Pin to taskbar. To remove it later: Windows Settings → Apps, or Options → Uninstall inside the app.";
                body.Height = Dpi(120);
                cDesk.Visible = false; cLogin.Visible = false; cancel.Visible = false;
                go.Text = "Close"; go.Left = Dpi(330); go.Enabled = true; done = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Setup could not finish:\r\n\r\n" + ex.Message, "Pomodoro Bar Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                go.Enabled = true; cancel.Enabled = true;
            }
            finally { Cursor = Cursors.Default; }
        }
    }

    static class SetupProgram
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }
    }
}
