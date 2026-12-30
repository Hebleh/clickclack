using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Security.Principal;
using System.Windows.Forms;

[assembly: AssemblyTitle("ClickClack")]
[assembly: AssemblyProduct("ClickClack")]
[assembly: AssemblyDescription("Lightweight mouse and keyboard auto clicker")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace ClickClack
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Native.KeepTimersPrecise();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    sealed class MainForm : Form
    {
        const string Title = "ClickClack";

        readonly TextBox hours, mins, secs, millis, offset, posX, posY;
        readonly CheckBox useOffset;
        readonly RadioButton mouse, keyboard, repeatTimes, repeatForever, currentPosition, fixedPosition;
        readonly KeyBox key;
        readonly ComboBox button, clickType;
        readonly NumericUpDown times;
        readonly GroupBox position;
        readonly Button start, stop, hotkeySetting, record;

        readonly Settings settings = Settings.Load();
        Hotkey hotkey;
        Keys hotkeyKey; // settings.Hotkey, or a stand-in while another program holds that
        Worker worker;
        bool busy; // a dialog of ours is open

        readonly Timer watch = new Timer { Interval = 500 };
        IntPtr lastActive;
        bool sawAdministratorWindow, askedAboutAdministrator;

        public MainForm()
        {
            Ui.Setup(this, Title, 442, 431);
            StartPosition = FormStartPosition.CenterScreen;

            var interval = Ui.Add(this, new GroupBox { Text = "Click interval" }, 8, 8, 425, 87);
            hours = Ui.Number(interval, 8, 24, 49);
            Ui.Label(interval, "hours", 62, 27);
            mins = Ui.Number(interval, 104, 24, 49);
            Ui.Label(interval, "mins", 158, 27);
            secs = Ui.Number(interval, 192, 24, 49);
            Ui.Label(interval, "secs", 246, 27);
            millis = Ui.Number(interval, 288, 24, 49);
            Ui.Label(interval, "milliseconds", 342, 27);
            var help = Ui.Add(interval, new Button { Text = "?" }, 8, 56, 22, 22);
            useOffset = Ui.Add(interval, new CheckBox { Text = "Random offset \u00B1", AutoSize = true }, 38, 59, 112, 17);
            offset = Ui.Number(interval, 155, 57, 60);
            Ui.Label(interval, "milliseconds", 220, 60);

            var input = Ui.Add(this, new GroupBox { Text = "Input" }, 8, 102, 425, 54);
            mouse = Ui.Radio(input, "Mouse", 8, 23);
            keyboard = Ui.Radio(input, "Keyboard", 88, 23);
            Ui.Label(input, "Key to press:", 208, 25);
            key = Ui.Add(input, new KeyBox { AllowModifierAlone = true }, 284, 22, 130, 20);

            var options = Ui.Add(this, new GroupBox { Text = "Click options" }, 8, 163, 193, 89);
            Ui.Label(options, "Mouse button:", 8, 27);
            button = Ui.Combo(options, 96, 24, 81, "Left", "Right", "Middle");
            Ui.Label(options, "Click type:", 8, 58);
            clickType = Ui.Combo(options, 96, 55, 81, "Single", "Double");

            var repeat = Ui.Add(this, new GroupBox { Text = "Click repeat" }, 216, 163, 217, 89);
            repeatTimes = Ui.Radio(repeat, "Repeat", 16, 25);
            times = Ui.Add(repeat, new NumericUpDown { Minimum = 1, Maximum = 999999, TextAlign = HorizontalAlignment.Center }, 92, 24, 62, 20);
            Ui.Label(repeat, "times", 166, 27);
            repeatForever = Ui.Radio(repeat, "Repeat until stopped", 16, 56);

            position = Ui.Add(this, new GroupBox { Text = "Cursor position" }, 8, 260, 425, 60);
            currentPosition = Ui.Radio(position, "Current location", 8, 25);
            fixedPosition = Ui.Radio(position, "", 165, 26);
            var pick = Ui.Add(position, new Button { Text = "Pick location" }, 184, 18, 96, 32);
            Ui.Label(position, "X", 288, 27);
            posX = Ui.Number(position, 304, 24, 44);
            Ui.Label(position, "Y", 354, 27);
            posY = Ui.Number(position, 370, 24, 44);

            start = Ui.Add(this, new Button(), 15, 333, 195, 41);
            stop = Ui.Add(this, new Button { Enabled = false }, 231, 333, 195, 41);
            hotkeySetting = Ui.Add(this, new Button { Text = "Hotkey setting" }, 15, 381, 195, 41);
            record = Ui.Add(this, new Button { Text = "Record && Playback" }, 231, 381, 195, 41);
            Ui.Finish(this);

            ApplySettings();

            mouse.CheckedChanged += delegate { ShowInputMode(); };
            key.Enter += delegate { keyboard.Checked = true; };
            help.Click += delegate
            {
                ShowMessage("Adds or subtracts a random amount of time, up to this many milliseconds, on every click. " +
                    "With an interval of 100 and an offset of 40, clicks are 60 to 140 milliseconds apart.", MessageBoxIcon.Information);
            };
            pick.Click += delegate { PickLocation(); };
            start.Click += delegate { StartClicking(); };
            stop.Click += delegate { StopClicking(); };
            hotkeySetting.Click += delegate { ChangeHotkey(); };
            record.Click += delegate { OpenRecorder(); };
            ShowInputMode();
            ActiveControl = start;

            watch.Tick += delegate { WatchActiveWindow(); };
            watch.Start();
        }

        // ---- running ----

        void StartClicking()
        {
            if (worker != null) return;
            var job = new ClickJob
            {
                Keyboard = keyboard.Checked,
                Key = key.Value,
                Button = new[] { MouseButtons.Left, MouseButtons.Right, MouseButtons.Middle }[button.SelectedIndex],
                Presses = clickType.SelectedIndex + 1,
                IntervalMs = ReadInterval(),
                RandomOffsetMs = useOffset.Checked ? Ui.Read(offset, 0) : 0,
                Repeat = repeatTimes.Checked ? (int)times.Value : 0,
                FixedPosition = fixedPosition.Checked,
                Position = new Point(Ui.Read(posX, int.MinValue), Ui.Read(posY, int.MinValue)),
            };
            if (job.Keyboard && (job.Key & Keys.KeyCode) == (hotkeyKey & Keys.KeyCode))
            {
                ShowMessage(KeyBox.NameOf(hotkeyKey) + " is the start/stop hotkey, so it can't also be the key to press. " +
                    "Pick another key, or change the hotkey in Hotkey setting.", MessageBoxIcon.Warning);
                return;
            }
            hotkey.AcceptAnyModifier(hotkeyKey, true);
            worker = Worker.Start(job.Run, this, delegate(Worker w)
            {
                if (w != worker) return;
                StopClicking();
                if (w.Blocked) OfferAdministrator("That window");
            });
            ShowState();
        }

        void StopClicking()
        {
            if (worker == null) return;
            worker.Stop();
            worker = null;
            hotkey.AcceptAnyModifier(hotkeyKey, false);
            ShowState();
        }

        long ReadInterval()
        {
            long ms = ((Ui.Read(hours, 0) * 60L + Ui.Read(mins, 0)) * 60L + Ui.Read(secs, 0)) * 1000L + Ui.Read(millis, 0);
            if (ms > 0) return ms;
            millis.Text = "1";
            return 1;
        }

        void ShowState()
        {
            bool running = worker != null;
            string suffix = hotkey.Registered ? " (" + KeyBox.NameOf(hotkeyKey) + ")" : "";
            start.Text = "Start" + suffix;
            stop.Text = "Stop" + suffix;
            start.Enabled = hotkeySetting.Enabled = record.Enabled = !running;
            stop.Enabled = running;
            Text = running ? "Clicking - " + Title
                : hotkey.Registered && hotkeyKey != settings.Hotkey ? Title + " - " + KeyBox.NameOf(settings.Hotkey) + " is in use, press " + KeyBox.NameOf(hotkeyKey)
                : Title;
        }

        void ShowInputMode()
        {
            button.Enabled = position.Enabled = mouse.Checked;
        }

        // ---- hotkey ----

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            hotkey = new Hotkey(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RegisterHotkey();
        }

        void RegisterHotkey()
        {
            hotkeyKey = settings.Hotkey;
            hotkey.Register(hotkeyKey);
            // Another clicker is probably open and holds it. Use the next free key for now.
            for (Keys k = Keys.F6; k <= Keys.F11 && !hotkey.Registered; k++)
            {
                if (keyboard.Checked && (key.Value & Keys.KeyCode) == k) continue;
                hotkeyKey = k;
                hotkey.Register(k);
            }
            ShowState();
            if (!hotkey.Registered)
                ShowMessage("Other programs use F6 to F11, so there is no hotkey to start and stop ClickClack. " +
                    "Choose another key in Hotkey setting.", MessageBoxIcon.Warning);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            // The program that held the chosen hotkey may be gone by now.
            if (hotkey.Registered && hotkeyKey != settings.Hotkey && worker == null && !busy) RegisterHotkey();
            if (sawAdministratorWindow && !askedAboutAdministrator && worker == null && !busy)
                BeginInvoke((Action)delegate { OfferAdministrator("The window you were just using"); });
        }

        /// <summary>
        /// Windows withholds even the hotkey while an administrator's window is active, so there ClickClack
        /// would just seem dead. Remember having seen one, and ask when the user comes back.
        /// </summary>
        void WatchActiveWindow()
        {
            IntPtr active = Native.ActiveWindow;
            if (active == lastActive) return;
            lastActive = active;
            if (Native.IsOutOfReach(active)) sawAdministratorWindow = true;
        }

        protected override void WndProc(ref Message m)
        {
            bool stopOnly;
            if (Hotkey.IsPress(m, out stopOnly))
            {
                if (worker != null) StopClicking();
                else if (!stopOnly && !busy) StartClicking();
            }
            base.WndProc(ref m);
        }

        void ChangeHotkey()
        {
            busy = true;
            hotkey.Unregister(); // so that the current hotkey can be typed into the box
            using (var dialog = new HotkeyDialog(settings.Hotkey))
                if (dialog.ShowDialog(this) == DialogResult.OK) settings.Hotkey = dialog.Value;
            busy = false;
            RegisterHotkey();
        }

        // ---- other windows ----

        void ShowMessage(string text, MessageBoxIcon icon)
        {
            busy = true;
            MessageBox.Show(this, text, Title, MessageBoxButtons.OK, icon);
            busy = false;
        }

        void OfferAdministrator(string window)
        {
            askedAboutAdministrator = true;
            if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            {
                ShowMessage("Windows does not let other programs send input to that window.", MessageBoxIcon.Warning);
                return;
            }
            busy = true;
            var answer = MessageBox.Show(this, window + " runs as administrator, so Windows blocks ClickClack's hotkey, clicks and keys there.\n\n" +
                "Restart ClickClack as administrator? Your settings are kept.", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            busy = false;
            if (answer != DialogResult.Yes) return;

            SaveSettings();
            hotkey.Unregister(); // the new instance needs it
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath) { Verb = "runas", UseShellExecute = true });
                Close();
            }
            catch (Win32Exception) { RegisterHotkey(); } // declined
        }

        void PickLocation()
        {
            busy = true;
            Hide();
            using (var picker = new PickForm())
                if (picker.ShowDialog() == DialogResult.OK)
                {
                    posX.Text = picker.Picked.X.ToString();
                    posY.Text = picker.Picked.Y.ToString();
                    fixedPosition.Checked = true;
                }
            Show();
            Activate();
            busy = false;
        }

        void OpenRecorder()
        {
            busy = true;
            hotkey.Unregister();
            Hide();
            using (var recorder = new RecorderForm(hotkeyKey, Location)) recorder.ShowDialog();
            Show();
            Activate();
            busy = false;
            RegisterHotkey();
        }

        // ---- settings ----

        void ApplySettings()
        {
            hours.Text = settings.Hours.ToString();
            mins.Text = settings.Minutes.ToString();
            secs.Text = settings.Seconds.ToString();
            millis.Text = settings.Milliseconds.ToString();
            useOffset.Checked = settings.UseOffset;
            offset.Text = settings.Offset.ToString();
            (settings.Keyboard ? keyboard : mouse).Checked = true;
            key.Value = settings.Key;
            button.SelectedIndex = Math.Max(0, Math.Min(2, settings.Button));
            clickType.SelectedIndex = Math.Max(0, Math.Min(1, settings.ClickType));
            (settings.RepeatForever ? repeatForever : repeatTimes).Checked = true;
            times.Value = Math.Max(times.Minimum, Math.Min(times.Maximum, settings.Times));
            (settings.FixedPosition ? fixedPosition : currentPosition).Checked = true;
            posX.Text = settings.X.ToString();
            posY.Text = settings.Y.ToString();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (worker != null) worker.StopAndWait();
            SaveSettings();
        }

        void SaveSettings()
        {
            settings.Hours = Ui.Read(hours, 0);
            settings.Minutes = Ui.Read(mins, 0);
            settings.Seconds = Ui.Read(secs, 0);
            settings.Milliseconds = Ui.Read(millis, 0);
            settings.UseOffset = useOffset.Checked;
            settings.Offset = Ui.Read(offset, 0);
            settings.Keyboard = keyboard.Checked;
            settings.Key = key.Value;
            settings.Button = button.SelectedIndex;
            settings.ClickType = clickType.SelectedIndex;
            settings.RepeatForever = repeatForever.Checked;
            settings.Times = (int)times.Value;
            settings.FixedPosition = fixedPosition.Checked;
            settings.X = Ui.Read(posX, int.MinValue);
            settings.Y = Ui.Read(posY, int.MinValue);
            settings.Save();
        }
    }

    /// <summary>An all but invisible sheet over every monitor that catches one click.</summary>
    sealed class PickForm : Form
    {
        readonly Form tip = new Tip();
        readonly Label text = new Label { AutoSize = true, Padding = new Padding(4) };
        public Point Picked { get; private set; }

        sealed class Tip : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        public PickForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            ShowInTaskbar = false;
            TopMost = true;
            Opacity = 0.01;
            Cursor = Cursors.Cross;

            tip.FormBorderStyle = FormBorderStyle.None;
            tip.StartPosition = FormStartPosition.Manual;
            tip.ShowInTaskbar = false;
            tip.BackColor = SystemColors.Info;
            tip.ForeColor = SystemColors.InfoText;
            tip.AutoSize = true;
            tip.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            tip.Controls.Add(text);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            MoveTip();
            tip.Show(this);
        }

        protected override void OnMouseMove(MouseEventArgs e) { MoveTip(); }

        // On release rather than press, so that the window underneath never sees half a click.
        protected override void OnMouseUp(MouseEventArgs e)
        {
            Picked = Native.Cursor;
            DialogResult = e.Button == MouseButtons.Left ? DialogResult.OK : DialogResult.Cancel;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) DialogResult = DialogResult.Cancel;
            return true;
        }

        void MoveTip()
        {
            Point p = Native.Cursor, at = MousePosition;
            text.Text = "X " + p.X + ", Y " + p.Y + "\nClick to pick, Esc to cancel";
            Rectangle screen = Screen.FromPoint(at).Bounds;
            int x = at.X + 18, y = at.Y + 18;
            if (x + tip.Width > screen.Right) x = at.X - 10 - tip.Width;
            if (y + tip.Height > screen.Bottom) y = at.Y - 10 - tip.Height;
            tip.Location = new Point(x, y);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
