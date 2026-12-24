using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // How a mouse writes its messages.
    sealed class MouseReport : IDisposable
    {
        const ushort Desktop = 1, Mouse = 2, Buttons = 9, SideX = 0x30, SideY = 0x31;
        readonly int bitsX, bitsY;
        IntPtr data;
        public readonly int Length;
        public bool IsMouse { get { return bitsX > 0 && bitsY > 0; } }

        public MouseReport(SafeFileHandle h)
        {
            if (h.IsInvalid || !Hid.HidD_GetPreparsedData(h, out data)) { data = IntPtr.Zero; return; }
            var caps = new ushort[32]; // usage, page, input length
            Hid.HidP_GetCaps(data, caps);
            if (caps[0] != Mouse || caps[1] != Desktop) return;
            Length = caps[2];
            bitsX = Bits(SideX);
            bitsY = Bits(SideY);
        }

        int Bits(ushort usage)
        {
            var caps = new byte[72];
            ushort count = 1;
            return Hid.HidP_GetSpecificValueCaps(0, Desktop, 0, usage, caps, ref count, data) == Hid.Ok && caps[15] == 0 ? BitConverter.ToUInt16(caps, 18) : 0;
        }

        int Value(ushort usage, int bits, byte[] report)
        {
            uint v;
            if (Hid.HidP_GetUsageValue(0, Desktop, 0, usage, out v, data, report, (uint)Length) != Hid.Ok) return 0;
            return (int)(v << (32 - bits)) >> (32 - bits);
        }

        public void Read(byte[] report, out int x, out int y, out HashSet<string> buttons)
        {
            x = Value(SideX, bitsX, report);
            y = Value(SideY, bitsY, report);
            var down = new ushort[8];
            uint count = (uint)down.Length;
            bool ok = Hid.HidP_GetUsages(0, Buttons, 0, down, ref count, data, report, (uint)Length) == Hid.Ok;
            buttons = new HashSet<string>(down.Take(ok ? (int)count : 0).Select(b => "MOUSE:" + b));
        }

        public void Dispose() { if (data != IntPtr.Zero) Hid.HidD_FreePreparsedData(data); data = IntPtr.Zero; }
    }

    // The mouse inside a GameSir controller. Windows moves the pointer with it, unless it is kept for the tool:
    // it then has the plain driver that Windows gives to the devices it doesn't use itself.
    public class MouseSide : IDisposable
    {
        public const string Keep = "--keep-gyro", GiveBack = "--give-gyro-back";
        public const int Cancelled = 1223, Restart = 3010, NotOurs = 20001, NoDriver = 20002, NotReadable = 20003;
        const string WindowsDriver = "mouhid";
        const int WaitMs = 4000;

        [StructLayout(LayoutKind.Sequential)]
        struct Device { public int Size; public Guid Class; public uint Node; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Parameters { public int Size; public uint Flags, FlagsEx; public IntPtr Window, Handler, Context, Queue, Reserved; public uint Unused; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Path; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Choice { public int Size; public uint Type; public IntPtr Reserved; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name, Maker, Provider; public long Date; public ulong Version; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Detail { public int Size; public long Date; public uint Offset, Length; public IntPtr Reserved; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Section; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 1000)] public string Ids; }

        [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr kind, IntPtr window);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiOpenDeviceInfo(IntPtr set, string id, IntPtr window, uint flags, ref Device d);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInstallParams(IntPtr set, ref Device d, ref Parameters p);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiSetDeviceInstallParams(IntPtr set, ref Device d, ref Parameters p);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiBuildDriverInfoList(IntPtr set, ref Device d, uint type);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiEnumDriverInfo(IntPtr set, ref Device d, uint type, uint index, ref Choice c);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiGetDriverInfoDetail(IntPtr set, ref Device d, ref Choice c, ref Detail x, int size, out int needed);
        [DllImport("newdev.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool DiInstallDevice(IntPtr window, IntPtr set, ref Device d, ref Choice c, uint flags, out bool restart);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_Registry_PropertyW(uint node, uint property, IntPtr type, [Out] char[] text, ref int bytes, uint flags);

        // Raised by the reading thread.
        public event Action<int, int> Moved;
        public event Action<ICollection<string>> Held;

        readonly Dictionary<string, bool> known = new Dictionary<string, bool>();
        readonly object gate = new object();
        string device;
        Reader reader;
        bool changing;

        public virtual bool Found { get { return device != null; } }
        public virtual bool Kept { get { var r = reader; return r != null && !r.Ended; } }

        protected void Say(int x, int y) { if (Moved != null) Moved(x, y); }
        protected void Say(ICollection<string> buttons) { if (Held != null) Held(buttons); }

        static bool IsMouse(string path)
        {
            using (var h = Hid.Open(path, 0))
            using (var report = new MouseReport(h)) return report.IsMouse;
        }

        static string Service(string id)
        {
            uint node;
            var text = new char[128];
            int bytes = text.Length * 2;
            return CM_Locate_DevNodeW(out node, id, 0) == 0 && CM_Get_DevNode_Registry_PropertyW(node, 5, IntPtr.Zero, text, ref bytes, 0) == 0 ? new string(text).TrimEnd('\0') : "";
        }

        internal static bool OwnedByWindows(string id) { return string.Equals(Service(id), WindowsDriver, StringComparison.OrdinalIgnoreCase); }

        internal string Find(PadInfo pad)
        {
            string best = null;
            var paths = Hid.Paths();
            foreach (var gone in known.Keys.Where(k => !paths.Contains(k)).ToList()) known.Remove(gone);
            foreach (var path in paths)
            {
                int vid, pid;
                if (!DeviceTree.TryId(path, out vid, out pid) || vid != Models.GameSir) continue;
                bool mouse;
                if (!known.TryGetValue(path, out mouse)) known[path] = mouse = IsMouse(path);
                if (mouse && (best == null || pid == pad.Pid)) best = path;
            }
            return best;
        }

        // From time to time: follows the controller and starts reading when its mouse is kept for the tool.
        public virtual void Watch(PadInfo pad)
        {
            lock (gate)
            {
                if (changing) return;
                var path = pad != null && pad.IsGameSir ? Find(pad) : null;
                device = path == null ? null : Hid.DeviceOf(path);
                if (reader != null && (reader.Path != path || reader.Ended)) Close();
                if (path != null && reader == null && !OwnedByWindows(device)) reader = new Reader(path, this);
            }
        }

        // Changing a driver takes an administrator: Windows asks, then this program is started again for that alone.
        public virtual int Change(bool keep)
        {
            string id;
            lock (gate)
            {
                id = device;
                if (id == null) return NotOurs;
                changing = true;
                Close(); // an open device can't change driver
            }
            try { return AsAdministrator((keep ? Keep : GiveBack) + " \"" + id + "\""); }
            finally { lock (gate) changing = false; }
        }

        // Returns its answer, or the error of Windows when it was refused.
        internal static int AsAdministrator(string args)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath, args) { UseShellExecute = true, Verb = "runas" }))
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (Win32Exception e) { return e.NativeErrorCode; }
        }

        void Close() { if (reader != null) reader.Dispose(); reader = null; }

        // Returns 0, a Windows error or one of the codes above.
        internal static int Set(string id, bool keep)
        {
            int vid, pid;
            if (!DeviceTree.TryId(id, out vid, out pid) || vid != Models.GameSir || PathOf(id) == null) return NotOurs;
            int error = Install(id, keep);
            if (error != 0 || !keep || CanRead(id)) return error;
            Install(id, false);
            return NotReadable;
        }

        static string PathOf(string id) { return Hid.Paths().FirstOrDefault(p => string.Equals(Hid.DeviceOf(p), id, StringComparison.OrdinalIgnoreCase) && IsMouse(p)); }

        static bool CanRead(string id)
        {
            for (int waited = 0; waited < WaitMs; waited += 100, Thread.Sleep(100))
            {
                var path = PathOf(id);
                if (path != null) using (var h = Hid.Open(path, Hid.Read)) if (!h.IsInvalid) return true;
            }
            return false;
        }

        static int Install(string id, bool plain)
        {
            var set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
            try
            {
                var d = new Device();
                d.Size = Marshal.SizeOf(d);
                if (!SetupDiOpenDeviceInfo(set, id, IntPtr.Zero, 0, ref d)) return Marshal.GetLastWin32Error();
                Choice c;
                int error = Pick(set, ref d, plain, out c);
                if (error != 0) return error;
                bool restart;
                if (!DiInstallDevice(IntPtr.Zero, set, ref d, ref c, 2, out restart)) return Marshal.GetLastWin32Error();
                return restart ? Restart : 0;
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        // Both drivers come with Windows.
        static int Pick(IntPtr set, ref Device d, bool plain, out Choice choice)
        {
            const uint compatible = 2, evenGeneric = 0x800;
            choice = new Choice();
            var p = new Parameters();
            p.Size = Marshal.SizeOf(p);
            if (!SetupDiGetDeviceInstallParams(set, ref d, ref p)) return Marshal.GetLastWin32Error();
            p.FlagsEx |= evenGeneric;
            if (!SetupDiSetDeviceInstallParams(set, ref d, ref p) || !SetupDiBuildDriverInfoList(set, ref d, compatible)) return Marshal.GetLastWin32Error();
            string file = plain ? "input.inf" : "msmouse.inf", section = plain ? "HID_Raw_Inst" : "HID_Mouse_Inst";
            for (uint i = 0; ; i++)
            {
                choice.Size = Marshal.SizeOf(choice);
                if (!SetupDiEnumDriverInfo(set, ref d, compatible, i, ref choice)) return NoDriver;
                var x = new Detail { Size = 1584 };
                int needed;
                SetupDiGetDriverInfoDetail(set, ref d, ref choice, ref x, Marshal.SizeOf(x), out needed);
                if (string.Equals(Path.GetFileName(x.File), file, StringComparison.OrdinalIgnoreCase) && x.Section.StartsWith(section, StringComparison.OrdinalIgnoreCase)) return 0;
            }
        }

        // Says which driver would be used, without changing anything.
        internal static string Offer(string id, bool plain)
        {
            var set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
            try
            {
                var d = new Device();
                d.Size = Marshal.SizeOf(d);
                Choice c;
                return SetupDiOpenDeviceInfo(set, id, IntPtr.Zero, 0, ref d) && Pick(set, ref d, plain, out c) == 0 ? c.Name + ", " + c.Provider : null;
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        public virtual void Dispose() { lock (gate) Close(); }

        sealed class Reader : IDisposable
        {
            public readonly string Path;
            readonly MouseSide side;
            readonly Thread thread;
            volatile SafeFileHandle handle;
            volatile bool stop, ended;
            public bool Ended { get { return ended; } }

            public Reader(string path, MouseSide side)
            {
                Path = path;
                this.side = side;
                thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "mouse side" };
                thread.Start();
            }

            void Loop()
            {
                try
                {
                    using (var h = Hid.Open(Path, Hid.Read))
                    using (var report = new MouseReport(h))
                    {
                        if (!report.IsMouse) return;
                        handle = h;
                        var data = new byte[report.Length];
                        var before = new HashSet<string>();
                        int read;
                        while (!stop && Hid.ReadFile(h, data, data.Length, out read, IntPtr.Zero))
                        {
                            int x, y;
                            HashSet<string> buttons;
                            report.Read(data, out x, out y, out buttons);
                            if (x != 0 || y != 0) side.Say(x, y);
                            if (!buttons.SetEquals(before)) side.Say(before = buttons);
                        }
                        if (before.Count > 0) side.Say(new HashSet<string>());
                    }
                }
                finally { ended = true; }
            }

            public void Dispose()
            {
                stop = true;
                for (int i = 0; i < 20 && !ended; i++)
                {
                    var h = handle;
                    try { if (h != null && !h.IsClosed) Hid.CancelIoEx(h, IntPtr.Zero); }
                    catch (ObjectDisposedException) { }
                    thread.Join(25);
                }
            }
        }
    }
}
