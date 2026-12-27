using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;

namespace MoreBetter
{
    // What a GameSir controller tells about itself 62 times per second. The places come from the G7Bridge project.
    static class Telemetry
    {
        public const int Length = 60;
        const byte Kind = 0xE0;
        const int Gyro = 13, Accel = 19, Cable = 28, Level = 29, Buttons = 53;
        const double DegreesPerUnit = .07, UnitsPerDegree = 32768 / 2000.0;
        // The gyroscope is not mounted quite flat.
        static readonly double Cos = Math.Cos(8.1 * Math.PI / 180), Sin = Math.Sin(8.1 * Math.PI / 180);

        static readonly KeyValuePair<string, int>[] Names = new[]
        {
            Bit("L4", 3), Bit("R4", 4), Bit("L5", 8), Bit("R5", 9), Bit(Share, 1)
        };
        public const string Share = "Share", ShareSignal = "HID:SHARE";

        static KeyValuePair<string, int> Bit(string name, int place) { return new KeyValuePair<string, int>(name, place); }

        public static bool Is(byte[] m) { return m != null && m.Length == Length && m[0] == Kind; }

        // Turning speed and gravity in the units of a PS4 controller.
        public static double[] Movement(byte[] m)
        {
            var v = new double[6];
            for (int i = 0; i < 3; i++)
            {
                v[i] = BitConverter.ToInt16(m, Gyro + 2 * i) * DegreesPerUnit * UnitsPerDegree;
                v[3 + i] = BitConverter.ToInt16(m, Accel + 2 * i);
            }
            double y = v[1] * Cos + v[2] * Sin, z = v[2] * Cos - v[1] * Sin;
            v[1] = y;
            v[2] = z;
            return v;
        }

        public static HashSet<string> Pressed(byte[] m)
        {
            int bits = BitConverter.ToUInt16(m, Buttons);
            return new HashSet<string>(Names.Where(n => (bits >> n.Value & 1) != 0).Select(n => n.Key));
        }

        public static int Battery(byte[] m) { return Math.Min((int)m[Level], 100); }
        public static bool Charging(byte[] m) { return m[Cable] == 1; }
    }

    // The gyroscope of the G7 Pro without Nexus: wakes its Xbox mode, and gets its messages from the small service.
    public class DirectGyro : IDisposable
    {
        public enum Step { Off, Starting, Waiting, Live, Silent, NoService }

        // Product IDs in the usual modes, then in the Xbox modes that the wake-up brings.
        static readonly int[] Asleep = { 0x6700, 0x100A }, Awake = { 0x090B, 0x106B, 0x1003, 0x1004 };
        const double PeriodMs = 16, StepMs = 4, LostMs = 400;
        const int WakeAgainMs = 10000, PatienceMs = 40000, SteadyMs = 60000, ChangingMs = 15000, UnpluggedMs = 5000, Tries = 3;

        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")] static extern uint SetState(uint slot, ref uint motors);

        readonly object gate = new object();
        readonly Func<double> clock;
        double[] from = new double[6], to = new double[6];
        double heardAt = double.NegativeInfinity, madeAt = double.NegativeInfinity, wokenAt = double.NegativeInfinity, waitsSince, liveSince, seenAt;
        byte[] block;
        int number, tries;
        HashSet<string> down = new HashSet<string>();
        volatile bool linked, refused;
        Link link;

        // Rear buttons and Share, by name. Raised by the reading thread.
        public event Action<ICollection<string>> Held;

        public DirectGyro() { var watch = Stopwatch.StartNew(); clock = () => watch.Elapsed.TotalMilliseconds; }
        internal DirectGyro(Func<double> clock) { this.clock = clock; }

        public static bool Fits(PadInfo pad) { return pad != null && pad.IsGameSir && pad.UsesSlot && (Asleep.Contains(pad.Pid) || Awake.Contains(pad.Pid)); }

        public static bool InXboxMode(PadInfo pad) { return pad != null && pad.IsGameSir && pad.UsesSlot && Awake.Contains(pad.Pid); }

        public virtual bool Installed { get { return GyroSetup.Installed; } }
        // Adds or removes the service. Windows asks for an administrator.
        public virtual int Change(bool add) { return MouseSide.AsAdministrator(add ? GyroSetup.Add : GyroSetup.Remove); }
        public bool Live { get { lock (gate) return clock() - heardAt < LostMs; } }
        public int Battery { get; private set; }
        public bool Charging { get; private set; }

        public Step Now
        {
            get { return link == null ? Step.Off : Live ? Step.Live : refused ? Step.NoService : !linked ? Step.Starting : tries >= Tries && clock() - wokenAt > WakeAgainMs || clock() - waitsSince > PatienceMs ? Step.Silent : Step.Waiting; }
        }

        // The controller is about to come back in another mode.
        public bool Settling { get { var n = Now; return n == Step.Starting || n == Step.Waiting; } }

        // From time to time. Each wake-up disconnects the controller, so after a few failures it is left alone
        // until it is unplugged or the gyroscope is turned on again.
        public void Watch(PadInfo pad, bool wanted)
        {
            double now = clock();
            if (pad != null) seenAt = now;
            else if (now - seenAt > UnpluggedMs && now - wokenAt > ChangingMs) tries = 0;
            if (!wanted) { tries = 0; wokenAt = double.NegativeInfinity; }
            bool mine = wanted && Installed && (Fits(pad) || link != null && (pad == null || pad.IsVague));
            if (!mine)
            {
                if (link != null) { link.Dispose(); link = null; Forget(); }
                return;
            }
            bool live = Live;
            if (!live) liveSince = now;
            else if (now - liveSince > SteadyMs) tries = 0;
            if (link == null || live || pad == null || !linked) waitsSince = now;
            if (link == null) { refused = linked = false; link = new Link(this); }
            if (live || pad == null || !linked || !Fits(pad) || !Asleep.Contains(pad.Pid) || tries >= Tries || now - wokenAt < WakeAgainMs) return;
            wokenAt = now;
            tries++;
            Wake(pad.Slot);
        }

        void Forget()
        {
            lock (gate) { heardAt = double.NegativeInfinity; block = null; }
            linked = false;
            Hold(new HashSet<string>());
        }

        // What Nexus does when it opens: its name, two letters at a time, in place of a vibration.
        protected virtual void Wake(int slot)
        {
            ThreadPool.QueueUserWorkItem(ignored =>
            {
                const string name = "gamesirapp";
                for (int i = 0; i < name.Length; i += 2)
                {
                    if (i > 0) Say(slot, 0);
                    Say(slot, (uint)(name[i] << 8 | name[i + 1] << 24));
                }
                Thread.Sleep(600);
                Say(slot, 0); // if it wasn't understood, it is only a vibration to stop
            });
        }

        static void Say(int slot, uint motors) { SetState((uint)slot, ref motors); Thread.Sleep(20); }

        protected virtual Stream Connect()
        {
            using (var s = new ServiceController(GyroService.Id))
                if (s.Status == ServiceControllerStatus.Stopped)
                    try { s.Start(); }
                    catch (InvalidOperationException e) { if (!(e.InnerException is Win32Exception) || ((Win32Exception)e.InnerException).NativeErrorCode != 1056) throw; } // started meanwhile
            return Reach();
        }

        internal static Stream Reach()
        {
            var pipe = new NamedPipeClientStream(".", GyroService.PipeName, PipeDirection.In, PipeOptions.None, TokenImpersonationLevel.Anonymous);
            try { pipe.Connect(5000); return pipe; }
            catch { pipe.Dispose(); throw; }
        }

        internal void Take(byte[] m)
        {
            if (!Telemetry.Is(m)) return;
            var v = Telemetry.Movement(m);
            Battery = Telemetry.Battery(m);
            Charging = Telemetry.Charging(m);
            lock (gate)
            {
                double now = clock();
                from = now - heardAt < LostMs ? At(now) : v;
                to = v;
                heardAt = now;
            }
            Hold(Telemetry.Pressed(m));
        }

        void Hold(HashSet<string> names)
        {
            if (names.SetEquals(down)) return;
            down = names;
            if (Held != null) Held(names);
        }

        // Goes from one message to the next in a straight line, otherwise the aim would move in small steps.
        double[] At(double now)
        {
            double part = Math.Min(1, (now - heardAt) / PeriodMs);
            return from.Select((v, i) => v + (to[i] - v) * part).ToArray();
        }

        // Laid out like the report of a PS4 controller. The same array as before when nothing changed.
        public byte[] Block()
        {
            lock (gate)
            {
                double now = clock();
                if (now - heardAt >= LostMs) return block = null;
                if (block != null && now - madeAt < StepMs) return block;
                madeAt = now;
                return block = MotionBlock.Make(++number, now, At(now));
            }
        }

        public virtual void Dispose() { if (link != null) link.Dispose(); link = null; }

        sealed class Link : IDisposable
        {
            readonly DirectGyro gyro;
            volatile bool stop;

            public Link(DirectGyro gyro)
            {
                this.gyro = gyro;
                Work.Make("gyroscope", Loop, ThreadPriority.AboveNormal).Start();
            }

            void Loop()
            {
                while (!stop)
                {
                    try { using (var pipe = gyro.Connect()) Read(pipe); }
                    catch (Exception e)
                    {
                        if (!(e is IOException || e is System.TimeoutException || e is InvalidOperationException || e is UnauthorizedAccessException || e is Win32Exception)) throw;
                        if (!stop) gyro.refused = true;
                    }
                    if (stop) return;
                    gyro.linked = false;
                    Thread.Sleep(1000);
                }
            }

            void Read(Stream pipe)
            {
                var m = new byte[Telemetry.Length];
                int length = 0;
                while (!stop)
                {
                    int n = pipe.Read(m, length, m.Length - length);
                    if (n == 0 || stop) return;
                    gyro.refused = false;
                    gyro.linked = true;
                    length = (length + n) % m.Length;
                    if (length == 0 && !stop) gyro.Take(m);
                }
            }

            public void Dispose() { stop = true; }
        }
    }
}
