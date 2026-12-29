using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MoreBetter
{
    // What the gyroscope of one controller gets wrong. In degrees per second.
    public class Calibration : PerController
    {
        public const double MostRest = 40, MostShake = 15, LeastScale = .5, MostScale = 2;

        // What it says when nothing moves, and how much that trembles.
        public double X, Y, Z, Shake;
        // Real speed for one that it says, and what it counted for a full turn, 0 when that wasn't measured.
        public double Scale = 1, Counted;

        public double Rest { get { return Math.Sqrt(X * X + Y * Y + Z * Z); } }

        public bool IsValid()
        {
            return !string.IsNullOrEmpty(Model) && Rest <= MostRest && Shake >= 0 && Shake <= MostShake && Scale >= LeastScale && Scale <= MostScale && Counted >= 0 && Counted <= 360 / LeastScale;
        }
    }

    // Puts the movements right in the message itself, so that the game, the emulators and the tool all get the same.
    sealed class Calibrator
    {
        const int Turning = 12, Gravity = 18;
        const double UnitsPerDegree = 32768 / 2000.0;
        byte[] seen, made;
        Calibration by;
        readonly double[] left = new double[3]; // what rounding took away goes to the next message

        public byte[] Fix(Calibration c, byte[] motion)
        {
            if (motion == null || c == null || c.Off) { seen = null; return motion; }
            if (motion == seen && c == by) return made;
            seen = motion;
            by = c;
            made = motion;
            if (BitConverter.ToInt64(motion, Turning) == 0 && BitConverter.ToInt32(motion, Turning + 8) == 0) return made; // nothing measured
            made = (byte[])motion.Clone();
            var wrong = new[] { c.X, c.Y, c.Z };
            for (int i = 0; i < 3; i++)
            {
                double v = (BitConverter.ToInt16(motion, Turning + 2 * i) - wrong[i] * UnitsPerDegree) * c.Scale + left[i];
                double sent = Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(v)));
                left[i] = Math.Max(-1, Math.Min(1, v - sent));
                BitConverter.GetBytes((short)sent).CopyTo(made, Turning + 2 * i);
            }
            return made;
        }
    }

    // Notes every movement with its moment: a window that stops for an instant would miss a part of the turn.
    sealed class MotionTape : IDisposable
    {
        const double AtLeastMs = 16;
        const int Most = 20000;
        readonly List<KeyValuePair<double, byte[]>> heard = new List<KeyValuePair<double, byte[]>>();
        volatile bool stop;

        public MotionTape(Func<byte[]> read, Func<double> clock)
        {
            new Thread(() =>
            {
                byte[] last = null;
                double at = double.NegativeInfinity;
                while (!stop)
                {
                    byte[] now;
                    try { now = read(); } catch (ObjectDisposedException) { return; }
                    double ms = clock();
                    if (now != last || ms - at >= AtLeastMs)
                    {
                        lock (heard) if (heard.Count < Most) heard.Add(new KeyValuePair<double, byte[]>(ms, now));
                        last = now;
                        at = ms;
                    }
                    Thread.Sleep(2);
                }
            }) { IsBackground = true, Name = "Calibration" }.Start();
        }

        public List<KeyValuePair<double, byte[]>> Take() { lock (heard) { var all = heard.ToList(); heard.Clear(); return all; } }
        public void Dispose() { stop = true; }
    }

    // Finds what the gyroscope of a controller gets wrong: left alone on a table, then turned all the way around.
    sealed class CalibrationTest
    {
        public enum Step { Rest, Turn, Done }
        public enum Ask { Leave, Wait, Shaky, Turn, Back, Early, Settle, Again, Lifted }

        const double RestMs = 3000, LookMs = 250, Sway = 1, Jump = 15, ShakyMs = 12000;
        const double Around = 6, NearlyAround = 300, HalfAround = 90, Lift = 22, Flat = 12, LiftMs = 300, LostMs = 1000;
        const double Calm = 4, CalmMs = 300, SettleMs = 2500;
        // A hand never puts it back quite where it was: a smaller mistake than this isn't one of the controller.
        const double HandPart = .02, AgreePart = .03;

        public Step Now { get; private set; }
        public Ask Says { get; private set; }
        // From 0 to 1, for what is being measured at rest.
        public double Progress { get; private set; }
        // Degrees around since the start of this turn, counterclockwise. What the last full turn counted.
        public double Angle { get; private set; }
        public double Last { get; private set; }
        // The same without the correction, and with it, once everything is known.
        public double Before { get; private set; }
        public double After { get; private set; }

        readonly double[] rest = new double[3], up = new double[3], low = new double[3], high = new double[3];
        readonly double[] sum = new double[3], square = new double[3], pull = new double[3], look = new double[3];
        int all, looked;
        double from = -1, lookFrom, triedFrom = -1, before = -1, rate, bare, liftedAt = -1, calmAt = -1, askedAt, asked;
        readonly List<double> turns = new List<double>();
        double shake, counted;
        bool turned;

        public CalibrationTest() { }
        // For the tests: as if it had come this far.
        internal CalibrationTest(Ask says) { Says = says; Now = says < Ask.Turn ? Step.Rest : Step.Turn; Last = 341; }

        static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        static double Size(double[] a) { return Math.Sqrt(Dot(a, a)); }

        // Pressed: the hand says that it made the full turn.
        public void See(double now, byte[] motion, bool pressed)
        {
            var v = Senses.TurningOf(motion);
            var g = Senses.GravityOf(motion);
            if (Now == Step.Rest) { Lie(now, v, g); return; }
            var bareRate = Dot(v, up);
            var right = v.Select((x, i) => x - rest[i]).ToArray();
            double speed = Dot(right, up), ms = before < 0 ? 0 : now - before;
            before = now;
            double turn = (speed + rate) / 2 * ms / 1000, wrong = (bareRate + bare) / 2 * ms / 1000;
            rate = speed;
            bare = bareRate;
            if (Now == Step.Done) { Before += wrong; After += turn * Scale; return; }
            Angle += turn;
            if (ms > LostMs) { Restart(Ask.Turn); return; }

            // Off the table, it no longer turns around the same line.
            double size = Size(g), lean = size < .3 ? 0 : Math.Acos(Math.Max(-1, Math.Min(1, Dot(g, up) / size))) * 180 / Math.PI;
            if (Says == Ask.Lifted)
            {
                Angle = 0;
                if (lean > Flat || Size(right) > Calm) calmAt = now;
                else if (now - calmAt > 2 * CalmMs) Restart(Ask.Turn);
                return;
            }
            if (Says == Ask.Settle && lean > Flat) { Angle = asked; Count(); return; }
            if (lean < Lift) liftedAt = now;
            else if (now - liftedAt > LiftMs) { Says = Ask.Lifted; calmAt = now; return; }

            if (Says == Ask.Settle)
            {
                if (Size(right) > Calm) calmAt = now;
                if (now - calmAt < CalmMs && now - askedAt < SettleMs) return;
                Count();
                return;
            }
            double far = Math.Abs(Angle);
            if (pressed)
            {
                if (far < HalfAround) { Says = Ask.Early; return; }
                Says = Ask.Settle;
                asked = Angle;
                askedAt = calmAt = now;
            }
            else if (far >= NearlyAround) Says = Ask.Back;
            else if (far > (Says == Ask.Early ? HalfAround : Around)) Says = Ask.Turn;
        }

        void Restart(Ask says) { Angle = 0; Says = says; liftedAt = before; }

        void Lie(double now, double[] v, double[] g)
        {
            if (triedFrom < 0) triedFrom = now;
            if (from < 0)
            {
                from = lookFrom = now;
                all = looked = 0;
                for (int i = 0; i < 3; i++) { sum[i] = square[i] = pull[i] = look[i] = 0; low[i] = double.MaxValue; high[i] = double.MinValue; }
            }
            bool still = true;
            for (int i = 0; i < 3; i++)
            {
                if (all > 0 && Math.Abs(v[i] - sum[i] / all) > Jump || Math.Abs(v[i]) > 2 * Calibration.MostRest) still = false;
                sum[i] += v[i]; square[i] += v[i] * v[i]; pull[i] += g[i]; look[i] += v[i];
            }
            all++;
            looked++;
            if (still && now - lookFrom >= LookMs)
            {
                // A sensor trembles around the same value, a hand never stays there.
                for (int i = 0; i < 3; i++)
                {
                    double mean = look[i] / looked;
                    low[i] = Math.Min(low[i], mean);
                    high[i] = Math.Max(high[i], mean);
                    if (high[i] - low[i] > Sway) still = false;
                    look[i] = 0;
                }
                looked = 0;
                lookFrom = now;
            }
            if (!still || Size(sum) / all > Calibration.MostRest)
            {
                from = -1;
                Progress = 0;
                Says = now - triedFrom > ShakyMs ? Ask.Shaky : Ask.Leave;
                return;
            }
            Progress = Math.Min(1, (now - from) / RestMs);
            if (Progress > .1) Says = Ask.Wait;
            if (now - from < RestMs) return;
            double most = 0, weight = Size(pull);
            for (int i = 0; i < 3; i++)
            {
                rest[i] = sum[i] / all;
                most = Math.Max(most, square[i] / all - rest[i] * rest[i]);
                up[i] = weight == 0 ? (i == 1 ? 1 : 0) : pull[i] / weight;
            }
            shake = Math.Min(Calibration.MostShake, 3.4 * Math.Sqrt(Math.Max(0, most)));
            before = now;
            rate = bare = 0;
            Now = Step.Turn;
            Restart(Ask.Turn);
        }

        void Count()
        {
            Last = Math.Abs(Angle);
            if (Math.Abs(Last / 360 - 1) <= HandPart) { End(Last, 1); return; }
            // Something else than a full turn: believed when a second one says the same.
            double same = turns.LastOrDefault();
            turns.Add(Last);
            double mean = (Last + same) / 2;
            if (same > 0 && Math.Abs(Last - same) / 360 <= AgreePart && 360 / mean >= Calibration.LeastScale && 360 / mean <= Calibration.MostScale) { End(mean, 360 / mean); return; }
            Restart(Ask.Again);
        }

        void End(double count, double scale)
        {
            turned = true;
            counted = count;
            Scale = scale;
            Now = Step.Done;
        }

        public double Scale { get; private set; }

        // Without the full turn: the speed stays the one known from before.
        public void Skip(Calibration old)
        {
            if (Now != Step.Turn) return;
            Scale = old == null ? 1 : old.Scale;
            counted = old == null ? 0 : old.Counted;
            Now = Step.Done;
        }

        // The full turn was made this time.
        public bool Turned { get { return turned; } }

        public Calibration Result() { return new Calibration { X = rest[0], Y = rest[1], Z = rest[2], Shake = shake, Scale = Scale, Counted = counted }; }
    }
}
