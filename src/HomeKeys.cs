using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MoreBetter
{
    // Some controllers send the Home key of a browser with their middle button, and Windows then opens the browser in the middle of a game.
    // That key is kept from Windows when it comes from the controller. Any other key goes on its way at once, unread.
    sealed class HomeKeys : IDisposable
    {
        delegate IntPtr Hook(int code, IntPtr kind, IntPtr data);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int kind, Hook hook, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr kind, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        const int Keyboard = 13, BrowserBack = 0xA6, BrowserHome = 0xAC;
        // The controller and Windows tell about the same press at almost the same time, in any order.
        const int SameMs = 300, WaitMs = 25;

        static readonly AutoResetEvent told = new AutoResetEvent(false);
        static int at = Environment.TickCount - 60000;
        static volatile bool down;

        // A controller has just pressed or let go of it.
        public static void Note(bool held) { down = held; Volatile.Write(ref at, Environment.TickCount); told.Set(); }
        static bool Recent { get { return down || unchecked(Environment.TickCount - Volatile.Read(ref at)) < SameMs; } }

        internal static bool Keep(int key)
        {
            if (key != BrowserHome && key != BrowserBack) return false;
            told.Reset();
            if (!Recent) told.WaitOne(WaitMs);
            return Recent;
        }

        readonly Hook onKey; // kept alive as long as Windows may call it
        readonly Thread thread;
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        ApplicationContext loop;

        public HomeKeys()
        {
            onKey = Hear;
            thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "home key" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.WaitOne(3000);
        }

        void Run()
        {
            var hook = SetWindowsHookEx(Keyboard, onKey, GetModuleHandle(null), 0);
            loop = new ApplicationContext();
            // Said from inside the loop, so that it can be ended from then on.
            using (var first = new System.Windows.Forms.Timer { Interval = 1 })
            {
                first.Tick += (s, e) => { first.Stop(); ready.Set(); };
                first.Start();
                if (hook != IntPtr.Zero) Application.Run(loop); else ready.Set();
            }
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        }

        IntPtr Hear(int code, IntPtr kind, IntPtr data)
        {
            return code == 0 && Keep(Marshal.ReadInt32(data)) ? new IntPtr(1) : CallNextHookEx(IntPtr.Zero, code, kind, data);
        }

        public void Dispose()
        {
            if (thread.IsAlive) loop.ExitThread();
            thread.Join(2000);
        }
    }
}
