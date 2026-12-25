using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MoreBetter
{
    // Hears the keyboard, and the mouse only while they play. Nothing is written down: a key without a button goes on its way.
    sealed class KeyEars : IDisposable
    {
        delegate IntPtr Hook(int code, IntPtr kind, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int kind, Hook hook, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr kind, IntPtr data);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Spot at);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }

        const int Keyboard = 13, Mouse = 14, Follow = 0x8001, Leave = 0x8002, FrontMs = 60;
        const int Injected = 0x10, Released = 0x80, SecondKey = 1, FalseCtrl = 0x21D; // typed by Windows before Alt Gr
        const int Moved = 0x200, Wheel = 0x20A, FirstButton = 0x201, SideDown = 0x20B, SideUp = 0x20C, InjectedMouse = 1, Notch = 120;
        const int Few = 8;

        // A window that nobody sees, for the messages of this thread.
        sealed class Inbox : NativeWindow
        {
            readonly KeyEars ears;
            public Inbox(KeyEars ears) { this.ears = ears; CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == RawInput.WmInput) ears.raw.Handle(m.LParam);
                else if (m.Msg == RawInput.WmDeviceChange) ears.raw.Forget(m.LParam);
                else if (m.Msg == Follow) { ears.Settle(); return; }
                else if (m.Msg == Leave) { Application.ExitThread(); return; }
                base.WndProc(ref m);
            }
        }

        readonly KeyPad pad;
        readonly RawInput raw;
        readonly Hook onKey, onMouse; // kept alive as long as Windows may call them
        readonly Thread thread;
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        IntPtr keys, mouse;
        Inbox inbox;
        int quiet, turned;
        volatile bool speaks;

        public Exception Failure { get; private set; }
        internal bool HasMouse { get { return mouse != IntPtr.Zero; } }

        public KeyEars(KeyPad pad, RawInput raw)
        {
            this.pad = pad;
            this.raw = raw;
            onKey = HearKey;
            onMouse = HearMouse;
            raw.Swept += Sweep;
            pad.Switched += Switched;
            thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "keyboard and mouse" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.WaitOne(3000);
        }

        void Run()
        {
            try
            {
                inbox = new Inbox(this);
                keys = SetWindowsHookEx(Keyboard, onKey, GetModuleHandle(null), 0);
                if (keys == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                using (var timer = new System.Windows.Forms.Timer { Interval = FrontMs })
                {
                    timer.Tick += (s, e) => Settle();
                    timer.Start();
                    ready.Set();
                    Application.Run();
                }
            }
            catch (Win32Exception e) { Failure = e; }
            finally
            {
                if (mouse != IntPtr.Zero) FreeMouse();
                if (keys != IntPtr.Zero) UnhookWindowsHookEx(keys);
                if (inbox != null) inbox.DestroyHandle();
                ready.Set();
            }
        }

        void Switched(bool on) { if (inbox != null) PostMessage(inbox.Handle, Follow, IntPtr.Zero, IntPtr.Zero); }

        void Settle()
        {
            pad.Look();
            bool live = pad.Live;
            if (live == (mouse != IntPtr.Zero)) return;
            if (!live) { FreeMouse(); return; }
            quiet = turned = 0;
            mouse = SetWindowsHookEx(Mouse, onMouse, GetModuleHandle(null), 0);
            raw.SendMouseTo(inbox.Handle);
        }

        void FreeMouse()
        {
            UnhookWindowsHookEx(mouse);
            mouse = IntPtr.Zero;
            raw.SendMouseTo(IntPtr.Zero);
        }

        IntPtr HearKey(int code, IntPtr kind, IntPtr data)
        {
            if (code == 0)
            {
                int scan = Marshal.ReadInt32(data, 4), flags = Marshal.ReadInt32(data, 8);
                if ((flags & Injected) == 0 && scan != FalseCtrl && (scan & 0xFF) != 0 && pad.Key((scan & 0xFF) + ((flags & SecondKey) != 0 ? KeyNames.Second : 0), (flags & Released) == 0)) return new IntPtr(1);
            }
            return CallNextHookEx(IntPtr.Zero, code, kind, data);
        }

        IntPtr HearMouse(int code, IntPtr kind, IntPtr data)
        {
            if (code == 0 && (Marshal.ReadInt32(data, 12) & InjectedMouse) == 0 && Take(kind.ToInt32(), data)) return new IntPtr(1);
            return CallNextHookEx(IntPtr.Zero, code, kind, data);
        }

        bool Take(int kind, IntPtr data)
        {
            int more = Marshal.ReadInt32(data, 8) >> 16;
            if (kind == Moved)
            {
                if (!pad.Aims) return false;
                // The mouse itself says it better, without the acceleration of Windows. When it never does, the pointer is followed.
                Spot at;
                if (!speaks && ++quiet > Few && GetCursorPos(out at)) pad.Move(Marshal.ReadInt32(data, 0) - at.X, Marshal.ReadInt32(data, 4) - at.Y);
                return true;
            }
            if (kind == Wheel)
            {
                turned = Math.Sign(turned) == -Math.Sign(more) ? more : turned + more;
                int notches = turned / Notch;
                turned %= Notch;
                return notches != 0 ? pad.Turn(notches) : pad.Live;
            }
            if (kind == SideDown || kind == SideUp) return pad.Button(3 + more, kind == SideDown);
            int n = (kind - FirstButton) / 3, step = (kind - FirstButton) % 3; // down, up, double click: left, right, then middle
            return n >= 0 && n < 3 && step < 2 && pad.Button(n + 1, step == 0);
        }

        void Sweep(int dx, int dy) { speaks = true; pad.Move(dx, dy); }

        public void Dispose()
        {
            pad.Switched -= Switched;
            raw.Swept -= Sweep;
            if (inbox != null) PostMessage(inbox.Handle, Leave, IntPtr.Zero, IntPtr.Zero);
            thread.Join(2000);
            ready.Dispose();
        }
    }
}
