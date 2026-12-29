using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace MoreBetter
{
    // Real controller -> settings -> rules -> virtual controller, about twice per millisecond.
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
        Func<IVirtualPad> create;
        bool padChanged;
        readonly Thread thread;
        readonly bool addOnly;
        // No real controller that the game could read, or one that most games don't understand: the virtual one does everything.
        bool Adds { get { var now = current; return addOnly && slot < KeyPad.Slot && (now == null || !now.IsGeneric); } }
        readonly Hands hands;
        readonly Senses senses = new Senses();
        readonly Aim aim = new Aim();
        readonly object profileGate = new object();
        volatile Engine engine;
        volatile Profile profile, layer; // layer: another profile while a button is held
        Rule layerRule;
        volatile RearMap rear = RearMap.Empty;
        Dictionary<string, Profile> others = new Dictionary<string, Profile>();
        byte lastLarge, lastSmall, lastShots;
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
        static readonly Btn[] NoKeys = new Btn[0];

        // Raised by the loop: a special action was asked, or the strength of a recoil was changed by so many steps.
        public event Action<Rule> Asked;
        public event Action<Rule, int> Adjusted;
        // The radial menu to show, or null, and the choice aimed at.
        public event Action<Rule, int> Turned;
        public volatile MotionServer Server;
        // The next time the real one leaves, the virtual one takes its place: many games only listen to the first controller.
        public volatile bool TakesPlace;
        // The keyboard and the mouse, when they play with this controller or in place of one.
        public volatile KeyPad Typing;
        // Asked by the window, done by the loop.
        public void Centre() { centre = true; }
        volatile bool centre;
        public Profile Layer { get { return layer; } }
        // Messages of the controller per second, 0 when not known yet, and what this loop adds to its delay.
        public double Rate { get { var b = heard; return b != null ? b.Rate : moves.Best; } }
        public double Delay { get { return late.Average; } }
        readonly Beat moves = new Beat();
        readonly Lateness late = new Lateness();
        volatile Beat heard;
        // Counts what the hands do. See Health.cs.
        internal readonly PadMeter Meter = new PadMeter();
        // While it is there, the view only turns the way it wants and the game gets nothing else.
        internal volatile FullTurn Turning;
        // Corrections of the two sticks, or null.
        public volatile StickWear[] Wear;
        // The same for its gyroscope.
        public volatile Calibration Tuned;
        readonly Calibrator calibrator = new Calibrator();
        // The sound of the game, for the profiles that make it felt.
        public volatile GameSound Sound;
        // The motors of the triggers with those of the grips, when they are wanted. See Motors.cs.
        public volatile IMotors Four;
        // How it is felt by the controller this one plays with, when its own profile doesn't say.
        public volatile SoundSettings Lent;
        public bool GyroOff { get { return aim.GyroOff; } }
        public System.Windows.Media.Color? GameLight { get { lock (padGate) return pad.Light; } }

        // The other controllers that play through this one, and the one that this one plays through.
        volatile Joint[] joints = new Joint[0];
        public Host Into { get { lock (padGate) { var j = pad as Joint; return j != null ? j.Lead : null; } } }
        internal void Add(Joint j) { lock (seat) joints = joints.Concat(new[] { j }).ToArray(); }
        internal void Remove(Joint j) { lock (seat) joints = joints.Where(x => x != j).ToArray(); }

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
            create = createPad;
            try { pad = createPad(); }
            catch { pads.Release(this); throw; }
            pad.Rumble += Shake;
            pad.Resist += Resist;
            thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "pad loop" };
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

        // Makes room for a real controller in place of the keyboard and the mouse alone.
        public bool Change(PadInfo next)
        {
            lock (seat)
            {
                if (slot != KeyPad.Slot || stop || pads.IsTaken(next.Slot)) return false;
                pads.Release(this);
                slot = -1;
            }
            return Take(next);
        }

        bool Read(int from, out Pad pad)
        {
            if (from != KeyPad.Slot) return pads.TryRead(from, out pad);
            pad = new Pad();
            return true;
        }

        static void Lean(ref Pad p, Pad typed)
        {
            p.LT = Math.Max(p.LT, typed.LT); p.RT = Math.Max(p.RT, typed.RT);
            if (typed.LX != 0 || typed.LY != 0) { p.LX = typed.LX; p.LY = typed.LY; }
            if (typed.RX != 0 || typed.RY != 0) { p.RX = typed.RX; p.RY = typed.RY; }
        }

        // The slot of the virtual controller is known, or it doesn't use any.
        public bool Settled { get { lock (padGate) return !padChanged && (mine >= 0 || !pad.UsesSlot); } }

        public void Remember(IEnumerable<Profile> all) { if (all != null) others = all.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First()); }

        public void SetProfile(Profile p, IEnumerable<Profile> all = null, RearMap map = null)
        {
            lock (profileGate)
            {
                Remember(all);
                if (map != null) rear = map;
                engine = Play(p.Rules);
                profile = p;
                layer = null;
                layerRule = null;
            }
        }

        Engine Play(IEnumerable<Rule> rules, Rule always = null) { return new Engine(rules, engine, new RearLinks(rear, rules, null, always)); }

        // The button that brought the other profile stays a rule there, so that letting it go is noticed.
        void Enter(Rule rule)
        {
            lock (profileGate)
            {
                Profile next;
                if (layer != null || !profile.Rules.Contains(rule) || !others.TryGetValue(rule.Argument, out next) || next == profile) return;
                var key = rear.Plain(rule.Source);
                engine = Play(next.Rules.Where(r => rear.Plain(r.Source) != key).Concat(new[] { rule }).ToList(), rule);
                layer = next;
                layerRule = rule;
            }
        }

        void Leave(Rule rule)
        {
            lock (profileGate)
            {
                if (layerRule != rule) return;
                engine = Play(profile.Rules);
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
            foreach (var j in joints) j.Shake(large, small);
            var p = layer ?? profile;
            lastShots = Stronger(small, p.Vibration);
            if (p.SwapMotors) { byte b = large; large = small; small = b; }
            lastLarge = Stronger(large, p.Vibration);
            lastSmall = Stronger(small, p.Vibration);
            shakenAt = Environment.TickCount;
            if (!Adds && !mixing) Turn(lastLarge, lastSmall, lastShots);
        }

        // Some controllers take a while to answer: with the sound, orders are too many to be waited for by the buttons.
        volatile Thread motors;
        volatile int order;
        readonly AutoResetEvent ordered = new AutoResetEvent(false);

        void Turn(byte large, byte small, byte shots)
        {
            order = large | small << 8 | shots << 16;
            Drive(motors != null);
        }

        // Which triggers are held by the hands, one bit each. Shots are felt there, or in both when none is.
        volatile int pulled;
        volatile bool split;
        const int LeftHeld = 1, RightHeld = 2, HeldFrom = 40;

        void Drive(bool later)
        {
            if (later) { ordered.Set(); return; }
            int asked = order, s = slot;
            if (s < 0) return;
            var four = Four;
            if (four == null || four.Error != 0) { split = false; pads.Rumble(s, (byte)asked, (byte)(asked >> 8)); return; }
            if (!split) { split = true; pads.Rumble(s, 0, 0); }
            var p = layer ?? profile;
            lock (four) // the game and the triggers can change at the same moment: the last one sees both
            {
                int held = pulled;
                asked = order;
                byte shots = p.TriggerShake ? Stronger((byte)(asked >> 16), p.TriggerPower) : (byte)0;
                four.Set(current, held == RightHeld ? (byte)0 : shots, held == LeftHeld ? (byte)0 : shots, (byte)asked, (byte)(asked >> 8));
            }
        }

        void WatchTriggers(Pad hands)
        {
            int now = (hands.LT > HeldFrom ? LeftHeld : 0) | (hands.RT > HeldFrom ? RightHeld : 0);
            if (now == pulled) return;
            pulled = now;
            if (Four != null && order >> 16 > 0) Drive(motors != null);
        }

        void TurnLoop()
        {
            while (!stop)
            {
                if (ordered.WaitOne(200) && !stop) Drive(false);
            }
        }

        // The vibration of the game and that of its sound: the strongest one is felt, on each side.
        const int MixMs = 12, MixStep = 6, RestMs = 180000;
        volatile bool mixing;
        double nextMix, usedAt;
        byte mixedLarge, mixedSmall, mixedShots;

        void Mix(double now, Profile p)
        {
            var from = Sound;
            var set = p.Sound.On || p.Vibration == 0 ? p.Sound : Lent ?? p.Sound;
            bool on = from != null && set.On && !Adds && slot >= 0;
            if (!on && !mixing || now < nextMix) return;
            nextMix = now + MixMs;
            byte large = lastLarge, small = lastSmall, shots = lastShots;
            // A controller left on the table doesn't shake there for the whole film.
            if (on && now - usedAt < RestMs)
            {
                byte deep = set.Motor(from.Deep), sharp = set.Motor(from.Sharp);
                var four = Four;
                if (four != null && four.Error == 0 && p.TriggerShake) { shots = Math.Max(shots, sharp); sharp = 0; }
                large = Math.Max(large, p.SwapMotors ? sharp : deep);
                small = Math.Max(small, p.SwapMotors ? deep : sharp);
            }
            if (motors == null) { var t = Work.Make("motors", TurnLoop); t.Start(); motors = t; }
            if (!mixing) { mixing = true; mixedLarge = lastLarge; mixedSmall = lastSmall; mixedShots = lastShots; }
            if (pulseEnd >= 0) return;
            bool ends = large == 0 && mixedLarge > 0 || small == 0 && mixedSmall > 0 || shots == 0 && mixedShots > 0;
            if (ends || Math.Abs(large - mixedLarge) >= MixStep || Math.Abs(small - mixedSmall) >= MixStep || Math.Abs(shots - mixedShots) >= MixStep)
            {
                mixedLarge = large; mixedSmall = small; mixedShots = shots;
                Turn(large, small, shots);
            }
            if (on) return;
            mixing = false;
            Turn(lastLarge, lastSmall, lastShots);
        }

        static bool IsUsed(Pad p) { return p.Buttons != 0 || p.LT > 40 || p.RT > 40 || StickSettings.Tilt(p.LX, p.LY) > .3 || StickSettings.Tilt(p.RX, p.RY) > .3; }

        void Resist(byte[] left, byte[] right)
        {
            foreach (var j in joints) j.Harden(left, right);
            int s = slot;
            if (s >= 0 && !addOnly) pads.Resist(s, left, right);
        }

        // Felt in the hands when the strength of a recoil changes, or with a message.
        public void Feel() { asked = true; }
        volatile bool asked;

        void Pulse(double now)
        {
            if (Adds || slot < 0) return;
            Turn(0, 150, 0);
            pulseEnd = now + PulseMs;
        }

        void WatchVibration(double now, Profile p)
        {
            if (pulseEnd >= 0 && now >= pulseEnd) { pulseEnd = -1; Turn(mixing ? mixedLarge : lastLarge, mixing ? mixedSmall : lastSmall, mixing ? mixedShots : lastShots); }
            if (!p.EndVibration || lastLarge + lastSmall == 0 || unchecked(Environment.TickCount - shakenAt) < StuckMs) return;
            lastLarge = lastSmall = lastShots = 0;
            if (!mixing) Turn(0, 0, 0);
        }

        // The game changes controller, the real one is not touched.
        public void Replace(Func<IVirtualPad> how)
        {
            var seen = pads.List().Select(p => p.Slot).ToList();
            var next = how();
            create = how;
            next.Rumble += Shake;
            next.Resist += Resist;
            IVirtualPad old;
            lock (padGate)
            {
                old = pad;
                pad = next;
                before = seen;
                padChanged = true;
            }
            old.Rumble -= Shake;
            old.Resist -= Resist;
            old.Dispose();
            Resist(null, null);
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
            // Of two that are the same model, the same one.
            var itself = seen.Where(p => p.Unit.Length > 0 && old != null && p.Unit == old.Unit).ToList();
            var next = pads.Choose(itself.Count > 0 ? itself : seen.Where(p => p.SameModel(old) || !strangers.Contains(p.Slot) && (!tied || MayBeMine(p, old))), this);
            return next != null && Take(next);
        }

        // A GameSir controller that changes mode comes back without a name for a moment.
        static bool MayBeMine(PadInfo p, PadInfo old) { return old == null || p.IsVague && (old.IsGameSir || old.Vid == Models.Microsoft) || old.IsVague && (p.IsGameSir || p.Vid == Models.Microsoft && !p.MayBeVirtual); }

        void MoveTo(int free)
        {
            if (!TakesPlace || free >= mine || !pad.UsesSlot) return;
            TakesPlace = false;
            try { Replace(create); }
            catch (Exception) { } // it stays where it was
        }

        void DropOwn()
        {
            if (mine >= 0) pads.DropOwn(mine);
            mine = -1;
        }

        void Loop()
        {
            timeBeginPeriod(1);
            var pace = new Pace();
            try
            {
                var clock = Stopwatch.StartNew();
                Pad last = new Pad(), lastSeen = new Pad(), lastRead = new Pad();
                byte[] lastMotion = null;
                var shaper = new Shaper();
                var steady = new Steady();
                var mender = new Mender();
                var keys = new HashSet<Btn>();
                double nextScan = 0;
                bool wasConnected = slot >= 0, waitRelease = false, taken = true;
                Rule open = null;
                int aimed = -1;
                while (!stop)
                {
                    double now = clock.Elapsed.TotalMilliseconds;
                    var input = new Pad();
                    if (slot < 0 && now >= nextScan)
                    {
                        nextScan = now + ScanMs;
                        if (Reconnect()) { if (wasConnected) NoteReconnection(); wasConnected = true; }
                    }
                    heard = slot >= 0 ? pads.BeatOf(slot) : null;
                    long message = heard != null ? heard.At : 0;
                    if (slot >= 0 && !Read(slot, out input))
                    {
                        int left = slot;
                        slot = -1;
                        moves.Forget();
                        pads.Release(this);
                        nextScan = now + ScanMs;
                        MoveTo(left);
                        strangers.Clear();
                        strangers.UnionWith(pads.List().Select(p => p.Slot));
                    }
                    if (!input.SameAs(lastRead)) { lastRead = input; moves.Note(); }
                    var bare = input;
                    bool adds = Adds;
                    if (!adds && slot >= 0) mender.Fix(Wear, ref input);
                    var used = layer ?? profile;
                    var typing = Typing;
                    var held = input; // by the hands on the controller, without the keyboard
                    var typed = typing != null ? typing.Step(used.Keys) : new Pad();
                    if (typing != null) input = input.Plus(typed);
                    if (now < ownUntil && now >= nextOwn && pad.UsesSlot) FindOwn(now);
                    var signals = extras();
                    if (slot >= 0 && slot < KeyPad.Slot) Meter.Tick(now, bare, signals); else Meter.Forget();
                    var turning = Turning;
                    if (turning != null) turning.Tick(now, held);
                    if (muted || turning != null) waitRelease = true;
                    else if (waitRelease && signals.Count == 0 && input.Held().Count == 0) waitRelease = false;
                    var rules = engine;
                    var sticks = input;
                    // The settings of the sticks and triggers are made for a controller: the mouse has its own.
                    if (typing != null) { input.LX = held.LX; input.LY = held.LY; input.RX = held.RX; input.RY = held.RY; input.LT = held.LT; input.RT = held.RT; rules.Hold(ref typed); }
                    if (!adds) rules.Hold(ref input);
                    var tuned = pads.Corrected(slot) ? null : Tuned;
                    var motion = slot >= 0 ? calibrator.Fix(tuned, pads.Motion(slot)) : null;
                    input.Buttons = steady.Tick(now, used.Debounce, input.Buttons);
                    senses.Read(now, ref input, motion, pads.Corrected(slot), tuned);
                    if (centre) { centre = false; senses.Centre(); }
                    aim.MouseMoves = pads.MovesPointer(slot);
                    var shaped = adds ? input : shaper.Shape(input, used, now, rules);
                    aim.Tick(now, senses, input, used, ref shaped);
                    if (typing != null) { Lean(ref shaped, typed); Lean(ref input, typed); }
                    var next = rules.Tick(now, waitRelease ? new Pad() : adds ? input : shaped, waitRelease ? NoExtras : signals, adds, waitRelease ? new Pad() : sticks, typed);
                    if (waitRelease)
                    {
                        next = new Pad();
                        if (turning == null) hands.Release(); else hands.Show(now, NoKeys, turning.X, 0, 0);
                    }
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
                        if (!adds)
                            foreach (var m in new[] { shaper.LeftMotion, shaper.RightMotion }) { keys.UnionWith(m.Keys); x += m.X; y += m.Y; wheel += m.Wheel; }
                        hands.Show(now, keys, x, y, wheel);
                    }
                    if (asked) { asked = false; Pulse(now); }
                    foreach (var n in rules.Notches) { Pulse(now); if (Adjusted != null) Adjusted(n.Key, n.Value); }
                    if (rules.Started.Count + rules.Ended.Count > 0) Obey(now, rules);
                    if (rules.Open != open || rules.Aimed != aimed) { open = rules.Open; aimed = rules.Aimed; if (Turned != null) Turned(open, aimed); }
                    WatchVibration(now, used);
                    if (IsUsed(held)) usedAt = now;
                    WatchTriggers(held);
                    Mix(now, used);
                    var server = Server;
                    if (server != null) server.Publish(now, slot >= 0, current, input, senses, motion, port);
                    lock (padGate)
                    {
                        if (used.NoPad) next = new Pad();
                        foreach (var j in joints) next = next.With(j.Now);
                        motion = !used.NoPad && !addOnly && !waitRelease && !pad.UsesSlot ? aim.ForGame(motion, used) : null;
                        if (padChanged) { DropOwn(); ownUntil = now + 10000; }
                        if (padChanged || !taken || !next.SameAs(last) || motion != null && motion != lastMotion) taken = pad.Submit(next, motion);
                        lastMotion = motion;
                        padChanged = false;
                    }
                    late.Turn(now, clock.Elapsed.TotalMilliseconds, message);
                    last = next;
                    var seen = adds ? input.Plus(next) : next;
                    if (!seen.SameAs(lastSeen))
                    {
                        lastSeen = seen;
                        lock (sent) output = seen;
                    }
                    if (seen.Buttons != 0 || seen.LT != 0 || seen.RT != 0) lock (sent) sent.UnionWith(seen.Held());
                    pace.Wait(heard);
                }
            }
            catch (Exception e) { Failure = e; }
            finally { hands.Release(); pace.Dispose(); timeEndPeriod(1); }
        }

        public void Dispose()
        {
            stop = true;
            thread.Join(2000);
            pad.Rumble -= Shake;
            pad.Resist -= Resist;
            var line = motors;
            if (line != null) { ordered.Set(); line.Join(2000); }
            if (slot >= 0) pads.Rumble(slot, 0, 0);
            Resist(null, null);
            pad.Dispose();
            DropOwn();
            lock (seat) pads.Release(this);
        }
    }
}
