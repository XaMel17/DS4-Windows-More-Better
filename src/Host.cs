using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
        readonly object padGate = new object();
        IVirtualPad pad;
        bool padChanged;
        readonly Thread thread;
        readonly bool addOnly;
        volatile Engine engine;
        volatile Profile profile;
        volatile bool stop;
        volatile int slot = -1;
        volatile PadInfo current;
        // Slots used just before the virtual controller was made, and by other controllers when ours was unplugged.
        List<int> before;
        readonly HashSet<int> others = new HashSet<int>();
        double ownUntil = 10000, nextOwn;

        public int Slot { get { return slot; } }
        public PadInfo Current { get { return current; } }
        public int Reconnections { get { return reconnections; } }
        volatile int reconnections;
        internal void NoteReconnection() { reconnections++; }
        public Exception Failure { get; private set; }
        // While true the game receives nothing, until every button is released.
        public bool Muted { get { return muted; } set { muted = value; } }
        volatile bool muted;
        const int ScanMs = 200;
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
            pads.Own = -1;
            var seen = pads.List();
            current = pads.Choose(seen);
            slot = current != null ? current.Slot : -1;
            before = seen.Select(p => p.Slot).ToList();
            pad = createPad();
            pad.Rumble += Shake;
            thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "pad loop" };
            thread.Start();
        }

        public void SetProfile(Profile p)
        {
            engine = new Engine(p.Rules, engine);
            profile = p;
        }

        void Shake(byte large, byte small)
        {
            int s = slot, power = profile.Vibration;
            if (s >= 0 && !addOnly) pads.Rumble(s, (byte)(large * power / 100), (byte)(small * power / 100));
        }

        // The game changes controller, the real one is not touched.
        public void Replace(Func<IVirtualPad> create)
        {
            var seen = pads.List().Select(p => p.Slot).ToList();
            var next = create();
            next.Rumble += Shake;
            IVirtualPad old;
            lock (padGate)
            {
                old = pad;
                pad = next;
                before = seen;
                padChanged = true;
            }
            old.Rumble -= Shake;
            old.Dispose();
        }

        // A virtual Xbox controller takes a slot too: it must never be taken for a real one.
        void FindOwn(double now)
        {
            nextOwn = now + 100;
            List<int> known;
            lock (padGate) known = before;
            var mine = pads.List().FirstOrDefault(p => p.MayBeVirtual && p.Slot != slot && !known.Contains(p.Slot));
            if (mine == null) return;
            pads.Own = mine.Slot;
            ownUntil = 0;
        }

        bool Reconnect()
        {
            var seen = pads.List();
            others.RemoveWhere(s => seen.All(p => p.Slot != s));
            var next = pads.Choose(seen.Where(p => p.SameModel(current) || !others.Contains(p.Slot)));
            if (next == null) return false;
            current = next;
            slot = next.Slot;
            return true;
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
                        nextScan = now + ScanMs;
                        if (Reconnect()) { if (wasConnected) NoteReconnection(); wasConnected = true; }
                    }
                    if (slot >= 0 && !pads.TryRead(slot, out input))
                    {
                        slot = -1;
                        nextScan = now + ScanMs;
                        others.Clear();
                        others.UnionWith(pads.List().Select(p => p.Slot));
                    }
                    if (now < ownUntil && now >= nextOwn && pad.UsesSlot) FindOwn(now);
                    var signals = extras();
                    if (muted) waitRelease = true;
                    else if (waitRelease && signals.Count == 0 && input.Held().Count == 0) waitRelease = false;
                    var next = engine.Tick(now, waitRelease ? new Pad() : addOnly ? input : shaper.Shape(input, profile), waitRelease ? NoExtras : signals, addOnly);
                    if (waitRelease) next = new Pad();
                    lock (padGate)
                    {
                        if (padChanged) { pads.Own = -1; ownUntil = now + 10000; }
                        if (padChanged || !next.SameAs(last)) pad.Submit(next);
                        padChanged = false;
                    }
                    last = next;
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
            pads.Own = -1;
        }
    }
}
