using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MoreBetter
{
    // Something measured on one controller, that comes back each time it is connected.
    public class PerController
    {
        // The controller: what the settings call it, its product, and a code made from its own number when it has one.
        public string Model = "", Id = "", Unit = "", On = "";
        public bool Off;

        public void Belongs(PadInfo pad, string unit)
        {
            Model = pad.Model; Id = pad.Id; Unit = unit ?? "";
            On = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public void Clean() { Id = Id ?? ""; Unit = Unit ?? ""; On = On ?? ""; }

        public string Day()
        {
            DateTime day;
            return DateTime.TryParseExact(On, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) ? L.T("Measured on {0}.", day.ToString("d", L.Culture)) : "";
        }

        // This very controller, or the only one of its model that was measured, unless their numbers say that they are two.
        // No code (null): there are two alike, and nothing says yet which one this is.
        public static T Find<T>(IEnumerable<T> all, PadInfo pad, string unit) where T : PerController
        {
            if (unit == null) return null;
            var same = all.Where(w => w.Model == pad.Model).ToList();
            var itself = same.LastOrDefault(w => w.Unit.Length > 0 && w.Unit == unit);
            if (itself != null) return itself;
            same.RemoveAll(w => w.Unit.Length > 0 && unit.Length > 0 && w.Id == pad.Id);
            return same.Select(w => w.Unit).Distinct().Count() == 1 ? same.Last() : null;
        }
    }

    // How one stick of one controller is worn, and what to do about it. In percent.
    public class StickWear : PerController
    {
        public const int Sides = 24;
        public const double MostShift = 45, MostRest = 30, LeastTravel = 15, FollowFrom = 1;

        public bool Right;
        // Where the stick really rests, how far around it may stop, and its trembling.
        public double X, Y, Rest, Shiver;
        // How far it goes from there, all around, from the right and counterclockwise.
        public double[] Reach = new double[0];
        // The worst position at rest before the correction.
        public double Found;

        static bool Within(double v, double low, double high) { return v >= low && v <= high; }

        public bool IsValid()
        {
            return !string.IsNullOrEmpty(Model) && Reach != null && Reach.Length == Sides && Math.Sqrt(X * X + Y * Y) <= MostShift && Within(Rest, 0, MostRest) && Within(Shiver, 0, MostRest)
                && Reach.All(r => Within(r, Rest + LeastTravel, 200)) && Within(Found, 0, 200);
        }

        double ReachAt(double angle)
        {
            double at = angle / (2 * Math.PI) * Sides;
            at -= Math.Floor(at / Sides) * Sides;
            int i = (int)at % Sides;
            return Reach[i] + (Reach[(i + 1) % Sides] - Reach[i]) * (at - Math.Floor(at));
        }

        // The last two are where the stick was, for a stick that trembles.
        public void Fix(ref short x, ref short y, ref double keptX, ref double keptY)
        {
            double a = x / 327.67, b = y / 327.67;
            bool follows = Shiver >= FollowFrom;
            if (follows)
            {
                double dx = a - keptX, dy = b - keptY, far = Math.Sqrt(dx * dx + dy * dy);
                if (far > Shiver) { keptX += dx * (1 - Shiver / far); keptY += dy * (1 - Shiver / far); }
                a = keptX; b = keptY;
            }
            a -= X; b -= Y;
            double tilt = Math.Sqrt(a * a + b * b);
            if (tilt <= Rest) { x = y = 0; return; }
            double angle = Math.Atan2(b, a), ahead = ReachAt(angle), behind = ReachAt(angle + Math.PI);
            // The shape of the controller stays, without the difference that the wear makes between two opposite sides.
            double most = Math.Max(100, (ahead + behind) / 2), edge = ahead * .97 - (follows ? 2 * Shiver : 0);
            double k = Math.Min(1, (tilt - Rest) / (edge - Rest)) * most / tilt * 327.67;
            x = (short)Math.Max(-32767, Math.Min(32767, Math.Round(a * k)));
            y = (short)Math.Max(-32767, Math.Min(32767, Math.Round(b * k)));
        }

        public static StickWear For(IEnumerable<StickWear> all, PadInfo pad, string unit, bool right) { return Find(all.Where(w => w.Right == right), pad, unit); }
    }

    // Corrects both sticks. One for each reader, since it remembers where the sticks were.
    sealed class Mender
    {
        readonly object gate = new object(); // the window and the macro recorder read at the same time
        double lx, ly, rx, ry;

        public void Fix(StickWear[] wear, ref Pad p)
        {
            if (wear == null) return;
            lock (gate)
            {
                if (wear[0] != null && !wear[0].Off) wear[0].Fix(ref p.LX, ref p.LY, ref lx, ref ly);
                if (wear[1] != null && !wear[1].Off) wear[1].Fix(ref p.RX, ref p.RY, ref rx, ref ry);
            }
        }
    }

    // Finds how a stick is worn from what a hand does with it: left alone, let go from every side, then turned all the way around.
    sealed class DriftTest
    {
        public enum Step { Rest, Flick, Turn, Done }
        public enum Ask { Leave, Push, Further, LetGo, Wait, Again, Turn, Slower }

        public struct Spot { public double X, Y; public double Tilt { get { return Math.Sqrt(X * X + Y * Y); } } }
        struct Sample { public double At, X, Y; }

        public const int Ways = 8;
        // Opposite sides one after the other: a worn stick stops at a different place after each.
        static readonly int[] Order = { 2, 6, 0, 4, 1, 5, 3, 7 };
        const double RestMs = 900, RestMostMs = 2600, HeldMs = 9000, Held = 60, Calm = 6;
        const double PushFrom = 50, WeakPush = 28, WeakAfterMs = 7000, BounceMs = 150, SettleMs = 350, SettleMostMs = 1500, Near = 25;
        const double TurnFrom = 20, Turns = 1.9, TooFast = 1.5;
        const int SamplesEach = 5;

        public Step Now { get; private set; }
        public Ask Says { get; private set; }
        // Of what is being measured, from 0 to 1.
        public double Progress { get; private set; }
        public readonly bool[] Flicked = new bool[Ways];
        public readonly List<Spot> Rests = new List<Spot>();
        public Spot Centre { get; private set; }
        public double Around { get; private set; }
        public double Shiver { get; private set; }
        public bool TooWorn { get; private set; }

        readonly List<Sample> recent = new List<Sample>();
        readonly List<double>[] reach = Enumerable.Range(0, StickWear.Sides).Select(i => new List<double>()).ToArray();
        readonly List<int> sides = new List<int>();
        readonly bool[] refused = new bool[Ways];
        Spot home;
        double from = -1, askedAt, letGoAt = -1, angle, turned, turnAt, speed;
        bool pushed, turning, checkedAgain;
        int way;

        // The side to push now, from the right and counterclockwise, or below 0.
        public int Next { get { return Now != Step.Flick ? -1 : Order.Where(w => !Flicked[w]).Concat(new[] { -1 }).First(); } }
        public bool Covered(int side) { return reach[side].Count >= SamplesEach; }

        static double Length(double x, double y) { return Math.Sqrt(x * x + y * y); }
        static double Middle(IEnumerable<double> values, double part = .5) { var v = values.OrderBy(x => x).ToList(); return v[Math.Min(v.Count - 1, (int)(v.Count * part))]; }
        static int SideOf(double x, double y, int sides) { return ((int)Math.Round(Math.Atan2(y, x) / (2 * Math.PI) * sides) + sides) % sides; }

        // Position in percent.
        public void See(double now, double x, double y)
        {
            if (from < 0) from = askedAt = now;
            if (Now == Step.Rest) Rest(now, x, y); else if (Now == Step.Flick) Flick(now, x, y); else if (Now == Step.Turn) Turn(now, x, y);
        }

        Spot Stop(out double noise)
        {
            var s = new Spot { X = Middle(recent.Select(r => r.X)), Y = Middle(recent.Select(r => r.Y)) };
            noise = Middle(recent.Select(r => Length(r.X - s.X, r.Y - s.Y)), .9);
            return s;
        }

        void Keep(double now, double x, double y, double ms) { recent.Add(new Sample { At = now, X = x, Y = y }); recent.RemoveAll(r => r.At < now - ms); }

        void Rest(double now, double x, double y)
        {
            Says = Ask.Leave;
            if (Length(x, y) > Held)
            {
                recent.Clear();
                Progress = 0;
                if (now - askedAt > HeldMs) { TooWorn = true; Now = Step.Done; }
                from = now;
                return;
            }
            Keep(now, x, y, RestMs);
            Progress = Math.Min(1, (now - from) / RestMs);
            if (now - from < RestMs || recent.Count < 8) return;
            double noise;
            var s = Stop(out noise);
            if (noise > Calm && now - from < RestMostMs) return;
            home = s;
            Shiver = noise;
            Rests.Add(s);
            Now = Step.Flick;
            Says = Ask.Push;
            Progress = 0;
            askedAt = now;
            recent.Clear();
        }

        void Flick(double now, double x, double y)
        {
            double dx = x - home.X, dy = y - home.Y, far = Length(dx, dy);
            if (far >= (now - askedAt > WeakAfterMs ? WeakPush : PushFrom))
            {
                way = SideOf(dx, dy, Ways);
                pushed = true;
                letGoAt = -1;
                recent.Clear();
                Progress = 0;
                Says = Ask.LetGo;
                return;
            }
            if (!pushed) { if (far > Near) Says = Ask.Further; else if (Says == Ask.Further) Says = Ask.Push; return; }
            if (letGoAt < 0) letGoAt = now;
            Says = Ask.Wait;
            double since = now - letGoAt;
            if (since < BounceMs) return;
            Keep(now, x, y, SettleMs);
            Progress = Math.Min(1, (since - BounceMs) / SettleMs);
            if (since < BounceMs + SettleMs || recent.Count < 5) return;
            double noise;
            var s = Stop(out noise);
            if (noise > Math.Max(2.5, 2 * Shiver) && since < SettleMostMs) return;
            pushed = false;
            Progress = 0;
            askedAt = now;
            // A thumb that brings the stick back, or a stick that really stays there: then it does it twice.
            if (Length(s.X - home.X, s.Y - home.Y) > Near && !refused[way]) { refused[way] = true; Says = Ask.Again; return; }
            Shiver = Math.Max(Shiver, noise);
            Rests.Add(s);
            sides.Add(way);
            Flicked[way] = true;
            Says = Ask.Push;
            if (Flicked.Any(f => !f)) return;
            if (!checkedAgain) { checkedAgain = true; if (Doubtful()) return; }
            double around;
            Centre = Circle(Rests, out around);
            Around = around;
            Now = Step.Turn;
            Says = Ask.Turn;
            turnAt = now;
        }

        // One stop far from all the others is asked for again, once.
        bool Doubtful()
        {
            double all, without = double.MaxValue;
            int worst = -1;
            Circle(Rests, out all);
            if (all < 5) return false;
            for (int i = 1; i < Rests.Count; i++)
            {
                double r;
                Circle(Rests.Where((s, n) => n != i).ToList(), out r);
                if (r < without) { without = r; worst = i; }
            }
            if (without > all / 2) return false;
            // The first stop is the stick left alone, then there is one for each push.
            Flicked[sides[worst - 1]] = false;
            sides.RemoveAt(worst - 1);
            Rests.RemoveAt(worst);
            Says = Ask.Again;
            return true;
        }

        // The smallest circle around these places: it goes through two or three of them.
        internal static Spot Circle(IList<Spot> all, out double radius)
        {
            var best = all[0];
            radius = 0;
            if (all.Count == 1) return best;
            radius = double.MaxValue;
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                    for (int k = j; k < all.Count; k++)
                    {
                        Spot c, a = all[i], b = all[j], d = all[k];
                        if (k == j) c = new Spot { X = (a.X + b.X) / 2, Y = (a.Y + b.Y) / 2 };
                        else
                        {
                            double bx = b.X - a.X, by = b.Y - a.Y, dx = d.X - a.X, dy = d.Y - a.Y, twice = 2 * (bx * dy - by * dx);
                            if (Math.Abs(twice) < 1e-9) continue;
                            double bb = bx * bx + by * by, dd = dx * dx + dy * dy;
                            c = new Spot { X = a.X + (dy * bb - by * dd) / twice, Y = a.Y + (bx * dd - dx * bb) / twice };
                        }
                        double r = Length(a.X - c.X, a.Y - c.Y);
                        if (r < radius && all.All(s => Length(s.X - c.X, s.Y - c.Y) <= r + 1e-6)) { radius = r; best = c; }
                    }
            return best;
        }

        void Turn(double now, double x, double y)
        {
            double dx = x - Centre.X, dy = y - Centre.Y, far = Length(dx, dy), ms = now - turnAt;
            turnAt = now;
            Says = Ask.Turn;
            if (far < TurnFrom) { turning = false; return; }
            double next = Math.Atan2(dy, dx);
            if (turning)
            {
                double moved = Math.IEEERemainder(next - angle, 2 * Math.PI) / (2 * Math.PI);
                turned += moved;
                speed += ((ms <= 0 ? 0 : Math.Abs(moved) / ms * 1000) - speed) * .1;
                if (speed > TooFast) Says = Ask.Slower;
            }
            turning = true;
            angle = next;
            reach[SideOf(dx, dy, StickWear.Sides)].Add(far);
            Progress = Math.Min(1, Math.Min(Math.Abs(turned) / Turns, reach.Average(r => Math.Min(1.0, r.Count / (double)SamplesEach))));
            if (Progress >= 1) { Now = Step.Done; TooWorn = !Result().IsValid(); }
        }

        // How far from the middle, in any direction, the stick stopped.
        public double Found { get { return Rests.Count == 0 ? 0 : Rests.Max(r => r.Tilt); } }

        // Not the farthest value: it can be a wrong one, or a corner of the gate.
        double Edge(int side) { var r = reach[side].OrderByDescending(v => v).ToList(); return r.Count == 0 ? 0 : r[Math.Min(r.Count - 1, Math.Max(1, r.Count / 3))]; }

        // The side where it goes the least far, and how far it goes there.
        public double Shortest(out double at)
        {
            var ends = Enumerable.Range(0, StickWear.Sides).Select(i => { double a = i * 2 * Math.PI / StickWear.Sides, r = Edge(i); return new { a, tilt = Length(Centre.X + Math.Cos(a) * r, Centre.Y + Math.Sin(a) * r) }; }).ToList();
            var least = ends.OrderBy(e => e.tilt).First();
            at = least.a;
            return least.tilt;
        }

        public StickWear Result()
        {
            return new StickWear
            {
                Model = "?", X = Math.Round(Centre.X, 2), Y = Math.Round(Centre.Y, 2), Shiver = Math.Round(Shiver, 2), Found = Math.Round(Found, 1),
                // It can stop a little further than what was seen in a few pushes.
                Rest = Math.Round(Around * 1.3 + Shiver + 1, 2),
                Reach = Enumerable.Range(0, StickWear.Sides).Select(i => Math.Round(Edge(i), 1)).ToArray()
            };
        }
    }
}
