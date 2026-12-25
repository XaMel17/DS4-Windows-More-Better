using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;

namespace MoreBetter
{
    static partial class Tests
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowStationW")] static extern IntPtr CreateStation(string name, int flags, uint access, IntPtr security);
        [DllImport("user32.dll")] static extern IntPtr GetProcessWindowStation();
        [DllImport("user32.dll")] static extern bool SetProcessWindowStation(IntPtr station);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateDesktopW")] static extern IntPtr CreateDesk(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
        [DllImport("user32.dll")] static extern bool SetThreadDesktop(IntPtr desk);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetUserObjectInformationW")] static extern bool Describe(IntPtr o, int what, StringBuilder text, int size, out int needed);
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] static extern bool CloseClipboard();

        static string StationNow() { var name = new StringBuilder(256); int needed; return Describe(GetProcessWindowStation(), 2, name, 512, out needed) ? name.ToString() : "WinSta0"; }

        static void Finish(Task t)
        {
            WaitFor(() => t.IsCompleted, 10000);
            if (t.Exception != null) throw t.Exception;
            Check(t.IsCompleted, "done in time");
        }

        // For real, on a clipboard of its own: that of the user is never touched.
        static void RealBoard()
        {
            IntPtr usual = GetProcessWindowStation(), station = CreateStation(null, 0, 0x37F, IntPtr.Zero);
            if (station == IntPtr.Zero || !SetProcessWindowStation(station)) { report.Add("skip  no clipboard of its own: " + Marshal.GetLastWin32Error()); return; }
            try
            {
                if (StationNow() == "WinSta0") { report.Add("skip  this is the clipboard of the user"); return; }
                var desk = CreateDesk("clipboard", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
                Exception failure = null;
                Action<Action> apart = work =>
                {
                    var t = new Thread(() => { try { if (!SetThreadDesktop(desk)) throw new InvalidOperationException("no desktop"); work(); } catch (Exception e) { failure = e; } });
                    t.SetApartmentState(ApartmentState.STA);
                    t.Start(); t.Join();
                };
                string back = null, held = "", none = "?", after = null;
                bool set = false, refused = false;
                var long1 = new string('é', 70000) + "日本 end";
                apart(() =>
                {
                    none = Board.Get();
                    set = Board.Set(long1);
                    back = Board.Get();
                    using (var ready = new ManualResetEvent(false))
                    using (var free = new ManualResetEvent(false))
                    {
                        var other = new Thread(() =>
                        {
                            SetThreadDesktop(desk);
                            using (var w = new HwndSource(new HwndSourceParameters("other") { ParentWindow = new IntPtr(-3), WindowStyle = 0 })) { OpenClipboard(w.Handle); ready.Set(); free.WaitOne(5000); CloseClipboard(); }
                        });
                        other.SetApartmentState(ApartmentState.STA);
                        other.Start();
                        ready.WaitOne(5000);
                        refused = !Board.Set("x") && Board.Get() == null;
                        held = Board.HolderNow();
                        free.Set();
                        other.Join();
                    }
                    Board.Set("MB1-free");
                    after = Board.Get();
                });
                Check(failure == null, "for real, on a clipboard of its own (" + StationNow() + ") " + (failure == null ? "" : failure.Message));
                Check(none != null && set && back == long1, "a long text goes and comes back whole: before " + (none == null ? "busy" : "“" + none + "”") + ", copied " + set + ", back " + (back == null ? "nothing" : back.Length + " of " + long1.Length));
                Check(refused && held == System.Diagnostics.Process.GetCurrentProcess().ProcessName, "held by a program: known, with its name: " + held);
                Check(after == "MB1-free", "and free again: copied");
            }
            finally { SetProcessWindowStation(usual); }
        }
    }
}
