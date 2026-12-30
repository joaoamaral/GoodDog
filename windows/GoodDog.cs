// Good Dog for Windows: a system tray posture trainer for the 20-8-2 rule.
// Single file, no dependencies. Written for the C# 5 compiler that ships with
// .NET Framework 4.x, so build.cmd can compile it on any Windows 10/11 PC.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Good Dog")]
[assembly: AssemblyDescription("20-8-2 posture trainer")]
[assembly: AssemblyProduct("Good Dog")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

namespace GoodDog
{
    enum Phase { Sit, Stand, Move }

    static class Phases
    {
        public static string Label(Phase p)
        {
            switch (p)
            {
                case Phase.Sit: return "Sit";
                case Phase.Stand: return "Stand";
                default: return "Move";
            }
        }

        public static string Prompt(Phase p)
        {
            switch (p)
            {
                case Phase.Sit: return "Sit! (20m)";
                case Phase.Stand: return "Stand! (8m)";
                default: return "Move! (2m)";
            }
        }

        public static int Duration(Phase p)
        {
            switch (p)
            {
                case Phase.Sit: return 20 * 60;
                case Phase.Stand: return 8 * 60;
                default: return 2 * 60;
            }
        }

        public static Phase Next(Phase p)
        {
            switch (p)
            {
                case Phase.Sit: return Phase.Stand;
                case Phase.Stand: return Phase.Move;
                default: return Phase.Sit;
            }
        }

        public static Color Accent(Phase p)
        {
            switch (p)
            {
                case Phase.Sit: return Color.FromArgb(90, 160, 255);
                case Phase.Stand: return Color.FromArgb(80, 200, 120);
                default: return Color.FromArgb(255, 170, 60);
            }
        }
    }

    // Simple stick-figure icons for each phase, drawn in a unit box and scaled.
    static class Figures
    {
        public static void Draw(Graphics g, Phase phase, RectangleF box, Color color)
        {
            SmoothingMode oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = Math.Min(box.Width, box.Height);
            float ox = box.X + (box.Width - s) / 2f;
            float oy = box.Y + (box.Height - s) / 2f;
            using (Pen pen = new Pen(color, s * 0.09f))
            using (SolidBrush brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                Func<float, float, PointF> P = (x, y) => new PointF(ox + x * s, oy + y * s);
                Action<float, float, float> Head = (cx, cy, r) =>
                    g.FillEllipse(brush, ox + (cx - r) * s, oy + (cy - r) * s, 2 * r * s, 2 * r * s);

                switch (phase)
                {
                    case Phase.Sit:
                        // chair
                        g.DrawLine(pen, P(0.22f, 0.40f), P(0.22f, 0.92f));
                        g.DrawLine(pen, P(0.22f, 0.66f), P(0.62f, 0.66f));
                        g.DrawLine(pen, P(0.62f, 0.66f), P(0.62f, 0.92f));
                        // person
                        Head(0.40f, 0.15f, 0.10f);
                        g.DrawLine(pen, P(0.38f, 0.29f), P(0.36f, 0.56f));
                        g.DrawLine(pen, P(0.37f, 0.36f), P(0.58f, 0.46f));
                        g.DrawLines(pen, new PointF[] { P(0.36f, 0.56f), P(0.74f, 0.56f), P(0.76f, 0.92f) });
                        break;
                    case Phase.Stand:
                        Head(0.50f, 0.14f, 0.10f);
                        g.DrawLine(pen, P(0.50f, 0.28f), P(0.50f, 0.58f));
                        g.DrawLines(pen, new PointF[] { P(0.33f, 0.52f), P(0.50f, 0.34f), P(0.67f, 0.52f) });
                        g.DrawLines(pen, new PointF[] { P(0.40f, 0.92f), P(0.50f, 0.58f), P(0.60f, 0.92f) });
                        break;
                    default:
                        Head(0.56f, 0.14f, 0.10f);
                        g.DrawLine(pen, P(0.53f, 0.28f), P(0.47f, 0.57f));
                        g.DrawLines(pen, new PointF[] { P(0.33f, 0.47f), P(0.52f, 0.34f), P(0.68f, 0.50f) });
                        g.DrawLines(pen, new PointF[] { P(0.30f, 0.92f), P(0.47f, 0.57f), P(0.62f, 0.74f), P(0.70f, 0.92f) });
                        break;
                }
            }
            g.SmoothingMode = oldMode;
        }

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // The translucent banner shown at the top-center of the screen on every phase change.
    // It never takes focus and lets clicks pass through.
    class Overlay : Form
    {
        const int WS_EX_TOPMOST = 0x00000008;
        const int WS_EX_TRANSPARENT = 0x00000020;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int WS_EX_LAYERED = 0x00080000;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const double MaxOpacity = 0.92;

        readonly Phase phase;
        readonly float scale;
        readonly System.Windows.Forms.Timer fadeTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer holdTimer = new System.Windows.Forms.Timer();
        bool fadingIn = true;

        public Overlay(Phase phase)
        {
            this.phase = phase;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.FromArgb(32, 32, 36);
            DoubleBuffered = true;
            Opacity = 0;

            using (Graphics g = CreateGraphics()) { scale = g.DpiX / 96f; }
            int width = (int)(440 * scale);
            int height = (int)(110 * scale);
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Bounds = new Rectangle(area.Left + (area.Width - width) / 2, area.Top + (int)(24 * scale), width, height);
            using (GraphicsPath path = Figures.RoundedRect(new RectangleF(0, 0, width, height), 20 * scale))
            {
                Region = new Region(path);
            }

            fadeTimer.Interval = 15;
            fadeTimer.Tick += OnFade;
            holdTimer.Interval = 3500;
            holdTimer.Tick += delegate
            {
                holdTimer.Stop();
                fadingIn = false;
                fadeTimer.Start();
            };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            fadeTimer.Start();
        }

        void OnFade(object sender, EventArgs e)
        {
            if (fadingIn)
            {
                // 0.25s fade in
                Opacity = Math.Min(MaxOpacity, Opacity + MaxOpacity * 15 / 250.0);
                if (Opacity >= MaxOpacity)
                {
                    fadeTimer.Stop();
                    holdTimer.Start();
                }
            }
            else
            {
                // 0.5s fade out
                Opacity = Math.Max(0, Opacity - MaxOpacity * 15 / 500.0);
                if (Opacity <= 0)
                {
                    fadeTimer.Stop();
                    Close();
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            using (GraphicsPath path = Figures.RoundedRect(new RectangleF(1, 1, Width - 3, Height - 3), 19 * scale))
            using (Pen border = new Pen(Color.FromArgb(70, 255, 255, 255), 1.5f * scale))
            {
                g.DrawPath(border, path);
            }

            Figures.Draw(g, phase, new RectangleF(28 * scale, 27 * scale, 56 * scale, 56 * scale), Color.White);

            using (Font title = new Font("Segoe UI", 26 * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font sub = new Font("Segoe UI", 15 * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
            {
                g.DrawString(Phases.Prompt(phase), title, white, 100 * scale, 20 * scale);
                g.DrawString("Good Dog \u2022 20-8-2 Posture Trainer", sub, dim, 102 * scale, 60 * scale);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                fadeTimer.Dispose();
                holdTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    class TrayApp : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "GoodDog";

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);

        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly ToolStripMenuItem statusItem = new ToolStripMenuItem();
        readonly ToolStripMenuItem pauseItem = new ToolStripMenuItem("Pause");
        readonly ToolStripMenuItem startupItem = new ToolStripMenuItem("Start with Windows");
        readonly System.Windows.Forms.Timer ticker = new System.Windows.Forms.Timer();

        Phase phase = Phase.Sit;
        int secondsRemaining = Phases.Duration(Phase.Sit);
        bool isPaused;
        bool autoPaused;
        bool locked;
        bool suspended;
        Overlay overlay;
        object voice;
        Icon trayIcon;
        IntPtr trayIconHandle = IntPtr.Zero;
        string trayIconKey;

        public TrayApp()
        {
            ToolStripMenuItem header = new ToolStripMenuItem("Good Dog \u2014 20-8-2 Trainer");
            header.Enabled = false;
            statusItem.Enabled = false;
            pauseItem.Click += delegate { TogglePause(); };
            startupItem.Click += delegate { ToggleStartup(); };
            startupItem.Checked = IsStartupEnabled();

            menu.Items.Add(header);
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Skip to Next Phase", null, delegate { AdvancePhase(); });
            menu.Items.Add(pauseItem);
            menu.Items.Add("Reset Cycle", null, delegate { ResetCycle(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(startupItem);
            menu.Items.Add("Quit Good Dog", null, delegate { Quit(); });

            tray.ContextMenuStrip = menu;
            tray.MouseUp += OnTrayMouseUp;
            tray.Visible = true;

            try
            {
                Type sapi = Type.GetTypeFromProgID("SAPI.SpVoice");
                if (sapi != null) voice = Activator.CreateInstance(sapi);
            }
            catch (Exception) { voice = null; }

            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;

            ticker.Interval = 1000;
            ticker.Tick += OnTick;
            ticker.Start();

            UpdateDisplay();
            ShowOverlay();
        }

        void OnTrayMouseUp(object sender, MouseEventArgs e)
        {
            // Open the menu on left click too, like a menu bar item.
            if (e.Button != MouseButtons.Left) return;
            MethodInfo show = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
            if (show != null) show.Invoke(tray, null);
        }

        void OnTick(object sender, EventArgs e)
        {
            if (isPaused) return;
            if (secondsRemaining > 0)
            {
                secondsRemaining--;
                UpdateDisplay();
            }
            else
            {
                AdvancePhase();
            }
        }

        void AdvancePhase()
        {
            phase = Phases.Next(phase);
            secondsRemaining = Phases.Duration(phase);
            UpdateDisplay();
            ShowOverlay();
        }

        void TogglePause()
        {
            isPaused = !isPaused;
            autoPaused = false;
            UpdateDisplay();
        }

        void ResetCycle()
        {
            phase = Phase.Sit;
            secondsRemaining = Phases.Duration(phase);
            isPaused = false;
            autoPaused = false;
            UpdateDisplay();
            ShowOverlay();
        }

        // Auto-pause while the screen is locked or the PC is asleep, and resume
        // only once it is both unlocked and awake (unless the user paused it).
        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock) { locked = true; AutoPause(); }
            else if (e.Reason == SessionSwitchReason.SessionUnlock) { locked = false; AutoResume(); }
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) { suspended = true; AutoPause(); }
            else if (e.Mode == PowerModes.Resume) { suspended = false; AutoResume(); }
        }

        void AutoPause()
        {
            if (!isPaused)
            {
                isPaused = true;
                autoPaused = true;
            }
            UpdateDisplay();
        }

        void AutoResume()
        {
            if (autoPaused && !locked && !suspended)
            {
                isPaused = false;
                autoPaused = false;
            }
            UpdateDisplay();
        }

        void UpdateDisplay()
        {
            string time = string.Format("{0:00}:{1:00}", secondsRemaining / 60, secondsRemaining % 60);
            string status = (isPaused ? "Paused \u2014 " : "") + Phases.Label(phase) + " " + time;
            tray.Text = "Good Dog: " + status;
            statusItem.Text = status;
            pauseItem.Text = isPaused ? "Resume" : "Pause";
            UpdateTrayIcon();
        }

        // The tray icon shows the minutes left, with a colored bar for the phase.
        void UpdateTrayIcon()
        {
            int minutes = (secondsRemaining + 59) / 60;
            string key = phase + "|" + minutes + "|" + isPaused;
            if (key == trayIconKey) return;
            trayIconKey = key;

            Size size = SystemInformation.SmallIconSize;
            int w = size.Width, h = size.Height;
            using (Bitmap bmp = new Bitmap(w, h))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);
                    using (GraphicsPath bg = Figures.RoundedRect(new RectangleF(0, 0, w - 1, h - 1), w * 0.2f))
                    using (SolidBrush dark = new SolidBrush(Color.FromArgb(38, 38, 42)))
                    {
                        g.FillPath(dark, bg);
                    }
                    using (SolidBrush accent = new SolidBrush(Phases.Accent(phase)))
                    {
                        g.FillRectangle(accent, w * 0.15f, h * 0.80f, w * 0.70f, Math.Max(2f, h * 0.12f));
                    }
                    using (SolidBrush white = new SolidBrush(Color.White))
                    {
                        if (isPaused)
                        {
                            float bw = w * 0.16f, bh = h * 0.46f, top = h * 0.18f;
                            g.FillRectangle(white, w * 0.30f, top, bw, bh);
                            g.FillRectangle(white, w * 0.54f, top, bw, bh);
                        }
                        else
                        {
                            string text = minutes.ToString();
                            float fontPx = h * (text.Length > 1 ? 0.62f : 0.72f);
                            using (Font font = new Font("Segoe UI", fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                            using (StringFormat fmt = new StringFormat())
                            {
                                fmt.Alignment = StringAlignment.Center;
                                fmt.LineAlignment = StringAlignment.Center;
                                g.DrawString(text, font, white, new RectangleF(-1, -h * 0.08f, w + 2, h * 0.86f), fmt);
                            }
                        }
                    }
                }

                IntPtr handle = bmp.GetHicon();
                Icon icon = Icon.FromHandle(handle);
                tray.Icon = icon;
                if (trayIcon != null)
                {
                    trayIcon.Dispose();
                    DestroyIcon(trayIconHandle);
                }
                trayIcon = icon;
                trayIconHandle = handle;
            }
        }

        void ShowOverlay()
        {
            Speak(phase);
            if (overlay != null && !overlay.IsDisposed) overlay.Close();
            overlay = new Overlay(phase);
            overlay.Show();
        }

        void Speak(Phase p)
        {
            SystemSounds.Asterisk.Play();
            if (voice == null) return;
            try
            {
                // SVSFlagsAsync (1) | SVSFPurgeBeforeSpeak (2)
                voice.GetType().InvokeMember("Speak", BindingFlags.InvokeMethod, null, voice,
                    new object[] { Phases.Label(p), 3 });
            }
            catch (Exception) { }
        }

        static bool IsStartupEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                return key != null && key.GetValue(RunValue) != null;
            }
        }

        void ToggleStartup()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (IsStartupEnabled()) key.DeleteValue(RunValue, false);
                    else key.SetValue(RunValue, "\"" + Application.ExecutablePath + "\"");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Couldn't change the startup setting:\n" + ex.Message, "Good Dog");
            }
            startupItem.Checked = IsStartupEnabled();
        }

        void Quit()
        {
            ticker.Stop();
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            if (overlay != null && !overlay.IsDisposed) overlay.Close();
            tray.Visible = false;
            tray.Dispose();
            if (trayIcon != null)
            {
                trayIcon.Dispose();
                DestroyIcon(trayIconHandle);
            }
            if (voice != null && Marshal.IsComObject(voice)) Marshal.ReleaseComObject(voice);
            ExitThread();
        }
    }

    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            bool isFirst;
            using (Mutex mutex = new Mutex(true, @"Local\GoodDog-20-8-2", out isFirst))
            {
                if (!isFirst) return; // already running
                try { SetProcessDPIAware(); } catch (Exception) { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
            }
        }
    }
}
