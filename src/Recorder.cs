using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace MoreBetter
{
    public sealed class Recorder : IDisposable
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        readonly Func<Pad> read;
        readonly Thread thread;
        readonly object gate = new object();
        readonly List<Step> steps = new List<Step>();
        List<Btn> held;
        Stopwatch clock;
        double changedAt;
        volatile bool stop;

        public bool Full { get { lock (gate) return steps.Count >= MacroText.MaxSteps; } }

        public Recorder(Func<Pad> read)
        {
            this.read = read;
            held = read().Held();
            thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "macro recorder" };
            thread.Start();
        }

        void Loop()
        {
            timeBeginPeriod(1);
            try { while (!stop) { Sample(read().Held()); Thread.Sleep(1); } }
            finally { timeEndPeriod(1); }
        }

        void Sample(List<Btn> now)
        {
            lock (gate)
            {
                if (now.SequenceEqual(held)) return;
                if (clock == null)
                {
                    // Buttons already down when recording started are not part of the macro.
                    if (now.Except(held).Any()) { clock = Stopwatch.StartNew(); changedAt = 0; }
                }
                else if (steps.Count < MacroText.MaxSteps)
                {
                    double t = clock.Elapsed.TotalMilliseconds;
                    steps.Add(new Step { Buttons = held, Ms = Math.Max(1, Math.Min(MacroText.MaxStepMs, (int)Math.Round(t - changedAt))) });
                    changedAt = t;
                }
                held = now;
            }
        }

        public List<Step> Snapshot()
        {
            lock (gate)
            {
                var list = steps.ToList();
                if (clock != null && held.Count > 0 && list.Count < MacroText.MaxSteps)
                    list.Add(new Step { Buttons = held, Ms = Math.Max(1, Math.Min(MacroText.MaxStepMs, (int)(clock.Elapsed.TotalMilliseconds - changedAt))) });
                return list;
            }
        }

        public List<Step> Finish()
        {
            Dispose();
            return MacroText.Clean(Snapshot());
        }

        public void Dispose()
        {
            stop = true;
            if (thread != Thread.CurrentThread) thread.Join(500);
        }
    }
}
