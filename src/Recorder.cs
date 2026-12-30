using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClickClack
{
    enum StepKind { Move, Down, Up, Wheel, KeyDown, KeyUp }

    /// <summary>One recorded event. Saved as a line: time kind [button|delta|key] [x y]</summary>
    sealed class Step
    {
        public long Time; // ms since the recording started
        public StepKind Kind;
        public int Code;  // MouseButtons, wheel delta or Keys, depending on Kind
        public Point At;

        public bool IsKey { get { return Kind == StepKind.KeyDown || Kind == StepKind.KeyUp; } }
        public bool IsPress { get { return Kind == StepKind.Down || Kind == StepKind.KeyDown; } }
        public bool IsRelease { get { return Kind == StepKind.Up || Kind == StepKind.KeyUp; } }

        public override string ToString()
        {
            string at = " " + At.X + " " + At.Y;
            switch (Kind)
            {
                case StepKind.Move: return Time + " Move" + at;
                case StepKind.Wheel: return Time + " Wheel " + Code + at;
                case StepKind.Down: case StepKind.Up: return Time + " " + Kind + " " + (MouseButtons)Code + at;
                default: return Time + " " + Kind + " " + (Keys)Code;
            }
        }

        public static Step Parse(string line)
        {
            string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var s = new Step { Time = long.Parse(p[0], CultureInfo.InvariantCulture), Kind = (StepKind)Enum.Parse(typeof(StepKind), p[1]) };
            int next = 2;
            if (s.IsKey) s.Code = (int)(Keys)Enum.Parse(typeof(Keys), p[next++]);
            else if (s.Kind == StepKind.Wheel) s.Code = int.Parse(p[next++], CultureInfo.InvariantCulture);
            else if (s.Kind != StepKind.Move) s.Code = (int)(MouseButtons)Enum.Parse(typeof(MouseButtons), p[next++]);
            if (!s.IsKey) s.At = new Point(int.Parse(p[next], CultureInfo.InvariantCulture), int.Parse(p[next + 1], CultureInfo.InvariantCulture));
            return s;
        }

        /// <summary>Drops presses that are never released and releases that were never pressed.</summary>
        public static List<Step> Balance(List<Step> steps)
        {
            Func<Step, int> id = s => s.IsKey ? s.Code : -s.Code;
            var keep = new bool[steps.Count];
            var seen = new HashSet<int>();
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].IsPress) seen.Add(id(steps[i]));
                keep[i] = !steps[i].IsRelease || seen.Contains(id(steps[i]));
            }
            seen.Clear();
            for (int i = steps.Count - 1; i >= 0; i--)
            {
                if (steps[i].IsRelease) seen.Add(id(steps[i]));
                if (steps[i].IsPress && !seen.Contains(id(steps[i]))) keep[i] = false;
            }
            return steps.Where((s, i) => keep[i]).ToList();
        }
    }

    /// <summary>Listens to the mouse and keyboard while it exists. ClickClack's own windows are left out.</summary>
    sealed class InputRecorder : IDisposable
    {
        const int MoveEveryMs = 10;

        public readonly List<Step> Steps = new List<Step>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Keys ignored;
        readonly Native.HookProc mouseProc, keyProc; // fields, so the garbage collector leaves them alone
        readonly IntPtr mouseHook, keyHook;
        long lastMove = -MoveEveryMs;

        public InputRecorder(Keys hotkey)
        {
            ignored = hotkey & Keys.KeyCode;
            mouseProc = OnMouse;
            keyProc = OnKey;
            IntPtr module = Native.GetModuleHandle(null);
            mouseHook = Native.SetWindowsHookEx(14 /* WH_MOUSE_LL */, mouseProc, module, 0);
            keyHook = Native.SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, keyProc, module, 0);
            if (mouseHook == IntPtr.Zero || keyHook == IntPtr.Zero)
            {
                var error = new Win32Exception();
                Dispose();
                throw error;
            }
        }

        public void Dispose()
        {
            if (mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(mouseHook);
            if (keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyHook);
        }

        void Add(StepKind kind, int code, Native.POINT at)
        {
            Steps.Add(new Step { Time = clock.ElapsedMilliseconds, Kind = kind, Code = code, At = new Point(at.X, at.Y) });
        }

        IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code == 0)
            {
                var e = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                int message = wParam.ToInt32(), data = e.mouseData >> 16;
                bool skip = message == 0x0200 && clock.ElapsedMilliseconds - lastMove < MoveEveryMs;
                if (!skip && !Native.IsOwnWindowAt(e.pt))
                {
                    int x = (int)(data == 2 ? MouseButtons.XButton2 : MouseButtons.XButton1);
                    switch (message)
                    {
                        case 0x0200: lastMove = clock.ElapsedMilliseconds; Add(StepKind.Move, 0, e.pt); break;
                        case 0x0201: Add(StepKind.Down, (int)MouseButtons.Left, e.pt); break;
                        case 0x0202: Add(StepKind.Up, (int)MouseButtons.Left, e.pt); break;
                        case 0x0204: Add(StepKind.Down, (int)MouseButtons.Right, e.pt); break;
                        case 0x0205: Add(StepKind.Up, (int)MouseButtons.Right, e.pt); break;
                        case 0x0207: Add(StepKind.Down, (int)MouseButtons.Middle, e.pt); break;
                        case 0x0208: Add(StepKind.Up, (int)MouseButtons.Middle, e.pt); break;
                        case 0x020A: Add(StepKind.Wheel, data, e.pt); break;
                        case 0x020B: Add(StepKind.Down, x, e.pt); break;
                        case 0x020C: Add(StepKind.Up, x, e.pt); break;
                    }
                }
            }
            return Native.CallNextHookEx(mouseHook, code, wParam, lParam);
        }

        IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code == 0)
            {
                var e = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                if ((Keys)e.vkCode != ignored && !Native.IsOwnWindowActive())
                    Add((e.flags & 0x80) != 0 ? StepKind.KeyUp : StepKind.KeyDown, (int)e.vkCode, new Native.POINT());
            }
            return Native.CallNextHookEx(keyHook, code, wParam, lParam);
        }
    }

    sealed class PlaybackJob
    {
        public List<Step> Steps;
        public int Repeat;   // 0 = until stopped
        public double Speed;

        public void Run(Worker w)
        {
            var held = new Dictionary<Step, bool>();
            try
            {
                double start = w.Now;
                for (int done = 0; Repeat == 0 || done < Repeat; done++)
                {
                    foreach (Step s in Steps)
                    {
                        double due = start + s.Time / Speed;
                        if (!w.SleepUntil(due)) return;
                        if (s.Kind == StepKind.KeyDown && Native.IsOwnWindowActive())
                        {
                            if (!w.WaitForOtherWindow()) return;
                            start += w.Now - due;
                        }
                        if (s.IsPress && !w.CanReach(s.IsKey ? Native.ActiveWindow : Native.WindowAt(s.At))) return;
                        Play(s);
                        if (s.IsPress) held[s] = true;
                        else if (s.IsRelease)
                            foreach (Step h in held.Keys.Where(h => h.IsKey == s.IsKey && h.Code == s.Code).ToList()) held.Remove(h);
                    }
                    start += Math.Max(1, Steps[Steps.Count - 1].Time / Speed);
                }
            }
            finally
            {
                foreach (Step h in held.Keys)
                {
                    if (h.IsKey) Native.SendKey((Keys)h.Code, false);
                    else Native.SendMouse((MouseButtons)h.Code, false);
                }
            }
        }

        static void Play(Step s)
        {
            if (s.IsKey)
            {
                Native.SendKey((Keys)s.Code, s.Kind == StepKind.KeyDown);
                return;
            }
            Native.Cursor = s.At;
            if (s.Kind == StepKind.Wheel) Native.SendWheel(s.Code);
            else if (s.Kind != StepKind.Move) Native.SendMouse((MouseButtons)s.Code, s.Kind == StepKind.Down);
        }
    }

    sealed class RecorderForm : Form
    {
        const string FileHeader = "ClickClack recording 1";
        const string Filter = "ClickClack recording (*.clack)|*.clack";
        static readonly double[] Speeds = { 1, 0.5, 2, 4, 8 };

        static List<Step> steps = new List<Step>(); // static: reopening the window keeps the last recording

        readonly Keys hotkeyKey;
        readonly string hotkeyName;
        readonly Button play, record, open, save;
        readonly RadioButton repeatTimes, repeatForever;
        readonly NumericUpDown times;
        readonly ComboBox speed;
        readonly Label status;
        Hotkey hotkey;
        InputRecorder recorder;
        Worker worker;
        bool busy; // a dialog of ours is open

        public RecorderForm(Keys hotkeyKey, Point location)
        {
            this.hotkeyKey = hotkeyKey;
            hotkeyName = KeyBox.NameOf(hotkeyKey);
            Ui.Setup(this, "Record & Playback - ClickClack", 330, 136);
            StartPosition = FormStartPosition.Manual;
            Location = location;

            play = Ui.Add(this, new Button(), 10, 10, 94, 34);
            record = Ui.Add(this, new Button(), 108, 10, 94, 34);
            open = Ui.Add(this, new Button { Text = "Open..." }, 206, 10, 55, 34);
            save = Ui.Add(this, new Button { Text = "Save..." }, 265, 10, 55, 34);
            repeatTimes = Ui.Radio(this, "Repeat", 12, 57);
            times = Ui.Add(this, new NumericUpDown { Minimum = 1, Maximum = 999999, TextAlign = HorizontalAlignment.Center }, 78, 56, 62, 20);
            Ui.Label(this, "times", 146, 59);
            repeatForever = Ui.Radio(this, "Repeat until stopped", 12, 82);
            Ui.Label(this, "Speed:", 206, 59);
            speed = Ui.Combo(this, 252, 56, 68, "1x", "0.5x", "2x", "4x", "8x");
            status = Ui.Label(this, "", 9, 111);
            repeatTimes.Checked = true;
            Ui.Finish(this);

            play.Click += delegate { if (worker != null) StopPlaying(); else StartPlaying(); };
            record.Click += delegate { if (recorder != null) StopRecording(); else StartRecording(); };
            open.Click += delegate { Open(); };
            save.Click += delegate { Save(); };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            hotkey = new Hotkey(Handle);
            hotkey.Register(hotkeyKey);
            ShowState();
        }

        protected override void WndProc(ref Message m)
        {
            bool stopOnly;
            if (Hotkey.IsPress(m, out stopOnly))
            {
                if (recorder != null) StopRecording();
                else if (worker != null) StopPlaying();
                else if (!stopOnly && !busy) StartPlaying();
            }
            base.WndProc(ref m);
        }

        void StartRecording()
        {
            try { recorder = new InputRecorder(hotkeyKey); }
            catch (Win32Exception error) { ShowError("Recording could not start: " + error.Message); return; }
            hotkey.AcceptAnyModifier(hotkeyKey, true);
            ShowState();
        }

        void StopRecording()
        {
            recorder.Dispose();
            steps = Step.Balance(recorder.Steps);
            recorder = null;
            hotkey.AcceptAnyModifier(hotkeyKey, false);
            ShowState();
        }

        void StartPlaying()
        {
            if (steps.Count == 0) return;
            var job = new PlaybackJob { Steps = steps, Repeat = repeatTimes.Checked ? (int)times.Value : 0, Speed = Speeds[speed.SelectedIndex] };
            hotkey.AcceptAnyModifier(hotkeyKey, true);
            worker = Worker.Start(job.Run, this, delegate(Worker w)
            {
                if (w != worker) return;
                StopPlaying();
                if (w.Blocked) ShowError("Playback stopped: the next window runs as administrator, so Windows blocks input from ClickClack. " +
                    "Save the recording, then run ClickClack as administrator and open it there.");
            });
            ShowState();
        }

        void StopPlaying()
        {
            worker.Stop();
            worker = null;
            hotkey.AcceptAnyModifier(hotkeyKey, false);
            ShowState();
        }

        void ShowState()
        {
            bool recording = recorder != null, playing = worker != null, idle = !recording && !playing;
            string suffix = hotkey.Registered ? " (" + hotkeyName + ")" : "";
            play.Text = (playing ? "Stop" : "Play") + (recording ? "" : suffix);
            record.Text = recording ? "Stop" + suffix : "Record";
            play.Enabled = playing || idle && steps.Count > 0;
            record.Enabled = !playing;
            open.Enabled = idle;
            save.Enabled = idle && steps.Count > 0;
            status.Text = recording ? "Recording mouse and keyboard..."
                : playing ? "Playing..."
                : steps.Count == 0 ? "Nothing recorded yet."
                : string.Format("{0} events, {1:0.0} seconds.", steps.Count, steps[steps.Count - 1].Time / 1000.0);
        }

        void Save()
        {
            busy = true;
            using (var dialog = new SaveFileDialog { Filter = Filter })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    try { File.WriteAllLines(dialog.FileName, new[] { FileHeader }.Concat(steps.Select(s => s.ToString()))); }
                    catch (Exception error)
                    {
                        if (!(error is IOException || error is UnauthorizedAccessException)) throw;
                        ShowError("The recording could not be saved: " + error.Message);
                    }
                }
            busy = false;
        }

        void Open()
        {
            busy = true;
            using (var dialog = new OpenFileDialog { Filter = Filter })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    try { steps = ReadSteps(dialog.FileName); }
                    catch (Exception error)
                    {
                        if (error is IOException || error is UnauthorizedAccessException) ShowError("The file could not be opened: " + error.Message);
                        else if (error is FormatException || error is ArgumentException || error is OverflowException || error is IndexOutOfRangeException)
                            ShowError("This is not a valid ClickClack recording.");
                        else throw;
                    }
                }
            busy = false;
            ShowState();
        }

        static List<Step> ReadSteps(string file)
        {
            string[] lines = File.ReadAllLines(file);
            if (lines.Length == 0 || lines[0] != FileHeader) throw new FormatException();
            return Step.Balance(lines.Skip(1).Where(l => l.Trim() != "").Select(l => Step.Parse(l)).ToList());
        }

        void ShowError(string text) { MessageBox.Show(this, text, "ClickClack", MessageBoxButtons.OK, MessageBoxIcon.Warning); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (recorder != null) StopRecording();
            if (worker != null) worker.StopAndWait();
            hotkey.AcceptAnyModifier(hotkeyKey, false);
            hotkey.Unregister();
        }
    }
}
