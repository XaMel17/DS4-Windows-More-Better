using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace G7ProTurbo
{
    // Real controller -> settings -> rules -> virtual controller, about once per millisecond.
    public sealed class Host : IDisposable
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        readonly Pads pads;
        readonly Func<ICollection<string>> extras;
        readonly IVirtualPad pad;
        readonly Thread thread;
        readonly bool addOnly;
        volatile Engine engine;
        volatile Profile profile;
        volatile bool stop;
        volatile int slot = -1;

        public int Slot { get { return slot; } }
        public int Reconnections { get { return reconnections; } }
        volatile int reconnections;
        internal void NoteReconnection() { reconnections++; }
        public Exception Failure { get; private set; }
        // While true the game receives nothing, until every button is released.
        public bool Muted { get { return muted; } set { muted = value; } }
        volatile bool muted;
        static readonly string[] NoExtras = new string[0];

        public bool IsActive(Rule rule) { return engine.IsActive(rule); }

        readonly HashSet<Btn> sent = new HashSet<Btn>();
        Pad output;

        public Pad Output { get { lock (sent) return output; } }

        public List<Btn> TakeSent()
        {
            lock (sent) { var list = new List<Btn>(sent); list.Sort(); sent.Clear(); return list; }
        }

        public Host(Profile profile, Pads pads, Func<ICollection<string>> extras, Func<IVirtualPad> createPad, bool addOnly = false)
        {
            this.profile = profile;
            this.addOnly = addOnly;
            engine = new Engine(profile.Rules);
            this.pads = pads;
            this.extras = extras;
            slot = pads.Find();
            pad = createPad();
            pad.Rumble += (large, small) =>
            {
                int s = slot, power = this.profile.Vibration;
                if (s >= 0 && !addOnly) pads.Rumble(s, (byte)(large * power / 100), (byte)(small * power / 100));
            };
            thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "pad loop" };
            thread.Start();
        }

        public void SetProfile(Profile p)
        {
            engine = new Engine(p.Rules, engine);
            profile = p;
        }

        void Loop()
        {
            timeBeginPeriod(1);
            try
            {
                var clock = Stopwatch.StartNew();
                Pad last = new Pad(), lastSeen = new Pad();
                var shaper = new Shaper();
                double nextScan = 0;
                bool wasConnected = slot >= 0, waitRelease = false;
                while (!stop)
                {
                    double now = clock.Elapsed.TotalMilliseconds;
                    var input = new Pad();
                    if (slot < 0 && now >= nextScan)
                    {
                        slot = pads.Find();
                        nextScan = now + 1000;
                        if (slot >= 0) { if (wasConnected) NoteReconnection(); wasConnected = true; }
                    }
                    if (slot >= 0 && !pads.TryRead(slot, out input)) { slot = -1; nextScan = now + 1000; }
                    var signals = extras();
                    if (muted) waitRelease = true;
                    else if (waitRelease && signals.Count == 0 && input.Held().Count == 0) waitRelease = false;
                    var next = engine.Tick(now, waitRelease ? new Pad() : addOnly ? input : shaper.Shape(input, profile), waitRelease ? NoExtras : signals, addOnly);
                    if (waitRelease) next = new Pad();
                    if (!next.SameAs(last))
                    {
                        pad.Submit(next);
                        last = next;
                    }
                    var seen = addOnly ? input.Plus(next) : next;
                    if (!seen.SameAs(lastSeen))
                    {
                        lastSeen = seen;
                        lock (sent) output = seen;
                    }
                    if (seen.Buttons != 0 || seen.LT != 0 || seen.RT != 0) lock (sent) sent.UnionWith(seen.Held());
                    Thread.Sleep(1);
                }
            }
            catch (Exception e) { Failure = e; }
            finally { timeEndPeriod(1); }
        }

        public void Dispose()
        {
            stop = true;
            thread.Join(2000);
            if (slot >= 0) pads.Rumble(slot, 0, 0);
            pad.Dispose();
        }
    }
}
