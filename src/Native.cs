using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClickClack
{
    /// <summary>Everything that talks to user32/kernel32/winmm.</summary>
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT { public int dx, dy, mouseData; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Explicit)]
        struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public INPUTUNION u; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public POINT pt; public int mouseData; public uint flags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        struct POWER_THROTTLING { public uint Version, ControlMask, StateMask; }

        public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process, int infoClass, ref POWER_THROTTLING info, int size);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);

        static readonly uint OwnPid = (uint)Process.GetCurrentProcess().Id;
        static readonly uint ProbeMessage = RegisterWindowMessage("ClickClack.Probe");

        // ---- input ----

        public static void SendMouse(MouseButtons button, bool down)
        {
            // SendInput speaks in physical buttons, the UI in logical ones.
            if (GetSystemMetrics(23 /* SM_SWAPBUTTON */) != 0)
            {
                if (button == MouseButtons.Left) button = MouseButtons.Right;
                else if (button == MouseButtons.Right) button = MouseButtons.Left;
            }
            switch (button)
            {
                case MouseButtons.Left: SendMouse(down ? 0x0002u : 0x0004u, 0); break;
                case MouseButtons.Right: SendMouse(down ? 0x0008u : 0x0010u, 0); break;
                case MouseButtons.Middle: SendMouse(down ? 0x0020u : 0x0040u, 0); break;
                case MouseButtons.XButton1: SendMouse(down ? 0x0080u : 0x0100u, 1); break;
                case MouseButtons.XButton2: SendMouse(down ? 0x0080u : 0x0100u, 2); break;
            }
        }

        public static void SendWheel(int delta) { SendMouse(0x0800, delta); }

        static void SendMouse(uint flags, int data)
        {
            var input = new INPUT();
            input.u.mi.dwFlags = flags;
            input.u.mi.mouseData = data;
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendKey(Keys key, bool down)
        {
            if (key == Keys.ShiftKey) key = Keys.LShiftKey;
            else if (key == Keys.ControlKey) key = Keys.LControlKey;
            else if (key == Keys.Menu) key = Keys.LMenu;

            uint vk = (uint)key;
            uint scan = MapVirtualKey(vk, 4 /* MAPVK_VK_TO_VSC_EX */);
            // Windows answers with the numpad twin for these. E0 marks the dedicated keys.
            if (key >= Keys.PageUp && key <= Keys.Down || key == Keys.Insert || key == Keys.Delete) scan |= 0xE000;

            var input = new INPUT();
            input.type = 1;
            input.u.ki.wVk = (ushort)vk;
            input.u.ki.wScan = (ushort)(scan & 0xFF);
            if (!down) input.u.ki.dwFlags |= 0x0002;
            if ((scan >> 8) == 0xE0) input.u.ki.dwFlags |= 0x0001;

            // Many games only see scan codes. Use one whenever it maps back to the same key;
            // the rest (numpad digits, Print Screen, media keys...) go out as virtual keys.
            if (scan != 0 && MapVirtualKey(scan, 3 /* MAPVK_VSC_TO_VK_EX */) == vk)
            {
                input.u.ki.wVk = 0;
                input.u.ki.dwFlags |= 0x0008;
            }
            SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT)));
        }

        public static char KeyChar(Keys key) { return (char)(MapVirtualKey((uint)key, 2 /* MAPVK_VK_TO_CHAR */) & 0xFFFF); }

        // ---- cursor and windows, always in real pixels even with mixed monitor scaling ----

        public static Point Cursor
        {
            get
            {
                IntPtr old = UsePhysicalPixels();
                try { POINT p; GetCursorPos(out p); return new Point(p.X, p.Y); }
                finally { SetDpiContext(old); }
            }
            set
            {
                IntPtr old = UsePhysicalPixels();
                try { SetCursorPos(value.X, value.Y); }
                finally { SetDpiContext(old); }
            }
        }

        public static bool IsOwnWindowAt(POINT p) { return IsOwn(WindowAt(new Point(p.X, p.Y))); }

        public static IntPtr ActiveWindow { get { return GetForegroundWindow(); } }

        public static IntPtr WindowAt(Point p)
        {
            IntPtr old = UsePhysicalPixels();
            try { return WindowFromPoint(new POINT { X = p.X, Y = p.Y }); }
            finally { SetDpiContext(old); }
        }

        /// <summary>
        /// Windows silently drops input meant for a program with higher rights. SendInput does not report that,
        /// but posting a message is refused for the same reason. This one is private to ClickClack, so others ignore it.
        /// </summary>
        public static bool IsOutOfReach(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && !PostMessage(hwnd, ProbeMessage, IntPtr.Zero, IntPtr.Zero)
                && Marshal.GetLastWin32Error() == 5 /* ERROR_ACCESS_DENIED */;
        }

        public static bool IsOwnWindowActive() { return IsOwn(GetForegroundWindow()); }

        static bool IsOwn(IntPtr hwnd)
        {
            uint pid;
            return hwnd != IntPtr.Zero && GetWindowThreadProcessId(hwnd, out pid) != 0 && pid == OwnPid;
        }

        static IntPtr UsePhysicalPixels() { return SetDpiContext(new IntPtr(-4) /* PER_MONITOR_AWARE_V2 */); }

        static IntPtr SetDpiContext(IntPtr context)
        {
            if (context == IntPtr.Zero) return context;
            try { return SetThreadDpiAwarenessContext(context); }
            catch (EntryPointNotFoundException) { return IntPtr.Zero; } // before Windows 10 1607
        }

        /// <summary>Windows 11 slows timers of minimized apps down to ~15 ms. Opt out.</summary>
        public static void KeepTimersPrecise()
        {
            var info = new POWER_THROTTLING { Version = 1, ControlMask = 4 /* IGNORE_TIMER_RESOLUTION */, StateMask = 0 };
            try { SetProcessInformation(Process.GetCurrentProcess().Handle, 4, ref info, Marshal.SizeOf(info)); }
            catch (EntryPointNotFoundException) { }
        }
    }
}
