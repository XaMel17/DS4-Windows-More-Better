using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace MoreBetter
{
    // Real controller -> settings -> rules -> virtual controller, about once per millisecond.
    public sealed class Host : IDisposable
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        readonly Pads pads;
        // Several can run together, each with its controller. Alone, it takes any that is plugged in.
        readonly bool tied;
        readonly int port; // of the motion server
        readonly object seat = new object();
        int mine = -1; // slot of the virtual controller
        readonly Func<ICollection<string>> extras;
        readonly object padGate = new object();
        IVirtualPad pad;
        bool padChanged;
        readonly Thread thread;
        readonly bool addOnly;
        readonly Hands hands;
        readonly Senses senses = new Senses();
        readonly Aim aim = new Aim();
        readonly object profileGate = new object();
        volatile Engine engine;
        volatile Profile profile, layer; // layer: another profile while a button is held
        Rule layerRule;
        Dictionary<string, Profile> others = new Dictionary<string, Profile>();
        byte lastLarge, lastSmall;
        volatile int shakenAt;
        // Keys that a special action asks for, held for a moment.
        readonly List<Btn> tapped = new List<Btn>();
        double tappedUntil = -1;
        double pulseEnd = -1;
        volatile bool stop;
        volatile int slot = -1;
        volatile PadInfo current;
        // Slots used just before the virtual controller was made, and by other controllers when ours was unplugged.
        List<int> before;
        readonly HashSet<int> strangers = new HashSet<int>();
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
        const int ScanMs = 200, StuckMs = 3000, PulseMs = 45, TapMs = 80;
        static readonly string[] NoExtras = new string[0];

        // Raised by the loop: a special action was asked, or the strength of a recoil was changed by so many steps.
        public event Action<Rule> Asked;
        public event Action<Rule, int> Adjusted;
        public volatile MotionServer Server;
        // Asked by the window, done by the loop.
        public void Centre() { centre = true; }
        volatile bool centre;
        public Profile Layer { get { return layer; } }
        // Corrections of the two sticks, or null.
        public volatile StickWear[] Wear;
        public bool GyroOff { get { return aim.GyroOff; } }
        public System.Windows.Media.Color? GameLight { get { lock (padGate) return pad.Light; } }

        public bool IsActive(Rule rule) { return engine.IsActive(rule); }

        readonly HashSet<Btn> sent = new HashSet<Btn>();
        Pad output;

        public Pad Output { get { lock (sent) return output; } }

        public List<Btn> TakeSent()
        {
            lock (sent) { var list = new List<Btn>(sent); list.Sort(); sent.Clear(); return list; }
        }

        public Host(Profile profile, Pads pads, Func<ICollection<string>> extras, Func<IVirtualPad> createPad, bool addOnly = false, IHands hands = null, IEnumerable<Profile> all = null, PadInfo tiedTo = null, int port = 0)
        {
            tied = tiedTo != null;
            this.port = port;
            this.hands = new Hands(hands);
            Remember(all);
            this.profile = profile;
            this.addOnly = addOnly;
            engine = new Engine(profile.Rules);
            this.pads = pads;
            this.extras = extras;
            var seen = pads.List();
            var first = tiedTo ?? pads.Choose(seen);
            if (first != null && !Take(first)) current = first;
            before = seen.Select(p => p.Slot).ToList();
            try { pad = createPad(); }
            catch { pads.Release(this); throw; }
            pad.Rumble += Shake;
            thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "pad loop" };
            thread.Start();
        }

        // True when another controller was not already playing with it.
        public bool Take(PadInfo next)
        {
            lock (seat)
            {
                if (slot >= 0 || stop || !pads.Claim(this, next.Slot)) return false;
                current = next;
                slot = next.Slot;
                return true;
            }
        }

        // The slot of the virtual controller is known, or it doesn't use any.
        public bool Settled { get { lock (padGate) return !padChanged && (mine >= 0 || !pad.UsesSlot); } }
        public PadKind Kind { get { lock (padGate) return pad.UsesSlot ? PadKind.Xbox : PadKind.PlayStation; } }

        public void Remember(IEnumerable<Profile> all) { if (all != null) others = all.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First()); }

        public void SetProfile(Profile p, IEnumerable<Profile> all = null)
        {
            lock (profileGate)
            {
                Remember(all);
                engine = new Engine(p.Rules, engine);
                profile = p;
                layer = null;
                layerRule = null;
            }
        }

        // The button that brought the other profile stays a rule there, so that letting it go is noticed.
        void Enter(Rule rule)
        {
            lock (profileGate)
            {
                Profile next;
                if (layer != null || !profile.Rules.Contains(rule) || !others.TryGetValue(rule.Argument, out next) || next == profile) return;
                var key = Rule.Key(rule.Source);
                engine = new Engine(next.Rules.Where(r => Rule.Key(r.Source) != key).Concat(new[] { rule }), engine);
                layer = next;
                layerRule = rule;
            }
        }

        void Leave(Rule rule)
        {
            lock (profileGate)
            {
                if (layerRule != rule) return;
                engine = new Engine(profile.Rules, engine);
                layer = null;
                layerRule = null;
            }
        }

        // Windows itself takes pictures and films of games: Windows + Alt + Print Screen, and Windows + Alt + R.
        void Tap(double now, params int[] keys)
        {
            tapped.Clear();
            tapped.AddRange(keys.Select(Pc.Key));
            tappedUntil = now + TapMs;
        }

        void Obey(double now, Engine e)
        {
            foreach (var r in e.Ended) if (r.Action == Act.Hold) Leave(r);
            foreach (var r in e.Started)
            {
                if (r.Action == Act.Hold) Enter(r);
                else if (r.Action == Act.Gyro) aim.GyroOff = !aim.GyroOff;
                else if (r.Action == Act.Centre) senses.Centre();
                else if (r.Action == Act.Picture) Tap(now, 0x5B, 0x12, 0x2C);
                else if (r.Action == Act.Film) Tap(now, 0x5B, 0x12, 0x52);
                if (Asked != null) Asked(r);
            }
        }

        static byte Stronger(byte v, int percent) { return (byte)Math.Min(255, v * percent / 100); }

        void Shake(byte large, byte small)
        {
            var p = layer ?? profile;
            if (p.SwapMotors) { byte b = large; large = small; small = b; }
            lastLarge = Stronger(large, p.Vibration);
            lastSmall = Stronger(small, p.Vibration);
            shakenAt = Environment.TickCount;
            int s = slot;
            if (s >= 0 && !addOnly) pads.Rumble(s, lastLarge, lastSmall);
        }

        // Felt in the hands when the strength of a recoil changes.
        void Pulse(double now)
        {
            if (addOnly || slot < 0) return;
            pads.Rumble(slot, 0, 150);
            pulseEnd = now + PulseMs;
        }

        void WatchVibration(double now, Profile p)
        {
            if (pulseEnd >= 0 && now >= pulseEnd) { pulseEnd = -1; if (slot >= 0) pads.Rumble(slot, lastLarge, lastSmall); }
            if (!p.EndVibration || lastLarge + lastSmall == 0 || unchecked(Environment.TickCount - shakenAt) < StuckMs) return;
            lastLarge = lastSmall = 0;
            if (slot >= 0) pads.Rumble(slot, 0, 0);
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
            var made = pads.List().FirstOrDefault(p => p.MayBeVirtual && !known.Contains(p.Slot) && !pads.IsTaken(p.Slot) && !pads.IsOwn(p.Slot));
            if (made == null || !pads.AddOwn(made.Slot)) return;
            mine = made.Slot;
            ownUntil = 0;
        }

        // Windows did not say at once which controller it was.
        public void Recognise(IEnumerable<PadInfo> list)
        {
            int s = slot;
            var same = list.FirstOrDefault(p => p.Slot == s);
            if (same != null && s == slot) current = same;
        }

        bool Reconnect()
        {
            var seen = pads.List();
            strangers.RemoveWhere(s => seen.All(p => p.Slot != s));
            var old = current;
            var next = pads.Choose(seen.Where(p => p.SameModel(old) || !strangers.Contains(p.Slot) && (!tied || MayBeMine(p, old))), this);
            return next != null && Take(next);
        }

        // A GameSir controller that changes mode comes back without a name for a moment.
        static bool MayBeMine(PadInfo p, PadInfo old) { return old == null || p.IsVague && (old.IsGameSir || old.Vid == Models.Microsoft) || old.IsVague && (p.IsGameSir || p.Vid == Models.Microsoft && !p.MayBeVirtual); }

        void DropOwn()
        {
            if (mine >= 0) pads.DropOwn(mine);
            mine = -1;
        }

        void Loop()
        {
            timeBeginPeriod(1);
            try
            {
                var clock = Stopwatch.StartNew();
                Pad last = new Pad(), lastSeen = new Pad();
                byte[] lastMotion = null;
                var shaper = new Shaper();
                var steady = new Steady();
                var mender = new Mender();
                var keys = new HashSet<Btn>();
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
                        pads.Release(this);
                        nextScan = now + ScanMs;
                        strangers.Clear();
                        strangers.UnionWith(pads.List().Select(p => p.Slot));
                    }
                    if (!addOnly && slot >= 0) mender.Fix(Wear, ref input);
                    if (now < ownUntil && now >= nextOwn && pad.UsesSlot) FindOwn(now);
                    var signals = extras();
                    if (muted) waitRelease = true;
                    else if (waitRelease && signals.Count == 0 && input.Held().Count == 0) waitRelease = false;
                    var used = layer ?? profile;
                    var rules = engine;
                    var motion = slot >= 0 ? pads.Motion(slot) : null;
                    input.Buttons = steady.Tick(now, used.Debounce, input.Buttons);
                    senses.Read(now, ref input, motion, pads.Corrected(slot));
                    if (centre) { centre = false; senses.Centre(); }
                    aim.MouseMoves = pads.MovesPointer(slot);
                    var shaped = addOnly ? input : shaper.Shape(input, used, now, rules);
                    aim.Tick(now, senses, input, used, ref shaped);
                    var next = rules.Tick(now, waitRelease ? new Pad() : addOnly ? input : shaped, waitRelease ? NoExtras : signals, addOnly);
                    if (waitRelease) { next = new Pad(); hands.Release(); }
                    else
                    {
                        keys.Clear();
                        keys.UnionWith(rules.Keys);
                        keys.UnionWith(aim.Clicks);
                        if (now < tappedUntil) keys.UnionWith(tapped);
                        hands.Speed = used.MouseSpeed;
                        hands.Rush = used.MouseRush;
                        if (aim.Points) hands.Point(aim.PointX, aim.PointY);
                        double x = aim.X, y = aim.Y, wheel = aim.Wheel;
                        if (!addOnly)
                            foreach (var m in new[] { shaper.LeftMotion, shaper.RightMotion }) { keys.UnionWith(m.Keys); x += m.X; y += m.Y; wheel += m.Wheel; }
                        hands.Show(now, keys, x, y, wheel);
                    }
                    foreach (var n in rules.Notches) { Pulse(now); if (Adjusted != null) Adjusted(n.Key, n.Value); }
                    if (rules.Started.Count + rules.Ended.Count > 0) Obey(now, rules);
                    WatchVibration(now, used);
                    var server = Server;
                    if (server != null) server.Publish(now, slot >= 0, current, input, senses, motion, port);
                    lock (padGate)
                    {
                        if (used.NoPad) next = new Pad();
                        motion = !used.NoPad && !addOnly && !waitRelease && !pad.UsesSlot ? aim.ForGame(motion, used) : null;
                        if (padChanged) { DropOwn(); ownUntil = now + 10000; }
                        if (padChanged || !next.SameAs(last) || motion != null && motion != lastMotion) pad.Submit(next, motion);
                        lastMotion = motion;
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
            finally { hands.Release(); timeEndPeriod(1); }
        }

        public void Dispose()
        {
            stop = true;
            thread.Join(2000);
            if (slot >= 0) pads.Rumble(slot, 0, 0);
            pad.Dispose();
            DropOwn();
            lock (seat) pads.Release(this);
        }
    }
}
