using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace ClickClack
{
    /// <summary>A background job that can be stopped at any moment and that sleeps accurately.</summary>
    sealed class Worker
    {
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly Stopwatch clock = Stopwatch.StartNew();
        Thread thread;
        IntPtr lastTarget;

        /// <summary>The job ended because its target runs as administrator and ClickClack does not.</summary>
        public bool Blocked { get; private set; }

        public static Worker Start(Action<Worker> job, Control ui, Action<Worker> finished)
        {
            var w = new Worker();
            w.thread = new Thread(delegate()
            {
                Native.timeBeginPeriod(1);
                try { job(w); }
                finally { Native.timeEndPeriod(1); }
                try { ui.BeginInvoke(finished, w); }
                catch (InvalidOperationException) { } // the window is already gone
            });
            w.thread.IsBackground = true;
            w.thread.Start();
            return w;
        }

        public double Now { get { return clock.Elapsed.TotalMilliseconds; } }

        public void Stop() { stop.Set(); }

        /// <summary>Stops and waits long enough for held keys and buttons to be released.</summary>
        public void StopAndWait() { stop.Set(); thread.Join(500); }

        /// <summary>Returns false if the job was stopped.</summary>
        public bool Sleep(double ms) { return SleepUntil(Now + ms); }

        /// <summary>Returns false if the job was stopped.</summary>
        public bool SleepUntil(double time)
        {
            while (true)
            {
                double left = time - Now;
                int ms = left <= 0 ? 0 : (int)Math.Min(Math.Ceiling(left), 60000);
                if (stop.WaitOne(ms)) return false;
                if (time <= Now) return true;
            }
        }

        /// <summary>Returns false, and sets Blocked, if Windows would drop input sent to this window.</summary>
        public bool CanReach(IntPtr target)
        {
            if (target == lastTarget) return true;
            lastTarget = target;
            return !(Blocked = Native.IsOutOfReach(target));
        }

        /// <summary>
        /// Keys always go to the active window, so hold them back while that is ClickClack itself.
        /// Returns false if the job was stopped.
        /// </summary>
        public bool WaitForOtherWindow()
        {
            while (Native.IsOwnWindowActive())
                if (!Sleep(30)) return false;
            return true;
        }
    }

    /// <summary>One press of Start: clicks a mouse button or a key at an interval.</summary>
    sealed class ClickJob
    {
        const double HoldMs = 35; // games look at the input once per frame; this spans one at 30 fps

        public bool Keyboard;
        public Keys Key;             // may include Ctrl/Shift/Alt
        public MouseButtons Button;
        public int Presses;          // 1 = single, 2 = double
        public long IntervalMs;
        public int RandomOffsetMs;
        public int Repeat;           // 0 = until stopped
        public bool FixedPosition;
        public System.Drawing.Point Position;

        public void Run(Worker w)
        {
            var random = new Random();
            // At short intervals hold for half of the time available, and below 3 ms not at all.
            double hold = Math.Min(HoldMs, IntervalMs / (Presses * 2.0));
            if (hold < 3) hold = 0;
            double next = w.Now;
            int done = 0;
            while (true)
            {
                if (Keyboard)
                {
                    if (!w.WaitForOtherWindow() || !w.CanReach(Native.ActiveWindow)) return;
                    PressKey(w, hold);
                }
                else
                {
                    if (FixedPosition) Native.Cursor = Position;
                    if (!w.CanReach(Native.WindowAt(Native.Cursor))) return;
                    for (int i = 0; i < Presses; i++)
                    {
                        if (i > 0) w.Sleep(hold);
                        Native.SendMouse(Button, true);
                        w.Sleep(hold);
                        Native.SendMouse(Button, false);
                    }
                }

                if (Repeat > 0 && ++done >= Repeat) return;

                // Schedule from the previous target, not from now, so the rate does not drift.
                next += Math.Max(1, IntervalMs + random.Next(-RandomOffsetMs, RandomOffsetMs + 1));
                if (w.Now - next > 100) next = w.Now;
                if (!w.SleepUntil(next)) return;
            }
        }

        void PressKey(Worker w, double hold)
        {
            Keys key = Key & Keys.KeyCode;
            bool ctrl = (Key & Keys.Control) != 0, shift = (Key & Keys.Shift) != 0, alt = (Key & Keys.Alt) != 0;

            if (ctrl) Native.SendKey(Keys.ControlKey, true);
            if (shift) Native.SendKey(Keys.ShiftKey, true);
            if (alt) Native.SendKey(Keys.Menu, true);
            for (int i = 0; i < Presses; i++)
            {
                if (i > 0) w.Sleep(hold);
                Native.SendKey(key, true);
                w.Sleep(hold);
                Native.SendKey(key, false);
            }
            if (alt) Native.SendKey(Keys.Menu, false);
            if (shift) Native.SendKey(Keys.ShiftKey, false);
            if (ctrl) Native.SendKey(Keys.ControlKey, false);
        }
    }
}
