using System;
using System.Windows.Forms;

namespace ClickClack
{
    /// <summary>The global start/stop hotkey, registered on one window.</summary>
    sealed class Hotkey
    {
        const int WM_HOTKEY = 0x0312, MainId = 1, StopIdBase = 0x10;
        const uint NoRepeat = 0x4000;

        readonly IntPtr window;
        public bool Registered { get; private set; }

        public Hotkey(IntPtr window) { this.window = window; }

        public bool Register(Keys key)
        {
            Unregister();
            return Registered = Native.RegisterHotKey(window, MainId, Modifiers(key) | NoRepeat, (uint)(key & Keys.KeyCode));
        }

        public void Unregister()
        {
            Native.UnregisterHotKey(window, MainId);
            Registered = false;
        }

        /// <summary>
        /// While something runs, the hotkey has to stop it even if Ctrl, Shift, Alt or Win is down,
        /// whether the user is holding it or the running job is.
        /// </summary>
        public void AcceptAnyModifier(Keys key, bool on)
        {
            for (uint m = 0; m < 16; m++)
            {
                if (on && m != Modifiers(key)) Native.RegisterHotKey(window, StopIdBase + (int)m, m | NoRepeat, (uint)(key & Keys.KeyCode));
                else Native.UnregisterHotKey(window, StopIdBase + (int)m);
            }
        }

        public static bool IsPress(Message m, out bool stopOnly)
        {
            stopOnly = m.Msg == WM_HOTKEY && m.WParam.ToInt32() >= StopIdBase;
            return m.Msg == WM_HOTKEY;
        }

        static uint Modifiers(Keys key)
        {
            return ((key & Keys.Alt) != 0 ? 1u : 0) | ((key & Keys.Control) != 0 ? 2u : 0) | ((key & Keys.Shift) != 0 ? 4u : 0);
        }
    }

    /// <summary>A text box that shows the key (or combination) last pressed in it.</summary>
    sealed class KeyBox : TextBox
    {
        Keys value;
        Keys pendingModifier;

        public bool AllowModifierAlone;
        public event EventHandler ValueChanged;

        public KeyBox()
        {
            ReadOnly = true;
            ShortcutsEnabled = false;
            TabStop = false; // it swallows Tab, so only a click may focus it
            BackColor = System.Drawing.SystemColors.Window;
            TextAlign = HorizontalAlignment.Center;
        }

        public Keys Value
        {
            get { return value; }
            set
            {
                this.value = value;
                Text = NameOf(value);
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnEnter(EventArgs e)
        {
            base.OnEnter(e);
            Text = "Press a key...";
        }

        protected override void OnLeave(EventArgs e)
        {
            base.OnLeave(e);
            Text = NameOf(value);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Alt | Keys.F4)) return base.ProcessCmdKey(ref msg, keyData);
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.ShiftKey || key == Keys.ControlKey || key == Keys.Menu)
            {
                pendingModifier = key; // decided on release: alone, or part of a combination
            }
            else
            {
                pendingModifier = Keys.None;
                Value = keyData;
            }
            return true;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.PrintScreen) Value = e.KeyData; // Windows only reports its release
            else if (AllowModifierAlone && pendingModifier != Keys.None && e.KeyCode == pendingModifier) Value = pendingModifier;
            pendingModifier = Keys.None;
            e.Handled = true;
        }

        public static string NameOf(Keys keys)
        {
            string prefix = ((keys & Keys.Control) != 0 ? "Ctrl+" : "") + ((keys & Keys.Shift) != 0 ? "Shift+" : "") + ((keys & Keys.Alt) != 0 ? "Alt+" : "");
            Keys key = keys & Keys.KeyCode;
            switch (key)
            {
                case Keys.Return: return prefix + "Enter";
                case Keys.Escape: return prefix + "Esc";
                case Keys.Back: return prefix + "Backspace";
                case Keys.Prior: return prefix + "Page Up";
                case Keys.Next: return prefix + "Page Down";
                case Keys.Capital: return prefix + "Caps Lock";
                case Keys.Snapshot: return prefix + "Print Screen";
                case Keys.ShiftKey: return "Shift";
                case Keys.ControlKey: return "Ctrl";
                case Keys.Menu: return "Alt";
                case Keys.LWin: case Keys.RWin: return prefix + "Windows";
                case Keys.Multiply: return prefix + "Num *";
                case Keys.Add: return prefix + "Num +";
                case Keys.Subtract: return prefix + "Num -";
                case Keys.Divide: return prefix + "Num /";
                case Keys.Decimal: return prefix + "Num .";
            }
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9) return prefix + "Num " + (key - Keys.NumPad0);
            char c = Native.KeyChar(key);
            if (c > ' ' && c < 0x7F || c > 0xA0) return prefix + char.ToUpper(c);
            return prefix + key;
        }
    }

    sealed class HotkeyDialog : Form
    {
        readonly KeyBox box = new KeyBox();
        public Keys Value { get { return box.Value; } }

        public HotkeyDialog(Keys current)
        {
            Ui.Setup(this, "Hotkey setting", 230, 110);
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            var set = Ui.Add(this, new Button { Text = "Start / Stop" }, 10, 14, 100, 35);
            box.Font = new System.Drawing.Font(Font.FontFamily, 12);
            Ui.Add(this, box, 120, 18, 100, 27);
            var ok = Ui.Add(this, new Button { Text = "Ok" }, 40, 64, 60, 30);
            var cancel = Ui.Add(this, new Button { Text = "Cancel" }, 130, 64, 60, 30);
            box.Value = current;

            set.Click += delegate { box.Focus(); };
            ok.Click += delegate { DialogResult = DialogResult.OK; };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            Ui.Finish(this);
        }
    }
}
