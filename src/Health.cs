using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace MoreBetter
{
    // What a controller did since the last time it was asked.
    sealed class Tally
    {
        public readonly Dictionary<string, int> Presses = new Dictionary<string, int>(), Doubles = new Dictionary<string, int>();
        public readonly List<double> Left = new List<double>(), Right = new List<double>();
        public double Ms;
        public bool Any { get { return Ms > 0 || Presses.Count > 0 || Left.Count > 0 || Right.Count > 0; } }
    }

    // Counts what the hands do, before any setting or rule. Called by the loop of the controller, about twice per millisecond.
    sealed class PadMeter
    {
        // No finger lets go and presses again that fast: the contact is worn.
        public const double BounceMs = 14;
        const double IdleMs = 10000, StillMs = 2500, StillBy = 1.5, Pushed = 60, FlushMs = 200;
        const byte TriggerDown = 64, TriggerUp = 32;
        static readonly Btn[] Real = Enum.GetValues(typeof(Btn)).Cast<Btn>().Where(b => b <= Btn.Touchpad && b != Btn.LT && b != Btn.RT || b >= Btn.Mute && b <= Btn.BackRight || b >= Btn.Capture && b <= Btn.RightSR).ToArray();
        static readonly string[] Names = Real.Select(b => b.ToString()).ToArray();

        // Where a stick stops when it is let go, told once each time.
        sealed class Rest
        {
            double x, y, since = -1;
            bool told;

            public double Tick(double now, short sx, short sy, bool held)
            {
                double a = sx / 327.67, b = sy / 327.67, tilt = Math.Sqrt(a * a + b * b);
                if (tilt > Pushed) told = false;
                if (since < 0 || held || Math.Abs(a - x) > StillBy || Math.Abs(b - y) > StillBy) { x = a; y = b; since = now; return -1; }
                if (told || now - since < StillMs || tilt > StickWear.MostRest) return -1;
                told = true;
                return tilt;
            }
        }

        readonly object gate = new object();
        readonly double[] upAt = Enumerable.Repeat(double.MinValue, Real.Length).ToArray();
        readonly List<string> rearDown = new List<string>();
        Rest left = new Rest(), right = new Rest();
        Tally tally = new Tally();
        Pad was;
        bool known, lt, rt;
        double last = -1, usedAt = double.MinValue, played, flushAt;
        // Signals of the rear buttons and their names.
        public volatile Dictionary<string, string> Rear = new Dictionary<string, string>();

        // It left: what it did last says nothing about what comes next.
        public void Forget() { known = false; }

        public void Tick(double now, Pad p, ICollection<string> signals)
        {
            double ms = last < 0 ? 0 : Math.Min(50, now - last);
            last = now;
            if (!known)
            {
                known = true;
                was = p;
                lt = p.LT >= TriggerDown; rt = p.RT >= TriggerDown;
                left = new Rest(); right = new Rest();
                rearDown.Clear();
                foreach (var s in signals) rearDown.Add(s);
                return;
            }
            if (p.Buttons != was.Buttons || p.More != was.More)
                for (int i = 0; i < Real.Length; i++)
                {
                    bool down = p.IsDown(Real[i]);
                    if (down == was.IsDown(Real[i])) continue;
                    if (down) Note(Names[i], now - upAt[i] < BounceMs); else upAt[i] = now;
                }
            Pull(ref lt, p.LT, "LT");
            Pull(ref rt, p.RT, "RT");
            if (signals.Count > 0 || rearDown.Count > 0) Behind(signals);
            was = p;

            bool held = p.Buttons != 0 || lt || rt || rearDown.Count > 0;
            if (held || StickSettings.Tilt(p.LX, p.LY) > .3 || StickSettings.Tilt(p.RX, p.RY) > .3) usedAt = now;
            if (now - usedAt < IdleMs) played += ms;
            double l = left.Tick(now, p.LX, p.LY, held), r = right.Tick(now, p.RX, p.RY, held);
            if (l < 0 && r < 0 && now < flushAt) return;
            flushAt = now + FlushMs;
            lock (gate)
            {
                if (l >= 0) tally.Left.Add(l);
                if (r >= 0) tally.Right.Add(r);
                tally.Ms += played;
            }
            played = 0;
        }

        void Pull(ref bool down, byte value, string name)
        {
            if (down ? value > TriggerUp : value < TriggerDown) return;
            down = !down;
            if (down) Note(name, false);
        }

        void Behind(ICollection<string> signals)
        {
            var names = Rear;
            string name;
            foreach (var s in signals)
            {
                if (rearDown.Contains(s)) continue;
                rearDown.Add(s);
                if (names.TryGetValue(s, out name)) Note(name, false);
            }
            rearDown.RemoveAll(s => !signals.Contains(s));
        }

        void Note(string name, bool twice)
        {
            lock (gate)
            {
                Count(tally.Presses, name, 1);
                if (twice) Count(tally.Doubles, name, 1);
            }
        }

        internal static void Count(Dictionary<string, int> to, string name, int n) { int v; to.TryGetValue(name, out v); to[name] = v + n; }

        // Null when nothing happened.
        public Tally Take()
        {
            lock (gate)
            {
                if (!tally.Any) return null;
                var t = tally;
                tally = new Tally();
                return t;
            }
        }
    }

    // One day of play. Left and Right: how far from the middle the sticks rest, in percent, below 0 when it was not seen.
    public class LifeDay
    {
        public string On = "";
        public int Presses, LeftSeen, RightSeen;
        public double Minutes, Left = -1, Right = -1;

        internal DateTime Day { get { DateTime d; return DateTime.TryParseExact(On, PadLife.DayForm, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MinValue; } }
        public double Rest(bool right) { return right ? Right : Left; }

        static void Mix(ref double value, ref int seen, List<double> more) { foreach (var v in more) { value = seen == 0 ? v : value + (v - value) / (seen + 1); seen++; } }
        internal void Add(Tally t)
        {
            Presses += t.Presses.Values.Sum();
            Minutes += t.Ms / 60000;
            Mix(ref Left, ref LeftSeen, t.Left);
            Mix(ref Right, ref RightSeen, t.Right);
        }
    }

    // The life of one controller, since this tool knows it.
    public class PadLife
    {
        internal const string DayForm = "yyyy-MM-dd";
        const int MostDays = 730, LeastDoubles = 5, DoublesIn = 100;
        public const double FarRest = 8;

        // As in StickWear.
        public string Model = "", Id = "", Unit = "", Since = "";
        public double Minutes;
        public Dictionary<string, int> Presses = new Dictionary<string, int>(), Doubles = new Dictionary<string, int>();
        public List<LifeDay> Days = new List<LifeDay>();

        public int Total() { return Presses.Values.Sum(); }

        internal void Add(Tally t, DateTime when)
        {
            var on = when.ToString(DayForm, CultureInfo.InvariantCulture);
            if (Since == "") Since = on;
            foreach (var p in t.Presses) PadMeter.Count(Presses, p.Key, p.Value);
            foreach (var p in t.Doubles) PadMeter.Count(Doubles, p.Key, p.Value);
            Minutes += t.Ms / 60000;
            var day = Days.LastOrDefault();
            if (day == null || day.On != on) Days.Add(day = new LifeDay { On = on });
            day.Add(t);
            if (Days.Count > MostDays) Days.RemoveAt(1); // the first one stays, to compare with
        }

        // Buttons that press twice more often than once in a hundred.
        public List<string> Worn()
        {
            return Doubles.Where(d => d.Value >= LeastDoubles && Presses.ContainsKey(d.Key) && d.Value * (long)DoublesIn >= Presses[d.Key]).OrderByDescending(d => d.Value).Select(d => d.Key).ToList();
        }

        public List<LifeDay> Rests(bool right) { return Days.Where(d => d.Rest(right) >= 0 && d.Day > DateTime.MinValue).OrderBy(d => d.Day).ToList(); }

        void Repair()
        {
            Model = Model ?? ""; Id = Id ?? ""; Unit = Unit ?? ""; Since = Since ?? "";
            Presses = Presses ?? new Dictionary<string, int>(); Doubles = Doubles ?? new Dictionary<string, int>();
            Days = (Days ?? new List<LifeDay>()).Where(d => d != null && d.On != null).ToList();
            foreach (var d in Days) { if (double.IsNaN(d.Left) || d.Left > 100) d.Left = -1; if (double.IsNaN(d.Right) || d.Right > 100) d.Right = -1; }
        }

        // In a file of their own: they change all the time, and a profile that is shared or restored has nothing to do with them.
        public static List<PadLife> Load(string path)
        {
            if (!File.Exists(path)) return new List<PadLife>();
            try
            {
                var all = new JavaScriptSerializer().Deserialize<List<PadLife>>(File.ReadAllText(path)) ?? new List<PadLife>();
                all.RemoveAll(l => l == null);
                foreach (var l in all) l.Repair();
                return all;
            }
            catch (Exception e)
            {
                if (!(e is ArgumentException || e is InvalidOperationException || e is FormatException)) throw;
                File.Copy(path, path + ".bak", true);
                return new List<PadLife>();
            }
        }

        public static void Save(string path, List<PadLife> all)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(all));
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, null); }
            catch (IOException) { File.Copy(tmp, path, true); File.Delete(tmp); }
        }

        // This very controller, or the only one of its model when nothing tells it apart.
        public static PadLife For(List<PadLife> all, PadInfo pad, string[] units)
        {
            var unit = string.Join("+", units.Where(u => !string.IsNullOrEmpty(u)).Distinct());
            var same = all.Where(l => l.Model == pad.Model).ToList();
            var found = same.FirstOrDefault(l => l.Unit == unit);
            if (found == null && same.Count == 1 && (unit == "" || same[0].Unit == "")) found = same[0];
            if (found == null) all.Add(found = new PadLife { Model = pad.Model, Id = pad.Id });
            if (unit != "") found.Unit = unit;
            return found;
        }
    }
}
