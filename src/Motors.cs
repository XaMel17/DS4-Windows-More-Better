using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // The four motors of a controller: those of the two triggers and of the two grips.
    public interface IMotors : IDisposable
    {
        void Set(PadInfo pad, byte left, byte right, byte large, byte small);
        // Why Windows doesn't take the last order, 0 when it does.
        int Error { get; }
    }

    // XInput only knows the motors of the grips. The driver below it takes the same message with two more values, those of the triggers.
    public sealed class TriggerMotors : IMotors
    {
        // What the user answered for a controller: Windows can't tell whether these motors exist.
        public const string Felt = "yes", None = "no";
        const int RetryMs = 1000;

        readonly Func<PadInfo, IMotorLine> open;
        readonly AutoResetEvent ordered = new AutoResetEvent(false);
        readonly object gate = new object();
        readonly Thread work;
        PadInfo pad;
        byte[] order;
        volatile bool stop;
        volatile int error;

        public int Error { get { return error; } }

        public TriggerMotors() : this(p => new DriverLine(p)) { }

        internal TriggerMotors(Func<PadInfo, IMotorLine> open)
        {
            this.open = open;
            work = Work.Make("triggers", Loop, ThreadPriority.AboveNormal);
            work.Start();
        }

        // Only controllers made for an Xbox One or later can have them.
        public static bool MayFit(PadInfo p) { return p != null && p.UsesSlot && !p.IsKeys && !(p.Vid == Models.Microsoft && Models.Is360(p.Pid)); }

        public void Set(PadInfo pad, byte left, byte right, byte large, byte small)
        {
            lock (gate) { this.pad = pad; order = DriverLine.Write(left, right, large, small); }
            ordered.Set();
        }

        void Loop()
        {
            IMotorLine line = null;
            try
            {
                while (true)
                {
                    ordered.WaitOne(error == 0 ? Timeout.Infinite : RetryMs);
                    bool last = stop;
                    PadInfo to;
                    byte[] now;
                    lock (gate) { to = pad; now = last ? DriverLine.Write(0, 0, 0, 0) : order; }
                    if (last && line == null) return;
                    try
                    {
                        if (line == null) line = open(to);
                        line.Send(now);
                        error = 0;
                    }
                    catch (Win32Exception e)
                    {
                        error = e.NativeErrorCode;
                        if (line != null) line.Dispose();
                        line = null;
                    }
                    if (last) return;
                }
            }
            finally { if (line != null) line.Dispose(); }
        }

        public void Dispose()
        {
            if (stop) return;
            stop = true;
            ordered.Set();
            if (Thread.CurrentThread != work) work.Join(1500);
        }
    }

    interface IMotorLine : IDisposable { void Send(byte[] order); }

    sealed class DriverLine : IMotorLine
    {
        const uint SetMotors = 0x8000A010;
        const byte Vibration = 2;
        const int Gone = 1167, Unknown = 31;
        readonly SafeFileHandle handle;

        public DriverLine(PadInfo pad)
        {
            var path = pad.Devices.SelectMany(d => Hid.Paths(Places.Kind, d)).FirstOrDefault();
            if (path == null) throw new Win32Exception(Gone);
            handle = Hid.Open(path, Hid.Read | Hid.Write);
            if (handle.IsInvalid) Fail();
        }

        static void Fail() { int code = Marshal.GetLastWin32Error(); throw new Win32Exception(code == 0 ? Unknown : code); }

        // The controller of this device, its light, the two grips, what changes, the version of the message, the two triggers.
        internal static byte[] Write(byte left, byte right, byte large, byte small) { return new byte[] { 0, 0, large, small, Vibration, 1, 1, left, right }; }

        public void Send(byte[] order)
        {
            int n;
            if (!Places.DeviceIoControl(handle, SetMotors, order, order.Length, null, 0, out n, IntPtr.Zero)) Fail();
        }

        public void Dispose() { handle.Dispose(); }
    }
}
