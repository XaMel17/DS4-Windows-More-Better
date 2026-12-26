using System;
using System.Collections.Generic;
using System.Linq;

namespace MoreBetter
{
    // Where a stick goes, how round its way along the edge is, and where it rests. Positions go from -1 to 1.
    sealed class StickProbe
    {
        public const int Sides = 72;
        const double Edge = .7, Enough = .9, QuietMs = 500, Quiet = .03, Middle = .35;

        readonly double[] far = new double[Sides];
        readonly List<Tuple<double, double, double>> calm = new List<Tuple<double, double, double>>();
        double lastX, lastY;
        bool moved;

        public double Left { get; private set; }
        public double Right { get; private set; }
        public double Up { get; private set; }
        public double Down { get; private set; }
        public double X { get { return lastX; } }
        public double Y { get { return lastY; } }
        // How far it rests from the middle, and how much it trembles there. Below 0 until it is let go.
        public double Rest { get; private set; }
        public double Shiver { get; private set; }

        public StickProbe() { Clear(); }

        public void Clear()
        {
            Array.Clear(far, 0, Sides);
            calm.Clear();
            Left = Right = Up = Down = 0;
            Rest = Shiver = -1;
            moved = false;
        }

        public double At(int side) { return far[(side % Sides + Sides) % Sides]; }
        static int SideOf(double x, double y) { return ((int)Math.Round(Math.Atan2(y, x) / (2 * Math.PI) * Sides) + Sides) % Sides; }

        public bool Seen { get { return moved; } }
        // From 0 to 1: how much of the edge was followed.
        public double Turned { get { return far.Count(f => f >= Edge) / (double)Sides; } }
        // Average distance to a perfect circle, below 0 until almost all of the edge was followed.
        public double Off { get { var edge = far.Where(f => f >= Edge).ToList(); return edge.Count < Sides * Enough ? -1 : edge.Average(f => Math.Abs(f - 1)); } }
        // The side where it goes the least far.
        public double Least { get { return Math.Min(Math.Min(Left, Right), Math.Min(Up, Down)); } }

        public void Add(double x, double y, double now)
        {
            double r = Math.Sqrt(x * x + y * y), before = Math.Sqrt(lastX * lastX + lastY * lastY);
            Left = Math.Max(Left, -x); Right = Math.Max(Right, x); Up = Math.Max(Up, y); Down = Math.Max(Down, -y);
            if (r > .5) moved = true;
            int side = SideOf(x, y);
            if (r > Edge) far[side] = Math.Max(far[side], r);
            // Turned quickly, it skips some sides between two readings.
            if (r > Edge && before > Edge)
            {
                int from = SideOf(lastX, lastY), step = ((side - from + Sides + Sides / 2) % Sides) - Sides / 2;
                if (Math.Abs(step) < Sides / 5) for (int i = 1; i < Math.Abs(step); i++) { int at = (from + Math.Sign(step) * i + Sides) % Sides; far[at] = Math.Max(far[at], before + (r - before) * i / Math.Abs(step)); }
            }
            lastX = x;
            lastY = y;

            calm.Add(Tuple.Create(now, x, y));
            calm.RemoveAll(c => now - c.Item1 > QuietMs * 2);
            var late = calm.Where(c => now - c.Item1 <= QuietMs).ToList();
            double wide = Math.Max(late.Max(c => c.Item2) - late.Min(c => c.Item2), late.Max(c => c.Item3) - late.Min(c => c.Item3));
            if (r > Middle || wide > Quiet || now - calm[0].Item1 < QuietMs || !moved) return;
            double cx = late.Average(c => c.Item2), cy = late.Average(c => c.Item3);
            Rest = Math.Sqrt(cx * cx + cy * cy);
            Shiver = wide;
        }
    }

    // How far a trigger goes, and whether it comes back. Levels go from 0 to 1.
    sealed class TriggerProbe
    {
        const double QuietMs = 400, Quiet = .02;
        double last, since;

        public double Now { get { return last; } }
        public double Most { get; private set; }
        // Below 0 until it is let go after a press.
        public double Rest { get; private set; }

        public TriggerProbe() { Clear(); }
        public void Clear() { Most = 0; Rest = -1; }

        public void Add(double level, double now)
        {
            if (Math.Abs(level - last) > Quiet) { since = now; last = level; }
            if (level > Most) Most = level;
            if (Most > .5 && level < .4 && now - since > QuietMs) Rest = level;
        }
    }

    // Short vibrations to compare the motors: the strong one and the light one, from 0 to 1, after so many milliseconds.
    static class Feelings
    {
        public const int LengthMs = 1600;

        public static double[] Shot(double t) { double k = t % 400; return t > 1200 ? new double[2] : new[] { k < 90 ? 1 : 0, k < 45 ? 1.0 : 0 }; }
        public static double[] Engine(double t) { double k = t / LengthMs; return new[] { .15 + .5 * k + .12 * Math.Sin(t / (28 - 14 * k)), .1 + .35 * k }; }
        public static double[] Heart(double t) { double k = t % 800; return new[] { k < 110 ? .9 : k > 220 && k < 330 ? .55 : 0, 0 }; }
        public static double[] Rain(double t) { int k = (int)(t / 50); return new[] { 0, new[] { .5, 0, .25, 0, 0, .7, 0, .3, 0, .45, 0, 0, .6, 0, .2, .35 }[k % 16] }; }
    }
}
