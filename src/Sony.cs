using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // What PS4 and PS5 controllers send and receive. Offsets come from the Linux driver (hid-playstation).
    static class SonyReport
    {
        public const int BluetoothLength = 78, MotionLength = 63;

        static readonly Btn[][] Hats =
        {
            new[] { Btn.Up }, new[] { Btn.Up, Btn.Right }, new[] { Btn.Right }, new[] { Btn.Right, Btn.Down },
            new[] { Btn.Down }, new[] { Btn.Down, Btn.Left }, new[] { Btn.Left }, new[] { Btn.Left, Btn.Up }
        };

        // Mute, and the four more buttons of the DualSense Edge.
        static readonly Btn[] Extras = { Btn.Mute, Btn.FnLeft, Btn.FnRight, Btn.BackLeft, Btn.BackRight };
        static readonly int[] ExtraBits = { 2, 4, 5, 6, 7 };

        public static short Side(byte v) { return (short)Axis(v); }
        public static short Height(byte v) { return (short)Math.Min(32767, -Axis(v)); }
        static int Axis(byte v) { return v >= 128 ? (v - 128) * 32767 / 127 : (v - 128) * 256; }

        // "motion" is the whole report of a PS4 controller, with its gyroscope and touchpad. Null when the controller sends less.
        public static bool Read(byte[] r, bool dualSense, bool bluetooth, out Pad pad, out byte[] motion)
        {
            pad = new Pad();
            motion = null;
            int start = 1;
            bool full = !bluetooth;
            if (bluetooth && r[0] == (dualSense ? 0x31 : 0x11)) { start = dualSense ? 2 : 3; full = true; }
            else if (r[0] != 1) return false;
            if (r.Length < start + (full ? MotionLength : 9)) return false;

            // Over Bluetooth, a PS5 controller first talks like a PS4 one.
            bool newer = dualSense && full;
            int buttons = start + (newer ? 7 : 4), triggers = start + (newer ? 4 : 7);
            pad.LX = Side(r[start]);
            pad.LY = Height(r[start + 1]);
            pad.RX = Side(r[start + 2]);
            pad.RY = Height(r[start + 3]);
            pad.LT = r[triggers];
            pad.RT = r[triggers + 1];
            int hat = r[buttons] & 15, held = r[buttons] | r[buttons + 1] << 8 | r[buttons + 2] << 16;
            if (hat < Hats.Length) foreach (var b in Hats[hat]) pad.Set(b, true);
            foreach (var b in DualShock.Bits) if ((held & 1 << b.Value) != 0) pad.Set(b.Key, true);
            if (newer) for (int i = 0; i < Extras.Length; i++) if ((r[buttons + 2] & 1 << ExtraBits[i]) != 0) pad.Set(Extras[i], true);
            if (full) motion = newer ? ToDualShock(r, start) : r.Skip(start).Take(MotionLength).ToArray();
            return true;
        }

        // Level in percent, or -1 when this report does not tell.
        public static int Battery(byte[] r, bool dualSense, bool bluetooth, out bool charging)
        {
            charging = false;
            if (bluetooth && r[0] != (dualSense ? 0x31 : 0x11)) return -1;
            int at = (bluetooth ? dualSense ? 2 : 3 : 1) + (dualSense ? 52 : 29);
            if (r.Length <= at) return -1;
            int level = r[at] & 15, state = r[at] >> 4;
            if (dualSense)
            {
                charging = state == 1;
                return state == 2 ? 100 : state > 2 ? -1 : Math.Min(100, level * 10 + 5);
            }
            bool cable = (state & 1) != 0;
            charging = cable && level < 11;
            return cable && level > 11 ? -1 : Math.Min(100, level * 10 + (level < 10 ? 5 : 0));
        }

        static byte[] ToDualShock(byte[] r, int start)
        {
            var m = new byte[MotionLength];
            BitConverter.GetBytes((ushort)(BitConverter.ToUInt32(r, start + 27) >> 4)).CopyTo(m, 9);
            Array.Copy(r, start + 15, m, 12, 12); // gyroscope and accelerometer
            m[29] = 0x1B; // plugged in, full
            m[32] = 1;
            m[33] = r[start + 40];
            for (int finger = 0; finger < 2; finger++)
            {
                int from = start + 32 + finger * 4, to = 34 + finger * 4;
                int x = r[from + 1] | (r[from + 2] & 15) << 8, y = (r[from + 2] >> 4 | r[from + 3] << 4) * 942 / 1079;
                m[to] = r[from];
                m[to + 1] = (byte)x;
                m[to + 2] = (byte)(x >> 8 | (y & 15) << 4);
                m[to + 3] = (byte)(y >> 4);
            }
            return m;
        }

        // Without a colour, the light is left as it is.
        public static byte[] Write(bool dualSense, bool bluetooth, int length, int sequence, byte large, byte small, Color? light, byte[] left = null, byte[] right = null)
        {
            var r = new byte[Math.Max(length, bluetooth ? BluetoothLength : dualSense ? 48 : 32)];
            int start = bluetooth ? 3 : 1;
            if (dualSense)
            {
                r[0] = (byte)(bluetooth ? 0x31 : 2);
                if (bluetooth) { r[1] = (byte)(sequence << 4); r[2] = 0x10; }
                r[start] = 3;
                if (right != null) { r[start] |= 4; right.CopyTo(r, start + 10); }
                if (left != null) { r[start] |= 8; left.CopyTo(r, start + 21); }
                r[start + 2] = small;
                r[start + 3] = large;
                if (light.HasValue) { r[start + 1] = 4; Paint(r, start + 44, light.Value); }
            }
            else
            {
                r[0] = (byte)(bluetooth ? 0x11 : 5);
                if (bluetooth) r[1] = 0xC0;
                r[start] = (byte)(light.HasValue ? 3 : 1);
                r[start + 3] = small;
                r[start + 4] = large;
                if (light.HasValue) Paint(r, start + 5, light.Value);
            }
            if (bluetooth) Sign(r);
            return r;
        }

        // One trigger of a PS5 controller: the effect, then up to ten values.
        public static byte[] Effect(TriggerFeel feel, int force)
        {
            byte power = (byte)Math.Round(force * 2.55);
            if (feel == TriggerFeel.Stiff) return new byte[] { 1, 0, power, 0, 0, 0, 0, 0, 0, 0, 0 };
            if (feel == TriggerFeel.Click) return new byte[] { 2, 70, 160, power, 0, 0, 0, 0, 0, 0, 0 };
            if (feel == TriggerFeel.Shake) return new byte[] { 6, 20, (byte)(force * .63), 20, 0, 0, 0, 0, 0, 0, 0 };
            return new byte[] { 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        }

        // Ends the blue animation of a PS5 controller, which ignores colours until then.
        public static byte[] FreeLight(bool bluetooth, int length)
        {
            var r = new byte[Math.Max(length, bluetooth ? BluetoothLength : 48)];
            int start = bluetooth ? 3 : 1;
            r[0] = (byte)(bluetooth ? 0x31 : 2);
            if (bluetooth) r[2] = 0x10;
            r[start + 38] = 2;
            r[start + 41] = 2;
            if (bluetooth) Sign(r);
            return r;
        }

        static void Paint(byte[] r, int at, Color c) { r[at] = c.R; r[at + 1] = c.G; r[at + 2] = c.B; }

        static void Sign(byte[] r) { BitConverter.GetBytes(Checksum(0xA2, r, BluetoothLength - 4)).CopyTo(r, BluetoothLength - 4); }

        public static uint Checksum(byte first, byte[] data, int length)
        {
            uint crc = Next(uint.MaxValue, first);
            for (int i = 0; i < length; i++) crc = Next(crc, data[i]);
            return ~crc;
        }

        static uint Next(uint crc, byte b)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
            return crc;
        }
    }

    // One controller. Reading and writing wait for the device, so each has its own thread.
    sealed class SonyPad : IHidPad
    {
        const int UsbLength = 64, SilenceMs = 3000, Adapter = 0x0BA0;

        public string Path { get; private set; }
        public int Slot { get; private set; }
        public int Vid { get; private set; }
        public int Pid { get; private set; }
        public bool Bluetooth { get; internal set; }
        public bool Ended { get { return ended; } }
        // Bluetooth addresses of GameSir controllers start like this.
        const string GameSirAddress = "A05A5E";
        public readonly bool Poses;

        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Thread reader, writer;
        readonly bool dualSense;
        volatile SafeFileHandle input;
        volatile bool stop, ended, ready;
        volatile int heardAt;
        ushort outputLength;
        Pad pad;
        byte[] motion;
        byte large, small;
        Color? light;
        byte[] left, right, gameLeft, gameRight;
        volatile int battery = -1, activeAt = Environment.TickCount;
        volatile bool charging;

        public int Battery { get { return battery; } }
        public bool Charging { get { return charging; } }
        public int RestingMs { get { return unchecked(Environment.TickCount - activeAt); } }

        internal string Feel = "";

        public SonyPad(string path, int vid, int pid, int slot)
        {
            Path = path; Vid = vid; Pid = pid; Slot = slot;
            dualSense = vid == Models.Sony && Models.IsDualSense(pid);
            Poses = DeviceTree.OwnNumber(DeviceTree.Unit(Hid.DeviceOf(path))).StartsWith(GameSirAddress);
            writer = Work.Make("sony write", WriteLoop);
            reader = Work.Make("sony read", ReadLoop, ThreadPriority.AboveNormal);
            reader.Start();
        }

        // Switched off, a Bluetooth controller can stay listed for a while without sending anything.
        public bool Connected { get { return ready && !ended && (!Bluetooth || unchecked(Environment.TickCount - heardAt) < SilenceMs); } }

        public bool TryRead(out Pad now)
        {
            bool ok = Connected;
            lock (gate) now = ok ? pad : new Pad();
            return ok;
        }

        public byte[] Motion { get { lock (gate) return motion; } }
        readonly Beat beat = new Beat();
        public Beat Beat { get { return beat; } }

        public void Shake(byte newLarge, byte newSmall)
        {
            lock (gate) { if (large == newLarge && small == newSmall) return; large = newLarge; small = newSmall; }
            wake.Set();
        }

        public void SetLight(Color? color)
        {
            lock (gate) { if (light == color) return; light = color; }
            wake.Set();
        }

        public void SetFeel(byte[] newLeft, byte[] newRight)
        {
            lock (gate) { left = newLeft; right = newRight; }
            wake.Set();
        }

        public void SetGameFeel(byte[] newLeft, byte[] newRight)
        {
            lock (gate) { gameLeft = newLeft; gameRight = newRight; }
            wake.Set();
        }

        void ReadLoop()
        {
            try
            {
                using (var h = Hid.Open(Path, Hid.Read | Hid.Write))
                {
                    if (h.IsInvalid) return;
                    var caps = new ushort[32]; // usage, page, input, output and feature lengths
                    IntPtr data;
                    if (!Hid.HidD_GetPreparsedData(h, out data)) return;
                    Hid.HidP_GetCaps(data, caps);
                    Hid.HidD_FreePreparsedData(data);
                    // DsHidMini does not call the PS3 controller a gamepad, so that games leave it alone.
                    if ((caps[0] != 5 || caps[1] != 1) && Vid != Models.MiniDriver || caps[2] < 10) return;
                    Bluetooth = caps[2] != UsbLength;
                    outputLength = caps[3];
                    if (Bluetooth) AskEverything(h, caps[4]);
                    input = h;
                    writer.Start();
                    Listen(h, new byte[caps[2]]);
                }
            }
            finally { ended = true; }
        }

        // Reading these blocks makes the controller send its full reports.
        void AskEverything(SafeFileHandle h, int length)
        {
            foreach (byte id in dualSense ? new byte[] { 5 } : new byte[] { 5, 2 })
            {
                var block = new byte[Math.Max(length, 64)];
                block[0] = id;
                Hid.HidD_GetFeature(h, block, block.Length);
            }
        }

        internal void Listen(SafeFileHandle h, byte[] report)
        {
            int read;
            while (!stop && Hid.ReadFile(h, report, report.Length, out read, IntPtr.Zero))
            {
                Pad now;
                byte[] all;
                if (!SonyReport.Read(report, dualSense, Bluetooth, out now, out all)) continue;
                if (Pid == Adapter && (report[31] & 4) != 0) { ready = false; continue; } // adapter without its controller
                lock (gate)
                {
                    if (Moved(now, pad)) activeAt = Environment.TickCount;
                    pad = now;
                    motion = all;
                }
                beat.Note();
                bool cable;
                battery = SonyReport.Battery(report, dualSense, Bluetooth, out cable);
                charging = cable;
                heardAt = Environment.TickCount;
                ready = true;
            }
        }

        // A stick at rest trembles a little.
        internal static bool Moved(Pad a, Pad b)
        {
            const int stick = 6000;
            return a.Buttons != b.Buttons || a.LT != b.LT || a.RT != b.RT || new int[] { a.LX, a.LY, a.RX, a.RY }.Any(v => Math.Abs(v) > stick);
        }

        void WriteLoop()
        {
            using (var h = Hid.Open(Path, Hid.Read | Hid.Write))
            {
                byte lastLarge = 0, lastSmall = 0;
                Color? lastLight = null;
                byte[] lastLeft = null, lastRight = null, off = SonyReport.Effect(TriggerFeel.None, 0);
                bool first = Bluetooth;
                for (int sequence = 0; !h.IsInvalid; )
                {
                    bool last = stop;
                    byte l, s;
                    Color? c;
                    byte[] a, b;
                    lock (gate) { l = last ? (byte)0 : large; s = last ? (byte)0 : small; c = light; a = left ?? gameLeft; b = right ?? gameRight; }
                    // Null leaves a trigger alone, unless it was given an effect here.
                    a = last || a == null ? (lastLeft == null ? null : off) : a;
                    b = last || b == null ? (lastRight == null ? null : off) : b;
                    if (first || l != lastLarge || s != lastSmall || c != lastLight || a != lastLeft || b != lastRight)
                    {
                        if (dualSense && c.HasValue && !lastLight.HasValue) Send(h, SonyReport.FreeLight(Bluetooth, outputLength));
                        Send(h, SonyReport.Write(dualSense, Bluetooth, outputLength, sequence++ & 15, l, s, c, a, b));
                        first = false;
                        lastLarge = l; lastSmall = s; lastLight = c; lastLeft = a; lastRight = b;
                    }
                    if (last) return;
                    wake.WaitOne();
                }
            }
        }

        // Asks Windows to end the Bluetooth connection, which turns the controller off.
        public bool TurnOff()
        {
            var h = input;
            return Bluetooth && h != null && !h.IsClosed && BluetoothRadio.TurnOff(h);
        }

        static void Send(SafeFileHandle h, byte[] report) { int written; Hid.WriteFile(h, report, report.Length, out written, IntPtr.Zero); }

        public void Dispose()
        {
            stop = true;
            wake.Set();
            if (writer.IsAlive) writer.Join(500);
            var h = input;
            for (int i = 0; i < 20 && !ended; i++)
            {
                try { if (h != null && !h.IsClosed) Hid.CancelIoEx(h, IntPtr.Zero); }
                catch (ObjectDisposedException) { }
                reader.Join(25);
            }
        }
    }

    static class BluetoothRadio
    {
        [DllImport("bthprops.cpl")] static extern IntPtr BluetoothFindFirstRadio(ref int size, out IntPtr radio);
        [DllImport("bthprops.cpl")] static extern bool BluetoothFindNextRadio(IntPtr find, out IntPtr radio);
        [DllImport("bthprops.cpl")] static extern bool BluetoothFindRadioClose(IntPtr find);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool DeviceIoControl(IntPtr h, uint code, ref long data, int length, IntPtr output, int outputLength, out int returned, IntPtr ov);

        const uint DisconnectDevice = 0x41000C;

        // False when Bluetooth is missing or turned off.
        public static bool Present
        {
            get
            {
                int size = 4;
                IntPtr radio, find = BluetoothFindFirstRadio(ref size, out radio);
                if (find == IntPtr.Zero) return false;
                CloseHandle(radio);
                BluetoothFindRadioClose(find);
                return true;
            }
        }

        // The serial number of a wireless controller is its Bluetooth address.
        public static bool TurnOff(SafeFileHandle h)
        {
            var text = new char[64];
            long address;
            if (!Hid.HidD_GetSerialNumberString(h, text, text.Length * 2)) return false;
            var hex = new string(text).TrimEnd('\0').Replace(":", "").Replace("-", "");
            return hex.Length == 12 && long.TryParse(hex, System.Globalization.NumberStyles.AllowHexSpecifier, null, out address) && Disconnect(address);
        }

        public static bool Disconnect(long address)
        {
            int size = 4, ignored;
            IntPtr radio, find = BluetoothFindFirstRadio(ref size, out radio);
            if (find == IntPtr.Zero) return false;
            bool done = false;
            do
            {
                done |= DeviceIoControl(radio, DisconnectDevice, ref address, 8, IntPtr.Zero, 0, out ignored, IntPtr.Zero);
                CloseHandle(radio);
            }
            while (!done && BluetoothFindNextRadio(find, out radio));
            BluetoothFindRadioClose(find);
            return done;
        }
    }

    // Controllers that are not XInput ones: they get the slots after the four of XInput.
    sealed class HidPads : IDisposable
    {
        public const int FirstSlot = 4;
        const int ScanMs = 250, RetryMs = 2000, SettleMs = 1000;
        internal static bool AllowVirtual; // for the tests

        readonly object gate = new object();
        readonly Dictionary<string, int> refused = new Dictionary<string, int>();
        // The ways in that were there last time, when each one came, and what the unknown ones are.
        HashSet<string> last = new HashSet<string>();
        readonly Dictionary<string, int> met = new Dictionary<string, int>();
        readonly Dictionary<string, HidShape.Side> sides = new Dictionary<string, HidShape.Side>();
        bool scanned;
        // The buttons of a controller that a usual one doesn't have, with its slot.
        public event Action<int, ICollection<string>> Touched;
        volatile IHidPad[] open = new IHidPad[0], shown = new IHidPad[0];
        // Two Joy-Con for two players, instead of one controller.
        public volatile bool Apart;
        int scannedAt = Environment.TickCount - ScanMs;

        public void SetLight(int slot, Color? color) { var p = At(slot) as SonyPad; if (p != null) p.SetLight(color); }

        public void Feel(int slot, TriggerSettings l, TriggerSettings r)
        {
            var p = At(slot) as SonyPad;
            var now = l.Feel + " " + l.Force + " " + r.Feel + " " + r.Force;
            if (p == null || now == p.Feel) return;
            p.Feel = now;
            p.SetFeel(l.Feel == TriggerFeel.None ? null : SonyReport.Effect(l.Feel, l.Force), r.Feel == TriggerFeel.None ? null : SonyReport.Effect(r.Feel, r.Force));
        }

        public void Resist(int slot, byte[] left, byte[] right) { var p = At(slot) as SonyPad; if (p != null) p.SetGameFeel(left, right); }

        public bool TurnOff(int slot) { var p = At(slot); return p != null && p.TurnOff(); }
        public int RestingMs(int slot) { var p = At(slot); return p == null || !p.Bluetooth ? 0 : p.RestingMs; }

        public List<PadInfo> List()
        {
            lock (gate)
            {
                int now = Environment.TickCount;
                if (unchecked(now - scannedAt) >= ScanMs) { scannedAt = now; Scan(now); }
                shown = JoyPair.Join(open, Apart).ToArray();
            }
            return shown.Where(p => p.Connected).Select(p => new PadInfo { Slot = p.Slot, Vid = p.Vid, Pid = p.Pid, Wireless = p.Bluetooth, Battery = p.Battery, Charging = p.Charging, Poses = p is SonyPad && ((SonyPad)p).Poses, Devices = DevicesOf(p), Unit = DeviceTree.Unit(Hid.DeviceOf(p.Path)) }).Select(Describe).ToList();
        }

        PadInfo Describe(PadInfo info)
        {
            var p = At(info.Slot) as GenericPad;
            if (p == null) return info;
            info.Called = p.Name;
            info.Guessed = p.Guessed;
            info.IsJoystick = p.Parts != null && p.Parts.IsJoystick;
            info.SendsKeys = p.SendsKeys;
            info.Paddles = p.Paddles;
            return info;
        }

        public RawState RawOf(int slot) { var p = At(slot) as GenericPad; return p == null ? null : p.Raw; }
        public PadParts PartsOf(int slot) { var p = At(slot) as GenericPad; return p == null ? null : p.Parts; }
        public string LayoutOf(int slot) { var p = At(slot) as GenericPad; return p == null ? "" : p.Layout; }
        // The layouts have changed.
        public void Learn() { foreach (var p in open.OfType<GenericPad>()) p.Learn(); }

        static string[] DevicesOf(IHidPad p)
        {
            var pair = p as JoyPair;
            return (pair == null ? new[] { p.Path } : new[] { pair.Left.Path, pair.Right.Path }).Select(Hid.DeviceOf).ToArray();
        }

        public string[] UnitsOf(int slot)
        {
            var p = At(slot);
            var pair = p as JoyPair;
            return p == null ? new[] { "", "" } : new[] { CodeOf(p.Path), CodeOf(pair != null ? pair.Right.Path : p.Path) };
        }

        static string CodeOf(string path) { return DeviceTree.Code(DeviceTree.OwnNumber(DeviceTree.Unit(Hid.DeviceOf(path)))); }

        IHidPad At(int slot) { return shown.FirstOrDefault(p => p.Slot == slot); }
        public bool TryRead(int slot, out Pad pad) { var p = At(slot); if (p != null) return p.TryRead(out pad); pad = new Pad(); return false; }
        public byte[] Motion(int slot) { var p = At(slot); return p == null ? null : p.Motion; }
        public Beat BeatOf(int slot) { var p = At(slot); return p == null ? null : p.Beat; }
        public void Shake(int slot, byte large, byte small) { var p = At(slot); if (p != null) p.Shake(large, small); }

        void Scan(int now)
        {
            var paths = Hid.Paths();
            bool moved = !paths.SetEquals(last);
            if (moved)
            {
                foreach (var gone in met.Keys.Where(k => !paths.Contains(k)).ToList()) { met.Remove(gone); sides.Remove(gone); }
                foreach (var path in paths) if (!met.ContainsKey(path)) met[path] = scanned ? now : now - SettleMs;
                last = paths;
            }
            scanned = true;
            var kept = new List<IHidPad>();
            foreach (var p in open)
            {
                if (!p.Ended && paths.Contains(p.Path) && !(moved && p is GenericPad && InXInput(p.Path, paths))) { kept.Add(p); continue; }
                if (p.Ended) refused[p.Path] = now;
                p.Dispose();
            }
            foreach (var path in paths)
            {
                int vid, pid, when;
                if (kept.Any(p => p.Path == path) || !DeviceTree.TryId(path, out vid, out pid)) continue;
                bool other = !Models.IsReadHere(vid, pid);
                if (other && (unchecked(now - met[path]) < SettleMs || SideOf(path) != HidShape.Side.Pad)) continue;
                if (refused.TryGetValue(path, out when) && unchecked(now - when) < RetryMs) continue;
                if (!AllowVirtual && !DeviceTree.IsReal(Hid.DeviceOf(path))) continue; // the one made by this tool or another one
                int slot = FirstSlot;
                while (kept.Any(p => p.Slot == slot)) slot++;
                if (!other) { kept.Add(Open(path, vid, pid, slot)); continue; }
                if (InXInput(path, paths)) { refused[path] = now; continue; }
                var unit = DeviceTree.Unit(Hid.DeviceOf(path));
                var generic = new GenericPad(path, vid, pid, slot, paths.Where(o => o != path && Same(o, vid) && SideOf(o) == HidShape.Side.Keys && DeviceTree.Unit(Hid.DeviceOf(o)) == unit));
                generic.Touched += (at, held) => { var touched = Touched; if (touched != null) touched(at, held); };
                kept.Add(generic);
            }
            open = kept.ToArray();
        }

        HidShape.Side SideOf(string path)
        {
            HidShape.Side side;
            if (!sides.TryGetValue(path, out side)) sides[path] = side = IsXInput(path) ? HidShape.Side.Other : HidShape.SideOf(path);
            return side;
        }

        static bool IsXInput(string path) { return path.IndexOf("&ig_", StringComparison.OrdinalIgnoreCase) >= 0; }
        static bool Same(string path, int vid) { int v, p; return DeviceTree.TryId(path, out v, out p) && v == vid; }

        // Another side of the same device already comes through XInput.
        static bool InXInput(string path, IEnumerable<string> paths)
        {
            var unit = DeviceTree.Unit(Hid.DeviceOf(path));
            return paths.Any(o => IsXInput(o) && DeviceTree.Unit(Hid.DeviceOf(o)) == unit);
        }

        static IHidPad Open(string path, int vid, int pid, int slot)
        {
            if (vid == Models.Nintendo) return new SwitchPad(path, pid, slot, () => HidWire.Open(path));
            return vid == Models.Sony && pid == Models.DualShock3 ? new OldSonyPad(path, slot) : (IHidPad)new SonyPad(path, vid, pid, slot);
        }

        public void Dispose()
        {
            lock (gate)
            {
                foreach (var p in open) p.Dispose();
                open = shown = new IHidPad[0];
            }
        }
    }
}
