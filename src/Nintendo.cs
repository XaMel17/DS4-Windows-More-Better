using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // A controller that the tool reads by itself, without XInput.
    interface IHidPad : IDisposable
    {
        string Path { get; }
        int Slot { get; }
        int Vid { get; }
        int Pid { get; }
        bool Bluetooth { get; }
        bool Connected { get; }
        bool Ended { get; }
        int Battery { get; }
        bool Charging { get; }
        int RestingMs { get; }
        byte[] Motion { get; }
        Beat Beat { get; } // null when it only answers questions
        bool TryRead(out Pad now);
        void Shake(byte large, byte small);
        bool TurnOff();
    }

    // The messages of a device, so that the tests can play the device.
    interface IWire : IDisposable
    {
        bool Bluetooth { get; }
        int InputLength { get; }
        int OutputLength { get; }
        bool Read(byte[] report);
        bool Write(byte[] report);
        void Cancel();
        bool TurnOff();
    }

    // Reading and writing each have their own handle: on the same one, they would wait for each other.
    sealed class HidWire : IWire
    {
        readonly SafeFileHandle input, output;

        public bool Bluetooth { get; private set; }
        public int InputLength { get; private set; }
        public int OutputLength { get; private set; }

        public static HidWire Open(string path)
        {
            var wire = new HidWire(path);
            if (wire.InputLength >= SwitchReport.Length) return wire;
            wire.Dispose();
            return null;
        }

        HidWire(string path)
        {
            Bluetooth = path.IndexOf("VID&", StringComparison.OrdinalIgnoreCase) >= 0;
            input = Hid.Open(path, Hid.Read | Hid.Write);
            output = Hid.Open(path, Hid.Read | Hid.Write);
            IntPtr data;
            if (input.IsInvalid || output.IsInvalid || !Hid.HidD_GetPreparsedData(input, out data)) return;
            var caps = new ushort[32];
            Hid.HidP_GetCaps(data, caps);
            Hid.HidD_FreePreparsedData(data);
            if (caps[1] != 1 || caps[0] != 4 && caps[0] != 5) return;
            InputLength = caps[2];
            OutputLength = caps[3];
        }

        public bool Read(byte[] report) { int read; return Hid.ReadFile(input, report, report.Length, out read, IntPtr.Zero); }
        public bool Write(byte[] report) { int written; return Hid.WriteFile(output, report, report.Length, out written, IntPtr.Zero); }
        public void Cancel()
        {
            try { if (!input.IsClosed) Hid.CancelIoEx(input, IntPtr.Zero); }
            catch (ObjectDisposedException) { }
        }
        public bool TurnOff() { return Bluetooth && !input.IsClosed && BluetoothRadio.TurnOff(input); }
        public void Dispose() { input.Dispose(); output.Dispose(); }
    }

    enum SwitchSide { Pro, Left, Right }

    // What each controller says about its own sticks and movements when it leaves the factory.
    sealed class SwitchTuning
    {
        public struct Range
        {
            public int Low, Middle, High;
            public bool Fits { get { return Middle > 1000 && Middle < 3100 && Low > 400 && Low < 2200 && High > 400 && High < 2200; } }
            public short Of(int raw)
            {
                double v = raw >= Middle ? (raw - Middle) / (double)High : (raw - Middle) / (double)Low;
                return (short)Math.Round(Math.Max(-1, Math.Min(1, v)) * 32767);
            }
        }

        static readonly Range Usual = new Range { Low = 1400, Middle = 2048, High = 1400 };
        public Range LX = Usual, LY = Usual, RX = Usual, RY = Usual;
        // Units for one g and for one degree per second, and what a gyroscope at rest says.
        public readonly double[] PerG = { 4096, 4096, 4096 }, PerDegree = { 14.2842, 14.2842, 14.2842 }, Rest = new double[3];

        static int[] Pairs(byte[] d, int at) { return Enumerable.Range(0, 3).SelectMany(i => new[] { d[at + 3 * i] | (d[at + 3 * i + 1] & 15) << 8, d[at + 3 * i + 1] >> 4 | d[at + 3 * i + 2] << 4 }).ToArray(); }

        // Nine bytes. The left stick gives its highest values first, the right one its middle first.
        public void Stick(bool left, byte[] d, int at)
        {
            var v = Pairs(d, at);
            int high = left ? 0 : 4, middle = left ? 2 : 0, low = left ? 4 : 2;
            var x = new Range { High = v[high], Middle = v[middle], Low = v[low] };
            var y = new Range { High = v[high + 1], Middle = v[middle + 1], Low = v[low + 1] };
            if (!x.Fits || !y.Fits) return;
            if (left) { LX = x; LY = y; } else { RX = x; RY = y; }
        }

        // Twenty-four bytes: acceleration at rest and its scale, then the same for the gyroscope.
        public void Movement(byte[] d, int at)
        {
            Func<int, short> word = i => BitConverter.ToInt16(d, at + 2 * i);
            for (int i = 0; i < 3; i++)
            {
                double g = (word(3 + i) - word(i)) / 4.0, turn = (word(9 + i) - word(6 + i)) / 936.0;
                if (g > 2000 && g < 8000) PerG[i] = g;
                if (turn > 7 && turn < 28) { PerDegree[i] = turn; Rest[i] = word(6 + i); }
            }
        }
    }

    // Messages of the Nintendo Switch controllers. The facts come from SDL and from the notes of dekuNukem.
    static class SwitchReport
    {
        public const int Length = 49;
        public const byte Full = 0x30, Plain = 0x3F, Answer = 0x21, UsbAnswer = 0x81;

        struct Key { public int At, Bit; public Btn Button, Alone; }
        static Key K(int at, int bit, Btn button, Btn alone) { return new Key { At = at, Bit = bit, Button = button, Alone = alone }; }

        // By place and not by letter: the bottom button is A for the tool. The last column is a Joy-Con held sideways, on its own.
        static readonly Key[] RightKeys =
        {
            K(3, 0x01, Btn.X, Btn.Y), K(3, 0x02, Btn.Y, Btn.B), K(3, 0x04, Btn.A, Btn.X), K(3, 0x08, Btn.B, Btn.A), K(3, 0x10, Btn.RightSR, Btn.RB), K(3, 0x20, Btn.RightSL, Btn.LB),
            K(3, 0x40, Btn.RB, Btn.LT), K(3, 0x80, Btn.RT, Btn.RT), K(4, 0x02, Btn.Menu, Btn.Menu), K(4, 0x04, Btn.R3, Btn.L3), K(4, 0x10, Btn.Guide, Btn.Guide)
        };
        static readonly Key[] LeftKeys =
        {
            K(5, 0x01, Btn.Down, Btn.B), K(5, 0x02, Btn.Up, Btn.X), K(5, 0x04, Btn.Right, Btn.Y), K(5, 0x08, Btn.Left, Btn.A), K(5, 0x10, Btn.LeftSR, Btn.RB), K(5, 0x20, Btn.LeftSL, Btn.LB),
            K(5, 0x40, Btn.LB, Btn.LT), K(5, 0x80, Btn.LT, Btn.RT), K(4, 0x01, Btn.View, Btn.Menu), K(4, 0x08, Btn.L3, Btn.L3), K(4, 0x20, Btn.Capture, Btn.View)
        };

        static void Position(byte[] r, int at, SwitchTuning.Range a, SwitchTuning.Range b, out short x, out short y)
        {
            x = a.Of(r[at] | (r[at + 1] & 15) << 8);
            y = b.Of(r[at + 1] >> 4 | r[at + 2] << 4);
        }

        public static Pad Read(byte[] r, SwitchSide side, SwitchTuning t, bool alone)
        {
            var p = new Pad();
            alone &= side != SwitchSide.Pro;
            if (side != SwitchSide.Left) foreach (var k in RightKeys) if ((r[k.At] & k.Bit) != 0) p.Set(alone ? k.Alone : k.Button, true);
            if (side != SwitchSide.Right) foreach (var k in LeftKeys) if ((r[k.At] & k.Bit) != 0) p.Set(alone ? k.Alone : k.Button, true);
            if (side != SwitchSide.Right) Position(r, 6, t.LX, t.LY, out p.LX, out p.LY);
            if (side != SwitchSide.Left) Position(r, 9, t.RX, t.RY, out p.RX, out p.RY);
            if (!alone) return p;
            // The rail is up: the left one was turned to the left, the right one to the right.
            short x = side == SwitchSide.Left ? p.LX : p.RX, y = side == SwitchSide.Left ? p.LY : p.RY;
            p.LX = side == SwitchSide.Left ? (short)-y : y;
            p.LY = side == SwitchSide.Left ? x : (short)-x;
            p.RX = p.RY = 0;
            return p;
        }

        // Gyroscope and accelerometer, written like a PS4 controller does.
        public static byte[] Motion(byte[] r, SwitchSide side, SwitchTuning t, bool alone, long microseconds)
        {
            const double UnitsPerG = 8192, UnitsPerDegree = 32768 / 2000.0;
            var turn = new double[3];
            var weight = new double[3];
            for (int i = 0; i < 3; i++) for (int sample = 0; sample < 3; sample++)
            {
                int at = 13 + 12 * sample + 2 * i;
                weight[i] += BitConverter.ToInt16(r, at) / t.PerG[i] / 3;
                turn[i] += (BitConverter.ToInt16(r, at + 6) - t.Rest[i]) / t.PerDegree[i] / 3;
            }
            var m = new byte[SonyReport.MotionLength];
            BitConverter.GetBytes((ushort)(microseconds * 3 / 16)).CopyTo(m, 9);
            Put(m, 12, Straight(turn, side, alone), UnitsPerDegree);
            Put(m, 18, Straight(weight, side, alone), UnitsPerG);
            m[29] = 0x1B;
            m[34] = m[38] = 0x80; // no finger
            return m;
        }

        static void Put(byte[] m, int at, double[] v, double scale)
        {
            for (int i = 0; i < 3; i++) BitConverter.GetBytes((short)Math.Max(-32767, Math.Min(32767, Math.Round(v[i] * scale)))).CopyTo(m, at + 2 * i);
        }

        // Right, up and towards the player, whatever the way the controller is held.
        static double[] Straight(double[] v, SwitchSide side, bool alone)
        {
            double x = -v[1], y = v[2], z = -v[0];
            if (side == SwitchSide.Right) { x = -x; y = -y; }
            if (!alone || side == SwitchSide.Pro) return new[] { x, y, z };
            return side == SwitchSide.Left ? new[] { z, y, -x } : new[] { -z, y, x };
        }

        public static int Battery(byte[] r, out bool charging)
        {
            charging = (r[2] & 0x10) != 0;
            return Math.Min(100, (r[2] >> 5) * 25);
        }

        // Two vibrators, each with a low and a high note. At rest they still get a message.
        static readonly byte[] Quiet = { 0, 1, 0x40, 0x40 };

        static int Loud(byte force)
        {
            double a = force / 255.0;
            if (force == 0) return 0;
            if (a < .23) return Math.Max(1, (int)Math.Round(a / .23 * 32));
            return Math.Min(100, (int)Math.Round(Math.Log(a * 1000, 2) * 32 - 219));
        }

        public static byte[] Rumble(byte large, byte small)
        {
            var one = Quiet;
            if (large != 0 || small != 0)
            {
                int low = Loud(large), high = Loud(small);
                one = new byte[] { 0x74, (byte)(high * 2), (byte)(0x3D | (low % 2 == 1 ? 0x80 : 0)), (byte)(0x40 + low / 2) };
            }
            return one.Concat(one).ToArray();
        }

        public static byte[] Shake(int length, int counter, byte[] rumble)
        {
            var r = new byte[Math.Max(length, 10)];
            r[0] = 0x10;
            r[1] = (byte)(counter & 15);
            rumble.CopyTo(r, 2);
            return r;
        }

        public static byte[] Ask(int length, int counter, byte[] rumble, byte what, params byte[] data)
        {
            var r = Shake(Math.Max(length, 11 + data.Length), counter, rumble);
            r[0] = 1;
            r[10] = what;
            data.CopyTo(r, 11);
            return r;
        }

        public static byte[] Usb(int length, byte what)
        {
            var r = new byte[Math.Max(length, 2)];
            r[0] = 0x80;
            r[1] = what;
            return r;
        }
    }

    // One Nintendo device: a Pro controller, or one of the two Joy-Con.
    sealed class SwitchPad : IHidPad
    {
        const int AnswerMs = 120, Tries = 6, KeepMs = 45, IdleMs = 500, SilenceMs = 3000, LostMs = 1500;
        const byte Kind = 2, Mode = 3, Memory = 0x10, Lights = 0x30, Sensors = 0x40, Vibration = 0x48;
        const int FactorySticks = 0x603D, UserSticks = 0x8010, FactoryMovement = 0x6020, UserMovement = 0x8026;

        public string Path { get; private set; }
        public int Slot { get; private set; }
        public int Vid { get { return Models.Nintendo; } }
        public int Pid { get; private set; }
        public bool Bluetooth { get; private set; }
        public bool Ended { get { return ended; } }
        public int Battery { get { return battery; } }
        public bool Charging { get { return charging; } }
        public int RestingMs { get { return unchecked(Environment.TickCount - activeAt); } }
        public SwitchSide Side { get; private set; }
        // Held sideways, not with the other one.
        public volatile bool Alone = true;
        internal SwitchPad Partner; // the other half, for as long as both are there

        readonly Func<IWire> open;
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false), answered = new AutoResetEvent(false);
        readonly Thread reader, writer;
        readonly SwitchTuning tuning = new SwitchTuning();
        volatile IWire wire;
        volatile bool stop, ended, ready, charging;
        volatile int heardAt, battery = -1, activeAt = Environment.TickCount;
        byte[] answer, motion;
        Pad pad;
        byte large, small;
        byte player = 1;
        int counter;

        public SwitchPad(string path, int pid, int slot, Func<IWire> open)
        {
            Path = path; Pid = pid; Slot = slot;
            this.open = open;
            Side = pid == Models.LeftJoyCon ? SwitchSide.Left : pid == Models.RightJoyCon ? SwitchSide.Right : SwitchSide.Pro;
            writer = Work.Make("switch write", Talk);
            reader = Work.Make("switch read", Listen, ThreadPriority.AboveNormal);
            reader.Start();
        }

        public bool Connected { get { return ready && !ended && unchecked(Environment.TickCount - heardAt) < SilenceMs; } }
        public byte[] Motion { get { lock (gate) return motion; } }
        readonly Beat beat = new Beat();
        public Beat Beat { get { return beat; } }

        public bool TryRead(out Pad now)
        {
            bool ok = Connected;
            lock (gate) now = ok ? pad : new Pad();
            return ok;
        }

        public void Shake(byte newLarge, byte newSmall)
        {
            lock (gate) { if (large == newLarge && small == newSmall) return; large = newLarge; small = newSmall; }
            wake.Set();
        }

        // The little green lights: one for the first player, two for the second one.
        public void SetPlayer(int number)
        {
            var lights = (byte)((1 << Math.Max(1, Math.Min(4, number))) - 1);
            lock (gate) { if (player == lights) return; player = lights; }
            wake.Set();
        }

        public bool TurnOff() { var w = wire; return w != null && w.TurnOff(); }

        void Listen()
        {
            IWire w = null;
            try
            {
                w = open();
                if (w == null) return;
                Bluetooth = w.Bluetooth;
                wire = w;
                writer.Start();
                var report = new byte[w.InputLength];
                while (!stop && w.Read(report))
                {
                    if (report[0] == SwitchReport.Answer || report[0] == SwitchReport.UsbAnswer)
                    {
                        lock (gate) answer = (byte[])report.Clone();
                        answered.Set();
                    }
                    if (report[0] != SwitchReport.Full) continue;
                    Take(report);
                }
            }
            finally
            {
                ended = true;
                wake.Set();
                answered.Set();
                if (writer.IsAlive) writer.Join(1000);
                if (w != null) w.Dispose();
            }
        }

        void Take(byte[] report)
        {
            bool cable;
            var now = SwitchReport.Read(report, Side, tuning, Alone);
            var moves = SwitchReport.Motion(report, Side, tuning, Alone, Stopwatch.GetTimestamp() * 1000000 / Stopwatch.Frequency);
            lock (gate)
            {
                if (SonyPad.Moved(now, pad)) activeAt = Environment.TickCount;
                pad = now;
                motion = moves;
            }
            battery = SwitchReport.Battery(report, out cable);
            charging = cable;
            heardAt = Environment.TickCount;
            beat.Note();
        }

        void Talk()
        {
            try
            {
                var w = wire;
                if (!Prepare(w)) { w.Cancel(); stop = true; return; }
                heardAt = Environment.TickCount;
                ready = true;
                byte lastLarge = 0, lastSmall = 0, lastPlayer;
                lock (gate) lastPlayer = player;
                int askedAt = Environment.TickCount;
                while (!stop && !ended)
                {
                    wake.WaitOne(lastLarge + lastSmall > 0 ? KeepMs : IdleMs);
                    byte l, s, lights;
                    lock (gate) { l = large; s = small; lights = player; }
                    // A vibration dies out by itself, so it is said again while it lasts.
                    if (l + s > 0 || lastLarge + lastSmall > 0) w.Write(SwitchReport.Shake(w.OutputLength, counter++, SwitchReport.Rumble(l, s)));
                    lastLarge = l; lastSmall = s;
                    if (lights != lastPlayer) { Ask(w, 1, Lights, lights); lastPlayer = lights; }
                    int now = Environment.TickCount;
                    if (unchecked(now - heardAt) > LostMs && unchecked(now - askedAt) > LostMs) { askedAt = now; Ask(w, 1, Mode, SwitchReport.Full); }
                    Thread.Sleep(Math.Min(30, KeepMs));
                }
                w.Write(SwitchReport.Shake(w.OutputLength, counter++, SwitchReport.Rumble(0, 0)));
                // The way it speaks to Windows when nobody asks anything.
                if (!ended) w.Write(SwitchReport.Ask(w.OutputLength, counter++, SwitchReport.Rumble(0, 0), Mode, SwitchReport.Plain));
            }
            catch (ObjectDisposedException) { }
        }

        // On the cable, the controller first has to be told to talk to a PC.
        bool Prepare(IWire w)
        {
            if (!w.Bluetooth)
            {
                if (!Usb(w, 2)) return false;
                Usb(w, 3);
                Usb(w, 2);
                w.Write(SwitchReport.Usb(w.OutputLength, 4));
            }
            var kind = Ask(w, Tries, Kind);
            if (kind == null) return false;
            // The charging grip has the same number for both of its Joy-Con.
            if (Pid == Models.JoyCons) { Side = kind[17] == 1 ? SwitchSide.Left : SwitchSide.Right; Pid = Side == SwitchSide.Left ? Models.LeftJoyCon : Models.RightJoyCon; }
            var d = Recall(w, FactorySticks, 18);
            if (d != null) { tuning.Stick(true, d, 20); tuning.Stick(false, d, 29); }
            d = Recall(w, UserSticks, 22);
            if (d != null && Changed(d, 20)) tuning.Stick(true, d, 22);
            if (d != null && Changed(d, 31)) tuning.Stick(false, d, 33);
            d = Recall(w, FactoryMovement, 24);
            if (d != null) tuning.Movement(d, 20);
            d = Recall(w, UserMovement, 26);
            if (d != null && Changed(d, 20)) tuning.Movement(d, 22);
            Ask(w, Tries, Sensors, 1);
            Ask(w, Tries, Vibration, 1);
            byte lights;
            lock (gate) lights = player;
            Ask(w, Tries, Lights, lights);
            return Ask(w, Tries, Mode, SwitchReport.Full) != null;
        }

        // Written by the console when its owner has calibrated the controller again.
        static bool Changed(byte[] d, int at) { return d[at] == 0xB2 && d[at + 1] == 0xA1; }

        byte[] Wait(Func<byte[], bool> right)
        {
            int until = Environment.TickCount + AnswerMs;
            while (!stop && !ended)
            {
                int left = unchecked(until - Environment.TickCount);
                if (left <= 0 || !answered.WaitOne(left)) return null;
                lock (gate) if (answer != null && right(answer)) return answer;
            }
            return null;
        }

        bool Usb(IWire w, byte what)
        {
            for (int i = 0; i < Tries && !stop && !ended; i++)
            {
                w.Write(SwitchReport.Usb(w.OutputLength, what));
                if (Wait(a => a[0] == SwitchReport.UsbAnswer && a[1] == what) != null) return true;
            }
            return false;
        }

        byte[] Ask(IWire w, int tries, byte what, params byte[] data) { return Ask(w, tries, a => true, what, data); }

        byte[] Ask(IWire w, int tries, Func<byte[], bool> right, byte what, params byte[] data)
        {
            for (int i = 0; i < tries && !stop && !ended; i++)
            {
                w.Write(SwitchReport.Ask(w.OutputLength, counter++, SwitchReport.Rumble(0, 0), what, data));
                var a = Wait(x => x[0] == SwitchReport.Answer && x[14] == what && right(x));
                if (a != null) return a;
            }
            return null;
        }

        // Only reads. The answer repeats the address, then the length, then the bytes from 20 on.
        byte[] Recall(IWire w, int address, byte length)
        {
            var where = BitConverter.GetBytes(address);
            return Ask(w, Tries, a => BitConverter.ToInt32(a, 15) == address && a[19] == length, Memory, where[0], where[1], where[2], where[3], length);
        }

        public void Dispose()
        {
            stop = true;
            wake.Set();
            answered.Set();
            if (writer.IsAlive) writer.Join(500);
            for (int i = 0; i < 20 && !ended; i++)
            {
                var w = wire;
                if (w != null) w.Cancel();
                reader.Join(25);
            }
        }
    }

    // Two Joy-Con that play as one controller.
    sealed class JoyPair : IHidPad
    {
        public readonly SwitchPad Left, Right;
        public JoyPair(SwitchPad left, SwitchPad right) { Left = left; Right = right; }

        public string Path { get { return Left.Path; } }
        public int Slot { get { return Math.Min(Left.Slot, Right.Slot); } }
        public int Vid { get { return Models.Nintendo; } }
        public int Pid { get { return Models.JoyCons; } }
        public bool Bluetooth { get { return Left.Bluetooth && Right.Bluetooth; } }
        public bool Connected { get { return Left.Connected && Right.Connected; } }
        public bool Ended { get { return Left.Ended || Right.Ended; } }
        public int Battery { get { return Math.Min(Left.Battery, Right.Battery); } }
        public bool Charging { get { return Left.Charging && Right.Charging; } }
        public int RestingMs { get { return Math.Min(Left.RestingMs, Right.RestingMs); } }
        public byte[] Motion { get { return Right.Motion; } }
        public Beat Beat { get { return Right.Beat; } }

        public bool TryRead(out Pad now)
        {
            Pad l, r;
            bool ok = Left.TryRead(out l) & Right.TryRead(out r);
            now = new Pad();
            if (!ok) return false;
            now = new Pad { Buttons = (ushort)(l.Buttons | r.Buttons), More = l.More | r.More, LT = l.LT, RT = r.RT, LX = l.LX, LY = l.LY, RX = r.RX, RY = r.RY };
            return true;
        }

        public void Shake(byte large, byte small) { Left.Shake(large, small); Right.Shake(large, small); }
        public bool TurnOff() { return Left.TurnOff() | Right.TurnOff(); }
        public void Dispose() { Left.Dispose(); Right.Dispose(); }

        // The first left one goes with the first right one, and so on. Two that play together stay together.
        public static List<IHidPad> Join(IEnumerable<IHidPad> all, bool apart)
        {
            var shown = all.ToList();
            var free = all.OfType<SwitchPad>().Where(p => p.Connected && p.Side != SwitchSide.Pro).OrderBy(p => p.Slot).ToList();
            foreach (var p in free) if (apart || !free.Contains(p.Partner) || p.Partner.Partner != p) p.Partner = null;
            var right = free.Where(p => p.Side == SwitchSide.Right && p.Partner == null).ToList();
            foreach (var l in free.Where(p => p.Side == SwitchSide.Left))
            {
                if (l.Partner == null && !apart && right.Count > 0) { l.Partner = right[0]; right[0].Partner = l; right.RemoveAt(0); }
                if (l.Partner == null) continue;
                shown.Remove(l);
                shown.Remove(l.Partner);
                shown.Add(new JoyPair(l, l.Partner));
            }
            foreach (var p in free) p.Alone = p.Partner == null;
            var order = shown.OrderBy(p => p.Slot).ToList();
            for (int i = 0; i < order.Count; i++)
            {
                var one = order[i] as SwitchPad;
                var two = order[i] as JoyPair;
                if (one != null) one.SetPlayer(i + 1);
                if (two != null) { two.Left.SetPlayer(i + 1); two.Right.SetPlayer(i + 1); }
            }
            return shown;
        }
    }

    // A PS3 controller given by the DsHidMini driver in its SXS mode: it only answers when asked.
    sealed class OldSonyPad : IHidPad
    {
        const int EveryMs = 4, Tries = 25;
        static readonly int[] Levels = { 0, 10, 25, 50, 75, 100 };
        // Bits of the two bytes of buttons, from Select on.
        static readonly Btn?[] Keys = { Btn.View, Btn.L3, Btn.R3, Btn.Menu, Btn.Up, Btn.Right, Btn.Down, Btn.Left, null, null, Btn.LB, Btn.RB, Btn.Y, Btn.B, Btn.A, Btn.X, Btn.Guide };

        public string Path { get; private set; }
        public int Slot { get; private set; }
        public int Vid { get { return Models.Sony; } }
        public int Pid { get { return Models.DualShock3; } }
        public bool Bluetooth { get { return false; } }
        public bool Connected { get { return ready && !ended; } }
        public bool Ended { get { return ended; } }
        public int Battery { get { return battery; } }
        public bool Charging { get { return charging; } }
        public int RestingMs { get { return 0; } }
        public byte[] Motion { get { return null; } }
        public Beat Beat { get { return null; } }
        public bool TurnOff() { return false; }

        readonly object gate = new object();
        readonly Thread loop;
        volatile bool stop, ended, ready, charging;
        volatile int battery = -1;
        Pad pad;
        byte large, small;

        public OldSonyPad(string path, int slot)
        {
            Path = path; Slot = slot;
            loop = Work.Make("ps3", Loop, ThreadPriority.AboveNormal);
            loop.Start();
        }

        // "r" starts with the report number, then the block of the controller.
        internal static Pad Read(byte[] r)
        {
            var p = new Pad();
            int held = r[3] | r[4] << 8 | r[5] << 16;
            for (int i = 0; i < Keys.Length; i++) if (Keys[i].HasValue && (held & 1 << i) != 0) p.Set(Keys[i].Value, true);
            p.LX = SonyReport.Side(r[7]); p.LY = SonyReport.Height(r[8]);
            p.RX = SonyReport.Side(r[9]); p.RY = SonyReport.Height(r[10]);
            p.LT = (held & 0x100) != 0 ? r[19] : (byte)0;
            p.RT = (held & 0x200) != 0 ? r[20] : (byte)0;
            return p;
        }

        internal static int LevelOf(byte v, out bool charging)
        {
            charging = v == 0xEE;
            return v == 0xEF ? 100 : v < Levels.Length ? Levels[v] : -1;
        }

        internal static byte[] Write(int length, byte large, byte small)
        {
            var r = new byte[Math.Max(length, 34)];
            r[1] = 2;
            r[5] = r[7] = 0xFF;
            r[6] = (byte)(small > 0 ? 1 : 0);
            r[8] = large;
            r[13] = 2; // first light
            for (int i = 14; i < 34; i += 5) { r[i] = r[i + 1] = r[i + 4] = 0xFF; r[i + 2] = 0x10; }
            return r;
        }

        public bool TryRead(out Pad now) { bool ok = Connected; lock (gate) now = ok ? pad : new Pad(); return ok; }
        public void Shake(byte newLarge, byte newSmall) { lock (gate) { large = newLarge; small = newSmall; } }

        void Loop()
        {
            try
            {
                using (var h = Hid.Open(Path, Hid.Read | Hid.Write))
                {
                    IntPtr data;
                    if (h.IsInvalid || !Hid.HidD_GetPreparsedData(h, out data)) return;
                    var caps = new ushort[32];
                    Hid.HidP_GetCaps(data, caps);
                    Hid.HidD_FreePreparsedData(data);
                    if (caps[4] < 32) return;
                    var block = new byte[caps[4]];
                    byte lastLarge = 0, lastSmall = 0;
                    for (int missed = 0; missed < Tries; Thread.Sleep(EveryMs))
                    {
                        byte l, s;
                        lock (gate) { l = stop ? (byte)0 : large; s = stop ? (byte)0 : small; }
                        if (l != lastLarge || s != lastSmall) { int written; var r = Write(caps[3], l, s); Hid.WriteFile(h, r, r.Length, out written, IntPtr.Zero); lastLarge = l; lastSmall = s; }
                        if (stop) return;
                        block[0] = 0;
                        if (!Hid.HidD_GetFeature(h, block, block.Length)) { missed++; continue; }
                        missed = 0;
                        bool cable;
                        int level = LevelOf(block[31], out cable);
                        lock (gate) pad = Read(block);
                        battery = level;
                        charging = cable;
                        ready = true;
                    }
                }
            }
            finally { ended = true; }
        }

        public void Dispose() { stop = true; loop.Join(500); }
    }
}
