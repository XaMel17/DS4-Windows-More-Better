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
    public static class XInput
    {
        [StructLayout(LayoutKind.Sequential)]
        struct State { public uint Packet; public Pad Pad; } // the last field of Pad takes the four bytes that XInput leaves empty

        // #100 = XInputGetStateEx (also reports the Guide button), #108 = XInputGetCapabilitiesEx (gives VID/PID)
        [DllImport("xinput1_4.dll", EntryPoint = "#100")] static extern uint GetStateEx(uint index, out State state);
        [DllImport("xinput1_4.dll", EntryPoint = "#108")] static extern uint GetCapsEx(uint one, uint index, uint flags, [Out] byte[] caps);
        [DllImport("xinput1_4.dll")] static extern uint XInputGetBatteryInformation(uint index, byte device, [Out] byte[] info);
        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")] static extern uint SetState(uint index, ref uint motors);

        public static bool TryRead(int slot, out Pad pad)
        {
            State s;
            bool ok = GetStateEx((uint)slot, out s) == 0;
            pad = ok ? s.Pad : new Pad();
            pad.More = 0;
            pad.Set(Btn.Touchpad, false); // not an XInput button
            return ok;
        }

        public static List<PadInfo> List()
        {
            var list = new List<PadInfo>();
            Dictionary<int, string> places = null;
            for (int i = 0; i < 4; i++)
            {
                var buf = new byte[64];
                if (GetCapsEx(1, (uint)i, 0, buf) != 0) continue;
                var p = new PadInfo { Slot = i, Vid = BitConverter.ToUInt16(buf, 20), Pid = BitConverter.ToUInt16(buf, 22) };
                if (p.Vid == 0) { p.Vid = Models.Microsoft; p.Pid = 0x02A1; } // wireless Xbox 360 controllers don't say who they are
                p.Battery = Battery(i);
                Place(p, places = places ?? Places.Now());
                list.Add(p);
            }
            Name(list.Where(p => p.IsVague).ToList());
            return list;
        }

        // The device in this place says who it is, even when Windows only calls it "an Xbox One controller".
        static void Place(PadInfo p, Dictionary<int, string> places)
        {
            string device;
            int vid, pid;
            if (!places.TryGetValue(p.Slot, out device)) return;
            p.Devices = new[] { device };
            p.Unit = DeviceTree.Unit(device);
            p.Wireless = p.Unit.StartsWith("BTH", StringComparison.OrdinalIgnoreCase);
            p.Made = DeviceTree.IsVirtual(device);
            if (!p.IsVague || !DeviceTree.TryId(p.Unit, out vid, out pid)) return;
            p.Vid = vid;
            p.Pid = pid;
        }

        static int realId, nameAgain;

        // Windows can give this ID to any controller in Xbox One mode. The real one is on the USB device above.
        static void Name(List<PadInfo> vague)
        {
            if (vague.Count != 1) { nameAgain = 0; return; }
            if (nameAgain-- <= 0) { realId = DeviceTree.BehindXboxOne(); nameAgain = realId == 0 ? 2 : 20; }
            if (realId == 0) return;
            vague[0].Vid = realId >> 16;
            vague[0].Pid = realId & 0xFFFF;
        }

        static readonly int[] Levels = { 5, 30, 65, 100 };

        // Only the controllers on batteries answer with a level: empty, low, medium or full.
        static int Battery(int slot)
        {
            var info = new byte[2];
            return XInputGetBatteryInformation((uint)slot, 0, info) == 0 && (info[0] == 2 || info[0] == 3) && info[1] < Levels.Length ? Levels[info[1]] : -1;
        }

        public static void Rumble(int slot, byte large, byte small)
        {
            uint motors = (uint)(large * 257) | ((uint)(small * 257) << 16);
            SetState((uint)slot, ref motors);
        }
    }

    public interface IVirtualPad : IDisposable
    {
        // "motion": gyroscope and touchpad of a real PS4 or PS5 controller, or null.
        // False when Windows was not waiting for anything: this state is lost, and must be sent again.
        bool Submit(Pad pad, byte[] motion = null);
        event Action<byte, byte> Rumble;
        // An Xbox controller takes one of the four XInput slots, a PS4 one doesn't.
        bool UsesSlot { get; }
        // Light bar colour chosen by the game, PS4 and PS5 only.
        System.Windows.Media.Color? Light { get; }
        // Effects of the left and right triggers chosen by the game, PS5 only. Null for one it never touched.
        event Action<byte[], byte[]> Resist;
    }

    public enum PadKind { Xbox, PlayStation, DualSense }

    static class DualShock
    {
        const byte Released = 8;
        // One value per mix of up (1), down (2), left (4) and right (8). Opposite directions cancel out.
        static readonly byte[] Hats = { Released, 0, 4, Released, 6, 7, 5, 6, 2, 1, 3, 2, Released, 0, 4, Released };
        internal static readonly KeyValuePair<Btn, int>[] Bits = new[]
        {
            Bit(Btn.X, 4), Bit(Btn.A, 5), Bit(Btn.B, 6), Bit(Btn.Y, 7), Bit(Btn.LB, 8), Bit(Btn.RB, 9),
            Bit(Btn.View, 12), Bit(Btn.Menu, 13), Bit(Btn.L3, 14), Bit(Btn.R3, 15), Bit(Btn.Guide, 16), Bit(Btn.Touchpad, 17)
        };

        static KeyValuePair<Btn, int> Bit(Btn b, int place) { return new KeyValuePair<Btn, int>(b, place); }

        // LX, LY, RX, RY, buttons (3 bytes), L2, R2. Vertical axes grow downwards.
        public static byte[] Report(Pad p)
        {
            int buttons = Hats[p.Buttons & 15] | (p.LT > 0 ? 1 << 10 : 0) | (p.RT > 0 ? 1 << 11 : 0);
            foreach (var b in Bits) if (p.IsDown(b.Key)) buttons |= 1 << b.Value;
            return new[] { Axis(p.LX), Axis(-p.LY), Axis(p.RX), Axis(-p.RY), (byte)buttons, (byte)(buttons >> 8), (byte)(buttons >> 16), p.LT, p.RT };
        }

        static byte Axis(int v) { return (byte)Math.Min(255, (v + 32768) >> 8); }
    }

    public sealed class VirtualPad : IVirtualPad
    {
        public static bool Installed { get { return FindInterface(BusInterface) != null; } }
        public bool UsesSlot { get { return !playStation; } }

        public static string Version
        {
            get
            {
                var file = Path.Combine(Environment.SystemDirectory, "drivers", "ViGEmBus.sys");
                return File.Exists(file) ? System.Diagnostics.FileVersionInfo.GetVersionInfo(file).FileVersion : "installed";
            }
        }

        static readonly Guid BusInterface = new Guid("96E42B22-F5E9-42F8-B043-ED0F932F014F");
        const uint IoPlugin = 0x2AA004, IoUnplug = 0x2AA008, IoCheckVersion = 0x2AA00C, IoWaitReady = 0x2AA010,
                   IoSubmit = 0x2AA808, IoNotification = 0x2AE804, IoSubmitPlayStation = 0x2AA80C, IoNotificationPlayStation = 0x2AA810;
        // The second one: Windows doesn't read the controller yet, or has not asked again since the last state.
        const int ErrorIoPending = 997, ErrorNotAsked = 259;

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
        readonly bool playStation;
        volatile bool disposed, noMotion;
        internal volatile byte[] LightAsked;
        public System.Windows.Media.Color? Light { get { var c = LightAsked; return c == null || c[0] + c[1] + c[2] == 0 ? (System.Windows.Media.Color?)null : System.Windows.Media.Color.FromRgb(c[0], c[1], c[2]); } }
        Thread rumbleThread;

        public event Action<byte, byte> Rumble;
        public event Action<byte[], byte[]> Resist { add { } remove { } }

        public VirtualPad(PadKind kind = PadKind.Xbox)
        {
            playStation = kind == PadKind.PlayStation;
            var path = FindInterface(BusInterface);
            if (path == null) throw new InvalidOperationException(L.T("The ViGEmBus driver is missing. It is needed to create the virtual controller."));
            bus = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (bus.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("ViGEmBus can't be opened"));
            try
            {
                Check(Call(IoCheckVersion, Ints(8, 1)), "This version of ViGEmBus is not compatible");
                int error = 0;
                for (int s = 1; s <= 16 && serial == 0; s++)
                {
                    error = Call(IoPlugin, playStation ? Ints(16, s, 2, 0x054C | (0x05C4 << 16)) : Ints(16, s, 0, 0x045E | (0x028E << 16)));
                    if (error == 0) serial = s;
                }
                if (serial == 0) throw new Win32Exception(error, L.T("The virtual controller can't be created"));
                Call(IoWaitReady, Ints(8, serial));
            }
            catch { bus.Dispose(); throw; }
            rumbleThread = Work.Make("rumble", RumbleLoop);
            rumbleThread.Start();
        }

        public bool Submit(Pad p, byte[] motion = null)
        {
            if (playStation && motion != null && !noMotion)
            {
                int error = Call(IoSubmitPlayStation, Whole(p, motion));
                if (error == 0 || error == ErrorNotAsked) return error == 0;
                noMotion = true; // ViGEmBus before 1.17
            }
            var b = new byte[20];
            BitConverter.GetBytes(20).CopyTo(b, 0);
            BitConverter.GetBytes(serial).CopyTo(b, 4);
            if (playStation)
            {
                DualShock.Report(p).CopyTo(b, 8);
                return Taken(Call(IoSubmitPlayStation, b));
            }
            p.Set(Btn.Touchpad, false);
            BitConverter.GetBytes(p.Buttons).CopyTo(b, 8);
            b[10] = p.LT; b[11] = p.RT;
            BitConverter.GetBytes(p.LX).CopyTo(b, 12);
            BitConverter.GetBytes(p.LY).CopyTo(b, 14);
            BitConverter.GetBytes(p.RX).CopyTo(b, 16);
            BitConverter.GetBytes(p.RY).CopyTo(b, 18);
            return Taken(Call(IoSubmit, b));
        }

        static bool Taken(int error)
        {
            if (error == ErrorNotAsked) return false;
            Check(error, "Sending to the virtual controller failed");
            return true;
        }

        byte[] Whole(Pad p, byte[] motion)
        {
            var buttons = DualShock.Report(p);
            buttons[6] |= (byte)(motion[6] & 0xFC); // counter of the controller
            return Ints(8 + SonyReport.MotionLength, serial).Concat(buttons).Concat(motion.Skip(buttons.Length)).ToArray();
        }

        void RumbleLoop()
        {
            while (!disposed)
            {
                var b = playStation ? Ints(16, serial, 0, 0) : Ints(12, serial, 0);
                if (Call(playStation ? IoNotificationPlayStation : IoNotification, b) != 0) { if (disposed) return; Thread.Sleep(50); continue; }
                if (playStation) LightAsked = new[] { b[10], b[11], b[12] };
                var h = Rumble;
                if (h != null && !disposed) h(b[playStation ? 9 : 8], b[playStation ? 8 : 9]);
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

        internal static string FindInterface(Guid g)
        {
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
        public const int KeptMouse = -1, DirectButtons = -2; // in place of a device of Windows
        const ushort ButtonPage = 0x09, MediaPage = 0x0C;

        const int Nobody = -1, Everyone = -2;

        class Source
        {
            public int Vid, Pid, Owner = Nobody;
            public bool IsPad; // the gamepad side of the controller
            public string Unit; // the USB device it belongs to
            public byte[] Preparsed;
            public HashSet<string> Down = new HashSet<string>();
        }

        readonly Dictionary<IntPtr, Source> sources = new Dictionary<IntPtr, Source>();
        readonly object gate = new object();
        HashSet<string> down = new HashSet<string>();
        volatile Dictionary<int, HashSet<string>> perSlot = new Dictionary<int, HashSet<string>>();
        List<PadInfo> pads = new List<PadInfo> { new PadInfo { Slot = 0, Vid = Models.GameSir } };
        // Two controllers of the same model: which USB device is in which slot.
        readonly Dictionary<string, int> units = new Dictionary<string, int>();
        static readonly HashSet<string> Nothing = new HashSet<string>();

        // Told with the slot of the controller, or below 0 when it is not known.
        public event Action<string, int> Pressed;
        // Mouse movements of a GameSir controller.
        public event Action<int, int, int> Moved;
        // Those of the mouse on the desk.
        public event Action<int, int> Swept;
        // Is a button of this slot held, as XInput sees it?
        public Func<int, bool> IsHeld = slot => { Pad p; return XInput.TryRead(slot, out p) && p.Held().Count > 0; };

        // Of all the controllers, then of one.
        public ICollection<string> Down { get { lock (gate) return down; } }
        public ICollection<string> DownAt(int slot)
        {
            HashSet<string> found;
            var now = perSlot;
            return now.TryGetValue(slot, out found) ? found : now.TryGetValue(Everyone, out found) ? found : Nothing;
        }

        IntPtr main;

        [DllImport("user32.dll")] static extern int GetRegisteredRawInputDevices([Out] Registration[] devices, ref uint count, uint size);
        // For the tests.
        internal IntPtr MouseTarget()
        {
            uint n = 32;
            var all = new Registration[n];
            int found = GetRegisteredRawInputDevices(all, ref n, (uint)Marshal.SizeOf(typeof(Registration)));
            return all.Take(Math.Max(0, found)).Where(r => r.Page == 1 && r.Usage == 2).Select(r => r.Window).FirstOrDefault();
        }

        // Another window of the tool hears the mouse for a moment. Zero: the usual one again.
        public void SendMouseTo(IntPtr window)
        {
            if (main == IntPtr.Zero) return;
            var one = new[] { new Registration { Page = 1, Usage = 2, Flags = 0x100 | 0x2000, Window = window == IntPtr.Zero ? main : window } };
            RegisterRawInputDevices(one, 1, (uint)Marshal.SizeOf(typeof(Registration)));
        }

        public void Register(IntPtr window)
        {
            main = window;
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

        // Only the keys typed by these controllers count, never those of the keyboard.
        public void Follow(params PadInfo[] now)
        {
            lock (gate)
            {
                if (now.Length == pads.Count && now.Zip(pads, (a, b) => a.Slot == b.Slot && a.Vid == b.Vid && a.Pid == b.Pid && a.Unit == b.Unit).All(same => same)) return;
                pads = now.Select(p => new PadInfo { Slot = p.Slot, Vid = p.Vid, Pid = p.Pid, Unit = p.Unit }).ToList();
                foreach (var unit in units.Where(u => pads.All(p => p.Slot != u.Value)).Select(u => u.Key).ToList()) units.Remove(unit);
                foreach (var s in sources.Values.Where(s => s.Vid != 0)) { s.Owner = OwnerOf(s); if (s.Owner == Nobody) s.Down.Clear(); }
                Gather();
            }
        }

        // Same device, or same product, or the same model in another mode, or the only GameSir controller there is.
        int OwnerOf(Source s)
        {
            int slot;
            var known = s.Unit == null || Models.IsReadHere(s.Vid, s.Pid) ? null : pads.FirstOrDefault(p => p.Unit.Length > 0 && string.Equals(p.Unit, s.Unit, StringComparison.OrdinalIgnoreCase));
            if (known != null) return known.Slot;
            if (s.Unit != null && units.TryGetValue(s.Unit, out slot)) return slot;
            if (Models.IsReadHere(s.Vid, s.Pid)) return Nobody;
            var same = pads.Where(p => p.Vid == s.Vid && p.Pid == s.Pid).ToList();
            if (same.Count == 0 && s.Vid == Models.GameSir)
            {
                var maker = pads.Where(p => p.IsGameSir).ToList();
                same = maker.Where(p => p.Pid == 0 || Models.MayBeSame(p.Pid, s.Pid)).ToList();
                if (same.Count == 0 && maker.Count == 1) same = maker;
            }
            if (same.Count == 0) return Nobody;
            var free = same.FirstOrDefault(p => !units.ContainsValue(p.Slot));
            return (free ?? same[0]).Slot;
        }

        // The same model twice: the device that moves while only one of the two slots does is that one.
        void Tell(Source s, bool held)
        {
            if (!held || s.Unit == null || units.ContainsKey(s.Unit)) return;
            var same = pads.Where(p => p.Vid == s.Vid && p.Pid == s.Pid).ToList();
            if (same.Count < 2) return;
            var moving = same.Where(p => !units.ContainsValue(p.Slot) && IsHeld(p.Slot)).ToList();
            if (moving.Count != 1) return;
            units[s.Unit] = moving[0].Slot;
            foreach (var o in sources.Values.Where(o => o.Vid == s.Vid)) o.Owner = OwnerOf(o);
        }

        // For the tests: a device that Windows would have described, then one of its buttons.
        internal void Place(int device, int vid, int pid, string unit, bool isPad)
        {
            lock (gate) { var s = sources[(IntPtr)device] = new Source { Vid = vid, Pid = pid, Unit = unit, IsPad = isPad }; s.Owner = OwnerOf(s); }
        }
        internal void Play(int device, params string[] down)
        {
            lock (gate) { var s = sources[(IntPtr)device]; if (s.IsPad) Tell(s, down.Length > 0); else s.Down = new HashSet<string>(down); Gather(); }
        }

        // The USB device in this slot, once it is known which of two twins it is.
        public string UnitOf(int slot)
        {
            lock (gate)
            {
                var pad = pads.FirstOrDefault(p => p.Slot == slot && p.Unit.Length > 0);
                return pad != null ? pad.Unit : units.Where(u => u.Value == slot).Select(u => u.Key).FirstOrDefault();
            }
        }

        void Gather()
        {
            down = new HashSet<string>(sources.Values.SelectMany(x => x.Down));
            var everyone = sources.Values.Where(x => x.Owner == Everyone).SelectMany(x => x.Down).ToList();
            var next = sources.Values.Where(x => x.Owner >= 0).GroupBy(x => x.Owner).ToDictionary(g => g.Key, g => new HashSet<string>(g.SelectMany(x => x.Down).Concat(everyone)));
            next[Everyone] = new HashSet<string>(everyone);
            perSlot = next;
        }

        public void Clear() { lock (gate) { sources.Clear(); Gather(); } }

        public void Forget(IntPtr device) { lock (gate) { sources.Remove(device); Gather(); } }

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
            Source s;
            HashSet<string> before;
            int x = 0, y = 0;
            lock (gate)
            {
                if (!sources.TryGetValue(device, out s)) sources[device] = s = Describe(device);
                if (s.Owner == Nobody)
                {
                    if (Swept == null || BitConverter.ToInt32(d, 0) != 0 || (d[HeaderSize] & 1) != 0) return;
                    x = BitConverter.ToInt32(d, HeaderSize + 12);
                    y = BitConverter.ToInt32(d, HeaderSize + 16);
                }
                before = new HashSet<string>(s.Down);
                if (s.Owner != Nobody)
                switch (BitConverter.ToInt32(d, 0))
                {
                    case 0:
                        ReadMouse(s, BitConverter.ToUInt16(d, HeaderSize + 4), BitConverter.ToUInt16(d, HeaderSize + 6));
                        if (s.Vid != Models.GameSir || (d[HeaderSize] & 1) != 0) break; // 1: a place on the screen
                        x = BitConverter.ToInt32(d, HeaderSize + 12);
                        y = BitConverter.ToInt32(d, HeaderSize + 16);
                        break;
                    case 1:
                        ushort flags = BitConverter.ToUInt16(d, HeaderSize + 2);
                        ReadKey(s, flags, Keypad(flags, BitConverter.ToUInt16(d, HeaderSize + 6)));
                        if ((flags & 1) == 0) lastKey = Environment.TickCount;
                        break;
                    case 2: ReadHid(s, d); break;
                }
                if (!before.SetEquals(s.Down)) Gather();
            }
            if (s.Owner == Nobody) { var swept = Swept; if (swept != null && (x != 0 || y != 0)) swept(x, y); return; }
            if ((x != 0 || y != 0) && Moved != null) Moved(x, y, s.Owner);
            Say(s, before);
        }

        void Say(Source s, HashSet<string> before)
        {
            if (Pressed == null) return;
            List<string> fresh;
            lock (gate) fresh = s.Down.Except(before).ToList();
            foreach (var signal in fresh) Pressed(signal, s.Owner);
        }

        // Buttons that the tool reads by itself, without Windows.
        public void Hold(int from, ICollection<string> buttons, int slot = Everyone)
        {
            Source s, old;
            HashSet<string> before;
            lock (gate)
            {
                before = sources.TryGetValue((IntPtr)from, out old) ? old.Down : new HashSet<string>();
                sources[(IntPtr)from] = s = new Source { Owner = slot, Down = new HashSet<string>(buttons) };
                Gather();
            }
            Say(s, before);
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

        void ReadHid(Source s, byte[] d)
        {
            if (s.Preparsed == null) return;
            int len = BitConverter.ToInt32(d, HeaderSize), count = BitConverter.ToInt32(d, HeaderSize + 4);
            if (len <= 0 || count <= 0) return;
            var report = new byte[len];
            Array.Copy(d, HeaderSize + 8 + len * (count - 1), report, 0, len);
            s.Down.RemoveWhere(x => x.StartsWith("HID:") || x.StartsWith("MEDIA:"));
            // Buttons 1-10 are the standard ones, already read through XInput.
            var buttons = s.IsPad ? Usages(s, ButtonPage, report).ToList() : new List<ushort>();
            Tell(s, buttons.Count > 0);
            // A controller read with a layout tells its extra buttons by itself. Its Home and Back keys are buttons too.
            bool generic = s.Owner >= HidPads.FirstSlot && s.Owner < KeyPad.Slot;
            if (s.Vid == Models.GameSir && !generic) foreach (var u in buttons) if (u > 10) s.Down.Add("HID:" + u);
            foreach (var u in Usages(s, MediaPage, report)) if (u > 0 && !(generic && (u == PadLayout.HomeKey || u == PadLayout.BackKey))) s.Down.Add("MEDIA:" + u);
        }

        static IEnumerable<ushort> Usages(Source s, ushort page, byte[] report)
        {
            var usages = new ushort[64];
            uint n = (uint)usages.Length;
            bool ok = HidP_GetUsages(0, page, 0, usages, ref n, s.Preparsed, report, (uint)report.Length) == 0x00110000;
            return usages.Take(ok ? (int)n : 0);
        }

        internal static IntPtr Simulated; // for the tests: the keys of a G7 Pro that is not plugged in

        Source Describe(IntPtr device)
        {
            var s = new Source();
            if (device != IntPtr.Zero && device == Simulated) { s.Vid = Models.GameSir; s.Pid = 0x6700; s.Unit = "simulated"; s.Owner = OwnerOf(s); return s; }
            uint size = 0;
            GetRawInputDeviceInfo(device, 0x20000007, null, ref size);
            if (size == 0) return s;
            var name = new char[size];
            GetRawInputDeviceInfo(device, 0x20000007, name, ref size);
            var path = new string(name).TrimEnd('\0');
            if (!DeviceTree.TryId(path, out s.Vid, out s.Pid)) return s;
            if (pads.Any(p => p.Vid == s.Vid)) s.Unit = DeviceTree.Unit(Hid.DeviceOf(path));
            s.Owner = OwnerOf(s);
            if (s.Owner == Nobody) return s;
            size = 0;
            GetRawInputDeviceBytes(device, 0x20000005, null, ref size);
            if (size == 0) return s;
            s.Preparsed = new byte[size];
            GetRawInputDeviceBytes(device, 0x20000005, s.Preparsed, ref size);
            var caps = new ushort[32]; // usage, then page
            var held = GCHandle.Alloc(s.Preparsed, GCHandleType.Pinned);
            try { s.IsPad = Hid.HidP_GetCaps(held.AddrOfPinnedObject(), caps) == Hid.Ok && caps[1] == 1 && (caps[0] == 4 || caps[0] == 5); }
            finally { held.Free(); }
            return s;
        }
    }

    public class HidHide
    {
        const int MaxPorts = 40;
        readonly string journal; // undo commands, on disk in case of a crash
        internal static bool AllowVirtual; // for the tests

        public HidHide(string journalPath)
        {
            journal = journalPath;
        }

        public static string JournalIn(string folder) { return Path.Combine(folder, "hidhide-undo.txt"); }

        // The tool, its guard and a tool opened again just after must not change the list together.
        T Alone<T>(Func<T> work)
        {
            using (var turn = new Mutex(false, "MoreBetter-" + journal.ToLowerInvariant().Replace('\\', '/')))
            {
                bool mine;
                try { mine = turn.WaitOne(15000); } catch (AbandonedMutexException) { mine = true; }
                try { return work(); } finally { if (mine) turn.ReleaseMutex(); }
            }
        }

        static string Cli
        {
            get
            {
                const string usual = @"C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe";
                if (File.Exists(usual)) return usual;
                var folder = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Nefarius Software Solutions e.U.\HidHide", "Path", null) as string;
                return folder == null ? usual : Path.Combine(folder, "x64", "HidHideCLI.exe");
            }
        }

        public static bool Installed { get { return File.Exists(Cli); } }
        public static string Version { get { return System.Diagnostics.FileVersionInfo.GetVersionInfo(Cli).FileVersion; } }
        public virtual bool HasPendingUndo { get { return File.Exists(journal); } }

        // Programs that already have the controller open keep it until it is unplugged.
        // Ports and modes used before are hidden too, so changing later needs nothing.
        // Returns the controllers that HidHide doesn't see, which may only be changing mode.
        public virtual List<PadInfo> Hide(string exePath, params PadInfo[] pads) { return Alone(() => HideThem(exePath, pads)); }

        List<PadInfo> HideThem(string exePath, PadInfo[] pads)
        {
            var chains = Chains();
            var found = pads.Select(p => Pick(chains, p)).ToList();
            var missing = pads.Where((p, i) => found[i].Count == 0).ToList();
            if (missing.Count == pads.Length) return missing;
            var mine = found.SelectMany(f => f).SelectMany(c => c).ToList();
            // A controller that is there and was not asked for stays visible.
            var others = chains.Where(c => !mine.Contains(c[0])).SelectMany(c => c).Except(mine);
            var ids = mine.Concat(pads.SelectMany((p, i) => Before(p, found[i]))).Except(others, StringComparer.OrdinalIgnoreCase).ToList();
            bool already = HasPendingUndo;
            var undo = already ? File.ReadAllLines(journal).ToList() : new List<string>();
            var todo = new List<string>();
            var now = Run("--app-list --dev-list --cloak-state");
            foreach (var program in new[] { exePath, GyroSetup.Exe }.Where(File.Exists))
            {
                if (now.IndexOf(program, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                todo.Add("--app-reg \"" + program + "\"");
                undo.Add("--app-unreg \"" + program + "\"");
            }
            foreach (var id in NotHidden(ids, now))
            {
                todo.Add("--dev-hide \"" + id + "\"");
                undo.Add("--dev-unhide \"" + id + "\"");
            }
            if (!now.Contains("--cloak-on"))
            {
                todo.Add("--cloak-on");
                undo.Insert(0, "--cloak-off");
            }
            if (todo.Count == 0) return missing;
            File.WriteAllLines(journal, undo);
            try { Run(string.Join(" ", todo)); }
            catch { if (!already) UndoAll(); throw; } // the controllers hidden before stay hidden
            return missing;
        }

        // Visible again, while the others stay hidden.
        public virtual void Show(PadInfo pad, params PadInfo[] others) { Alone(() => ShowIt(pad, others)); }

        bool ShowIt(PadInfo pad, PadInfo[] others)
        {
            if (!HasPendingUndo) return false;
            var chains = Chains();
            Func<PadInfo, IEnumerable<string>> all = p => { var found = Pick(chains, p); return found.SelectMany(c => c).Concat(Before(p, found)); };
            var ids = all(pad).Except(others.SelectMany(all), StringComparer.OrdinalIgnoreCase).Select(i => "--dev-unhide \"" + i + "\"").ToList();
            var undo = File.ReadAllLines(journal);
            var todo = undo.Intersect(ids, StringComparer.OrdinalIgnoreCase).ToList();
            if (todo.Count == 0) return false;
            Run(string.Join(" ", todo));
            File.WriteAllLines(journal, undo.Except(todo));
            return true;
        }

        // Null when HidHide doesn't see it.
        public virtual bool? CoversConnected(PadInfo pad)
        {
            var ids = Instances(pad);
            return ids.Count == 0 ? (bool?)null : NotHidden(ids, Run("--dev-list")).Count == 0;
        }

        static List<string> NotHidden(List<string> ids, string hidden)
        {
            return ids.Where(i => hidden.IndexOf("\"" + i + "\"", StringComparison.OrdinalIgnoreCase) < 0).ToList();
        }

        public virtual void Restore() { if (HasPendingUndo) Alone(UndoAll); }

        bool UndoAll()
        {
            if (!File.Exists(journal)) return false;
            var undo = File.ReadAllLines(journal).Where(l => l.Trim().Length > 0).ToList();
            if (undo.Count > 0) Run(string.Join(" ", undo));
            File.Delete(journal);
            return true;
        }

        // Depending on the mode, XInput reads the gamepad node or one above it. The keyboard side stays visible.
        internal static List<string> Instances(PadInfo pad) { return Pick(Chains(), pad).SelectMany(c => c).Distinct().ToList(); }

        // Each gamepad there is, from its node to the whole controller.
        static List<List<string>> Chains()
        {
            var groups = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<List<Dictionary<string, object>>>(Run("--dev-gaming"));
            return groups.SelectMany(g => ((System.Collections.ArrayList)g["devices"]).Cast<Dictionary<string, object>>())
                .Where(d => (bool)d["gamingDevice"] && (bool)d["present"])
                .Select(d => Chain((string)d["deviceInstancePath"], (string)d["baseContainerDeviceInstancePath"]))
                .Where(c => AllowVirtual || !DeviceTree.IsVirtual(c[0])).ToList();
        }

        internal static List<List<string>> Pick(List<List<string>> chains, PadInfo pad) { return Pick(chains, pad, DeviceTree.Unit); }

        // The device it is read through leaves no doubt. Without it, the IDs are compared, and those of the nodes above:
        // Windows sometimes gives the gamepad node a shared product ID. Never another controller of the same maker.
        internal static List<List<string>> Pick(List<List<string>> chains, PadInfo pad, Func<string, string> unitOf)
        {
            if (pad.Devices.Length > 0)
            {
                var units = pad.Devices.Select(unitOf).ToList();
                return chains.Where(c => c.Intersect(pad.Devices, StringComparer.OrdinalIgnoreCase).Any() || units.Contains(unitOf(c[0]), StringComparer.OrdinalIgnoreCase)).ToList();
            }
            Func<string, bool, bool> match = (id, exact) => { int v, p; return DeviceTree.TryId(id, out v, out p) && (exact ? pad.Holds(v, p) : pad.SameModel(new PadInfo { Vid = v, Pid = p })); };
            foreach (var exact in new[] { true, false })
            {
                var found = chains.Where(c => c.Any(id => match(id, exact))).ToList();
                if (found.Count > 0) return found;
            }
            var xinput = chains.Where(c => c[0].IndexOf("&IG_", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            return xinput.Count == 1 && !Named(xinput[0]) ? xinput : new List<List<string>>();
        }

        // A controller that is known by its name can't be the unknown one.
        static bool Named(List<string> chain) { int v, p; return chain.Any(id => DeviceTree.TryId(id, out v, out p) && (v << 16 | p) != (Models.Microsoft << 16 | Models.AnyXboxOne) && Models.Knows(v, p)); }

        static List<string> Chain(string id, string container)
        {
            var chain = new List<string> { id };
            int vid, pid, v, p;
            DeviceTree.TryId(id, out vid, out pid);
            for (var up = id; !string.Equals(up, container, StringComparison.OrdinalIgnoreCase); )
            {
                up = DeviceTree.Parent(up);
                bool top = string.Equals(up, container, StringComparison.OrdinalIgnoreCase);
                if (up == null || !DeviceTree.TryId(up, out v, out p) || v != vid && !top) break;
                chain.Add(up);
                if (up.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) >= 0) break;
            }
            return chain;
        }

        // The same controller on the other ports, and in the other modes, where Windows has seen it.
        static IEnumerable<string> Before(PadInfo pad, List<List<string>> found)
        {
            if (pad.SharesId || found.Count == 0) return new string[0]; // it would hide the virtual controller too
            if (pad.UsesSlot) return DeviceTree.Known("HID", false).Where(id => id.IndexOf("&IG_", StringComparison.OrdinalIgnoreCase) >= 0).SelectMany(id => Before(id, pad, DeviceTree.LastParent)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxPorts);
            // The other Joy-Con may be connected later.
            var kinds = found.SelectMany(c => c).Select(id => id.Substring(0, id.LastIndexOf('\\'))).SelectMany(k => pad.IsJoyCon ? new[] { k, k.Replace("2006", "2007"), k.Replace("2007", "2006") } : new[] { k });
            return kinds.Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(k => DeviceTree.Known(k, false)).Take(MaxPorts);
        }

        // From a gamepad node up to the whole controller, when it is this model. Nothing otherwise.
        internal static List<string> Before(string id, PadInfo pad, Func<string, string> parent)
        {
            int v, p;
            var line = new List<string>();
            bool mine = false, side = false;
            for (; id != null && line.Count < 6 && DeviceTree.TryId(id, out v, out p); id = parent(id))
            {
                bool same = v == pad.Vid && (p == pad.Pid || pad.IsGameSir && Models.AreSame(pad.Pid, p));
                if (!same && !(v == Models.Microsoft && p == Models.AnyXboxOne)) return new List<string>();
                mine |= same;
                if (!side) line.Add(id);
                side |= line.Count > 1 && id.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            return mine ? line : new List<string>();
        }

        const int Tries = 4, TryAgainMs = 200;

        // It only answers one program at a time.
        public static string Run(string args)
        {
            for (int i = 1; ; i++)
                try { return Once(args); }
                catch (InvalidOperationException) { if (i == Tries) throw; Thread.Sleep(TryAgainMs); }
        }

        static string Once(string args)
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
