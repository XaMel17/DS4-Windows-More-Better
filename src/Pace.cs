using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MoreBetter
{
    // The messages of one controller: how many it sends, and when the last one came.
    public sealed class Beat
    {
        const int Kept = 128;
        const double PauseMs = 50;
        readonly double[] waits = new double[Kept];
        double sum;
        int next, count;
        long last;
        double rate, best;

        // Set at each message, so that the loop doesn't wait for its next turn.
        internal readonly AutoResetEvent Fresh = new AutoResetEvent(false);
        public long At { get { return Interlocked.Read(ref last); } }
        // Per second, 0 while there are too few to tell. The best one is for a controller that only speaks when something changes.
        public double Rate { get { return rate; } }
        public double Best { get { return best; } }

        public void Note() { Note(Stopwatch.GetTimestamp()); }

        internal void Note(long now)
        {
            double ms = (now - last) * 1000.0 / Stopwatch.Frequency;
            Interlocked.Exchange(ref last, now);
            if (ms > PauseMs) { count = next = 0; sum = 0; }
            else
            {
                if (count == Kept) sum -= waits[next]; else count++;
                sum += waits[next] = ms;
                next = (next + 1) % Kept;
                if (count == Kept) { rate = Kept * 1000 / sum; best = Math.Max(best, rate); }
            }
            Fresh.Set();
        }

        public void Forget() { count = next = 0; sum = rate = best = 0; }
    }

    // The waits of the loop between two turns. Windows alone makes the shortest one last about 2 ms.
    sealed class Pace : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeWaitHandle CreateWaitableTimerExW(IntPtr security, string name, uint flags, uint access);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period, IntPtr done, IntPtr argument, bool resume);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessInformation(IntPtr process, int kind, uint[] information, int length);

        sealed class Timer : WaitHandle { public Timer(SafeWaitHandle h) { SafeWaitHandle = h; } }

        const uint HighResolution = 2, AllAccess = 0x1F0003;
        const long QuarterMs = 2500; // in tenths of a microsecond, about half a millisecond once Windows has rounded it
        const int StallMs = 20;

        // False: as before, for a little less work.
        public static volatile bool Fast = true;

        readonly Timer timer;
        readonly WaitHandle[] alone = new WaitHandle[1], both = new WaitHandle[2];

        public Pace()
        {
            var h = CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, AllAccess); // null before Windows 10 1803
            if (!h.IsInvalid) alone[0] = both[1] = timer = new Timer(h);
        }

        public void Wait(Beat beat)
        {
            long due = -QuarterMs;
            if (!Fast || timer == null || !SetWaitableTimer(timer.SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) { Thread.Sleep(1); return; }
            if (beat == null) { WaitHandle.WaitAny(alone, StallMs); return; }
            both[0] = beat.Fresh;
            WaitHandle.WaitAny(both, StallMs);
        }

        // Windows slows down the clock of a program whose window is hidden, which is the usual case during a game.
        public static void KeepClock()
        {
            const int powerThrottling = 4;
            const uint version = 1, speedAndClock = 1 | 4, never = 0;
            try { SetProcessInformation(Process.GetCurrentProcess().Handle, powerThrottling, new[] { version, speedAndClock, never }, 12); }
            catch (EntryPointNotFoundException) { }
        }

        public void Dispose() { if (timer != null) timer.Dispose(); }
    }

    // The time that the tool adds between the controller and the game, in milliseconds.
    sealed class Lateness
    {
        const double EveryMs = 500;
        double turns, squares, work, late, started = -1, previous;
        int count, heard;
        long seen;

        // Below 0 until it has run for half a second.
        public double Average = -1;

        // "message": when the one just read came, 0 when it is not known: at any moment between two turns.
        public void Turn(double start, double end, long message)
        {
            if (started < 0) { started = previous = start; return; }
            double wait = start - previous;
            previous = start;
            turns += wait;
            squares += wait * wait;
            work += end - start;
            count++;
            if (message != 0 && message != seen) { seen = message; late += (Stopwatch.GetTimestamp() - message) * 1000.0 / Stopwatch.Frequency; heard++; }
            if (start - started < EveryMs || turns <= 0) return;
            Average = heard > 0 ? late / heard : squares / (2 * turns) + work / count;
            started = start;
            turns = squares = work = late = 0;
            count = heard = 0;
        }
    }
}
