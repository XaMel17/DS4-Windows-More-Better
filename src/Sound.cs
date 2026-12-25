using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace MoreBetter
{
    // The sound of the game felt in the controller. Percentages.
    public class SoundSettings
    {
        public const int LeastPower = 20, MostPower = 200;

        public bool On;
        public int Power = 100;
        // How small a sound can be and still be felt.
        public int Small = 50;

        public bool IsDefault() { return !On && Power == 100 && Small == 50; }
        public void Repair() { Power = Math.Max(LeastPower, Math.Min(MostPower, Power)); Small = Math.Max(0, Math.Min(100, Small)); }

        // From a level between 0 and 1 to the strength of a motor. Below the first value, a motor doesn't turn at all.
        const double Hardest = .6, Easiest = .05, Turns = 24;
        public byte Motor(double level)
        {
            double from = Hardest - (Hardest - Easiest) * Small / 100, v = (level - from) / (1 - from);
            return v <= 0 ? (byte)0 : (byte)Math.Min(255, Turns + (255 - Turns) * Math.Pow(v, .8) * Power / 100);
        }
    }

    // Two levels from 0 to 1 out of a sound: Deep for what rumbles, Sharp for what bangs.
    public sealed class SoundSense
    {
        public const int Rate = 48000;
        const int Block = Rate / 100;
        const double BlockMs = 10, Bass = 90, Voice = 200, Least = .004, Usual = .1;

        public double Deep, Sharp;

        // Second order filter.
        sealed class Filter
        {
            readonly double b0, b1, b2, a1, a2;
            double x1, x2, y1, y2;
            public Filter(double hz, bool low)
            {
                double w = 2 * Math.PI * hz / Rate, c = Math.Cos(w), alpha = Math.Sin(w) / Math.Sqrt(2), a0 = 1 + alpha;
                b1 = (low ? 1 - c : -1 - c) / a0;
                b0 = b2 = (low ? 1 - c : 1 + c) / 2 / a0;
                a1 = -2 * c / a0;
                a2 = (1 - alpha) / a0;
            }
            public double Next(double x)
            {
                double y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = Math.Abs(y) < 1e-12 ? 0 : y;
                return y;
            }
        }

        readonly Filter still = new Filter(20, false), low = new Filter(Bass, true), lower = new Filter(Bass, true), high = new Filter(Voice, false);
        double deepest, highest, energy, loud = Usual, usual, usualDeep;
        int count;

        static double After(double ms, double lasts) { return Math.Exp(-ms / lasts); }

        public void Add(float[] sound, int frames, int channels)
        {
            for (int i = 0; i < frames; i++)
            {
                double v = 0;
                for (int c = 0; c < channels; c++) v += sound[i * channels + c];
                v /= channels;
                if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
                highest = Math.Max(highest, Math.Abs(v));
                deepest = Math.Max(deepest, Math.Abs(lower.Next(low.Next(still.Next(v)))));
                double h = high.Next(v);
                energy += h * h;
                if (++count == Block) Turn();
            }
        }

        void Turn()
        {
            // Compared to the loudest sound of the last minute: the volume of the PC, or a call that lowers it, changes nothing.
            loud = Math.Max(Math.Max(Least, highest), loud * After(BlockMs, 30000));
            double deep = Math.Min(1, deepest / (loud * .75)), strong = Math.Sqrt(energy / Block);
            // What lasts is felt less than what starts.
            usualDeep += (deep - usualDeep) * (1 - After(BlockMs, 1500));
            usual += (strong - usual) * (1 - After(BlockMs, 500));
            Deep = Math.Max(Math.Max(0, deep - .4 * usualDeep), Deep * After(BlockMs, 70));
            Sharp = Math.Max(Math.Min(1, Math.Max(0, strong - 1.5 * usual) / (loud * .5)), Sharp * After(BlockMs, 45));
            highest = deepest = energy = 0;
            count = 0;
        }

        public void Fade(double ms) { Deep *= After(ms, 70); Sharp *= After(ms, 45); }
    }

    public interface ISoundTap : IDisposable
    {
        // Waits a little for sound and gives it, false when there was none.
        bool Read(int ms, Action<float[], int, int> take);
        // Every sound of the PC: this version of Windows can't separate them.
        bool Whole { get; }
    }

    // What one program plays, as Windows gives it to those who ask. Nothing is done to the program itself.
    sealed class SoundTap : ISoundTap
    {
        [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAgileObject { }

        [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICompletion { void ActivateCompleted(IOperation operation); }

        [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOperation { void GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object made); }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IAudioClient
        {
            void Initialize(int share, uint flags, long buffer, long period, [In, MarshalAs(UnmanagedType.LPArray)] byte[] format, IntPtr session);
            void GetBufferSize(out int frames);
            void GetStreamLatency(out long latency);
            void GetCurrentPadding(out int frames);
            void IsFormatSupported(int share, IntPtr format, IntPtr closest);
            void GetMixFormat(out IntPtr format);
            void GetDevicePeriod(out long usual, out long least);
            void Start();
            void Stop();
            void Reset();
            void SetEventHandle(IntPtr handle);
            void GetService([In] ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICapture
        {
            void GetBuffer(out IntPtr data, out int frames, out int flags, out long at, out long clock);
            void ReleaseBuffer(int frames);
            void GetNextPacketSize(out int frames);
        }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices
        {
            void EnumAudioEndpoints(int flow, int states, out IntPtr all);
            void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { void Activate([In] ref Guid id, int context, IntPtr with, [MarshalAs(UnmanagedType.IUnknown)] out object made); }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class Devices { }

        [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int ActivateAudioInterfaceAsync(string path, [In] ref Guid id, IntPtr with, ICompletion done, out IOperation operation);

        sealed class Done : ICompletion, IAgileObject
        {
            public readonly ManualResetEvent Ready = new ManualResetEvent(false);
            public void ActivateCompleted(IOperation operation) { Ready.Set(); }
        }

        internal static readonly Guid ClientId = typeof(IAudioClient).GUID;
        const uint Loopback = 0x00020000, EventCallback = 0x00040000, Convert = 0x80000000, GoodRate = 0x08000000;
        const int Silent = 2, Channels = 2, ActivateMs = 3000;
        const long Buffer = 400000; // 40 ms

        readonly IAudioClient client;
        readonly ICapture capture;
        readonly AutoResetEvent fresh = new AutoResetEvent(false);
        float[] taken = new float[SoundSense.Rate / 10 * Channels];

        public bool Whole { get; private set; }

        public SoundTap(int process)
        {
            try { client = Of(process); }
            catch (Exception e)
            {
                // An older Windows.
                if (!(e is COMException || e is EntryPointNotFoundException || e is DllNotFoundException || e is ArgumentException || e is NotImplementedException || e is InvalidCastException)) throw;
                client = OfAll();
                Whole = true;
            }
            client.Initialize(0, Loopback | EventCallback | Convert | GoodRate, Buffer, 0, Format(), IntPtr.Zero);
            client.SetEventHandle(fresh.SafeWaitHandle.DangerousGetHandle());
            var id = typeof(ICapture).GUID;
            object service;
            client.GetService(ref id, out service);
            capture = (ICapture)service;
            client.Start();
        }

        // 32 bits, floating, two channels.
        internal static byte[] Format()
        {
            var f = new List<byte>();
            f.AddRange(BitConverter.GetBytes((short)3));
            f.AddRange(BitConverter.GetBytes((short)Channels));
            f.AddRange(BitConverter.GetBytes(SoundSense.Rate));
            f.AddRange(BitConverter.GetBytes(SoundSense.Rate * Channels * 4));
            f.AddRange(BitConverter.GetBytes((short)(Channels * 4)));
            f.AddRange(BitConverter.GetBytes((short)32));
            f.AddRange(BitConverter.GetBytes((short)0));
            return f.ToArray();
        }

        // The program and those it started.
        static IAudioClient Of(int process)
        {
            IntPtr asked = Marshal.AllocHGlobal(12), with = Marshal.AllocHGlobal(24);
            try
            {
                Marshal.WriteInt32(asked, 0, 1);
                Marshal.WriteInt32(asked, 4, process);
                Marshal.WriteInt32(asked, 8, 0);
                for (int i = 0; i < 24; i += 4) Marshal.WriteInt32(with, i, 0);
                Marshal.WriteInt16(with, 0, 65); // VT_BLOB
                Marshal.WriteInt32(with, 8, 12);
                Marshal.WriteIntPtr(with, 8 + IntPtr.Size, asked);
                var id = ClientId;
                var done = new Done();
                IOperation operation;
                Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", ref id, with, done, out operation));
                if (!done.Ready.WaitOne(ActivateMs)) throw new COMException("The sound of the program did not come in time");
                int result;
                object made;
                operation.GetActivateResult(out result, out made);
                Marshal.ThrowExceptionForHR(result);
                GC.KeepAlive(done);
                return (IAudioClient)made;
            }
            finally { Marshal.FreeHGlobal(with); Marshal.FreeHGlobal(asked); }
        }

        internal static IAudioClient OfAll()
        {
            IDevice device;
            ((IDevices)new Devices()).GetDefaultAudioEndpoint(0, 0, out device);
            var id = ClientId;
            object made;
            device.Activate(ref id, 23, IntPtr.Zero, out made);
            return (IAudioClient)made;
        }

        public bool Read(int ms, Action<float[], int, int> take)
        {
            if (!fresh.WaitOne(ms)) return false;
            bool any = false;
            int left;
            for (capture.GetNextPacketSize(out left); left > 0; capture.GetNextPacketSize(out left))
            {
                IntPtr data;
                int frames, flags;
                long at, clock;
                capture.GetBuffer(out data, out frames, out flags, out at, out clock);
                if (frames * Channels > taken.Length) taken = new float[frames * Channels];
                if ((flags & Silent) != 0) Array.Clear(taken, 0, frames * Channels); else Marshal.Copy(data, taken, 0, frames * Channels);
                capture.ReleaseBuffer(frames);
                take(taken, frames, Channels);
                any = true;
            }
            return any;
        }

        public void Dispose()
        {
            try { client.Stop(); } catch (COMException) { } // the device went away
            Marshal.ReleaseComObject(capture);
            Marshal.ReleaseComObject(client);
            fresh.Dispose();
        }
    }

    // Listens to the game in front while it is of use, and says how strong its sound is. Nothing is kept.
    public class GameSound : IDisposable
    {
        const int StayMs = 600, WaitMs = 20, AgainMs = 3000;

        public Func<int> Front = () => 0, Shell = MainWindow.ReadShell;
        public Func<int, ISoundTap> Open = id => new SoundTap(id);
        public int Own = Process.GetCurrentProcess().Id;

        readonly object gate = new object();
        Thread thread;
        volatile bool wanted, whole;
        volatile int heard;
        volatile float deep, sharp;
        volatile Exception failure;

        // The program that is listened to, 0 when there is none yet.
        public virtual int Heard { get { return heard; } }
        public virtual bool Whole { get { return whole; } }
        public virtual Exception Failure { get { return failure; } }
        public virtual double Deep { get { return deep; } }
        public virtual double Sharp { get { return sharp; } }

        public virtual bool Wanted
        {
            get { return wanted; }
            set
            {
                lock (gate)
                {
                    if (wanted == value) return;
                    wanted = value;
                    if (!value) { var old = thread; thread = null; if (old != null) old.Join(2000); return; }
                    thread = Work.Make("sound", Loop, ThreadPriority.AboveNormal);
                    thread.Start();
                }
            }
        }

        void Loop()
        {
            var clock = Stopwatch.StartNew();
            var sense = new SoundSense();
            ISoundTap tap = null;
            int seen = 0, target = 0;
            double since = 0, again = 0;
            Action<float[], int, int> take = sense.Add;
            try
            {
                while (wanted)
                {
                    double now = clock.Elapsed.TotalMilliseconds;
                    int front = Front();
                    if (front != seen) { seen = front; since = now; }
                    // In the window of the tool the game goes on, so that the settings can be tried.
                    bool here = front == Own, plays = front > 0 && !here && front != Shell();
                    if (plays && now >= again && (front != target && now - since >= StayMs || tap == null && front == target))
                    {
                        if (tap != null) tap.Dispose();
                        tap = null;
                        heard = target = front;
                        sense = new SoundSense();
                        take = sense.Add;
                        try { tap = Open(front); whole = tap.Whole; failure = null; }
                        catch (Exception e) { if (!Expected(e)) throw; failure = e; again = now + AgainMs; }
                    }
                    bool any = false;
                    if (tap == null) Thread.Sleep(WaitMs);
                    else
                    {
                        // The headphones were unplugged, or the game was closed.
                        try { any = tap.Read(WaitMs, take); }
                        catch (Exception e) { if (!Expected(e)) throw; Drop(ref tap); again = now + AgainMs; }
                    }
                    if (!any) sense.Fade(clock.Elapsed.TotalMilliseconds - now);
                    bool felt = here || front == target;
                    deep = felt ? (float)sense.Deep : 0;
                    sharp = felt ? (float)sense.Sharp : 0;
                }
            }
            finally
            {
                Drop(ref tap);
                deep = sharp = 0;
                heard = 0;
            }
        }

        static bool Expected(Exception e) { return e is COMException || e is Win32Exception || e is InvalidCastException || e is UnauthorizedAccessException || e is NotImplementedException || e is ArgumentException; }

        static void Drop(ref ISoundTap tap)
        {
            var old = tap;
            tap = null;
            if (old == null) return;
            try { old.Dispose(); } catch (COMException) { }
        }

        public void Dispose() { Wanted = false; }
    }
}
