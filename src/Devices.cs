using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace G7ProTurbo
{
    public static class XInput
    {
        public const int GameSirVid = 0x3537;

        [StructLayout(LayoutKind.Sequential)]
        struct State { public uint Packet; public Pad Pad; }

        // #100 = XInputGetStateEx (also reports the Guide button), #108 = XInputGetCapabilitiesEx (gives VID/PID)
        [DllImport("xinput1_4.dll", EntryPoint = "#100")] static extern uint GetStateEx(uint index, out State state);
        [DllImport("xinput1_4.dll", EntryPoint = "#108")] static extern uint GetCapsEx(uint one, uint index, uint flags, [Out] byte[] caps);
        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")] static extern uint SetState(uint index, ref uint motors);

        public static bool TryRead(int slot, out Pad pad)
        {
            State s;
            bool ok = GetStateEx((uint)slot, out s) == 0;
            pad = ok ? s.Pad : new Pad();
            return ok;
        }

        public static bool TryGetId(int slot, out int vid, out int pid)
        {
            var buf = new byte[64];
            bool ok = GetCapsEx(1, (uint)slot, 0, buf) == 0;
            vid = BitConverter.ToUInt16(buf, 20);
            pid = BitConverter.ToUInt16(buf, 22);
            return ok;
        }

        public static int FindGameSir()
        {
            for (int i = 0; i < 4; i++)
            {
                int vid, pid;
                if (TryGetId(i, out vid, out pid) && vid == GameSirVid) return i;
            }
            return -1;
        }

        public static void Rumble(int slot, byte large, byte small)
        {
            uint motors = (uint)(large * 257) | ((uint)(small * 257) << 16);
            SetState((uint)slot, ref motors);
        }
    }

    public class Pads
    {
        public virtual int Find() { return XInput.FindGameSir(); }
        public virtual bool TryRead(int slot, out Pad pad) { return XInput.TryRead(slot, out pad); }
        public virtual void Rumble(int slot, byte large, byte small) { XInput.Rumble(slot, large, small); }
        public virtual int ProductId(int slot) { int vid, pid; return XInput.TryGetId(slot, out vid, out pid) ? pid : 0; }
    }

    public interface IVirtualPad : IDisposable
    {
        void Submit(Pad pad);
        event Action<byte, byte> Rumble;
    }

    public sealed class VirtualPad : IVirtualPad
    {
        public const string DownloadPage = "https://github.com/nefarius/ViGEmBus/releases/latest";
        public static bool Installed { get { return FindBus() != null; } }
        static readonly Guid BusInterface = new Guid("96E42B22-F5E9-42F8-B043-ED0F932F014F");
        const uint IoPlugin = 0x2AA004, IoUnplug = 0x2AA008, IoCheckVersion = 0x2AA00C, IoWaitReady = 0x2AA010,
                   IoSubmit = 0x2AA808, IoNotification = 0x2AE804;
        const int ErrorIoPending = 997;

        [StructLayout(LayoutKind.Sequential)]
        struct InterfaceData { public int Size; public Guid Class; public int Flags; public IntPtr Reserved; }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, string e, IntPtr w, int f);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref InterfaceData did);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref InterfaceData did, IntPtr detail, int size, out int req, IntPtr dev);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string n, uint acc, uint share, IntPtr sa, uint disp, uint flags, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, int inLen, IntPtr outBuf, int outLen, out int ret, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr ov, out int transferred, bool wait);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);

        readonly SafeFileHandle bus;
        readonly int serial;
        volatile bool disposed;
        Thread rumbleThread;

        public event Action<byte, byte> Rumble;

        public VirtualPad()
        {
            var path = FindBus();
            if (path == null) throw new InvalidOperationException(L.T("The ViGEmBus driver is missing. It is needed to create the virtual controller."));
            bus = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (bus.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("ViGEmBus can't be opened"));
            try
            {
                Check(Call(IoCheckVersion, Ints(8, 1)), "This version of ViGEmBus is not compatible");
                int error = 0;
                for (int s = 1; s <= 16 && serial == 0; s++)
                {
                    error = Call(IoPlugin, Ints(16, s, 0, 0x045E | (0x028E << 16))); // Xbox 360 wired
                    if (error == 0) serial = s;
                }
                if (serial == 0) throw new Win32Exception(error, L.T("The virtual controller can't be created"));
                Call(IoWaitReady, Ints(8, serial));
            }
            catch { bus.Dispose(); throw; }
            rumbleThread = new Thread(RumbleLoop) { IsBackground = true, Name = "rumble" };
            rumbleThread.Start();
        }

        public void Submit(Pad p)
        {
            var b = new byte[20];
            BitConverter.GetBytes(20).CopyTo(b, 0);
            BitConverter.GetBytes(serial).CopyTo(b, 4);
            BitConverter.GetBytes(p.Buttons).CopyTo(b, 8);
            b[10] = p.LT; b[11] = p.RT;
            BitConverter.GetBytes(p.LX).CopyTo(b, 12);
            BitConverter.GetBytes(p.LY).CopyTo(b, 14);
            BitConverter.GetBytes(p.RX).CopyTo(b, 16);
            BitConverter.GetBytes(p.RY).CopyTo(b, 18);
            Check(Call(IoSubmit, b), "Sending to the virtual controller failed");
        }

        void RumbleLoop()
        {
            while (!disposed)
            {
                var b = Ints(12, serial, 0);
                if (Call(IoNotification, b) != 0) { if (disposed) return; Thread.Sleep(50); continue; }
                var h = Rumble;
                if (h != null && !disposed) h(b[8], b[9]);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Call(IoUnplug, Ints(8, serial));
            CancelIoEx(bus, IntPtr.Zero);
            rumbleThread.Join(1000);
            bus.Dispose();
        }

        // Returns the Win32 error, 0 when it worked.
        int Call(uint code, byte[] data)
        {
            IntPtr buf = Marshal.AllocHGlobal(data.Length), ov = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            using (var done = new ManualResetEvent(false))
            {
                try
                {
                    Marshal.Copy(data, 0, buf, data.Length);
                    Marshal.StructureToPtr(new NativeOverlapped { EventHandle = done.SafeWaitHandle.DangerousGetHandle() }, ov, false);
                    int n;
                    if (!DeviceIoControl(bus, code, buf, data.Length, buf, data.Length, out n, ov))
                    {
                        int e = Marshal.GetLastWin32Error();
                        if (e != ErrorIoPending) return e;
                        if (!GetOverlappedResult(bus, ov, out n, true)) return Marshal.GetLastWin32Error();
                    }
                    Marshal.Copy(buf, data, 0, data.Length);
                    return 0;
                }
                finally { Marshal.FreeHGlobal(buf); Marshal.FreeHGlobal(ov); }
            }
        }

        static void Check(int error, string message)
        {
            if (error != 0) throw new Win32Exception(error, L.T("{0} (error {1})", L.T(message), error));
        }

        static byte[] Ints(params int[] values)
        {
            return values.SelectMany(BitConverter.GetBytes).ToArray();
        }

        static string FindBus()
        {
            Guid g = BusInterface;
            IntPtr set = SetupDiGetClassDevs(ref g, null, IntPtr.Zero, 0x12);
            try
            {
                var did = new InterfaceData();
                did.Size = Marshal.SizeOf(did);
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, 0, ref did)) return null;
                int req;
                SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out req, IntPtr.Zero);
                IntPtr buf = Marshal.AllocHGlobal(req);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    return SetupDiGetDeviceInterfaceDetail(set, ref did, buf, req, out req, IntPtr.Zero) ? Marshal.PtrToStringUni(buf + 4) : null;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }
    }

    public class RawInput
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Registration { public ushort Page, Usage; public uint Flags; public IntPtr Window; }

        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(Registration[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, byte[] data, ref uint size, uint header);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr h, uint cmd, char[] data, ref uint size);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")] static extern uint GetRawInputDeviceBytes(IntPtr h, uint cmd, byte[] data, ref uint size);
        [DllImport("hid.dll")] static extern int HidP_GetUsages(int type, ushort page, ushort link, ushort[] usages, ref uint count, byte[] preparsed, byte[] report, uint len);

        public const int WmInput = 0x00FF, WmDeviceChange = 0x00FE;
        const int HeaderSize = 24;
        const ushort ButtonPage = 0x09, MediaPage = 0x0C;

        class Source { public bool IsGameSir; public byte[] Preparsed; public HashSet<string> Down = new HashSet<string>(); }

        readonly Dictionary<IntPtr, Source> sources = new Dictionary<IntPtr, Source>();
        readonly object gate = new object();
        HashSet<string> down = new HashSet<string>();

        public event Action<string> Pressed;

        public ICollection<string> Down { get { lock (gate) return down; } }

        public void Register(IntPtr window)
        {
            // Also receive in the background, and be told when a device leaves.
            const uint inputSink = 0x100 | 0x2000;
            var list = new[]
            {
                new Registration { Page = 1, Usage = 6, Flags = inputSink, Window = window },
                new Registration { Page = 1, Usage = 2, Flags = inputSink, Window = window },
                new Registration { Page = 1, Usage = 5, Flags = inputSink, Window = window },
                new Registration { Page = MediaPage, Usage = 1, Flags = inputSink, Window = window }
            };
            if (!RegisterRawInputDevices(list, (uint)list.Length, (uint)Marshal.SizeOf(typeof(Registration))))
                throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("Raw Input is not available"));
        }

        public void Clear()
        {
            lock (gate) { sources.Clear(); down = new HashSet<string>(); }
        }

        public void Forget(IntPtr device)
        {
            lock (gate)
            {
                sources.Remove(device);
                down = new HashSet<string>(sources.Values.SelectMany(x => x.Down));
            }
        }

        public void Handle(IntPtr lParam)
        {
            uint size = 0;
            GetRawInputData(lParam, 0x10000003, null, ref size, HeaderSize);
            if (size < HeaderSize) return;
            var d = new byte[size];
            if (GetRawInputData(lParam, 0x10000003, d, ref size, HeaderSize) == size) Process(d);
        }

        internal void Process(byte[] d)
        {
            var device = (IntPtr)BitConverter.ToInt64(d, 8);
            HashSet<string> before = down, after;
            lock (gate)
            {
                Source s;
                if (!sources.TryGetValue(device, out s)) sources[device] = s = Describe(device);
                if (!s.IsGameSir) return;
                switch (BitConverter.ToInt32(d, 0))
                {
                    case 0: ReadMouse(s, BitConverter.ToUInt16(d, HeaderSize + 4), BitConverter.ToUInt16(d, HeaderSize + 6)); break;
                    case 1:
                        ushort flags = BitConverter.ToUInt16(d, HeaderSize + 2);
                        ReadKey(s, flags, Keypad(flags, BitConverter.ToUInt16(d, HeaderSize + 6)));
                        if ((flags & 1) == 0) lastKey = Environment.TickCount;
                        break;
                    case 2: ReadHid(s, d); break;
                }
                down = after = new HashSet<string>(sources.Values.SelectMany(x => x.Down));
            }
            if (Pressed != null) foreach (var signal in after.Except(before)) Pressed(signal);
        }

        volatile int lastKey = Environment.TickCount - 60000;
        public bool IsTyping { get { return Down.Any(x => x.StartsWith("KEY:")) || unchecked(Environment.TickCount - lastKey) < 120; } }

        // Without Num Lock, Windows reports the numpad as Insert, End, Down... The separate keys carry the E0 flag.
        static readonly ushort[] KeypadOff = { 0x2D, 0x23, 0x28, 0x22, 0x25, 0x0C, 0x27, 0x24, 0x26, 0x21 };

        static ushort Keypad(ushort flags, ushort vk)
        {
            if ((flags & 2) != 0) return vk;
            int digit = Array.IndexOf(KeypadOff, vk);
            return digit >= 0 ? (ushort)(0x60 + digit) : vk == 0x2E ? (ushort)0x6E : vk;
        }

        static void ReadKey(Source s, ushort flags, ushort vk)
        {
            if (vk == 0 || vk == 0xFF) return;
            if ((flags & 1) == 0) s.Down.Add("KEY:" + vk); else s.Down.Remove("KEY:" + vk);
        }

        static void ReadMouse(Source s, ushort flags, ushort data)
        {
            if ((flags & 0x40) != 0) s.Down.Add("MOUSE:" + (data + 3)); // side buttons 4 and 5
            if ((flags & 0x80) != 0) s.Down.Remove("MOUSE:" + (data + 3));
            for (int b = 0; b < 3; b++) // left, right, middle: down then up flags
            {
                if ((flags & (1 << (b * 2))) != 0) s.Down.Add("MOUSE:" + (b + 1));
                if ((flags & (2 << (b * 2))) != 0) s.Down.Remove("MOUSE:" + (b + 1));
            }
        }

        static void ReadHid(Source s, byte[] d)
        {
            if (s.Preparsed == null) return;
            int len = BitConverter.ToInt32(d, HeaderSize), count = BitConverter.ToInt32(d, HeaderSize + 4);
            if (len <= 0 || count <= 0) return;
            var report = new byte[len];
            Array.Copy(d, HeaderSize + 8 + len * (count - 1), report, 0, len);
            s.Down.RemoveWhere(x => x.StartsWith("HID:") || x.StartsWith("MEDIA:"));
            // Buttons 1-10 are the standard ones, already read through XInput.
            foreach (var u in Usages(s, ButtonPage, report)) if (u > 10) s.Down.Add("HID:" + u);
            foreach (var u in Usages(s, MediaPage, report)) if (u > 0) s.Down.Add("MEDIA:" + u);
        }

        static IEnumerable<ushort> Usages(Source s, ushort page, byte[] report)
        {
            var usages = new ushort[64];
            uint n = (uint)usages.Length;
            bool ok = HidP_GetUsages(0, page, 0, usages, ref n, s.Preparsed, report, (uint)report.Length) == 0x00110000;
            return usages.Take(ok ? (int)n : 0);
        }

        static Source Describe(IntPtr device)
        {
            var s = new Source();
            uint size = 0;
            GetRawInputDeviceInfo(device, 0x20000007, null, ref size);
            if (size == 0) return s;
            var name = new char[size];
            GetRawInputDeviceInfo(device, 0x20000007, name, ref size);
            s.IsGameSir = new string(name).IndexOf("VID_3537", StringComparison.OrdinalIgnoreCase) >= 0;
            size = 0;
            GetRawInputDeviceBytes(device, 0x20000005, null, ref size);
            if (s.IsGameSir && size > 0)
            {
                s.Preparsed = new byte[size];
                GetRawInputDeviceBytes(device, 0x20000005, s.Preparsed, ref size);
            }
            return s;
        }
    }

    public class HidHide
    {
        public const string DownloadPage = "https://github.com/nefarius/HidHide/releases/latest";
        const string Cli = @"C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe";
        readonly string journal; // undo commands, on disk in case of a crash
        public HidHide(string journalPath) { journal = journalPath; }

        public static bool Installed { get { return File.Exists(Cli); } }
        public virtual bool HasPendingUndo { get { return File.Exists(journal); } }

        // Programs that already have the controller open keep it until it is unplugged.
        public virtual void Hide(string exePath, string vid = "VID_3537")
        {
            var ids = Instances(vid);
            if (ids.Count == 0) throw new InvalidOperationException(L.T("HidHide can't find the G7 Pro."));
            var undo = HasPendingUndo ? File.ReadAllLines(journal).ToList() : new List<string>();
            var todo = new List<string>();
            if (Run("--app-list").IndexOf(exePath, StringComparison.OrdinalIgnoreCase) < 0)
            {
                todo.Add("--app-reg \"" + exePath + "\"");
                undo.Add("--app-unreg \"" + exePath + "\"");
            }
            foreach (var id in NotHidden(ids))
            {
                todo.Add("--dev-hide \"" + id + "\"");
                undo.Add("--dev-unhide \"" + id + "\"");
            }
            if (!Run("--cloak-state").Contains("--cloak-on"))
            {
                todo.Add("--cloak-on");
                undo.Insert(0, "--cloak-off");
            }
            if (todo.Count == 0) return;
            File.WriteAllLines(journal, undo);
            try { foreach (var c in todo) Run(c); }
            catch { Restore(); throw; }
        }

        public virtual bool CoversConnected(string vid = "VID_3537")
        {
            var ids = Instances(vid);
            return ids.Count > 0 && NotHidden(ids).Count == 0;
        }

        static List<string> NotHidden(List<string> ids)
        {
            var hidden = Run("--dev-list");
            return ids.Where(i => hidden.IndexOf(i, StringComparison.OrdinalIgnoreCase) < 0).ToList();
        }

        public virtual void Restore()
        {
            if (!File.Exists(journal)) return;
            foreach (var c in File.ReadAllLines(journal).Where(l => l.Trim().Length > 0)) Run(c);
            File.Delete(journal);
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out uint parent, uint node, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_IDW(uint node, char[] buffer, int length, uint flags);

        // Depending on the mode, XInput reads the gamepad node or one above it. The keyboard side stays visible.
        static List<string> Instances(string vid)
        {
            var ids = new List<string>();
            var groups = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<List<Dictionary<string, object>>>(Run("--dev-gaming"));
            foreach (var device in groups.SelectMany(g => ((System.Collections.ArrayList)g["devices"]).Cast<Dictionary<string, object>>()))
            {
                var id = (string)device["deviceInstancePath"];
                if (!(bool)device["gamingDevice"] || !(bool)device["present"] || id.IndexOf(vid, StringComparison.OrdinalIgnoreCase) < 0) continue;
                ids.Add(id);
                uint node, parent;
                var name = new char[256];
                if (CM_Locate_DevNodeW(out node, id, 0) != 0) continue;
                while (CM_Get_Parent(out parent, node, 0) == 0)
                {
                    Array.Clear(name, 0, name.Length);
                    if (CM_Get_Device_IDW(parent, name, name.Length, 0) != 0) break;
                    var parentId = new string(name).TrimEnd('\0');
                    if (parentId.IndexOf(vid, StringComparison.OrdinalIgnoreCase) < 0) break;
                    ids.Add(parentId);
                    if (parentId.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) >= 0) break;
                    node = parent;
                }
            }
            return ids.Distinct().ToList();
        }

        public static string Run(string args)
        {
            var psi = new ProcessStartInfo(Cli, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
            using (var p = Process.Start(psi))
            {
                p.StandardInput.Close();
                var err = p.StandardError.ReadToEndAsync();
                var text = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(10000)) { p.Kill(); throw new TimeoutException(L.T("HidHide is not answering.")); }
                if (p.ExitCode != 0) throw new InvalidOperationException(L.T("HidHide refused “{0}”: {1}", args, (err.Result + text).Trim()));
                return text;
            }
        }
    }
}
